<#
.SYNOPSIS
Publishes MessagesRegistration in each variant with NativeAOT and reports what of the fixtures' locales the binary keeps (row LC3,
docs/benchmarks/lc3-registration-size.md).

.DESCRIPTION
For each variant: deletes the project's bin and obj, publishes it for win-x64 in Release with ILC's map file, and reports the
executable's size, the warnings of the publish, the classes of LibraryStrings the map holds, the texts of the fixtures the executable
holds in UTF-16, and what the executable writes. The map is copied next to the executable.

.PARAMETER OutRoot
The folder the variants are published under, one folder each.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$OutRoot
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'MessagesRegistration.csproj'
$classes = 'LibraryStringsEn', 'LibraryStringsJa', 'LibraryStringsFr', 'LibraryStringsDe', 'LibraryStringsZh', 'LibraryStringsZhTW', 'LibraryStringsEnGB'
$texts = 'ライブラリ', 'Bibliothèque', 'Bibliothek', '函数库', '函式庫', 'Library (UK)', 'menuHint'

foreach ($variant in 'declared', 'no-translations', 'untranslated', 'all') {
    foreach ($folder in 'bin', 'obj') {
        $path = Join-Path $PSScriptRoot $folder
        if (Test-Path $path) {
            Remove-Item -Recurse -Force $path
        }
    }

    $out = Join-Path $OutRoot $variant
    $log = dotnet publish $project -c Release -r win-x64 -o $out "-p:MessagesRegistrationVariant=$variant" -p:IlcGenerateMapFile=true 2>&1
    if ($LASTEXITCODE -ne 0) {
        $log | Select-Object -Last 30
        throw "The publish of $variant failed."
    }

    $warnings = @($log | Select-String -Pattern ': warning ' | ForEach-Object { $_.Line } | Sort-Object -Unique)
    $exe = Join-Path $out 'MessagesRegistration.exe'
    $map = Get-ChildItem -Recurse -Path (Join-Path $PSScriptRoot 'obj') -Filter 'MessagesRegistration.map*' | Select-Object -First 1
    $mapText = Get-Content -Raw $map.FullName
    Copy-Item $map.FullName (Join-Path $out 'MessagesRegistration.map.xml')
    $bytes = [System.IO.File]::ReadAllBytes($exe)
    $binary = [System.Text.Encoding]::Unicode.GetString($bytes) + [System.Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)
    [pscustomobject]@{
        variant  = $variant
        bytes    = (Get-Item $exe).Length
        warnings = $warnings.Count
        # ILC names a type by its assembly and its full name: XylemUI_Fixtures_Messages_XylemUI_Fixtures_LibraryStringsJa.
        classes  = @($classes | Where-Object { $mapText -match ('_XylemUI_Fixtures_' + $_ + '(?![A-Za-z0-9])') })
        texts    = @($texts | Where-Object { $binary.Contains($_) })
        output   = (& $exe) -join ' | '
    } | ConvertTo-Json -Compress
}
