[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$clock = [Diagnostics.Stopwatch]::StartNew()
function Say($t) { Write-Host ("[{0,5:0.0}s] {1}" -f $clock.Elapsed.TotalSeconds, $t) }
function Shot($name) {
  try {
    $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = [Drawing.Bitmap]::new($b.Width, $b.Height)
    [Drawing.Graphics]::FromImage($bmp).CopyFromScreen(0, 0, 0, 0, $bmp.Size)
    $ms = [IO.MemoryStream]::new(); $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Jpeg)
    $s = [Convert]::ToBase64String($ms.ToArray())
    Write-Host "SHOT-BEGIN $name"
    for ($i = 0; $i -lt $s.Length; $i += 4000) { Write-Host ("SHOT " + $s.Substring($i, [Math]::Min(4000, $s.Length - $i))) }
    Write-Host "SHOT-END"
  } catch { Say "screenshot failed: $_" }
}
function Pipes { @([IO.Directory]::GetFiles('\\.\pipe\') | Where-Object { $_ -match 'Picard' }) }
function State($t) {
  Say "$t | pipes: $(Pipes) | processes: $(@(Get-Process picard -ea 0).Count) | windows: $((Get-Process | Where-Object MainWindowTitle | ForEach-Object { "$($_.ProcessName) '$($_.MainWindowTitle)'" }) -join '; ')"
}
function Launch($exe, [string[]]$a) {
  $p = [Diagnostics.ProcessStartInfo]::new($exe); $p.UseShellExecute = $false
  $a | ForEach-Object { $p.ArgumentList.Add($_) }
  [Diagnostics.Process]::Start($p)
}
function SendPipe([string[]]$commands) {
  $name = @(Pipes)[0] -replace '^.*\\', ''
  $c = [IO.Pipes.NamedPipeClientStream]::new('.', $name, [IO.Pipes.PipeDirection]::InOut)
  $c.Connect(5000)
  $bytes = [Text.Encoding]::UTF8.GetBytes(($commands | ForEach-Object { "$_`0" }) -join '')
  $c.Write($bytes, 0, $bytes.Length); $c.Flush(); $c.Dispose()
  Say "sent $($commands.Count) commands, $($bytes.Length) bytes, to $name"
}
