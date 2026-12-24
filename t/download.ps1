. $PSScriptRoot/lib.ps1; . $PSScriptRoot/media.ps1; . $PSScriptRoot/ui.ps1
$repo = 'D:\a\youtube-to-mp3\youtube-to-mp3'
dotnet publish "$repo\src\App" -c Release -o "$d\app" 2>&1 | Select-String 'error'
dotnet publish "$repo\stub" -c Release -o "$d\stub" 2>&1 | Select-String 'error'
$tools = "$env:LOCALAPPDATA\YouTubeToMP3\tools"; New-Item -ItemType Directory -Force "$tools\yt-dlp" | Out-Null
curl.exe -sSL -o "$d\y.zip" https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp_win.zip; Expand-Archive "$d\y.zip" "$tools\yt-dlp"
Rename-Item "$tools\yt-dlp\yt-dlp.exe" yt-dlp-real.exe; Copy-Item "$d\stub\stub.exe" "$tools\yt-dlp\yt-dlp.exe"; Set-Content "$tools\yt-dlp.sha256" 'x'
New-Item -ItemType Directory "$d\srv" | Out-Null
$media = @{ ghostsone01 = 'g1.mp3'; ghoststwo02 = 'g2.mp3'; vibeace0001 = 'vibe.ogg' }
foreach ($k in $media.Keys) { & $ff -loglevel error -y -i "$d\$($media[$k])" -map 0:a -map_metadata -1 -b:a 128k "$d\srv\$k.m4a" }
& $ff -loglevel error -y -i "$PSScriptRoot\tone.mp3" -map 0:a -map_metadata -1 "$d\srv\tonetone001.m4a"
Unknown "$d\srv\sheeran0001.m4a" 264
& $ff -loglevel error -y -f lavfi -i testsrc=d=1:s=640x360 -frames:v 1 "$d\srv\t.jpg"
$server = Start-Process python "`"$PSScriptRoot\server.py`"" -PassThru -WindowStyle Hidden
$null = Launch "$d\app\YouTubeToMP3.exe" @()
Start-Sleep 5
$box = (AppWindow).FindFirst($all, [Windows.Automation.PropertyCondition]::new($A::ControlTypeProperty, [Windows.Automation.ControlType]::Document))
if (-not $box) { $box = (AppWindow).FindAll($all, [Windows.Automation.PropertyCondition]::new($A::ControlTypeProperty, [Windows.Automation.ControlType]::Edit))[0] }
$links = ('ghostsone01', 'ghoststwo02', 'vibeace0001', 'tonetone001', 'sheeran0001', 'missing0001' | ForEach-Object { "https://youtu.be/$_" }) -join ' '
$box.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($links)
Click 'Download MP3s'; Start-Sleep 2; WaitDone 300; Show 'finished'; Shot 'downloaded'
$out = Join-Path ([Environment]::GetFolderPath('MyMusic')) 'YouTube to MP3'
Tags $out
Say "history: $((Get-Content "$env:LOCALAPPDATA\YouTubeToMP3\history.json" -Raw) -replace '\s+', ' ')"
$box.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('https://youtu.be/ghostsone01'); Click 'Clear finished'; Click 'Download MP3s'; Start-Sleep 5; Show 'same link again'
