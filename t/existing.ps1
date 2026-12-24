. $PSScriptRoot/lib.ps1; . $PSScriptRoot/media.ps1; . $PSScriptRoot/ui.ps1
$build = Start-ThreadJob { dotnet publish D:\a\youtube-to-mp3\youtube-to-mp3\src\App -c Release -o C:\pt\app 2>&1 | Select-String 'error|->' }
$out = Join-Path ([Environment]::GetFolderPath('MyMusic')) 'YouTube to MP3'
$in = "$d\existing"; New-Item -ItemType Directory -Force "$in\a", "$in\b\deep", $out | Out-Null
$plain = @('-map', '0:a', '-map_metadata', '-1')
& $ff -loglevel error -y -i "$d\g1.mp3" @plain -c copy "$in\a\track one.mp3"
& $ff -loglevel error -y -i "$d\g1.mp3" @plain -c:a flac "$in\a\same song ＂日本＂ é.flac"
& $ff -loglevel error -y -i "$d\g2.mp3" @plain -b:a 128k "$in\b\unknown.m4a"
& $ff -loglevel error -y -i "$d\g3.mp3" @plain -c:a libopus -b:a 128k "$in\b\deep\webm rip.opus"
& $ff -loglevel error -y -i "$d\g4.mp3" @plain -b:a 192k "$in\b\$('a very long name ' * 11).mp3"
New-Item -ItemType Directory -Force "$out\old", "$in\c" | Out-Null
Unknown "$in\c\Ed Sheeran - Shape of You (Official Video).mp3" 234
Unknown "$in\c\track07.mp3" 295 @('-metadata', 'artist=Toto', '-metadata', 'title=Africa')
Unknown "$out\Coldplay - Yellow (Official Video).mp3" 269
Unknown "$out\old\01 - Adele - Someone Like You.mp3" 285
Copy-Item "$PSScriptRoot\tone.mp3" "$in\just a tone.mp3"
[IO.File]::WriteAllBytes("$in\broken.mp3", [byte[]](1..3000 | ForEach-Object { $_ % 251 }))
Set-Content "$in\notes.txt" 'not music'
(Get-Item "$in\a\track one.mp3").IsReadOnly = $true
$before = Get-ChildItem -Recurse -File $in | Get-FileHash
Tags $in $out
$build | Wait-Job | Receive-Job
$null = Launch "$d\app\YouTubeToMP3.exe" @($in, $out)
Start-Sleep 6; Show 'started'; WaitDone 300; Show 'finished'; Shot 'fixed'
Tags $out
$after = Get-ChildItem -Recurse -File $in | Get-FileHash
Say "originals unchanged: $(-not (Compare-Object $before $after -Property Hash, Path)) ($($after.Count) files)"
Say "recycle bin: $(@((New-Object -ComObject Shell.Application).Namespace(10).Items() | ForEach-Object Name) -join '; ')"
Say "left in work folder: $(@(Get-ChildItem "$env:LOCALAPPDATA\YouTubeToMP3\work" -Recurse -ea 0).Count); in temp: $(@(Get-ChildItem $env:TEMP -Filter '_MEI*').Count)"
# Picard's own window: first with one song, then with all of them while it is open
$rows = Rows; $select = [Windows.Automation.SelectionItemPattern]::Pattern
$rows[0].GetCurrentPattern($select).Select(); MouseClick 'Open in Picard'
for ($i = 0; $i -lt 60 -and -not (Get-Process | Where-Object MainWindowTitle -match 'Picard'); $i++) { Start-Sleep 1 }
Start-Sleep 6; State 'picard opened'; Say "in front: $(Front)"; Shot 'picard1'
Add-Type -AssemblyName Microsoft.VisualBasic; [Microsoft.VisualBasic.Interaction]::AppActivate('YouTube to MP3'); Start-Sleep 1
$rows[0].GetCurrentPattern($select).RemoveFromSelection(); MouseClick 'Open in Picard'
Start-Sleep 12; State 'sent the rest'; Say "status: $(Status); in front: $(Front)"; Shot 'picard2'
SendPipe @("WRITE_LOGS $d\log.txt"); for ($i = 0; $i -lt 90 -and -not (Test-Path "$d\log.txt"); $i++) { Start-Sleep 1 }; Start-Sleep 1
Say "songs sent to picard: $(@(Select-String -Path "$d\log.txt" -Pattern 'command: LOAD ').Count)"
Say "settings: $((Get-Content "$env:LOCALAPPDATA\YouTubeToMP3\tools\picard\settings.ini") -join ' ' | ForEach-Object { $_.Substring(0, [Math]::Min(200, $_.Length)) })"
