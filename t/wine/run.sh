#!/bin/bash
# Runs the app in Wine, on Linux or Mac, with songs that are known by sound, known by name only, or unknown.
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
if [ -n "$PATIENT" ]; then  # the app then asks patient.py instead of MusicBrainz itself
  python3 "$here/patient.py" > /tmp/patient.log 2>&1 &
  patient=$!
  sed -i.bak 's#https://musicbrainz.org/ws/2#http://localhost:8124/ws/2#' "$repo/src/Core/MusicBrainzSearch.cs"
  perl -pi -e 's#^( *)browser_integration=false#$1server_host=localhost\n$1server_port=8124\n$&#' "$repo/src/Core/SongFixer.cs"
fi
state() { ps axo time,pcpu,command | grep -E "[P]icard-3|[f]pcalc" | awk '{print $1, $2"%"}' | tr '\n' ';'; lsof -nP -iTCP 2>/dev/null | grep -iE "wine|picard" | awk '{print $9, $10}' | sed 's/.*->//' | sort | uniq -c | tr '\n' ';'; [ -n "$PATIENT" ] && tail -1 /tmp/patient.log; }
( cd "$repo" && dotnet publish src/App -c Release -o /tmp/app 2>&1 | grep -E "error|->" ) & jobs=($!)
( python3 -m venv /tmp/v && /tmp/v/bin/pip install -q mutagen ) > /dev/null 2>&1 & jobs+=($!)
for n in 1 2; do curl -fsSL --retry 5 --retry-all-errors -o /tmp/g$n.mp3 "https://archive.org/download/nineinchnails_ghosts_I_IV/0${n}_Ghosts_I_64kb.mp3" & jobs+=($!); done
$WINE wineboot -i > /tmp/boot.log 2>&1; wait "${jobs[@]}"
say "ready; icuuc.dll in Wine: $(ls "$WINEPREFIX/drive_c/windows/system32" | grep -ic '^icuuc.dll')"
c="$WINEPREFIX/drive_c"; user=$(ls "$c/users" | grep -v Public | head -1); local="$c/users/$user/AppData/Local/YouTubeToMP3"; out="$c/users/$user/Music/YouTube to MP3"
mkdir -p "$c/app" "$c/in/a" "$c/in/b" "$out"; cp /tmp/app/YouTubeToMP3.exe "$c/app/"; cp "$here/dump.exe" "$c/"
windows() { $WINE 'C:\dump.exe' 'C:\dump.txt' > /dev/null 2>&1; tr -d '\r' < "$c/dump.txt" | grep -v "WindowsForms"; }
cat > /tmp/strip.py <<'P'
import sys, mutagen
for p in sys.argv[1:]:
    f = mutagen.File(p); f.delete()
P
cp /tmp/g1.mp3 "$c/in/a/track one.mp3"; cp /tmp/g2.mp3 "$c/in/b/some upload é 日本.mp3"; /tmp/v/bin/python /tmp/strip.py "$c/in/a/track one.mp3" "$c/in/b/some upload é 日本.mp3"
cp "$here/media/yellow.mp3" "$c/in/b/Coldplay - Yellow (Official Video).mp3"; cp "$here/media/africa.mp3" "$c/in/Toto - Africa.mp3"
cp "$here/../tone.mp3" "$c/in/just a tone.mp3"; cp "$here/media/someone.mp3" "$out/01 - Adele - Someone Like You.mp3"
sums() { find "$c/in" -type f -exec shasum {} \; | sort; }
before=$(sums)
$WINE start 'C:\app\YouTubeToMP3.exe' 'C:\in' "$($WINE winepath -w "$out" 2>/dev/null)" > /tmp/app.log 2>&1
done_() { find "$out" -name "*.mp3" | grep -cE "Ghosts I|Coldplay - Yellow|Toto - Africa|/Adele - Someone"; }
sleep 25; ps ax | grep -q "[Y]ouTubeToMP3.exe" || { say "the app is not running"; cat /tmp/app.log; shot failed; exit 1; }
for i in $(seq 1 ${MINUTES:-7}0); do sleep 6; n=$(done_); p=$(ps ax | grep -c "[P]icard-3.0.6"); cp "$local"/work/*/picard.log /tmp/picard-$i.log 2>/dev/null; [ $((i % 5)) = 1 ] && say "$n of 5 named; Picard processes: $p; $(state)"; windows | grep -A60 Unhandled && { shot error; break; }; [ "$n" -ge 5 ] && [ "$p" = 0 ] && break; done
sleep 5; shot finished; say "$(done_) of 5 named"
cat > /tmp/tags.py <<'P'
import sys, os, mutagen
for r, _, fs in os.walk(sys.argv[1]):
    for f in sorted(fs):
        t = mutagen.File(os.path.join(r, f)).tags or {}
        print('TAGS', f, '|', t.get('TPE1'), '-', t.get('TIT2'), '|', t.get('TALB'), '| art', any(k.startswith('APIC') for k in t.keys()))
P
/tmp/v/bin/python /tmp/tags.py "$out"
[ "$before" = "$(sums)" ] && say "originals unchanged" || say "ORIGINALS CHANGED"
say "in the trash: $(ls ~/.Trash ~/.local/share/Trash/files 2>/dev/null | tr '\n' ' ')"
say "left in the work folder: $(find "$local/work" -type f 2>/dev/null | wc -l)"
grep -v "^$" /tmp/app.log | head -20
if [ -n "$PATIENT" ]; then echo "answers from MusicBrainz: $(curl -s localhost:8124/seen)"; tail -40 /tmp/patient.log; fi
for l in $(ls -t /tmp/picard-*.log 2>/dev/null | head -3); do echo "-- $l"; grep -E "^(E|W):" $l | cut -c1-330 | head -12; done
[ -f "$here/after-$(uname).sh" ] && . "$here/after-$(uname).sh"
[ -n "$patient" ] && kill $patient
say "end"
