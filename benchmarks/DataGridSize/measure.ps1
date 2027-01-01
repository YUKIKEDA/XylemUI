<#
.SYNOPSIS
Publishes DataGridSize in each variant with NativeAOT and reports the executable's size (row DG1a, design §13.1, "列の型ごとの既定の
編集の部品").

.DESCRIPTION
For each variant: deletes the project's bin and obj, publishes it for win-x64 in Release with ILC's map file, and reports the
executable's size and the warnings of the publish. The map is copied next to the executable, to split a size that grew by what added
it (aot rule).

.PARAMETER OutRoot
The folder the variants are published under, one folder each.

.PARAMETER Variants
The variants to publish; text and typed by default.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$OutRoot,
    [string[]]$Variants = @('text', 'typed')
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'DataGridSize.csproj'

foreach ($variant in $Variants) {
    foreach ($folder in 'bin', 'obj') {
        $path = Join-Path $PSScriptRoot $folder
        if (Test-Path $path) {
            Remove-Item -Recurse -Force $path
        }
    }

    $out = Join-Path $OutRoot $variant
    $log = dotnet publish $project -c Release -r win-x64 -o $out "-p:DataGridSizeVariant=$variant" -p:IlcGenerateMapFile=true 2>&1
    if ($LASTEXITCODE -ne 0) {
        $log | Select-Object -Last 30
        throw "The publish of $variant failed."
    }

    $warnings = @($log | Select-String -Pattern ': warning ' | ForEach-Object { $_.Line } | Sort-Object -Unique)
    $map = Get-ChildItem -Recurse -Path (Join-Path $PSScriptRoot 'obj') -Filter 'DataGridSize.map*' | Select-Object -First 1
    Copy-Item $map.FullName (Join-Path $out 'DataGridSize.map.xml')
    [pscustomobject]@{
        variant  = $variant
        bytes    = (Get-Item (Join-Path $out 'DataGridSize.exe')).Length
        warnings = $warnings.Count
    } | ConvertTo-Json -Compress
}
