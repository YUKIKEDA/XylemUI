# Runs messages-format (benchmarks/XylemUI.E2E/MessagesFormatCost.cs, docs/benchmarks/lc3-messages.md) several times in one
# NativeAOT build of XylemUI.E2E, pinned to logical processor 2 at high priority, as messages-offset.ps1 runs messages-offset. Each
# run appends one JSON line to <Out>: the run's number, the processor load before it, the CPU seconds that the five busiest other
# processes used while it ran, and the scene's report. The scene times the generated messages and the same formats written without
# them in one process, so one build is enough. The runs go in the order message first, direct first, direct first, message first,
# repeated (--direct-first), so that each side runs first as often as second (.cursor/rules/bench.mdc).
#   ./benchmarks/compare/messages-format.ps1 -Exe <XylemUI.E2E.exe> -Out <file.jsonl> [-Runs 12]
param([Parameter(Mandatory = $true)][string]$Exe, [Parameter(Mandatory = $true)][string]$Out, [int]$Runs = 12)

$ErrorActionPreference = 'Stop'

# The repository is public: the name of a process that is not XylemUI's, the OS's, or the build's is written as "other".
$named = '^(XylemUI\..*|pwsh|powershell|Taskmgr|explorer|dotnet|VBCSCompiler|MSBuild|conhost|cmd|csrss|dwm|lsass|services|svchost|System|Idle|MsMpEng)$'

# The CPU seconds of each process that can be read, by process id.
function Get-CpuSeconds {
    $seconds = @{}
    foreach ($process in Get-Process) {
        if ($process.CPU) { $seconds[$process.Id] = @($(if ($process.ProcessName -match $named) { $process.ProcessName } else { 'other' }), $process.CPU) }
    }
    return $seconds
}

for ($run = 1; $run -le $Runs; $run++) {
    $load = (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average
    $before = Get-CpuSeconds
    $order = if ((($run - 1) % 4) -in 1, 2) { ' --direct-first' } else { '' }
    $lines = cmd /c "start `"`" /b /wait /high /affinity 4 `"$Exe`" messages-format$order" 2>&1
    $after = Get-CpuSeconds
    $json = $lines | Where-Object { "$_".StartsWith('{') } | Select-Object -Last 1
    if (-not $json) { throw "Run $run wrote no report: $lines" }
    $busy = foreach ($id in $after.Keys) {
        $start = if ($before.ContainsKey($id)) { $before[$id][1] } else { 0 }
        [pscustomobject]@{ name = $after[$id][0]; cpu_s = [math]::Round($after[$id][1] - $start, 2) }
    }
    $top = ConvertTo-Json -Compress -InputObject @($busy | Where-Object { $_.name -ne 'XylemUI.E2E' } | Sort-Object cpu_s -Descending | Select-Object -First 5)
    Add-Content -Path $Out -Encoding utf8 -Value ('{"run":' + $run + ',"load_before":' + $load + ',"busiest_during":' + $top + ',"result":' + $json + '}')
    Write-Host "run $run load $load"
}
