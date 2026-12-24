. $PSScriptRoot/lib.ps1
$d = 'C:\pt'; New-Item -ItemType Directory -Force "$d\music" | Out-Null
curl.exe -sSL -o "$d\picard.exe" https://github.com/metabrainz/picard/releases/latest/download/MusicBrainz-Picard-3.0.6.exe
Say "version $((Get-Item "$d\picard.exe").VersionInfo.FileVersion)"
function Make($names) { $names | ForEach-Object { $f = "$d\music\$_.mp3"; Copy-Item "$PSScriptRoot\tone.mp3" $f; $f } }
$a = Make @('A1', 'A2 Café： ＂Part #1＂？ 日本', 'A3 100%')
$b = Make (1..8 | ForEach-Object { "B$_ ＂é＂" })
$c = Make (1..40 | ForEach-Object { "C$_ 日本 long name to make the message bigger" })
$null = Launch "$d\picard.exe" (@('-d', '-e', 'LOAD') + $a + @('-e', 'SCAN'))
while (-not (Pipes) -and $clock.Elapsed.TotalSeconds -lt 120) { Start-Sleep -Milliseconds 250 }
State 'pipe appeared'
Start-Sleep 12; State 'after first launch'; Shot 'first'
$null = Launch "$d\picard.exe" (@('-e', 'LOAD') + $b + @('-e', 'SCAN'))
Start-Sleep 15; State 'after second launch by command line'; Shot 'second'
SendPipe (@($c | ForEach-Object { "LOAD $_" }) + 'SCAN' + 'SHOW')
Start-Sleep 10; State 'after pipe'; Shot 'third'
1..5 | ForEach-Object { [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 2; State "enter $_"; Shot "enter$_" }
SendPipe @("WRITE_LOGS $d\log.txt"); Start-Sleep 3
Say 'log:'; Get-Content "$d\log.txt" -Encoding utf8 | Where-Object { $_ -match 'Python|command|pipe|rror|Adding|Loading file' } | Select-Object -First 260 | ForEach-Object { Write-Host "LOG $_" }
Get-ChildItem -Recurse "$d" -Depth 2 | Where-Object { $_.FullName -notmatch 'music' } | ForEach-Object { Say $_.FullName }
