<#
.SYNOPSIS
Publishes EmojiPickerSize in each variant with NativeAOT and reports which names of the emoji the binary keeps (row B8,
docs/benchmarks/b8-emoji-size.md).

.DESCRIPTION
For each variant: deletes the project's bin and obj, publishes it for win-x64 in Release with ILC's map file, and reports the
executable's size, the warnings of the publish, and the classes of EmojiNames and whether EmojiTable is in the map. The map is copied
next to the executable.

.PARAMETER OutRoot
The folder the variants are published under, one folder each.

.PARAMETER Variants
The variants to publish; all six by default.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$OutRoot,
    [string[]]$Variants = @('none', 'none-all', 'en', 'ja', 'ten', 'all')
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'EmojiPickerSize.csproj'

foreach ($variant in $Variants) {
    foreach ($folder in 'bin', 'obj') {
        $path = Join-Path $PSScriptRoot $folder
        if (Test-Path $path) {
            Remove-Item -Recurse -Force $path
        }
    }

    $out = Join-Path $OutRoot $variant
    $log = dotnet publish $project -c Release -r win-x64 -o $out "-p:EmojiPickerSizeVariant=$variant" -p:IlcGenerateMapFile=true 2>&1
    if ($LASTEXITCODE -ne 0) {
        $log | Select-Object -Last 30
        throw "The publish of $variant failed."
    }

    $warnings = @($log | Select-String -Pattern ': warning ' | ForEach-Object { $_.Line } | Sort-Object -Unique)
    $map = Get-ChildItem -Recurse -Path (Join-Path $PSScriptRoot 'obj') -Filter 'EmojiPickerSize.map*' | Select-Object -First 1
    $mapText = Get-Content -Raw $map.FullName
    Copy-Item $map.FullName (Join-Path $out 'EmojiPickerSize.map.xml')
    # ILC names a type by its assembly and its full name: XylemUI_Primitives_Translations_XylemUI_Primitives_EmojiNamesJa.
    $names = @([regex]::Matches($mapText, '_XylemUI_Primitives_EmojiNames([A-Z][A-Za-z0-9]*?)(?=__|[^A-Za-z0-9_]|$)') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    [pscustomobject]@{
        variant  = $variant
        bytes    = (Get-Item (Join-Path $out 'EmojiPickerSize.exe')).Length
        warnings = $warnings.Count
        names    = $names.Count
        table    = $mapText.Contains('_XylemUI_Primitives_EmojiTable')
        list     = ($names -join ',')
    } | ConvertTo-Json -Compress
}
