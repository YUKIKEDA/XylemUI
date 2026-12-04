# Counts the hardware events of the message read loop of row LC3 (PR #1021, docs/benchmarks/lc3-messages.md): the same code read
# through 1, 10, 500, and 1,000 jump targets, so that the indirect branch predictor's share (BTB, misses of indirect branches,
# resteers) and the front end's share (L1 instruction cache misses and stalls, the uop cache against the legacy decoder) of the
# 2 to 15 ns a read can be told apart. The executable is a NativeAOT publish of XylemUI.E2E, whose scene
# `message-reads <way> <rounds>` builds the tree of messages-switch and then runs only the read loop of that way.
#
# Run it once from a PowerShell started as administrator (one UAC prompt): the hardware events need VTune's sampling driver,
# which a shell of medium integrity cannot use.
#   pwsh -NoProfile -ExecutionPolicy Bypass -File benchmarks/counters/messages.ps1 -Exe <publish>\XylemUI.E2E.exe -Out <dir>
#
# Each way runs at two counts of rounds (Low and High, 1,000 reads a round), so that the difference of the counts takes out the
# start of the process and the build of the tree. Each run is pinned to logical processor 2 (a performance core) at high priority,
# as the scene runs are. The events are in five groups (below; -Groups picks them), each run on its own, so that a group fits the
# core's counters (topdown has more events than counters, and VTune multiplexes it: read only its ratios); the
# order of the ways turns between the two rounds. Only the CSV reports stay under the output folder: each raw result is deleted
# right after its report. No window opens; the console prints each run.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Out,
    [string[]]$Ways = @('switch_one', 'switch_k10', 'switch_k500', 'switch'),
    # The groups of events below to run: branch and frontend were the first run (PR #1021); decode, topdown, and misses the second.
    [string[]]$Groups = @('branch', 'frontend'),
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
# reads that missed L2, and the uops delivered by the uop cache (DSB) and by the legacy decoder (MITE). decode: the cycles a switch
# from the uop cache to the legacy decoder lost, the cycles the uop cache and the decoder delivered any uop, the uops and the cycles
# of the loop stream detector (LSD), and the uops of the microcode sequencer. topdown: the slots of the core (the fixed counter and
# its programmable twin, in case the fixed one is dropped), the slots lost to bad speculation and to mispredicted branches, the
# slots the back end was busy, the slots and the cycles the front end delivered no uop, and the slots retired. misses: the
# mispredicted indirect branches (jumps and calls apart) and the decoder's resteers, sampled every 2,003 events so that the rare
# counts of 1 and 10 targets reach a few hundred samples; the fixed counters every 2,000,003 there, to keep the interrupts few.
# An event without its own sample-after is sampled every 100,003.
$all = [ordered]@{
    branch   = @('INST_RETIRED.ANY', 'CPU_CLK_UNHALTED.THREAD', 'BR_INST_RETIRED.INDIRECT', 'BR_MISP_RETIRED.INDIRECT', 'BR_MISP_RETIRED.ALL_BRANCHES', 'BACLEARS.ANY', 'INT_MISC.CLEAR_RESTEER_CYCLES')
    frontend = @('INST_RETIRED.ANY', 'CPU_CLK_UNHALTED.THREAD', 'FRONTEND_RETIRED.L1I_MISS', 'ICACHE_DATA.STALLS', 'ICACHE_TAG.STALLS', 'L2_RQSTS.CODE_RD_MISS', 'IDQ.DSB_UOPS', 'IDQ.MITE_UOPS')
    decode   = @('INST_RETIRED.ANY', 'CPU_CLK_UNHALTED.THREAD', 'DSB2MITE_SWITCHES.PENALTY_CYCLES', 'IDQ.DSB_CYCLES_ANY', 'IDQ.MITE_CYCLES_ANY', 'LSD.UOPS', 'LSD.CYCLES_ACTIVE', 'IDQ.MS_UOPS')
    topdown  = @('INST_RETIRED.ANY', 'CPU_CLK_UNHALTED.THREAD', 'TOPDOWN.SLOTS', 'TOPDOWN.SLOTS_P', 'TOPDOWN.BAD_SPEC_SLOTS', 'TOPDOWN.BR_MISPREDICT_SLOTS', 'TOPDOWN.BACKEND_BOUND_SLOTS', 'IDQ_BUBBLES.CORE', 'IDQ_BUBBLES.CYCLES_0_UOPS_DELIV.CORE', 'UOPS_RETIRED.SLOTS')
    misses   = @('INST_RETIRED.ANY:sa=2000003', 'CPU_CLK_UNHALTED.THREAD:sa=2000003', 'BR_MISP_RETIRED.INDIRECT:sa=2003', 'BR_MISP_RETIRED.INDIRECT_CALL:sa=2003', 'BACLEARS.ANY:sa=2003')
}
# PowerShell names are not case-sensitive: the selected table must not be called $groups, or it replaces the $Groups parameter.
$selected = [ordered]@{}
foreach ($name in $Groups) {
    if (-not $all.Contains($name)) { throw "No group $name; the groups are $($all.Keys -join ', ')." }
    $selected[$name] = $all[$name]
}

$runs = $Rounds * $Ways.Count * $selected.Count * 2
# The first run (32 runs) took about 10 minutes: about 18 s a run, VTune's start and end included.
Write-Host ("message read loop under VTune: {0} runs, about {1:N0} minutes. Output: {2}" -f $runs, ($runs * 18 / 60), $Out)
New-Item -ItemType Directory -Force $Out | Out-Null
$raw = Join-Path $Out 'raw'
$mask = '{0:X}' -f (1L -shl $Processor)
$clock = [Diagnostics.Stopwatch]::StartNew()
$index = 0
try {
    for ($round = 1; $round -le $Rounds; $round++) {
        $order = if ($round % 2 -eq 1) { $Ways } else { $Ways[($Ways.Count - 1)..0] }
        foreach ($way in $order) {
            foreach ($group in $selected.Keys) {
                $config = ($selected[$group] | ForEach-Object { if ($_.Contains(':sa=')) { $_ } else { "${_}:sa=100003" } }) -join ','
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
