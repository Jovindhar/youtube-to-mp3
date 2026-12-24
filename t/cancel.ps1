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
function CloseWindow { (AppWindow).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close() }
function Running { @(Get-Process YouTubeToMP3 -ea 0).Count }
$p = Get-Process YouTubeToMP3; Say "main window according to Windows: $($p.MainWindowHandle) '$($p.MainWindowTitle)'; the app's own: $((AppWindow).Current.NativeWindowHandle)"
CloseWindow; 1..6 | ForEach-Object { Say "closed the window, copies still running: $(Running)"; Start-Sleep -Milliseconds 500 }
# Closing the window in the middle of the work
$null = Launch "$d\app\YouTubeToMP3.exe" @($in)
WaitForPicard; CloseWindow; Start-Sleep 1; Shot 'closing'
$yes = $A::RootElement.FindFirst([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.AndCondition]::new(
  [Windows.Automation.PropertyCondition]::new($A::NameProperty, 'Yes'), [Windows.Automation.PropertyCondition]::new($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)))
Say "asks before closing: $($null -ne $yes)"; if ($yes) { $yes.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
1..6 | ForEach-Object { Say "answered Yes, copies still running: $(Running), picard processes: $(Hidden)"; Start-Sleep -Milliseconds 500 }
After 'after closing'
# The next start clears up and simply works
$null = Launch "$d\app\YouTubeToMP3.exe" @($in)
Start-Sleep 5; WaitDone 150; Show 'started again'; After 'finished'
