# Times messages-offset (benchmarks/XylemUI.E2E/MessagesOffsetCost.cs, docs/benchmarks/lc3-messages.md) in two NativeAOT builds of
# XylemUI.E2E, in the order base, head, head, base, repeated, pinned to logical processor 2 at high priority. Each run appends one
# JSON line to <Out>: the run's number, the build, the processor load before it, the CPU seconds that the five busiest other
# processes used while it ran, and the scene's report.
#   ./benchmarks/compare/messages-offset.ps1 -Base <XylemUI.E2E.exe> -Head <XylemUI.E2E.exe> -Out <file.jsonl> [-Rounds 6]
# A round is four runs, two of each build.
param(
    [Parameter(Mandatory = $true)][string]$Base,
    [Parameter(Mandatory = $true)][string]$Head,
    [Parameter(Mandatory = $true)][string]$Out,
    [int]$Rounds = 6
)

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

$run = 0
for ($round = 1; $round -le $Rounds; $round++) {
    foreach ($side in 'base', 'head', 'head', 'base') {
        $run++
        $exe = if ($side -eq 'base') { $Base } else { $Head }
        $load = (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average
        $before = Get-CpuSeconds
        $lines = cmd /c "start `"`" /b /wait /high /affinity 4 `"$exe`" messages-offset" 2>&1
        $after = Get-CpuSeconds
        $json = $lines | Where-Object { "$_".StartsWith('{') } | Select-Object -Last 1
        if (-not $json) { throw "Run $run ($side) wrote no report: $lines" }
        $busy = foreach ($id in $after.Keys) {
            $start = if ($before.ContainsKey($id)) { $before[$id][1] } else { 0 }
            [pscustomobject]@{ name = $after[$id][0]; cpu_s = [math]::Round($after[$id][1] - $start, 2) }
        }
        $top = ConvertTo-Json -Compress -InputObject @($busy | Sort-Object cpu_s -Descending | Select-Object -First 5)
        Add-Content -Path $Out -Encoding utf8 -Value ('{"run":' + $run + ',"build":"' + $side + '","load_before":' + $load +
            ',"busiest_during":' + $top + ',"result":' + $json + '}')
        Write-Host "run $run $side load $load"
    }
}
