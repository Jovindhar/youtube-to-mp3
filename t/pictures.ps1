. $PSScriptRoot/lib.ps1; . $PSScriptRoot/media.ps1; . $PSScriptRoot/ui.ps1
dotnet publish D:\a\youtube-to-mp3\youtube-to-mp3\src\App -c Release -o C:\pt\app 2>&1 | Select-String 'error|->'
$out = Join-Path ([Environment]::GetFolderPath('MyMusic')) 'YouTube to MP3'
$in = "$d\existing"; New-Item -ItemType Directory -Force $in, $out | Out-Null
Unknown "$in\jawed - Me at the zoo.mp3" 19
Unknown "$in\Charlie bit my finger.mp3" 56
Unknown "$in\holiday video 2.mp3" 60
Unknown "$in\Coldplay - Yellow (Official Video).mp3" 269
Unknown "$out\Mister Rogers Fan - Me at the zoo.mp3" 19
Unknown "$out\jawed - Me at the zoo (audio).mp3" 19
$before = Get-ChildItem -Recurse -File $in | Get-FileHash
Tags $in $out
$null = Launch "$d\app\YouTubeToMP3.exe" @($in, $out)
Start-Sleep 6; WaitDone 400; Show 'finished'; Shot 'fixed'
Tags $in $out
$after = Get-ChildItem -Recurse -File $in | Get-FileHash
Say "originals unchanged: $(-not (Compare-Object $before $after -Property Hash, Path)) ($($after.Count) files)"
Say "recycle bin: $(@((New-Object -ComObject Shell.Application).Namespace(10).Items() | ForEach-Object Name) -join '; ')"
Say "tools: $((Get-ChildItem "$env:LOCALAPPDATA\YouTubeToMP3\tools").Name -join ' '); left in work: $(@(Get-ChildItem "$env:LOCALAPPDATA\YouTubeToMP3\work" -Recurse -ea 0).Count)"
