. $PSScriptRoot/lib.ps1; . $PSScriptRoot/media.ps1; . $PSScriptRoot/ui.ps1
dotnet publish D:\a\youtube-to-mp3\youtube-to-mp3\src\App -c Release -o C:\pt\app 2>&1 | Select-String 'error'
$in = "$d\existing"; New-Item -ItemType Directory -Force $in | Out-Null
1..4 | ForEach-Object { Copy-Item "$d\g$_.mp3" "$in\song $_.mp3" }
$before = Get-ChildItem $in | Get-FileHash
$work = "$env:LOCALAPPDATA\YouTubeToMP3\work"
function Hidden { @(Get-Process 'MusicBrainz-Picard*' -ea 0).Count }
function WaitForPicard { for ($i = 0; $i -lt 60 -and (Hidden) -lt 2; $i++) { Start-Sleep 1 }; Start-Sleep 4; Say "picard processes: $(Hidden)" }
function After($t) {
  Say "$t | picard processes: $(Hidden) | files in work folder: $(@(Get-ChildItem $work -Recurse -File -ea 0).Count) | saved: $(@(Get-ChildItem (Join-Path ([Environment]::GetFolderPath('MyMusic')) 'YouTube to MP3') -ea 0).Count) | originals unchanged: $(-not (Compare-Object $before (Get-ChildItem $in | Get-FileHash) -Property Hash, Path))"
}
$null = Launch "$d\app\YouTubeToMP3.exe" @($in)
WaitForPicard; Click 'Cancel all'; Start-Sleep 1; After 'one second after cancelling'; Start-Sleep 3; After 'four seconds after'; Show 'cancelled'; Shot 'cancelled'
(Get-Process YouTubeToMP3).CloseMainWindow(); Start-Sleep 3; Say "app closed: $(-not (Get-Process YouTubeToMP3 -ea 0))"
# Closing the window in the middle of the work
$null = Launch "$d\app\YouTubeToMP3.exe" @($in)
WaitForPicard; $null = (Get-Process YouTubeToMP3).CloseMainWindow(); Start-Sleep 2; Shot 'closing'
[Windows.Forms.SendKeys]::SendWait('%y'); Start-Sleep 1; After 'one second after closing'; Say "app closed: $(-not (Get-Process YouTubeToMP3 -ea 0))"
Start-Sleep 2; After 'later'
