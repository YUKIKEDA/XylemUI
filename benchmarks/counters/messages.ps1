# Counts the hardware events of the message read loop of PR #1021 (row LC3, B2(d) of the owner's review): the same code read
# through 1, 10, 500, and 1,000 jump targets, so that the indirect branch predictor's share (BTB, misses of indirect branches,
# resteers) and the front end's share (L1 instruction cache misses and stalls, the uop cache against the legacy decoder) of the
# 2 to 15 ns a read can be told apart (docs/benchmarks/lc3-messages.md). The executable is a NativeAOT publish of XylemUI.E2E, whose scene
# `message-reads <way> <rounds>` builds the tree of messages-switch and then runs only the read loop of that way.
#
# Run it once from a PowerShell started as administrator (one UAC prompt): the hardware events need VTune's sampling driver,
# which a shell of medium integrity cannot use.
#   pwsh -NoProfile -ExecutionPolicy Bypass -File benchmarks/counters/messages.ps1 -Exe <publish>\XylemUI.E2E.exe -Out <dir>
#
# Each way runs at two counts of rounds (Low and High, 1,000 reads a round), so that the difference of the counts takes out the
# start of the process and the build of the tree. Each run is pinned to logical processor 2 (a performance core) at high priority,
# as the scene runs are. The events are in two groups, so that each group fits the core's counters without multiplexing; the
# order of the ways turns between the two rounds. Only the CSV reports stay under the output folder: each raw result is deleted
# right after its report. No window opens; the console prints each run.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Out,
    [string[]]$Ways = @('switch_one', 'switch_k10', 'switch_k500', 'switch'),
    [int]$Low = 50000,
    [int]$High = 250000,
    [int]$Rounds = 2,
    [int]$Processor = 2,
    [string]$VTune = 'C:\Program Files (x86)\Intel\oneAPI\vtune\latest\bin64\vtune.exe'
)

$ErrorActionPreference = 'Stop'
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this from a PowerShell started as administrator: VTune needs it for the hardware events.'
}

if (-not (Test-Path $Exe)) { throw "No executable at $Exe." }
if (-not (Test-Path $VTune)) { throw "No VTune at $VTune." }

# Fixed counters (instructions, cycles) come with every group. branch: indirect branches retired and mispredicted, all mispredicted
# branches, front-end resteers after a branch the decoder found (BACLEARS) and the cycles of resteers. frontend: retired
# instructions that missed the L1 instruction cache, the cycles the fetch stalled on the instruction cache's data and tags, code
# reads that missed L2, and the uops delivered by the uop cache (DSB) and by the legacy decoder (MITE).
$groups = [ordered]@{
    branch   = @('INST_RETIRED.ANY', 'CPU_CLK_UNHALTED.THREAD', 'BR_INST_RETIRED.INDIRECT', 'BR_MISP_RETIRED.INDIRECT', 'BR_MISP_RETIRED.ALL_BRANCHES', 'BACLEARS.ANY', 'INT_MISC.CLEAR_RESTEER_CYCLES')
    frontend = @('INST_RETIRED.ANY', 'CPU_CLK_UNHALTED.THREAD', 'FRONTEND_RETIRED.L1I_MISS', 'ICACHE_DATA.STALLS', 'ICACHE_TAG.STALLS', 'L2_RQSTS.CODE_RD_MISS', 'IDQ.DSB_UOPS', 'IDQ.MITE_UOPS')
}

$runs = $Rounds * $Ways.Count * $groups.Count * 2
Write-Host "message read loop under VTune: $runs runs, about 10 minutes (8 to 15). Output: $Out"
New-Item -ItemType Directory -Force $Out | Out-Null
$raw = Join-Path $Out 'raw'
$mask = '{0:X}' -f (1L -shl $Processor)
$clock = [Diagnostics.Stopwatch]::StartNew()
$index = 0
try {
    for ($round = 1; $round -le $Rounds; $round++) {
        $order = if ($round % 2 -eq 1) { $Ways } else { $Ways[($Ways.Count - 1)..0] }
        foreach ($way in $order) {
            foreach ($group in $groups.Keys) {
                $config = ($groups[$group] | ForEach-Object { "${_}:sa=100003" }) -join ','
                foreach ($count in $Low, $High) {
                    $index++
                    $tag = '{0:D2}-{1}-{2}-{3}-r{4}' -f $index, $way, $group, $count, $round
                    $result = Join-Path $raw $tag
                    & $VTune -collect-with runsa -knob "event-config=$config" -r $result -- cmd.exe /c start '""' /affinity $mask /high /wait $Exe message-reads $way $count | Out-Null
                    if ($LASTEXITCODE -ne 0) { throw "VTune failed for $tag with exit code $LASTEXITCODE." }
                    & $VTune -report hw-events -group-by process -r $result -format csv -csv-delimiter comma -report-output (Join-Path $Out "$tag.csv") | Out-Null
                    if ($LASTEXITCODE -ne 0) { throw "The report of $tag failed with exit code $LASTEXITCODE." }
                    Remove-Item -Recurse -Force $result
                    Write-Host ('{0} ({1}/{2}, {3:N0} s)' -f $tag, $index, $runs, $clock.Elapsed.TotalSeconds)
                }
            }
        }
    }
}
finally {
    # A run that failed leaves its raw result; none stays.
    if (Test-Path $raw) { Remove-Item -Recurse -Force $raw }
}

Write-Host ('Done: {0} runs in {1:N0} s; the CSV reports are under {2}.' -f $index, $clock.Elapsed.TotalSeconds, $Out)
