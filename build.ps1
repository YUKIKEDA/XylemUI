# Local verification gate. Hosted CI (.github/workflows/ci.yml) runs the same steps.
# Usage: ./build.ps1            every test project (what CI runs)
#        ./build.ps1 -Affected  only the test projects the branch's changes reach (before a push, .cursor/rules/engineering.mdc)
#        ./build.ps1 -Parallel  the test projects of a configuration at the same time (with or without -Affected)
#        ./build.ps1 -WindowTests Exclude|Only|ScreenReader  leave out, or keep only, the test projects that open windows or send
#                   keys; ScreenReader keeps the NVDA tests alone
#                   (the shared part and the locked part of a local gate, .cursor/rules/workflow.mdc)
#        ./build.ps1 -ScreenReader  also run the NVDA tests (CI passes it; a local run needs an idle desktop)
#        ./build.ps1 -ScreenReader -ScreenReaderLocale ja|en  the NVDA tests of one language only (CI's two halves)
#        ./build.ps1 -Configuration Release|Debug  build and test one configuration only (CI's Windows jobs split the gate so)
# Exits non-zero on the first failure.

param(
    # Run only the test projects that the changes since origin/main, and those of the working tree, reach.
    [switch] $Affected,

    # Run the test projects of a configuration at the same time, each with its output in artifacts/gate. CI runs them one
    # after the other, which is the reference: a test that fails here is run again alone before it is called a failure.
    [switch] $Parallel,

    # Exclude: leave out the test projects that open windows or send keys; Only: run those alone. A local gate runs the
    # rest beside other worktrees and these under .dev/gate.lock (.cursor/rules/workflow.mdc). ScreenReader: run the NVDA tests
    # alone, with -ScreenReader.
    [ValidateSet("All", "Exclude", "Only", "ScreenReader")]
    [string] $WindowTests = "All",

    # Run the NVDA tests too (tests/XylemUI.ScreenReader.Tests). CI passes it. A local run takes the keyboard and the foreground
    # for minutes, and NVDA logs what a person at the desktop does, so it is asked for only while nobody uses the desktop (the
    # owner's decision: https://github.com/YUKIKEDA/XylemUI/issues/1444#issuecomment-7869208945).
    [switch] $ScreenReader,

    # The language whose NVDA tests run. Each of those tests is a case in ja and a case in en, and takes about the same time in both,
    # so CI runs the two languages in two jobs side by side (Issue #2446). NvdaRun takes no other locale: the two halves hold every case.
    [ValidateSet("All", "ja", "en")]
    [string] $ScreenReaderLocale = "All",

    # Release or Debug: build and test that configuration alone; All: both, Release first. CI's Windows jobs each run a part of
    # the gate on a runner of their own, and together they run every step (Issue #1463).
    [ValidateSet("All", "Release", "Debug")]
    [string] $Configuration = "All"
)

# The test projects whose tests open windows or send keys: they take the focus from one another's windows.
$windowTestProjects = @("XylemUI.Desktop.Tests", "XylemUI.Platform.Windows.Tests", "XylemUI.Rendering.D3D11.Tests", "XylemUI.ScreenReader.Tests")

# The tests that run the samples under NVDA (Issue #1444). NVDA reads the foreground window, so the project runs alone, after the
# others of a parallel run, and in Release only: it checks what a sample gives the screen reader, which is what ships, and each
# configuration's run starts NVDA once a sample.
$screenReaderProject = "XylemUI.ScreenReader.Tests"

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

function Invoke-Step([string] $name, [scriptblock] $command) {
    Write-Host "==> $name"
    & $command
    if ($LASTEXITCODE -ne 0) {
        Write-Error "$name failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }
}

$solution = "XylemUI.slnx"

Invoke-Step "Restore local tools" { dotnet tool restore }
Invoke-Step "Check format (CSharpier)" { dotnet csharpier check . }

# A merge that a script resolved once left docs/conventions.md empty, and nothing looked at documents (PR #871, Issue #923).
# The tracked documents, rules, and skills must not be empty and must hold no conflict marker.
Write-Host "==> Check documents (not empty, no conflict marker)"
$documents = git ls-files -- docs .cursor/rules .agents/skills .claude/skills "*.md" | Sort-Object -Unique
$broken = foreach ($document in $documents) {
    if ((Get-Item -LiteralPath $document).Length -eq 0) {
        "$document is empty."
    }
    elseif (Select-String -LiteralPath $document -Pattern '^(<<<<<<<|>>>>>>>) ' -CaseSensitive -Quiet) {
        "$document holds a conflict marker."
    }
}
if ($broken) {
    $broken | ForEach-Object { Write-Host "    $_" }
    Write-Error "Check documents failed: $(@($broken).Count) file(s)."
    exit 1
}
# HarfBuzz from source (vendor/versions.lock); a no-op when they are up to date, and on Linux and macOS until
# P04 / P06. The script throws on a failure, which stops this one.
Write-Host "==> Native libraries (vendor/build.ps1)"
& ./vendor/build.ps1
Invoke-Step "Restore" { dotnet restore $solution }

# The primitives' translations are the output of tools/FlutterArbImport (design §4.11, "取り込みの道具"): run it on a copy of the
# template and the checked-in files, and stop when its output differs, so that a hand edit of a key the tool writes is found
# (PR #1076's review). Like vendor/build.ps1, it downloads the pinned files into vendor/.cache once and checks their SHA-256.
if ($WindowTests -ne "Only") {
    Write-Host "==> Check the primitives' translations (tools/FlutterArbImport)"
    $translations = "src/XylemUI.Primitives.Translations"
    $copy = Join-Path ([System.IO.Path]::GetTempPath()) ("xylem-arb-" + [guid]::NewGuid().ToString("N"))
    try {
        New-Item -ItemType Directory -Force (Join-Path $copy "src/XylemUI.Primitives/l10n"), (Join-Path $copy "$translations/l10n") | Out-Null
        Copy-Item "src/XylemUI.Primitives/l10n/primitives_en.arb" (Join-Path $copy "src/XylemUI.Primitives/l10n")
        Copy-Item "$translations/l10n/*.arb" (Join-Path $copy "$translations/l10n")
        dotnet run --project tools/FlutterArbImport -c Release -- --out $copy
        if ($LASTEXITCODE -ne 0) { Write-Error "tools/FlutterArbImport failed with exit code $LASTEXITCODE."; exit 1 }
        $written = @(Get-ChildItem (Join-Path $copy "$translations/l10n") -Filter *.arb | ForEach-Object { "l10n/$($_.Name)" }) + "LICENSE-Flutter.txt"
        $checkedIn = @(Get-ChildItem "$translations/l10n" -Filter *.arb | ForEach-Object { "l10n/$($_.Name)" }) + "LICENSE-Flutter.txt"
        $differs = @(Compare-Object ($written | Sort-Object) ($checkedIn | Sort-Object) | ForEach-Object { "$($_.InputObject) is only in $(if ($_.SideIndicator -eq '<=') { 'the output' } else { 'the repository' })." })
        $differs += foreach ($file in $written | Where-Object { $checkedIn -contains $_ }) {
            $one = (Get-FileHash -Algorithm SHA256 (Join-Path $copy "$translations/$file")).Hash
            $other = (Get-FileHash -Algorithm SHA256 "$translations/$file").Hash
            if ($one -ne $other) { "$translations/$file differs from the tool's output." }
        }
        if ($differs) {
            $differs | ForEach-Object { Write-Host "    $_" }
            Write-Error "The primitives' translations are not the tool's output: $(@($differs).Count) file(s). Run dotnet run --project tools/FlutterArbImport -c Release."
            exit 1
        }
    }
    finally {
        Remove-Item -Recurse -Force $copy -ErrorAction SilentlyContinue
    }
}

# Test projects follow the tests/*.Tests naming (docs/conventions.md).
# A project whose target framework is Windows-only (net10.0-windows: the Win32 platform, the D3D11 renderer) runs on Windows
# only; the merge gate is Windows.
$testProjects = Get-ChildItem -Path tests -Recurse -Filter *.Tests.csproj -ErrorAction SilentlyContinue

# The test projects a set of changed files reaches: those with a changed file in their own folder or in the folder of a project
# they reference, directly or through others. A file outside every project's folder (the build's settings, vendor/, this script)
# reaches them all, and so does the source generator, which Directory.Build.props gives every project as an analyzer, not as a
# reference a project file names. Documents, rules, and skills reach none: no test reads them.
function Select-AffectedTests([System.IO.FileInfo[]] $tests, [string[]] $changed) {
    $root = (Resolve-Path $PSScriptRoot).Path
    $projects = Get-ChildItem -Path src, tests, samples, benchmarks -Recurse -Filter *.csproj -ErrorAction SilentlyContinue
    $folderOf = @{}
    foreach ($project in $projects) {
        $folderOf[$project.FullName] = [System.IO.Path]::GetRelativePath($root, $project.DirectoryName).Replace('\', '/') + '/'
    }

    $touched = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($file in $changed) {
        $path = $file.Replace('\', '/')
        if ($path -match '^(docs|\.cursor|\.agents|\.claude|\.github/ISSUE_TEMPLATE)/' -or $path -match '^[^/]+\.md$' -or $path -eq '.github/pull_request_template.md') {
            continue
        }

        $owner = $projects | Where-Object { $path.StartsWith($folderOf[$_.FullName], [System.StringComparison]::OrdinalIgnoreCase) } | Select-Object -First 1
        if ($null -eq $owner -or $owner.BaseName -eq 'XylemUI.Generators') {
            Write-Host "    $path reaches every test project"
            return $tests
        }

        [void] $touched.Add($owner.FullName)
    }

    $references = @{}
    foreach ($project in $projects) {
        $references[$project.FullName] = @(
            Select-String -Path $project.FullName -Pattern '<ProjectReference\s[^>]*Include="([^"]+)"' -AllMatches |
                ForEach-Object { $_.Matches } |
                ForEach-Object { [System.IO.Path]::GetFullPath((Join-Path $project.DirectoryName $_.Groups[1].Value)) }
        )
    }

    $reached = foreach ($test in $tests) {
        $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
        $queue = [System.Collections.Generic.Queue[string]]::new()
        $queue.Enqueue($test.FullName)
        $hit = $false
        while ($queue.Count -gt 0 -and -not $hit) {
            $current = $queue.Dequeue()
            if (-not $seen.Add($current)) {
                continue
            }

            $hit = $touched.Contains($current)
            foreach ($next in @($references[$current])) {
                if ($next) {
                    $queue.Enqueue($next)
                }
            }
        }

        if ($hit) {
            $test
        }
    }

    return @($reached)
}

if ($Affected) {
    Write-Host "==> Test projects the changes reach (-Affected)"
    # The branch's commits since it left origin/main, the working tree's changes, and the files not yet added.
    [string[]] $changed = @(git diff --name-only 'origin/main...HEAD') + @(git diff --name-only HEAD) + @(git ls-files --others --exclude-standard) |
        Where-Object { $_ } |
        Sort-Object -Unique
    if ($LASTEXITCODE -ne 0) {
        Write-Error "git could not list the changes since origin/main; fetch it, or run ./build.ps1 with no switch."
        exit 1
    }

    $testProjects = @(Select-AffectedTests $testProjects $changed)
    Write-Host ("    " + ($testProjects.Count -gt 0 ? (($testProjects | ForEach-Object BaseName) -join ', ') : 'none'))
}

if ($WindowTests -eq "ScreenReader" -and -not $ScreenReader) {
    Write-Error "-WindowTests ScreenReader runs the NVDA tests alone, and needs -ScreenReader."
    exit 1
}

if ($WindowTests -ne "All") {
    $testProjects = @($testProjects | Where-Object {
            $WindowTests -eq "ScreenReader" ? ($_.BaseName -eq $screenReaderProject) : (($windowTestProjects -contains $_.BaseName) -eq ($WindowTests -eq "Only"))
        })
    Write-Host ("==> Test projects with -WindowTests ${WindowTests}: " + ($testProjects.Count -gt 0 ? (($testProjects | ForEach-Object BaseName) -join ', ') : 'none'))
}

if (-not $ScreenReader -and ($testProjects | Where-Object BaseName -eq $screenReaderProject)) {
    Write-Host "==> Skip $screenReaderProject (it runs with -ScreenReader, on an idle desktop; CI passes it)"
    $testProjects = @($testProjects | Where-Object BaseName -ne $screenReaderProject)
}

# The tests skip without this variable, so a dotnet test of the project alone does not take the desktop either.
# With -ScreenReaderLocale it names the language, and the cases of the other one skip.
$env:XYLEM_NVDA_TESTS = -not $ScreenReader ? $null : $ScreenReaderLocale -eq "All" ? "1" : $ScreenReaderLocale

# The portable NVDA the screen-reader tests run, downloaded and checked once (tests/XylemUI.ScreenReader.Tests/get-nvda.ps1). A
# download or a check that fails throws and stops the gate: a gate that cannot run the speech checks does not pass.
if ($IsWindows -and ($testProjects | Where-Object BaseName -eq $screenReaderProject)) {
    Write-Host "==> NVDA for $screenReaderProject (get-nvda.ps1)"
    & ./tests/XylemUI.ScreenReader.Tests/get-nvda.ps1
}

# Release is what ships. Debug runs the checks that only exist there (Invariant.Fail throws instead of ending the process).
foreach ($config in @("Release", "Debug") | Where-Object { $Configuration -eq "All" -or $_ -eq $Configuration }) {
    Invoke-Step "Build $config (warnings are errors)" { dotnet build $solution --no-restore -c $config }

    # With -Parallel: what each project's run is given, started together after the loop.
    $runs = @()
    $alone = @()
    foreach ($project in $testProjects) {
        if (-not $IsWindows -and (Select-String -Path $project.FullName -Pattern '<TargetFramework>[^<]*-windows' -Quiet)) {
            Write-Host "==> Skip $($project.BaseName) (Windows only)"
            continue
        }

        if ($project.BaseName -eq $screenReaderProject -and $config -eq "Debug") {
            Write-Host "==> Skip $($project.BaseName) (Debug: it runs in Release only)"
            continue
        }

        # Each test's name as it ends, so that a run that hangs shows which test never ended (PR #410: the Desktop tests stopped
        # once on the Windows runner until the job's 30-minute limit, and the log named none). xUnit's long-running notices do not
        # reach this output. The text tests, 21,000 and more, stay quiet.
        [string[]]$output = $project.BaseName -eq 'XylemUI.Text.Tests' ? @() : @('--output', 'Detailed')

        # After 5 minutes in which no test started or ended, the hang dump names the tests still running, writes a full dump of the
        # process, and ends the run; the CI uploads the dump. The Desktop tests stopped on the Windows runner until the job's
        # 30-minute limit, four times by PR #426, with no stack (row Q5), and the gate on macOS until its 45-minute limit, which did
        # not end it either (Issue #2001). A dump of the heap alone held no metadata of the modules, so dotnet-dump named no method
        # of the stuck thread (PR #432's run, #415). An NVDA test whose keys all wait for their limit takes 7 minutes and then says
        # what each key waited for (NvdaRun, StepWatch.Limit), so that project has 10.
        $limit = $project.BaseName -eq $screenReaderProject ? '10m' : '5m'
        $output += @('--hangdump', '--hangdump-timeout', $limit, '--hangdump-type', 'Full', '--results-directory', (Join-Path $PSScriptRoot 'artifacts' 'hangdump'))
        if ($Parallel) {
            if ($project.BaseName -eq $screenReaderProject) {
                $alone += , @($project, $output)
            }
            else {
                $runs += , @($project, $output)
            }

            continue
        }

        Invoke-Step "Test $($project.BaseName) ($config)" { dotnet test --project $project.FullName --no-build -c $config @output }
    }

    if ($runs.Count -gt 0) {
        # All at once: the longest project is the time of the whole (XylemUI.Rendering.D3D11.Tests, three minutes of the five
        # that the ten take one after the other; Issue #822). Each run's output goes to a file, and a failed one's is printed.
        Write-Host "==> Test $($runs.Count) projects at the same time ($config)"
        $logs = Join-Path $PSScriptRoot 'artifacts' 'gate'
        [void] (New-Item -ItemType Directory -Force $logs)
        $jobs = foreach ($run in $runs) {
            Start-ThreadJob -ThrottleLimit 16 -ArgumentList $run[0].FullName, $config, $run[1], (Join-Path $logs "$($run[0].BaseName).$config.txt") -ScriptBlock {
                param($path, $config, $output, $log)
                $watch = [System.Diagnostics.Stopwatch]::StartNew()
                dotnet test --project $path --no-build -c $config @output *> $log
                [pscustomobject]@{ Name = [System.IO.Path]::GetFileNameWithoutExtension($path); Exit = $LASTEXITCODE; Seconds = [int] $watch.Elapsed.TotalSeconds; Log = $log }
            }
        }

        $failed = @()
        foreach ($result in ($jobs | Receive-Job -Wait -AutoRemoveJob | Sort-Object Name)) {
            Write-Host ("    {0,-32} {1,4}s  {2}" -f $result.Name, $result.Seconds, ($result.Exit -eq 0 ? 'passed' : "failed with exit code $($result.Exit)"))
            if ($result.Exit -ne 0) {
                $failed += $result
            }
        }

        foreach ($result in $failed) {
            Write-Host "==> $($result.Name) ($config): the end of $($result.Log)"
            Get-Content $result.Log -Tail 60 | Write-Host
        }

        if ($failed.Count -gt 0) {
            Write-Error "Test $(($failed | ForEach-Object Name) -join ', ') ($config) failed."
            exit 1
        }
    }

    foreach ($run in $alone) {
        $output = $run[1]
        Invoke-Step "Test $($run[0].BaseName) ($config, alone)" { dotnet test --project $run[0].FullName --no-build -c $config @output }
    }
}

Write-Host "build.ps1 completed successfully."
