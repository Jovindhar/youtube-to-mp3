# Drives the app's window the way a person would
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]; $all = [Windows.Automation.TreeScope]::Descendants
function AppWindow { $A::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, [Windows.Automation.PropertyCondition]::new($A::NameProperty, 'YouTube to MP3')) }
function Find($name) { (AppWindow).FindFirst($all, [Windows.Automation.PropertyCondition]::new($A::NameProperty, $name)) }
function Click($name) { (Find $name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Say "clicked $name" }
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
