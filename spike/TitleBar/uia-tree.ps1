# Prints the UI Automation tree of a top-level window: control type, name, automation id, class, bounds, and patterns of each
# element, in the raw view (every element the providers expose, the OS's HWND proxy included). Row TB1's spike reads with it
# whether a window whose top edge was removed by WM_NCCALCSIZE still has the OS's TitleBar element and its buttons
# (docs/benchmarks/tb1-title-bar.md, item 8).
#
# Run it with Windows PowerShell 5.1, which loads UIAutomationClient from the .NET Framework:
#   powershell.exe -NoProfile -File spike/TitleBar/uia-tree.ps1 -ProcessName TitleBarSpike
#   powershell.exe -NoProfile -File spike/TitleBar/uia-tree.ps1 -Hwnd 0x1234AB      (the "hwnd" of the probe's "window" line)
#   powershell.exe -NoProfile -File spike/TitleBar/uia-tree.ps1 -ProcessName notepad (a standard window, for comparison)
param(
    [string]$ProcessName = 'TitleBarSpike',
    [string]$Hwnd = '',
    [int]$Depth = 3,
    [switch]$ControlView
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

if ($Hwnd -ne '') {
    $handle = [IntPtr][Convert]::ToInt64($Hwnd, 16)
}
else {
    $process = Get-Process -Name $ProcessName | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
    if ($null -eq $process) {
        throw "No process named $ProcessName has a main window."
    }

    $handle = $process.MainWindowHandle
}

$root = [System.Windows.Automation.AutomationElement]::FromHandle($handle)
$walker = if ($ControlView) { [System.Windows.Automation.TreeWalker]::ControlViewWalker } else { [System.Windows.Automation.TreeWalker]::RawViewWalker }

function Show-Element([System.Windows.Automation.AutomationElement]$element, [int]$level) {
    $current = $element.Current
    $rect = $current.BoundingRectangle
    $patterns = ($element.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName -replace 'Identifiers.Pattern', '' }) -join ','
    '{0}{1} name="{2}" id="{3}" class="{4}" rect=({5},{6},{7},{8}) offscreen={9} patterns=[{10}]' -f `
        ('  ' * $level), $current.ControlType.ProgrammaticName, $current.Name, $current.AutomationId, $current.ClassName, `
        $rect.X, $rect.Y, $rect.Width, $rect.Height, $current.IsOffscreen, $patterns
    if ($level -ge $Depth) {
        return
    }

    $child = $walker.GetFirstChild($element)
    while ($null -ne $child) {
        Show-Element $child ($level + 1)
        $child = $walker.GetNextSibling($child)
    }
}

'hwnd=0x{0:X} view={1}' -f $handle.ToInt64(), $(if ($ControlView) { 'control' } else { 'raw' })
Show-Element $root 0
