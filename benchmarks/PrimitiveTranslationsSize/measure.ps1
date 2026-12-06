<#
.SYNOPSIS
Publishes PrimitiveTranslationsSize in each variant with NativeAOT and reports what of the primitives' translations the binary keeps
(row LC4, docs/benchmarks/lc4-translations-size.md).

.DESCRIPTION
For each variant: deletes the project's bin and obj, publishes it for win-x64 in Release with ILC's map file, and reports the
executable's size, the warnings of the publish, the locales' classes of PrimitiveStrings the map holds, which of a few translations
the executable holds in UTF-16, and what the executable writes. The map is copied next to the executable.

.PARAMETER OutRoot
The folder the variants are published under, one folder each.

.PARAMETER Variants
The variants to publish; all five by default.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$OutRoot,
    [string[]]$Variants = @('none', 'en', 'ja', 'all', 'hours')
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'PrimitiveTranslationsSize.csproj'
# ja's from Flutter and by hand, de's and zh-TW's from Flutter.
$texts = 'テンキー 1', 'アプリケーション', 'Umschalttaste', '數字鍵盤 1'

foreach ($variant in $Variants) {
    foreach ($folder in 'bin', 'obj') {
        $path = Join-Path $PSScriptRoot $folder
        if (Test-Path $path) {
            Remove-Item -Recurse -Force $path
        }
    }

    $out = Join-Path $OutRoot $variant
    $log = dotnet publish $project -c Release -r win-x64 -o $out "-p:PrimitiveTranslationsSizeVariant=$variant" -p:IlcGenerateMapFile=true 2>&1
    if ($LASTEXITCODE -ne 0) {
        $log | Select-Object -Last 30
        throw "The publish of $variant failed."
    }

    $warnings = @($log | Select-String -Pattern ': warning ' | ForEach-Object { $_.Line } | Sort-Object -Unique)
    $exe = Join-Path $out 'PrimitiveTranslationsSize.exe'
    $map = Get-ChildItem -Recurse -Path (Join-Path $PSScriptRoot 'obj') -Filter 'PrimitiveTranslationsSize.map*' | Select-Object -First 1
    $mapText = Get-Content -Raw $map.FullName
    Copy-Item $map.FullName (Join-Path $out 'PrimitiveTranslationsSize.map.xml')
    $bytes = [System.IO.File]::ReadAllBytes($exe)
    $binary = [System.Text.Encoding]::Unicode.GetString($bytes) + [System.Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)
    # ILC names a type by its assembly and its full name: XylemUI_Primitives_Translations_XylemUI_Primitives_PrimitiveStringsJa.
    $classes = @([regex]::Matches($mapText, '_XylemUI_Primitives_PrimitiveStrings([A-Z][A-Za-z0-9]*?)(?=__|[^A-Za-z0-9_]|$)') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    [pscustomobject]@{
        variant  = $variant
        bytes    = (Get-Item $exe).Length
        warnings = $warnings.Count
        classes  = $classes.Count
        list     = ($classes -join ',')
        texts    = @($texts | Where-Object { $binary.Contains($_) })
        output   = (& $exe) -join ' | '
    } | ConvertTo-Json -Compress
}
