# Fetches freely licensed songs and the tools to prepare them
$d = 'C:\pt'; New-Item -ItemType Directory -Force $d | Out-Null
$jobs = @(
  Start-ThreadJob { curl.exe -sSL -o C:\pt\ff.zip https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip; Expand-Archive C:\pt\ff.zip C:\pt\ff }
  Start-ThreadJob { python -m pip install -q mutagen }
  Start-ThreadJob { curl.exe -fsSL --retry 5 --retry-all-errors -o C:\pt\vibe.ogg "https://raw.githubusercontent.com/librosa/data/main/audio/Kevin_MacLeod_-_Vibe_Ace.ogg" }
  1..4 | ForEach-Object { $n = $_; Start-ThreadJob { curl.exe -fsSL --retry 5 --retry-all-errors -o "C:\pt\g$using:n.mp3" "https://archive.org/download/nineinchnails_ghosts_I_IV/0$($using:n)_Ghosts_I_64kb.mp3" } }
)
$jobs | Wait-Job | Receive-Job
$ff = (Get-ChildItem -Recurse "$d\ff" -Filter ffmpeg.exe)[0].FullName
Get-ChildItem $d -File | ForEach-Object { Say "$($_.Name) $($_.Length)" }
# A sound nobody knows, for songs that can only be found by name
function Unknown($file, $seconds, [string[]]$tags = @()) { & $ff -loglevel error -y -f lavfi -i "aevalsrc=0.2*sin($(300 + $seconds)*2*PI*t)*sin($seconds*t)+0.1*random(0):s=22050:d=$seconds" -ac 1 -b:a 32k @tags $file }
$env:PYTHONUTF8 = 1
@'
import sys, os, mutagen
for root in sys.argv[1:]:
    for r, _, fs in os.walk(root):
        for f in sorted(fs):
            p = os.path.join(r, f)
            try: m = mutagen.File(p)
            except Exception as e: print('TAGS', p, 'unreadable', type(e).__name__, flush=True); continue
            t = (m.tags if m else None) or {}
            g = lambda *k: next((str(t[x][0] if isinstance(t[x], list) else t[x]) for x in k if x in t), None)
            pic = any(k.startswith('APIC') or k in ('covr', 'metadata_block_picture') for k in t.keys()) or bool(getattr(m, 'pictures', []))
            print('TAGS', p, '|', g('TPE1', 'artist', '\xa9ART'), '-', g('TIT2', 'title', '\xa9nam'), '|', g('TALB', 'album', '\xa9alb'), '| art', pic, flush=True)
'@ | Set-Content -Encoding utf8 "$d\tags.py"
function Tags { python "$d\tags.py" @args | ForEach-Object { Say $_ } }
