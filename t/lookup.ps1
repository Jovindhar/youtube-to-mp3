. $PSScriptRoot/lib.ps1
$d = 'C:\pt'; New-Item -ItemType Directory -Force $d | Out-Null; Set-Location $d
$jobs = @(
  Start-ThreadJob { curl.exe -sSL -o C:\pt\picard.exe https://github.com/metabrainz/picard/releases/latest/download/MusicBrainz-Picard-3.0.6.exe }
  Start-ThreadJob { curl.exe -sSL -o C:\pt\ff.zip https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip; Expand-Archive C:\pt\ff.zip C:\pt\ff }
  Start-ThreadJob { python -m pip install -q mutagen }
)
$jobs | Wait-Job | Receive-Job
$ff = (Get-ChildItem -Recurse "$d\ff" -Filter ffmpeg.exe)[0].FullName
$cases = @(
  @('exact', 'Rick Astley', 'Never Gonna Give You Up', 213), @('video longer', 'Rick Astley', 'Never Gonna Give You Up', 225),
  @('much longer', 'Rick Astley', 'Never Gonna Give You Up', 275), @('live', 'Adele', 'Someone Like You (Live from her living room)', 281),
  @('karaoke', 'Sing King', 'Someone Like You (Karaoke Version)', 287), @('featuring', 'Mark Ronson', 'Uptown Funk ft. Bruno Mars', 270),
  @('channel as artist', 'AdeleVEVO', 'Someone Like You', 285), @('typo', 'Weeknd', 'Blinding Light', 200),
  @('podcast', 'Some Cooking Podcast', 'Episode 12 How to cook rice', 1500), @('intro', 'My Holiday Channel', 'Intro', 31),
  @('vlog', 'Jane Travels', 'Morning in Lusaka', 640), @('swapped', 'Someone Like You', 'Adele', 285),
  @('remix', 'DJ Nobody', 'Blinding Lights (Remix)', 240), @('sped up', 'The Weeknd', 'Blinding Lights (sped up)', 160)
)
@'
import sys, os, mutagen
for f in sorted(os.listdir(sys.argv[1])):
    t = mutagen.File(os.path.join(sys.argv[1], f)).tags
    g = lambda k: str(t.get(k) or '-')
    hit = any(k.startswith('TXXX:MusicBrainz Album Id') for k in t.keys())
    print('CASE', f, '|', 'MATCH' if hit else 'none', '|', g('TPE1'), '-', g('TIT2'), '|', g('TALB'), '| art', any(k.startswith('APIC') for k in t.keys()), flush=True)
'@ | Set-Content -Encoding utf8 "$d\tags.py"
$env:PYTHONUTF8 = 1; $env:QT_QPA_PLATFORM = 'offscreen'
$run = foreach ($min in '0.75', '0.85') {
  $w = "$d\w$min"; New-Item -ItemType Directory $w | Out-Null
  $n = 10
  foreach ($c in $cases) { $n++; & $ff -loglevel error -y -f lavfi -i "aevalsrc=0.2*sin($(300 + $n)*2*PI*t)*sin($n*t)+0.1*random(0):s=22050:d=$($c[3])" -ac 1 -b:a 32k -metadata "artist=$($c[1])" -metadata "title=$($c[2])" "$w\$n $($c[0]).mp3" }
  "[persist]`nsetup_wizard_completed=true`ntutorial_disabled=true`n`n[setting]`nshow_new_user_dialog=false`nbrowser_integration=false`nmatch_min_similarity=$min`n" | Set-Content -Encoding ascii "$d\$min.ini"
  $p = Launch "$d\picard.exe" (@('-c', "$d\$min.ini", '-s', '-M', '-N', '-P', '--no-crash-dialog', '-e', 'LOAD') + (Get-ChildItem $w).FullName + @('-e', 'SCAN', '-e', 'LOOKUP', 'UNCLUSTERED', '-e', 'SAVE_MODIFIED', '-e', 'QUIT', 'FORCE'))
  $ok = $p.WaitForExit(180000); if (-not $ok) { $p.Kill($true) }
  Say "threshold $min exited $ok"; python "$d\tags.py" $w | ForEach-Object { Say $_ }
}
