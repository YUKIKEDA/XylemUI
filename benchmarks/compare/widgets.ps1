# Measures the widget windows of row M1b (Issue #1769) in the apps built by build.ps1: XylemUI, Avalonia, Flutter, and GPUI, each
# with --buttons (1,000 buttons) and --texts (10,000 Japanese text leaves), in the same window and by the same definitions
# (.cursor/rules/bench.mdc). Three parts, each in rounds that interleave the apps and change which runs first:
#   size     each window's client area and DPI, read once from the OS; a window whose client area is not 1,860 x 980 at 96 DPI
#            scaled by its DPI stops the script, since every figure after it would compare windows of different sizes; so does a
#            window without its scene: the marker's pixel (20,20 scaled) not #3366CC, or less than 2 % of a grid of every 8th pixel
#            away from the color of the client area's bottom right corner (the texts window of 2026-12-26 showed before its
#            content, and its content never came, since its root function threw)
#   external startup to the marker on the screen, idle CPU and memory (XylemUI.E2E external, M1a's definitions)
#   keys     input to display (XylemUI.E2E input-latency): the space key (the marker alone), T in --buttons (the theme switch),
#            and C in --texts (every text changed); the scene's key switches the marker in the same handler as its change
#            (Desktop Duplication alone: PresentMon traced the presents of 5 of the 20 key runs of 2026-12-26)
# Each run appends one JSON line to <Built>/widgets.jsonl.
#   ./benchmarks/compare/widgets.ps1 -Built <build.ps1 -Out> -PresentMon <PresentMon-2.6.0-x64.exe> [-Rounds 6] [-Presses 100]
#       [-Check] [-Until HH:MM] [-Skip <app>,...] [-Scenes --buttons,--texts] [-KeysOnly]
# -Scenes measures only the scenes named; -KeysOnly leaves out the external part (startup, idle CPU and memory).
# -Check runs the size part alone and keeps a picture of each window's client area in <Built>/check (<app>-<scene>.png), to see
# that the four draw the same scene (the texts break after every character in all four, WidgetApps.cs). It then launches each
# window once more as the external part's startup does (XylemUI.E2E app-startup at the marker's point, 20,20) and stops when the
# marker is not seen on any output, so that a window the startup part could not read stops the check and not the night's run:
# with a second monitor, a run stopped in its first round when the duplicated output was not the window's (2026-12-26). -Until stops before a
# window would open less than 20 s before that time, of the next day when it is earlier than the start, so that a run keeps to
# the window of time it was given. -Skip leaves out the apps named (XylemUI, Avalonia, Flutter, GPUI), for a run after one that
# stopped at a window of the wrong size: that run leaves <Built>/widgets-size-stop.txt with the reason, which every run deletes
# first. Each run first appends a line naming its apps, so that the runs in one widgets.jsonl can be told apart.
# The key runs click once on each app's window and send it keys: nobody uses the machine while they run. Run it at a monitor
# at any scale: each app fills the same number of pixels, and every line of the results carries the scale (dpi / 96), so the
# figures say which scale they are for. The owner's monitor runs at 125 % (2026-12-25).
param(
    [Parameter(Mandatory = $true)][string]$Built,
    [Parameter(Mandatory = $true)][string]$PresentMon,
    [int]$Rounds = 6,
    [int]$Presses = 100,
    [switch]$Check,
    [string]$Until,
    [string[]]$Skip = @(),
    [string[]]$Scenes = @('--buttons', '--texts'),
    [switch]$KeysOnly
)

$ErrorActionPreference = 'Stop'
$e2e = Join-Path $Built 'xylemui\XylemUI.E2E.exe'
$apps = @(
    @{ Name = 'XylemUI'; App = $e2e; Prefix = 'app '; Frames = @() },
    @{ Name = 'Avalonia'; App = (Join-Path $Built 'avalonia\CompareAvalonia.exe'); Prefix = ''; Frames = @('--frames-args', '--redirection') },
    @{ Name = 'Flutter'; App = (Join-Path $Built 'flutter\compare_flutter.exe'); Prefix = ''; Frames = @() },
    @{ Name = 'GPUI'; App = (Join-Path $Built 'gpui\compare_gpui.exe'); Prefix = ''; Frames = @() }
)
foreach ($name in $Skip) {
    if ($name -notin $apps.Name) { throw "-Skip $name is none of the apps: $($apps.Name -join ', ')." }
}
$apps = @($apps | Where-Object { $_.Name -notin $Skip })
# Not $scenes: PowerShell's names ignore case, and that would assign to the parameter -Scenes, a [string[]] (2026-12-26).
$sceneList = @(@{ Flag = '--buttons'; Keys = @('space', 't') }, @{ Flag = '--texts'; Keys = @('space', 'c') } | Where-Object { $_.Flag -in $Scenes })
if ($sceneList.Count -eq 0) { throw "-Scenes $($Scenes -join ',') names none of --buttons, --texts." }
$results = Join-Path $Built 'widgets.jsonl'
$sizeStop = Join-Path $Built 'widgets-size-stop.txt'
Remove-Item -Force -ErrorAction SilentlyContinue $sizeStop
# A time earlier than now is of the next day: -Until 00:15 started at 23:30 ends after midnight.
$deadline = if ($Until) { [datetime]::ParseExact($Until, 'HH:mm', [Globalization.CultureInfo]::InvariantCulture) } else { [datetime]::MaxValue }
if ($Until -and $deadline -lt (Get-Date)) { $deadline = $deadline.AddDays(1) }
if ((Get-Date).AddSeconds(20) -gt $deadline) { throw "It is past $Until less 20 s: no window opens." }

# Stops the script when the next window would open less than 20 s before -Until.
function Assert-Time([string]$What) {
    if ((Get-Date).AddSeconds(20) -gt $deadline) { throw "Stopped before $What`: it would end after $Until." }
}

Add-Type -Namespace Widgets -Name Native -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct Rect { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool GetClientRect(System.IntPtr window, out Rect rect);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetProcessDpiAwarenessContext(System.IntPtr context);
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct Point { public int X, Y; }
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool ClientToScreen(System.IntPtr window, ref Point point);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetForegroundWindow(System.IntPtr window);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetDpiForWindow(System.IntPtr window);
'@
# Per-monitor aware v2, so that the client area reads in the monitor's pixels, not scaled to 96 DPI.
[void][Widgets.Native]::SetProcessDpiAwarenessContext([IntPtr]-4)

function Read-ClientSize([string]$App, [string]$Arguments, [string]$Picture) {
    Add-Type -AssemblyName System.Drawing
    Assert-Time "$App $Arguments"
    $started = Get-Date
    $process = Start-Process -FilePath $App -ArgumentList $Arguments -PassThru
    try {
        # Avalonia shows its window of 10,000 texts only after it laid them out, which took more than 10 s while other builds ran
        # (the check of 2026-12-24): the size part waits up to a minute, and the times are measured by XylemUI.E2E, not here.
        $shown = (Get-Date).AddSeconds(60)
        while ($process.MainWindowHandle -eq 0 -and (Get-Date) -lt $shown -and -not $process.HasExited) {
            Start-Sleep -Milliseconds 100
            $process.Refresh()
        }

        if ($process.HasExited) { throw "$App $Arguments exited with code $($process.ExitCode) before it showed a window." }
        if ($process.MainWindowHandle -eq 0) { throw "$App $Arguments showed no window in 60 s." }
        # The main run's parts in XylemUI.E2E give a window 10 s: the check says how long each took.
        $took = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
        Start-Sleep -Seconds 1
        $rect = New-Object Widgets.Native+Rect
        [void][Widgets.Native]::GetClientRect($process.MainWindowHandle, [ref]$rect)
        $width = $rect.Right - $rect.Left
        $height = $rect.Bottom - $rect.Top
        $dpi = [Widgets.Native]::GetDpiForWindow($process.MainWindowHandle)
        # The scene has drawn by now in every app (10,000 texts take well under 3 s); the window is brought to the front first.
        [void][Widgets.Native]::SetForegroundWindow($process.MainWindowHandle)
        Start-Sleep -Seconds 3
        $origin = New-Object Widgets.Native+Point
        [void][Widgets.Native]::ClientToScreen($process.MainWindowHandle, [ref]$origin)
        $bitmap = New-Object System.Drawing.Bitmap $width, $height
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.CopyFromScreen($origin.X, $origin.Y, 0, 0, $bitmap.Size)
            if ($Picture) { $bitmap.Save($Picture, [System.Drawing.Imaging.ImageFormat]::Png) }
            $at = [int][math]::Round(20 * $dpi / 96)
            $marker = '{0:X6}' -f ($bitmap.GetPixel($at, $at).ToArgb() -band 0xFFFFFF)
            $background = $bitmap.GetPixel($width - 1, $height - 1).ToArgb()
            $samples = 0
            $other = 0
            for ($y = 0; $y -lt $height; $y += 8) {
                for ($x = 0; $x -lt $width; $x += 8) {
                    $samples++
                    if ($bitmap.GetPixel($x, $y).ToArgb() -ne $background) { $other++ }
                }
            }
        }
        finally {
            $graphics.Dispose()
            $bitmap.Dispose()
        }

        return @($width, $height, $took, $dpi, $marker, [math]::Round($other / $samples, 4))
    }
    finally {
        if (-not $process.HasExited) { $process.Kill() }
        $process.WaitForExit()
    }
}

# The order of the apps in a round: the other frameworks shifted by one each round, so that none always runs first, and XylemUI
# last, so that a run that stops at XylemUI's window has measured the others (2026-12-26).
function Get-Order([int]$Round) {
    $others = @($apps | Where-Object { $_.Name -ne 'XylemUI' })
    $ours = @($apps | Where-Object { $_.Name -eq 'XylemUI' })
    if ($others.Count -eq 0) { return $ours }
    $shift = ($Round - 1) % $others.Count
    return @($others[$shift..($others.Count - 1)]) + @(if ($shift -gt 0) { $others[0..($shift - 1)] }) + $ours
}

if ($Check) {
    $pictures = New-Item -ItemType Directory -Force (Join-Path $Built 'check')
}

# Puts the scale the size part read into a line XylemUI.E2E wrote, first.
function Add-Scale($Lines) {
    return @($Lines | ForEach-Object { if ("$_".StartsWith('{')) { '{"scale":' + $script:scale + ',' + "$_".Substring(1) } else { $_ } })
}

$script:scale = $null
$wrongSizes = @()
if (-not $Check) {
    [ordered]@{ scenario = 'widgets-run'; apps = @($apps.Name); skipped = @($Skip); scenes = @($sceneList.Flag); keys_only = [bool]$KeysOnly; rounds = $Rounds; presses = $Presses; started = (Get-Date).ToString('s') } |
        ConvertTo-Json -Compress | Add-Content -Path $results -Encoding utf8
}
$shell = New-Object -ComObject Shell.Application
$shell.MinimizeAll()
try {
    foreach ($scene in $sceneList) {
        foreach ($app in $apps) {
            $picture = if ($Check) { Join-Path $pictures "$($app.Name)$($scene.Flag).png" } else { $null }
            $size = Read-ClientSize $app.App ($app.Prefix + $scene.Flag) $picture
            $dpi = [int]$size[3]
            if ($null -eq $script:scale) { $script:scale = $dpi / 96 }
            $line = [ordered]@{ scenario = 'widgets-size'; name = $app.Name; scene = $scene.Flag; width = $size[0]; height = $size[1]; dpi = $dpi; scale = $dpi / 96; shown_s = $size[2]; marker = $size[4]; drawn = $size[5] } | ConvertTo-Json -Compress
            $line | Add-Content -Path $results -Encoding utf8
            Write-Host $line
            # The client area at 96 DPI scaled as Windows scales it (MulDiv rounds to the nearest pixel).
            $wantWidth = [math]::Floor((1860 * $dpi + 48) / 96)
            $wantHeight = [math]::Floor((980 * $dpi + 48) / 96)
            if ($size[0] -ne $wantWidth -or $size[1] -ne $wantHeight -or $dpi / 96 -ne $script:scale) {
                $wrong = "$($app.Name) $($scene.Flag) has a client area of $($size[0]) x $($size[1]) at $dpi DPI, not $wantWidth x $wantHeight at the first window's scale $($script:scale)."
                # -Check reads every window before it stops, so that one short check shows all of them.
                if (-not $Check) {
                    Set-Content -Path $sizeStop -Value $wrong -Encoding utf8
                    throw $wrong
                }
                $wrongSizes += $wrong
            }
            elseif ($size[4] -ne '3366CC' -or $size[5] -lt 0.02) {
                $wrong = "$($app.Name) $($scene.Flag) shows no scene: the marker's pixel is #$($size[4]), not #3366CC, and $($size[5] * 100) % of the sampled pixels differ from the background (at least 2 % wanted)."
                if (-not $Check) {
                    Set-Content -Path $sizeStop -Value $wrong -Encoding utf8
                    throw $wrong
                }
                $wrongSizes += $wrong
            }
        }
    }

    if ($Check) {
        if ($wrongSizes.Count -gt 0) { throw ($wrongSizes -join ' ') }
        $unseen = @()
        foreach ($scene in $sceneList) {
            foreach ($app in $apps) {
                $lines = @(& $e2e app-startup $app.App --app-args ($app.Prefix + $scene.Flag) --at 20,20 --runs 1 2>&1 | ForEach-Object { "$_" })
                $report = $lines | Where-Object { $_.StartsWith('{') } | Select-Object -Last 1
                $seen = if ($report) { $report | ConvertFrom-Json } else { $null }
                $line = [ordered]@{ scenario = 'widgets-screen'; name = $app.Name; scene = $scene.Flag; seen = ($null -ne $seen -and $seen.startup_screen_missed -eq 0); outputs = $(if ($seen) { $seen.screen_outputs } else { '' }); ms = $(if ($seen) { $seen.startup_screen_ms_p50 } else { $null }) } | ConvertTo-Json -Compress
                $line | Add-Content -Path $results -Encoding utf8
                Write-Host $line
                if ($null -eq $seen -or $seen.startup_screen_missed -ne 0) {
                    $unseen += "$($app.Name) $($scene.Flag): the marker was not seen on any output ($(($lines | Select-Object -Last 3) -join ' '))."
                }
            }
        }

        if ($unseen.Count -gt 0) { throw ($unseen -join ' ') }
        return
    }

    for ($round = 1; $round -le $Rounds; $round++) {
        foreach ($scene in $sceneList) {
            foreach ($app in $(if ($KeysOnly) { @() } else { Get-Order $round })) {
                $arguments = ($app.Prefix + $scene.Flag)
                Assert-Time "round $round, $($app.Name) $($scene.Flag) external"
                Write-Host "==> round $round, $($app.Name) $($scene.Flag) external"
                $line = & $e2e external --presentmon $PresentMon --app $app.App --name "$($app.Name) $($scene.Flag)" --runs 1 --app-args $arguments @($app.Frames)
                if ($LASTEXITCODE -ne 0) { throw "external failed for $($app.Name) $($scene.Flag) with exit code $LASTEXITCODE." }
                Add-Scale $line | Add-Content -Path $results -Encoding utf8
            }

            foreach ($key in $scene.Keys) {
                foreach ($app in (Get-Order $round)) {
                    $arguments = ($app.Prefix + $scene.Flag)
                    Assert-Time "round $round, $($app.Name) $($scene.Flag) key $key"
                    Write-Host "==> round $round, $($app.Name) $($scene.Flag) key $key"
                    $line = & $e2e input-latency --app $app.App --name "$($app.Name) $($scene.Flag)" --presses $Presses --key $key --app-args $arguments
                    if ($LASTEXITCODE -ne 0) { throw "input-latency failed for $($app.Name) $($scene.Flag) $key with exit code $LASTEXITCODE." }
                    Add-Scale $line | Add-Content -Path $results -Encoding utf8
                }
            }
        }
    }
}
finally {
    $shell.UndoMinimizeALL()
}
