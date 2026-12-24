#!/bin/bash
# Finds out why Picard doesn't start in this Wine: prints the text of its error window and what it could not load.
set +e
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); repo=$(cd "$here/../.." && pwd); start=$(date +%s)
say() { echo "[$(( $(date +%s) - start ))s] $*"; }
shot() { screencapture -x /tmp/shot.png && sips -s format jpeg -Z 1200 /tmp/shot.png --out /tmp/shot.jpg >/dev/null; echo "SHOT-BEGIN $1"; base64 < /tmp/shot.jpg | tr -d '\n' | fold -w 4000 | sed 's/^/SHOT /'; echo; echo SHOT-END; }
export WINEDLLOVERRIDES='mscoree=;mshtml=' WINEPREFIX=$HOME/ptwine WINEDEBUG=-all
c="$WINEPREFIX/drive_c"; gh=https://github.com
say "$($WINE --version) on $(uname -sm), macOS $(sw_vers -productVersion), $(sysctl -n machdep.cpu.brand_string), LANG=$LANG LC_ALL=$LC_ALL"
( python3 -m venv /tmp/v && /tmp/v/bin/pip install -q mutagen ) > /dev/null 2>&1 &
curl -fsSL --retry 3 -o /tmp/app.exe $gh/Jovindhar/youtube-to-mp3/releases/download/v1.0.4/YouTubeToMP3.exe &
curl -fsSL --retry 3 -o /tmp/p3.exe $gh/metabrainz/picard/releases/download/release-3.0.6/MusicBrainz-Picard-3.0.6.exe &
curl -fsSL --retry 3 -o /tmp/p2.exe $gh/metabrainz/picard/releases/download/release-2.13.3/MusicBrainz-Picard-2.13.3.exe &
curl -fsSL --retry 5 --retry-all-errors -o /tmp/g1.mp3 https://archive.org/download/nineinchnails_ghosts_I_IV/01_Ghosts_I_64kb.mp3 &
$WINE wineboot -i > /tmp/boot.log 2>&1; wait
user=$(ls "$c/users" | grep -v Public | head -1); local="$c/users/$user/AppData/Local/YouTubeToMP3"
mkdir -p "$c/app" "$c/in" "$c/p2" "$c/p3" "$local/tools/picard"
cp /tmp/app.exe "$c/app/YouTubeToMP3.exe"; cp /tmp/p3.exe "$local/tools/picard/MusicBrainz-Picard-3.0.6.exe"; cp "$here/dump.exe" "$c/"
cp /tmp/g1.mp3 "$c/in/track one.mp3"; /tmp/v/bin/python -c "import mutagen,sys; mutagen.File(sys.argv[1]).delete()" "$c/in/track one.mp3"
windows() { $WINE 'C:\dump.exe' 'C:\dump.txt' > /dev/null 2>&1; tr -d '\r' < "$c/dump.txt"; }
say "ready"; ls -la /tmp/app.exe /tmp/p3.exe /tmp/p2.exe /tmp/g1.mp3

echo "== the app"
WINEDEBUG=err+all,+loaddll,fixme-all $WINE start 'C:\app\YouTubeToMP3.exe' 'C:\in' > /tmp/app.log 2>&1
for i in $(seq 1 40); do
  sleep 3; windows > /tmp/win.txt; p=$(ps ax | grep -c "[P]icard-3.0.6"); [ $((i % 5)) = 1 ] && say "windows: $(grep -c ^WINDOW /tmp/win.txt), Picard processes: $p"
  grep -qE "Unhandled|Failed to|Traceback" /tmp/win.txt && break
  find "$c/users/$user/Music" "$HOME/Music" -name "*Ghosts*.mp3" 2>/dev/null | grep -q . && { say "NAMED"; break; }
done
say "windows now:"; cut -c1-6000 /tmp/win.txt; shot app
echo "-- not loaded or errors:"; grep -E ":err:" /tmp/app.log | sort | uniq -c | sort -rn | cut -c1-300 | head -40
echo "-- last files Picard loaded:"; grep -E "_MEI|picard" /tmp/app.log | grep -v ":err:" | sed 's/.*Loaded L//' | tail -12
cat "$local"/work/*/picard.log 2>/dev/null | tail -20
$WINE wineserver -k 2>/dev/null; "$(dirname "$WINE")/wineserver" -k; sleep 2; mkdir -p "$WINEPREFIX"

echo "== Picard 2.13.3, out of sight"
cp /tmp/p2.exe "$c/p2/picard2.exe"; cp "$c/in/track one.mp3" "$c/p2/song.mp3"
printf '[setting]\nshow_new_user_dialog=false\nbrowser_integration=false\nsave_images_to_tags=true\n' > "$c/p2/s.ini"
( QT_QPA_PLATFORM=offscreen WINEDEBUG=err+all,fixme-all $WINE start /wait 'C:\p2\picard2.exe' -c 'C:\p2\s.ini' --stand-alone-instance --no-player --no-restore --no-plugins --no-crash-dialog -e LOAD 'C:\p2\song.mp3' -e SCAN -e SAVE_MODIFIED -e WRITE_LOGS 'C:\p2\log.txt' -e QUIT FORCE; echo "exit $?" ) > /tmp/p2.log 2>&1 &
for i in $(seq 1 25); do sleep 3; grep -q "^exit" /tmp/p2.log && break; [ $((i % 6)) = 0 ] && windows | grep -E "Unhandled|Failed to|Traceback" && break; done
say "$(tail -1 /tmp/p2.log)"; windows | cut -c1-3000; grep ":err:" /tmp/p2.log | sort | uniq -c | head -8 | cut -c1-250; tail -12 "$c/p2/log.txt" | cut -c1-220
/tmp/v/bin/python - "$c/p2" <<'P'
import sys, os, mutagen
for r, _, fs in os.walk(sys.argv[1]):
    for f in fs:
        if f.endswith('.mp3'):
            t = mutagen.File(os.path.join(r, f)).tags or {}
            print('TAGS', f, '|', t.get('TPE1'), '-', t.get('TIT2'), '|', t.get('TALB'), '| art', any(k.startswith('APIC') for k in t.keys()))
P
"$(dirname "$WINE")/wineserver" -k; say "end"
