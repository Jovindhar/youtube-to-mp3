#!/bin/bash
# Runs the app in Wine, on Linux or Mac, with songs that are known by sound, known by name only, or unknown.
# RELEASE is the published version to test, such as v1.0.6. MusicBrainz is often too busy for test machines, so if
# that doesn't name every song within MINUTES, there is a second round with a build that asks patient.py instead.
set +e
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); repo=$(cd "$here/../.." && pwd); start=$(date +%s)
say() { echo "[$(( $(date +%s) - start ))s] $*"; }
shot() {
  if [ "$(uname)" = Darwin ]; then screencapture -x /tmp/shot.png && sips -s format jpeg -Z 1200 /tmp/shot.png --out /tmp/shot.jpg >/dev/null
  else import -window root /tmp/shot.jpg; fi
  echo "SHOT-BEGIN $1"; base64 < /tmp/shot.jpg | tr -d '\n' | fold -w 4000 | sed 's/^/SHOT /'; echo; echo SHOT-END
}
export WINEDEBUG=${WINEDEBUG:-err+module,fixme-all} WINEDLLOVERRIDES='mscoree=;mshtml=' WINEPREFIX=${WINEPREFIX:-$HOME/ptwine}
say "$($WINE --version) on $(uname -sm)"; $WINE --version > /dev/null || exit 1

python3 "$here/patient.py" $PATIENT > /tmp/patient.log 2>&1 &
patient=$!
rm -rf /tmp/src; cp -r "$repo/src" /tmp/src
perl -pi -e 's#https://musicbrainz.org/ws/2#http://localhost:8124/ws/2#' /tmp/src/Core/MusicBrainzSearch.cs
perl -pi -e 's#^( *)browser_integration=false#$1server_host=localhost\n$1server_port=8124\n$&#' /tmp/src/Core/SongFixer.cs
( cd /tmp/src && dotnet publish App -c Release -o /tmp/app 2>&1 | grep -E "error|->" ) & jobs=($!)
( python3 -m venv /tmp/v && /tmp/v/bin/pip install -q mutagen ) > /dev/null 2>&1 & jobs+=($!)
for n in 1 2; do [ -f /tmp/g$n.mp3 ] || { curl -fsSL --retry 5 --retry-all-errors -o /tmp/g$n.mp3 "https://archive.org/download/nineinchnails_ghosts_I_IV/0${n}_Ghosts_I_64kb.mp3" & jobs+=($!); }; done
curl -fsSL --retry 5 -o /tmp/release.exe "https://github.com/Jovindhar/youtube-to-mp3/releases/download/$RELEASE/YouTubeToMP3.exe" & jobs+=($!)
$WINE wineboot -i > /tmp/boot.log 2>&1; wait "${jobs[@]}"
c="$WINEPREFIX/drive_c"; user=$(ls "$c/users" | grep -v Public | head -1); local="$c/users/$user/AppData/Local/YouTubeToMP3"; out="$c/users/$user/Music/YouTube to MP3"
mkdir -p "$c/app"; cp "$here/dump.exe" "$c/"
say "ready; icuuc.dll in Wine: $(ls "$c/windows/system32" | grep -ic '^icuuc.dll'); sizes: $(ls -la /tmp/release.exe /tmp/app/*.exe /tmp/g?.mp3 | awk '{print $5}' | tr '\n' ' ')"

cat > /tmp/tags.py <<'P'
import sys, os, mutagen
if sys.argv[1] == 'strip':
    for p in sys.argv[2:]: mutagen.File(p).delete()
    sys.exit()
for r, _, fs in os.walk(sys.argv[1]):
    for f in sorted(fs):
        t = mutagen.File(os.path.join(r, f)).tags or {}
        print('TAGS', f, '|', t.get('TPE1'), '-', t.get('TIT2'), '|', t.get('TALB'), '| art', any(k.startswith('APIC') for k in t.keys()))
P
songs() {  # puts them in place, with nothing left of an earlier round
  rm -rf "$c/in" "$out" "$local/history.json"; mkdir -p "$c/in/a" "$c/in/b" "$out"
  cp /tmp/g1.mp3 "$c/in/a/track one.mp3"; cp /tmp/g2.mp3 "$c/in/b/some upload é 日本.mp3"; /tmp/v/bin/python /tmp/tags.py strip "$c/in/a/track one.mp3" "$c/in/b/some upload é 日本.mp3"
  cp "$here/media/yellow.mp3" "$c/in/b/Coldplay - Yellow (Official Video).mp3"; cp "$here/media/africa.mp3" "$c/in/Toto - Africa.mp3"
  cp "$here/../tone.mp3" "$c/in/just a tone.mp3"; cp "$here/media/someone.mp3" "$out/01 - Adele - Someone Like You.mp3"
}
sums() { find "$c/in" -type f -exec shasum {} \; | sort; }
named() { find "$out" -name "*.mp3" | grep -cE "Ghosts I|Coldplay - Yellow|Toto - Africa|/Adele - Someone"; }
picards() { ps ax | grep -c "[M]usicBrainz-Picard-"; }
windows() { $WINE 'C:\dump.exe' 'C:\dump.txt' > /dev/null 2>&1; tr -d '\r' < "$c/dump.txt"; }
state() {
  ps axo time,pcpu,command | grep -E "[M]usicBrainz-Picard-|[f]pcalc" | awk '{print $1, $2"%"}' | tr '\n' ';'
  lsof -nP -iTCP 2>/dev/null | grep -iE "wine|picard" | awk '{print $9, $10}' | sed 's/.*->//' | sort | uniq -c | tr '\n' ';'; tail -1 /tmp/patient.log
}
round() {  # $1: its name, $2: the app
  "$(dirname "$WINE")/wineserver" -k; sleep 3; songs; cp "$2" "$c/app/YouTubeToMP3.exe"; before=$(sums)
  $WINE start 'C:\app\YouTubeToMP3.exe' 'C:\in' "$($WINE winepath -w "$out" 2>/dev/null)" > /tmp/app.log 2>&1
  # Picard's logs are there only for a moment
  ( while sleep 0.6; do cp "$local"/work/*/picard.log /tmp/picard.log && cp /tmp/picard.log "/tmp/picard-$1-$(cksum < /tmp/picard.log | cut -d' ' -f1).log"; done ) 2> /dev/null & logs=$!
  sleep 20; ps ax | grep -q "[Y]ouTubeToMP3.exe" || { say "$1: the app is not running"; cat /tmp/app.log; shot "$1"; return; }
  for i in $(seq 1 ${MINUTES:-5}0); do
    sleep 5; text=$(windows)
    [ $((i % 5)) = 1 ] && say "$1: $(named) of 5 named; Picard processes: $(picards); $(state)"
    grep -A60 Unhandled <<< "$text" && break
    grep -q "Finished: " <<< "$text" && break
  done
  say "$1: $(named) of 5 named; the app says: $(grep -oE "(Finished: |Finding|Waiting|Picard \().*" <<< "$text" | head -1)"; shot "$1"; /tmp/v/bin/python /tmp/tags.py "$out"
  kill $logs
  if [ "$(named)" = 0 ]; then  # the app tells the reason on a double-click
    $WINE 'C:\dump.exe' 'C:\dump.txt' "first song" > /dev/null 2>&1; sleep 3; echo "why the first song failed:"; windows | grep -v WindowsForms
    $WINE 'C:\dump.exe' 'C:\dump.txt' OK > /dev/null 2>&1
  fi
  [ "$before" = "$(sums)" ] && echo "originals unchanged" || echo "ORIGINALS CHANGED"
  echo "in the trash: $(ls ~/.Trash ~/.local/share/Trash/files 2>/dev/null | tr '\n' ' ') | left in the work folder: $(find "$local/work" -type f 2>/dev/null | wc -l) | tools: $(ls "$local/tools/picard" | tr '\n' ' ')"
  grep -v "^$" /tmp/app.log | head -12 | cut -c1-200
  for l in $(ls -t /tmp/picard-$1-*.log 2>/dev/null | head -3); do echo "-- $l"; grep -E "^E:" $l | cut -c1-300 | head -14; done
}
round release /tmp/release.exe
[ "$(named)" -ge 5 ] || { round patient /tmp/app/YouTubeToMP3.exe; echo "answers from MusicBrainz: $(curl -s localhost:8124/seen)"; tail -30 /tmp/patient.log; }
[ -f "$here/after-$(uname).sh" ] && . "$here/after-$(uname).sh"
kill $patient
say "end"
