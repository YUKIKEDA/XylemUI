# Row LC3's measurement 3 (design §4.11): converts Flutter's Material ARB files, publishes each variant of MessagesSize with
# NativeAOT and the ILC map file, runs it, and prints the executable's size. Record: docs/benchmarks/lc3-locale-size.md.
# Usage: pwsh -File benchmarks/MessagesSize/measure.ps1 -Flutter <flutter checkout> -Out <folder>
# The checkout needs the git objects of the tag convert_material.py names (a sparse checkout is enough).
param(
    [Parameter(Mandatory)] [string] $Flutter,
    [Parameter(Mandatory)] [string] $Out,
    [string[]] $Variants = @('none', 'en', 'en-ja', 'ten', 'all')
)
$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot

# Since row LC3's fourth PR (#1044), the generator adds every locale of an executable's own dictionary in a module initializer, so
# the variants that register fewer locales register all of them; the record's figures come from the code as it was measured.
if (Test-Path (Join-Path $project '..\..\src\XylemUI.Core\Localization\MessageBundles.cs')) {
    throw 'This code registers every locale of the program''s dictionary (PR #1044), so the variants are not what they measure. Run the script on the measured commit: git worktree add <folder> ea1118a9, then run it there (docs/benchmarks/lc3-locale-size.md, "再現").'
}
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
New-Item -ItemType Directory -Force $Out | Out-Null

python -I (Join-Path $project 'convert_material.py') $Flutter (Join-Path $project 'l10n')
if ($LASTEXITCODE -ne 0) { throw 'convert_material.py failed' }

foreach ($variant in $Variants) {
    $target = Join-Path $Out $variant
    $log = Join-Path $Out "$variant.log"
    dotnet publish $project -c Release -r win-x64 -p:Variant=$variant -p:IlcGenerateMapFile=true -o $target *> $log
    if ($LASTEXITCODE -ne 0) { throw "publish $variant failed (see $log)" }

    # The map is written into obj for every publish; keep each variant's.
    Copy-Item (Join-Path $project 'obj\Release\net10.0\win-x64\native\MessagesSize.map.xml') (Join-Path $Out "$variant.map.xml")
    $exe = Join-Path $target 'MessagesSize.exe'
    $run = & $exe
    if ($LASTEXITCODE -ne 0) { throw "$variant ran with exit code $LASTEXITCODE ($run)" }

    # The generator's warnings on Flutter's data (MessagesSize.csproj); the build's log repeats each in its summary.
    $warnings = Select-String -Path $log -Pattern 'warning (XYLEM\d+): ([^\[]*)' -AllMatches |
        ForEach-Object { $_.Matches } | ForEach-Object { $_.Groups[1].Value + ' ' + $_.Groups[2].Value } | Sort-Object -Unique
    $byId = ($warnings | Group-Object { $_.Split(' ')[0] } | ForEach-Object { "$($_.Name) $($_.Count)" }) -join ', '
    $trim = @(Select-String -Path $log -Pattern 'warning IL\d+').Count
    "{0,-6} {1,10:N0} B  {2}  (trim/AOT warnings {3}; {4})" -f $variant, (Get-Item $exe).Length, $run, $trim, $byId
}
