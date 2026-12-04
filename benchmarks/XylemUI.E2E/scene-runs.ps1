# Runs one E2E scene several times, pinned to logical processor 2 at high priority. Before each run it waits (up to 10 min) for
# three load readings in a row below 25 % and records the last reading and the five processes that used the most CPU over 2 s
# (bench.mdc: the load before each run, and what used it). It also records the five processes that used the most CPU while the
# scene ran (the scene's own process left out), the run's length, and the load right after it.
# Writes one JSON line per run: {"run", "load_before", "busiest", "busiest_during", "run_s", "load_after", "result"}.
# Usage: pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <XylemUI.E2E.exe> -Scene 'theme-follow' -Runs 3 -Out <file.jsonl>
param([Parameter(Mandatory)] [string] $Exe, [Parameter(Mandatory)] [string] $Scene, [int] $Runs = 3, [Parameter(Mandatory)] [string] $Out)

# The repository is public: the name of a process that is not XylemUI's, the OS's, or the build's is written as "other".
$named = '^(XylemUI\..*|pwsh|powershell|Taskmgr|explorer|dotnet|VBCSCompiler|MSBuild|conhost|cmd|csrss|dwm|lsass|services|svchost|System|Idle|MsMpEng)$'

function Wait-Quiet {
    $quiet = 0
    $deadline = (Get-Date).AddMinutes(10)
    while ((Get-Date) -lt $deadline) {
        $load = (Get-CimInstance Win32_Processor).LoadPercentage
        $quiet = if ($load -lt 25) { $quiet + 1 } else { 0 }
        if ($quiet -ge 3) { return $load }
        Start-Sleep -Seconds 2
    }
    return (Get-CimInstance Win32_Processor).LoadPercentage
}

# The CPU seconds of each process that can be read, by process id.
function Get-CpuTimes {
    $times = @{}
    foreach ($p in Get-Process) { if ($p.CPU) { $times[$p.Id] = [pscustomobject]@{ name = $(if ($p.ProcessName -match $named) { $p.ProcessName } else { 'other' }); cpu = $p.CPU } } }
    return $times
}

# The five processes that used the most CPU between two readings; a process that started between them counts from 0.
function Get-Busiest($first, $second, [string] $leaveOut) {
    $deltas = foreach ($id in $second.Keys) {
        $now = $second[$id]
        if ($leaveOut -and $now.name -eq $leaveOut) { continue }
        $before = if ($first.ContainsKey($id)) { $first[$id].cpu } else { 0 }
        [pscustomobject]@{ name = $now.name; cpu_s = [math]::Round($now.cpu - $before, 2) }
    }
    return @($deltas | Sort-Object cpu_s -Descending | Select-Object -First 5)
}

$sceneName = [System.IO.Path]::GetFileNameWithoutExtension($Exe)
for ($run = 1; $run -le $Runs; $run++) {
    $load = Wait-Quiet
    $quietStart = Get-CpuTimes
    Start-Sleep -Seconds 2
    $runStart = Get-CpuTimes
    $busiest = Get-Busiest $quietStart $runStart $null
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $lines = cmd /c "start `"`" /b /wait /high /affinity 4 `"$Exe`" $Scene" 2>&1
    $runSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
    $runEnd = Get-CpuTimes
    $loadAfter = (Get-CimInstance Win32_Processor).LoadPercentage
    $during = Get-Busiest $runStart $runEnd $sceneName
    $json = $lines | Where-Object { "$_".StartsWith('{') } | Select-Object -Last 1
    if (-not $json) { $json = '{"error":' + (ConvertTo-Json (($lines | Select-Object -Last 3) -join ' | ')) + '}' }
    $line = '{"run":' + $run + ',"load_before":' + $load + ',"busiest":' + (ConvertTo-Json $busiest -Compress) +
        ',"busiest_during":' + (ConvertTo-Json $during -Compress) + ',"run_s":' + $runSeconds + ',"load_after":' + $loadAfter +
        ',"result":' + $json + '}'
    Add-Content -Path $Out -Value $line -Encoding utf8
    Write-Host "run $run load $load during $runSeconds s after $loadAfter"
}
