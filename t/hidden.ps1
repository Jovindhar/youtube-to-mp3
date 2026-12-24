. $PSScriptRoot/lib.ps1
$d = 'C:\pt'; New-Item -ItemType Directory -Force "$d\w" | Out-Null; Set-Location $d
$dl = {
  param($o, $u) curl.exe -sSL --retry 2 -o $o $u
}
$jobs = @(
  Start-ThreadJob { curl.exe -sSL -o C:\pt\picard.exe https://github.com/metabrainz/picard/releases/latest/download/MusicBrainz-Picard-3.0.6.exe }
  Start-ThreadJob { curl.exe -sSL -o C:\pt\ff.zip https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip; Expand-Archive C:\pt\ff.zip C:\pt\ff }
  Start-ThreadJob { python -m pip install -q mutagen }
  Start-ThreadJob { curl.exe -sSL -o C:\pt\vibe.ogg "https://raw.githubusercontent.com/librosa/data/main/audio/Kevin_MacLeod_-_Vibe_Ace.ogg" }
)
$jobs | Wait-Job | Receive-Job
$ff = (Get-ChildItem -Recurse "$d\ff" -Filter ffmpeg.exe)[0].FullName
$meta = curl.exe -sSL https://archive.org/metadata/nineinchnails_ghosts_I_IV | ConvertFrom-Json
$mp3 = @($meta.files | Where-Object { $_.name -like '*.mp3' } | Sort-Object name)
Say "archive files: $($mp3.Count): $(($mp3 | Select-Object -First 5).name -join ' | ')"
$i = 0
foreach ($m in $mp3 | Select-Object -Skip 1 -First 4) { $i++; curl.exe -sSL -o "$d\g$i.mp3" ("https://archive.org/download/nineinchnails_ghosts_I_IV/" + [uri]::EscapeDataString($m.name)) }
function Work($n, $name) { New-Item -ItemType Directory -Force "$d\w\$n" | Out-Null; "$d\w\$n\$name" }
& $ff -loglevel error -y -i "$d\g1.mp3" -map 0:a -map_metadata -1 -c copy (Work 1 'track one.mp3')
& $ff -loglevel error -y -i "$d\g2.mp3" -map 0:a -map_metadata -1 -b:a 192k (Work 2 'Nine Inch Nails - Ghosts 3 (Official Video).mp3')
& $ff -loglevel error -y -i "$d\g2.mp3" -map 0:a -map_metadata -1 -c:a flac (Work 3 'same song again ＂日本＂.flac')
& $ff -loglevel error -y -i "$d\g3.mp3" -map 0:a -map_metadata -1 -b:a 128k (Work 4 'unknown.m4a')
& $ff -loglevel error -y -i "$d\vibe.ogg" -map 0:a -map_metadata -1 -metadata artist='Kevin MacLeod' -metadata title='Vibe Ace' -b:a 192k (Work 5 'Kevin MacLeod - Vibe Ace.mp3')
Copy-Item "$PSScriptRoot\tone.mp3" (Work 6 'just a tone.mp3')
& $ff -loglevel error -y -i "$d\g4.mp3" -map 0:a -map_metadata -1 -c:a libopus -b:a 128k (Work 7 'webm rip.opus')
$files = @(Get-ChildItem -Recurse -File "$d\w").FullName
@'
import sys, os, mutagen
for r, _, fs in os.walk(sys.argv[1]):
    for f in fs:
        p = os.path.join(r, f); m = mutagen.File(p); t = m.tags or {}
        g = lambda *k: next((str(t[x]) for x in k if x in t), None)
        pic = sum(len(getattr(v, 'data', b'')) for k, v in t.items() if k.startswith('APIC')) if hasattr(t, 'getall') else len(getattr(m, 'pictures', []) or t.get('covr', []) or t.get('metadata_block_picture', []))
        print('TAGS', os.path.relpath(p, sys.argv[1]), '| artist', g('TPE1', 'artist', '\xa9ART'), '| title', g('TIT2', 'title', '\xa9nam'), '| album', g('TALB', 'album', '\xa9alb'), '| pic', pic, '| ver', getattr(t, 'version', ''), flush=True)
'@ | Set-Content -Encoding utf8 "$d\tags.py"
$env:PYTHONUTF8 = 1
function Tags($t) { Say $t; python "$d\tags.py" "$d\w" | ForEach-Object { Say $_ } }
Tags 'before'
@'
[persist]
setup_wizard_completed=true
tutorial_disabled=true

[setting]
show_new_user_dialog=false
browser_integration=false
'@ | Set-Content -Encoding ascii "$d\hidden.ini"
$env:QT_QPA_PLATFORM = 'offscreen'
$p = Launch "$d\picard.exe" (@('-c', "$d\hidden.ini", '-s', '-M', '-N', '-P', '--no-crash-dialog', '-d', '-e', 'LOAD') + $files + @('-e', 'SCAN', '-e', 'SAVE_MODIFIED', '-e', 'WRITE_LOGS', "$d\log.txt", '-e', 'QUIT', 'FORCE'))
Start-Sleep 9; State 'hidden running'; Shot 'hidden'
$done = $p.WaitForExit(150000); Say "exited: $done code: $(if ($done) { $p.ExitCode })"
State 'end'
if (-not $done) { Shot 'stuck'; $p.Kill($true) }
Tags 'after'
if (Test-Path "$d\log.txt") { Get-Content "$d\log.txt" -Encoding utf8 | Where-Object { $_ -match 'command|rror|AcoustID|Saving|matched|threshold|arning|release/' } | Select-Object -First 170 | ForEach-Object { Write-Host "LOG $($_.Substring(0, [Math]::Min(330, $_.Length)))" } } else { Say 'no log' }
Get-ChildItem -Recurse $d -Depth 2 -Exclude ff | Where-Object { $_.FullName -notmatch '\\ff|\\w\\' } | ForEach-Object { Say $_.FullName }
Get-Content "$d\hidden.ini" | ForEach-Object { Write-Host "LOG INI $_" }
