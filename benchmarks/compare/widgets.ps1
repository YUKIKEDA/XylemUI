# Measures the widget windows of row M1b (Issue #1769) in the apps built by build.ps1: XylemUI, Avalonia, Flutter, and GPUI, each
# with --buttons (1,000 buttons) and --texts (10,000 Japanese text leaves), in the same window and by the same definitions
# (.cursor/rules/bench.mdc). Three parts, each in rounds that interleave the apps and change which runs first:
#   size     each window's client area, read once from the OS; a window that is not 1,860 x 980 stops the script, since every
#            figure after it would compare windows of different sizes
#   external startup to the marker on the screen, idle CPU and memory (XylemUI.E2E external, M1a's definitions)
#   keys     input to display (XylemUI.E2E input-latency): the space key (the marker alone), T in --buttons (the theme switch),
#            and C in --texts (every text changed); the scene's key switches the marker in the same handler as its change
# Each run appends one JSON line to <Built>/widgets.jsonl.
#   ./benchmarks/compare/widgets.ps1 -Built <build.ps1 -Out> -PresentMon <PresentMon-2.6.0-x64.exe> [-Rounds 6] [-Presses 100]
# The key runs click once on each app's window and send it keys: nobody uses the machine while they run. Run it at a monitor
# at 100 %: the sizes are logical pixels, and Flutter's runner adds its frame at 96 DPI (build.ps1).
param(
    [Parameter(Mandatory = $true)][string]$Built,
    [Parameter(Mandatory = $true)][string]$PresentMon,
    [int]$Rounds = 6,
    [int]$Presses = 100
)

$ErrorActionPreference = 'Stop'
$e2e = Join-Path $Built 'xylemui\XylemUI.E2E.exe'
$apps = @(
    @{ Name = 'XylemUI'; App = $e2e; Prefix = 'app '; Frames = @() },
    @{ Name = 'Avalonia'; App = (Join-Path $Built 'avalonia\CompareAvalonia.exe'); Prefix = ''; Frames = @('--frames-args', '--redirection') },
    @{ Name = 'Flutter'; App = (Join-Path $Built 'flutter\compare_flutter.exe'); Prefix = ''; Frames = @() },
    @{ Name = 'GPUI'; App = (Join-Path $Built 'gpui\compare_gpui.exe'); Prefix = ''; Frames = @() }
)
$scenes = @(@{ Flag = '--buttons'; Keys = @('space', 't') }, @{ Flag = '--texts'; Keys = @('space', 'c') })
$results = Join-Path $Built 'widgets.jsonl'

Add-Type -Namespace Widgets -Name Native -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct Rect { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool GetClientRect(System.IntPtr window, out Rect rect);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetProcessDpiAwarenessContext(System.IntPtr context);
'@
# Per-monitor aware v2, so that the client area reads in the monitor's pixels, not scaled to 96 DPI.
[void][Widgets.Native]::SetProcessDpiAwarenessContext([IntPtr]-4)

function Read-ClientSize([string]$App, [string]$Arguments) {
    $process = Start-Process -FilePath $App -ArgumentList $Arguments -PassThru
    try {
        $deadline = (Get-Date).AddSeconds(10)
        while ($process.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 100
            $process.Refresh()
        }

        if ($process.MainWindowHandle -eq 0) { throw "$App $Arguments showed no window in 10 s." }
        Start-Sleep -Seconds 1
        $rect = New-Object Widgets.Native+Rect
        [void][Widgets.Native]::GetClientRect($process.MainWindowHandle, [ref]$rect)
        return @($rect.Right - $rect.Left, $rect.Bottom - $rect.Top)
    }
    finally {
        if (-not $process.HasExited) { $process.Kill() }
        $process.WaitForExit()
    }
}

# The order of the apps in a round: shifted by one each round, so that no app always runs first.
function Get-Order([int]$Round) {
    $shift = ($Round - 1) % $apps.Count
    return @($apps[$shift..($apps.Count - 1)]) + @(if ($shift -gt 0) { $apps[0..($shift - 1)] })
}

$shell = New-Object -ComObject Shell.Application
$shell.MinimizeAll()
try {
    foreach ($scene in $scenes) {
        foreach ($app in $apps) {
            $size = Read-ClientSize $app.App ($app.Prefix + $scene.Flag)
            $line = [ordered]@{ scenario = 'widgets-size'; name = $app.Name; scene = $scene.Flag; width = $size[0]; height = $size[1] } | ConvertTo-Json -Compress
            $line | Add-Content -Path $results -Encoding utf8
            if ($size[0] -ne 1860 -or $size[1] -ne 980) {
                throw "$($app.Name) $($scene.Flag) has a client area of $($size[0]) x $($size[1]), not 1860 x 980."
            }
        }
    }

    for ($round = 1; $round -le $Rounds; $round++) {
        foreach ($scene in $scenes) {
            foreach ($app in (Get-Order $round)) {
                $arguments = ($app.Prefix + $scene.Flag)
                Write-Host "==> round $round, $($app.Name) $($scene.Flag) external"
                $line = & $e2e external --presentmon $PresentMon --app $app.App --name "$($app.Name) $($scene.Flag)" --runs 1 --app-args $arguments @($app.Frames)
                if ($LASTEXITCODE -ne 0) { throw "external failed for $($app.Name) $($scene.Flag) with exit code $LASTEXITCODE." }
                $line | Add-Content -Path $results -Encoding utf8
            }

            foreach ($key in $scene.Keys) {
                foreach ($app in (Get-Order $round)) {
                    $arguments = ($app.Prefix + $scene.Flag)
                    Write-Host "==> round $round, $($app.Name) $($scene.Flag) key $key"
                    $line = & $e2e input-latency --presentmon $PresentMon --app $app.App --name "$($app.Name) $($scene.Flag)" --presses $Presses --key $key --app-args $arguments
                    if ($LASTEXITCODE -ne 0) { throw "input-latency failed for $($app.Name) $($scene.Flag) $key with exit code $LASTEXITCODE." }
                    $line | Add-Content -Path $results -Encoding utf8
                }
            }
        }
    }
}
finally {
    $shell.UndoMinimizeALL()
}
