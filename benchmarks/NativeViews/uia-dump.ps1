# Spike NV0, part uia: prints the raw-view UIA tree under one window, one element per line, indented by depth.
# Runs in Windows PowerShell 5.1 (System.Windows.Automation is the .NET Framework UIA client); started by NativeViews.exe.
# -Mode focus prints the focused element and its parents up to the desktop; -Mode root walks the desktop root into the
# top-level elements of the processes in -Pids only (comma-separated), as a client that starts at the root reaches them.
param([long]$Hwnd = 0, [string]$Mode = 'hwnd', [string]$Pids = '', [int]$MaxDepth = 12, [int]$MaxElements = 400)

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
# Only the elements of the processes in -Pids are read past their process id: the names of the owner's other windows are
# never written, only how many there are.
$set = @($Pids -split ',' | Where-Object { $_ } | ForEach-Object { [int]$_ })
$script:count = 0

function Write-Element-Line($element) {
    $c = $element.Current
    $r = $c.BoundingRectangle
    $rect = if ($r.IsEmpty) { 'empty' } else { '{0},{1},{2}x{3}' -f [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height }
    '{0} name="{1}" class="{2}" framework="{3}" pid={4} hwnd={5} rect={6} focus={7}' -f `
        $c.ControlType.ProgrammaticName, $c.Name, $c.ClassName, $c.FrameworkId, $c.ProcessId, $c.NativeWindowHandle, $rect, `
        $c.HasKeyboardFocus
}

function Write-Element($element, [int]$depth) {
    if ($script:count -ge $MaxElements) { return }
    $script:count++
    if ($set.Count -gt 0 -and -not ($set -contains $element.Current.ProcessId)) {
        Write-Output ('{0}another process' -f ('  ' * $depth))
        return
    }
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

if ($Mode -eq 'focus') {
    $element = [System.Windows.Automation.AutomationElement]::FocusedElement
    $depth = 0
    while ($null -ne $element) {
        if ($set -contains $element.Current.ProcessId) {
            Write-Output (('ancestor{0} ' -f $depth) + (Write-Element-Line $element))
        } else {
            Write-Output ('ancestor{0} another process' -f $depth)
        }
        $element = $walker.GetParent($element)
        $depth++
    }
    exit 0
}
if ($Mode -eq 'root') {
    $desktop = [System.Windows.Automation.AutomationElement]::RootElement
    $skipped = 0
    $child = $walker.GetFirstChild($desktop)
    while ($null -ne $child) {
        if ($set -contains $child.Current.ProcessId) { Write-Element $child 0 } else { $skipped++ }
        $child = $walker.GetNextSibling($child)
    }
    Write-Output ('elements={0} other_top_level={1}' -f $script:count, $skipped)
    exit 0
}
$root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
Write-Element $root 0
Write-Output ('elements={0}' -f $script:count)
