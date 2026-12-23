# Spike NV0, part uia: prints the raw-view UIA tree under one window, one element per line, indented by depth.
# Runs in Windows PowerShell 5.1 (System.Windows.Automation is the .NET Framework UIA client); started by NativeViews.exe.
param([Parameter(Mandatory = $true)][long]$Hwnd, [int]$MaxDepth = 12, [int]$MaxElements = 400)

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
$root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
$script:count = 0

function Write-Element($element, [int]$depth) {
    if ($script:count -ge $MaxElements) { return }
    $script:count++
    $c = $element.Current
    $r = $c.BoundingRectangle
    $rect = if ($r.IsEmpty) { 'empty' } else { '{0},{1},{2}x{3}' -f [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height }
    $line = '{0}{1} name="{2}" class="{3}" framework="{4}" pid={5} hwnd={6} rect={7} focusable={8}' -f `
        ('  ' * $depth), $c.ControlType.ProgrammaticName, $c.Name, $c.ClassName, $c.FrameworkId, $c.ProcessId, `
        $c.NativeWindowHandle, $rect, $c.IsKeyboardFocusable
    Write-Output $line
    if ($depth -ge $MaxDepth) { return }
    $child = $walker.GetFirstChild($element)
    while ($null -ne $child) {
        Write-Element $child ($depth + 1)
        $child = $walker.GetNextSibling($child)
    }
}

Write-Element $root 0
Write-Output ('elements={0}' -f $script:count)
