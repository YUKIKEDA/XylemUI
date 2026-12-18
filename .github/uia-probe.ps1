# PROBE for Issue #1399, not for merging: runs the Desktop tests as build.ps1 does on CI, several times, with the UIA trace on.
$ErrorActionPreference = 'Continue'
$out = Join-Path $PSScriptRoot '..' 'artifacts' 'uia-probe'
New-Item -ItemType Directory -Force $out | Out-Null
Get-CimInstance Win32_Processor | Select-Object Name, NumberOfCores, NumberOfLogicalProcessors | Format-List | Out-String | Write-Host
$watch = [System.Diagnostics.Stopwatch]::StartNew()
dotnet build tests/XylemUI.Desktop.Tests -c Release
Write-Host "build: $([int]$watch.Elapsed.TotalSeconds)s"
function Invoke-Probe([string] $name, [string[]] $extra) {
    $env:XYLEM_UIA_TRACE = Join-Path $out "$name.trace"
    $log = Join-Path $out "$name.out"
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    dotnet test --project tests/XylemUI.Desktop.Tests --no-build -c Release --output Detailed --hangdump --hangdump-timeout 5m --hangdump-type Mini --results-directory (Join-Path $out 'hangdump') @extra *> $log
    $exit = $LASTEXITCODE
    Write-Host "==== $name exit=$exit $([int]$watch.Elapsed.TotalSeconds)s"
    Select-String -Path $log -Pattern 'failed |total:|  failed:' | ForEach-Object { Write-Host "  $($_.Line)" }
    if (Test-Path $env:XYLEM_UIA_TRACE) {
        $lines = Get-Content $env:XYLEM_UIA_TRACE
        Write-Host "  trace lines: $($lines.Count)"
        # The first 60 lines, and every line that is not a quick WM_GETOBJECT.
        $lines | Select-Object -First 60 | ForEach-Object { Write-Host "  | $_" }
        $lines | Select-Object -Skip 60 | Where-Object { $_ -notmatch 'WM_GETOBJECT l=-?\d+ (begin|end [0-4]\.\d ms)' -and $_ -notmatch 'reader thread started|ActByUia (reader started|FromHandle done|act done)' } | Select-Object -First 300 | ForEach-Object { Write-Host "  ! $_" }
    }
}
Invoke-Probe 'proj1' @()
Invoke-Probe 'proj2' @()
Invoke-Probe 'class1' @('--filter-class', 'XylemUI.Desktop.Tests.UiaTests')
Invoke-Probe 'proj3' @()
Invoke-Probe 'class2' @('--filter-class', 'XylemUI.Desktop.Tests.UiaTests')
Invoke-Probe 'proj4' @()
Invoke-Probe 'proj5' @()
Invoke-Probe 'proj6' @()
exit 0
