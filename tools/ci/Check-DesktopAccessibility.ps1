# Read-only UI Automation smoke against an already running, installed locked shell.
# Does not enter credentials, invoke buttons, grant a plan, send prompts or start Rhino.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][int]$ProcessId,
    [Parameter(Mandatory = $true)][ValidateSet('Customer', 'Owner')][string]$Application
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$process = Get-Process -Id $ProcessId -ErrorAction Stop
if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw 'No application window handle for accessibility smoke.' }
$window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
$expected = if ($Application -eq 'Customer') { 'CustomerWorkspace' } else { 'OwnerConsole' }
if ($window.Current.AutomationId -cne $expected -or !$window.Current.IsEnabled) { throw 'Unexpected/disabled top-level automation root.' }
$buttons = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))
if ($buttons.Count -lt 1) { throw 'No exposed button controls in locked shell.' }
if ($Application -eq 'Owner') {
    $password = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'OwnerPassword'))
    if (!$password -or !$password.Current.IsPassword -or !$password.Current.IsKeyboardFocusable -or [string]::IsNullOrWhiteSpace($password.Current.Name)) {
        throw 'Owner password must be named, keyboard-focusable and exposed as a protected password control.'
    }
}
Write-Host "PASS: $Application installed locked-shell automation root and button exposure; Owner protected-password semantics where applicable. Not keyboard traversal, screen-reader, high-DPI or CAD acceptance."
