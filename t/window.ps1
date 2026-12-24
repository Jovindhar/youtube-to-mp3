# "Open in Picard": first one selected song, then all of them while its window is already open
. $PSScriptRoot/lib.ps1; . $PSScriptRoot/media.ps1; . $PSScriptRoot/ui.ps1
dotnet publish D:\a\youtube-to-mp3\youtube-to-mp3\src\App -c Release -o C:\pt\app 2>&1 | Select-String 'error'
$in = "$d\music"; New-Item -ItemType Directory -Force $in | Out-Null
$history = @{}
1..8 | ForEach-Object { $f = "$in\sóng ＂$_＂.mp3"; Copy-Item "$d\g$(1 + ($_ % 4)).mp3" $f; $history[$f] = $f }
$data = "$env:LOCALAPPDATA\YouTubeToMP3"; New-Item -ItemType Directory -Force $data | Out-Null
$history | ConvertTo-Json | Set-Content -Encoding utf8NoBOM "$data\history.json" # so the app shows them as finished at once
$null = Launch "$d\app\YouTubeToMP3.exe" @($in); Start-Sleep 4; Show 'started'
$list = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent((Rows)[0])
function ClickAt($x, $y) { $null = [Win.Api]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 200; [Win.Api]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Win.Api]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 300 }
function Selected { @(Rows | Where-Object { $_.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected }).Count }
function Loaded { Remove-Item "$d\log.txt" -ea 0; SendPipe @("WRITE_LOGS $d\log.txt"); for ($i = 0; $i -lt 100 -and -not (Test-Path "$d\log.txt"); $i++) { Start-Sleep 1 }; Start-Sleep 1; @(Select-String -Path "$d\log.txt" -Pattern 'Executing command: LOAD ').Count }
$r = (Rows)[0].Current.BoundingRectangle; ClickAt ($r.X + 60) ($r.Y + 8); Say "selected: $(Selected)"
MouseClick 'Open in Picard'
for ($i = 0; $i -lt 60 -and -not (Get-Process | Where-Object MainWindowTitle -match 'Picard'); $i++) { Start-Sleep 1 }
Start-Sleep 5; Say "in front: $(Front)"; Shot 'one'; Say "songs in Picard: $(Loaded)"
Add-Type -AssemblyName Microsoft.VisualBasic; [Microsoft.VisualBasic.Interaction]::AppActivate('YouTube to MP3'); Start-Sleep 4
$b = $list.Current.BoundingRectangle; ClickAt ($b.X + $b.Width / 2) ($b.Y + $b.Height - 20); Say "selected: $(Selected)"
Say "minimising Picard"; $w = (Get-Process | Where-Object MainWindowTitle -match 'Picard')[0].MainWindowHandle
$A::FromHandle($w).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState('Minimized'); Start-Sleep 1; $null = [Microsoft.VisualBasic.Interaction]::AppActivate('YouTube to MP3'); Start-Sleep 1
MouseClick 'Open in Picard'; Start-Sleep 2; Say "two seconds later in front: $(Front)"; Shot 'all'; Say "songs in Picard: $(Loaded)"
Start-Sleep 8; Say "status: $(Status)"
