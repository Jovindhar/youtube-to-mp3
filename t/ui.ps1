# Drives the app's window the way a person would
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]; $all = [Windows.Automation.TreeScope]::Descendants
function AppWindow { $A::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, [Windows.Automation.PropertyCondition]::new($A::NameProperty, 'YouTube to MP3')) }
function Find($name) { (AppWindow).FindFirst($all, [Windows.Automation.PropertyCondition]::new($A::NameProperty, $name)) }
function Click($name) { (Find $name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Say "clicked $name" }
Add-Type -Namespace Win -Name Api -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, System.UIntPtr e);
[DllImport("user32.dll")] public static extern System.IntPtr GetForegroundWindow();
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(System.IntPtr w, System.Text.StringBuilder t, int n);
'@
function Front { $t = [Text.StringBuilder]::new(200); $null = [Win.Api]::GetWindowText([Win.Api]::GetForegroundWindow(), $t, 200); "'$t'" }
# With the mouse, because Windows treats that differently when it decides which window may come to the front
function MouseClick($name) {
  $r = (Find $name).Current.BoundingRectangle
  $null = [Win.Api]::SetCursorPos($r.X + $r.Width / 2, $r.Y + $r.Height / 2); Start-Sleep -Milliseconds 200
  [Win.Api]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Win.Api]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Say "clicked $name with the mouse; in front: $(Front)"
}
function Rows { (AppWindow).FindAll($all, [Windows.Automation.PropertyCondition]::new($A::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)) }
function Texts($e) { @($e.FindAll($all, [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }) }
function Status { @(Texts (AppWindow) | Where-Object { $_ -match ' done|Getting|Ready|Picard|setup|Opening|Looking|Saved' -and $_ -notmatch '^Open in|^Check or' }) | Select-Object -Last 1 }
function Show($t) { Say "$t | status: $(Status)"; foreach ($r in Rows) { Say "   ROW $((Texts $r) -join ' => ')" } }
function WaitDone($seconds) {
  $last = ''
  $until = $clock.Elapsed.TotalSeconds + $seconds
  while ($clock.Elapsed.TotalSeconds -lt $until) {
    Start-Sleep -Milliseconds 700
    $s = Status; $short = $s -replace '\d+% of', '..% of'
    if ($short -ne $last) { Say "status: $s"; $last = $short }
    if ($s -match '^Finished') { return }
  }
  Say 'gave up waiting'
}
