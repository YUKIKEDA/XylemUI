<#
.SYNOPSIS
Runs the zoom variant of WebViewSpike on a PC with a screen, for each way of drawing the page again, and prints what it saw (row WV1,
design §5.0.6 "拡大").

.DESCRIPTION
For each method (raster, mode, zoomfactor, raf) and each page (plain, heavy), starts WebViewSpike.exe with --report. It opens one window
of 800 x 600 for about 25 seconds, shows a small page at its top left, zooms it to 2x by the layer, draws it again at 2x, then at 4x,
then back at 1x, and closes. Nothing is clicked or typed. The window must not be covered, and the screen must not be locked.

While it runs, the script reads the GPU memory of the page's processes (the msedgewebview2 processes whose command line has the
spike's data folder) every 250 ms from the counters "GPU Process Memory", and prints the largest sum of each phase the spike writes.
The PNGs of the stretched and the redrawn page side by side are copied into OutDir.

.PARAMETER Exe
The published WebViewSpike.exe of the zoom variant.

.PARAMETER OutDir
Where the PNGs go.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Exe,

    [Parameter(Mandatory = $true)]
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null

function Get-PageMemory {
    $ids = @(Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" |
        Where-Object { $_.CommandLine -like '*WebViewSpike*' } | ForEach-Object { $_.ProcessId })
    if ($ids.Count -eq 0) { return 0 }
    $samples = (Get-Counter '\GPU Process Memory(*)\Dedicated Usage', '\GPU Process Memory(*)\Shared Usage' -ErrorAction SilentlyContinue).CounterSamples
    $sum = 0
    foreach ($sample in $samples) {
        if ($sample.InstanceName -match '^pid_(\d+)_' -and $ids -contains [int]$Matches[1]) { $sum += $sample.CookedValue }
    }
    $sum
}

foreach ($method in 'raster', 'mode', 'zoomfactor', 'raf') {
    foreach ($page in 'plain', 'heavy') {
        "== $method $page"
        $report = Join-Path ([System.IO.Path]::GetTempPath()) "webviewspike-zoom-$PID.txt"
        Remove-Item "$report*" -ErrorAction SilentlyContinue
        $arguments = @('--report', "`"$report`"", '--method', $method)
        if ($page -eq 'heavy') { $arguments += '--heavy' }
        $process = Start-Process -FilePath $Exe -ArgumentList $arguments -PassThru
        $largest = [ordered]@{}
        $deadline = (Get-Date).AddSeconds(120)
        while (-not $process.HasExited -and (Get-Date) -lt $deadline) {
            $phase = Get-Content "$report.phase" -ErrorAction SilentlyContinue
            if ($phase) {
                $bytes = Get-PageMemory
                if (-not $largest.Contains($phase) -or $largest[$phase] -lt $bytes) { $largest[$phase] = $bytes }
            }

            Start-Sleep -Milliseconds 250
        }

        if (-not $process.HasExited) {
            $process.Kill()
            "timeout 120 s"
            continue
        }

        if (Test-Path $report) { Get-Content $report } else { "no report, exit $($process.ExitCode)" }
        foreach ($phase in $largest.Keys) { "gpu_memory $phase $([math]::Round($largest[$phase] / 1MB, 1)) MB" }
        "exit $($process.ExitCode)"
        # The PNGs, found by the report's own name: PowerShell gives $null to a [string] parameter as "", so ChangeExtension of the
        # report with $null ended in "." and matched no picture (the third run on a PC with a screen). They go to OutDir, and also as
        # Base64 lines of the report, 160 characters a line.
        $pictures = @(Get-ChildItem -Path ([System.IO.Path]::GetTempPath()) -Filter "webviewspike-zoom-$PID-*.png" -ErrorAction SilentlyContinue)
        "png_count $($pictures.Count)"
        foreach ($picture in $pictures) {
            $text = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($picture.FullName))
            for ($at = 0; $at -lt $text.Length; $at += 160) {
                "png_b64 $($picture.Name) $($text.Substring($at, [math]::Min(160, $text.Length - $at)))"
            }

            Move-Item $picture.FullName -Destination $OutDir -Force
        }
        Remove-Item "$report*" -ErrorAction SilentlyContinue
    }
}
