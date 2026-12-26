<#
.SYNOPSIS
Builds SheenBidi 3.1.0 and ICU 79.1's ubidi for the measurement, and publishes each variant of BidiEngines with NativeAOT.
.DESCRIPTION
Sources holds the unpacked sources: src-sheen/SheenBidi-3.1.0 and src-icu/icu. Nothing is downloaded. The libraries are compiled as
vendor/build.ps1 compiles the product's (static CRT, /O2 /Gy), with malloc counted. ICU's common library is compiled whole: ubidi.cpp
uses UnicodeString, which leads to most of it, and the linker takes only what an executable reaches.
Libraries already in Out/native are kept.
#>
param(
    [Parameter(Mandatory)] [string]$Sources,
    [Parameter(Mandatory)] [string]$Out,
    [string[]]$Variants = @('all', 'none', 'own', 'sheen', 'icu')
)
$ErrorActionPreference = 'Stop'
$native = New-Item -ItemType Directory -Force (Join-Path $Out 'native')
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vcvars = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'VC/Auxiliary/Build/vcvars64.bat'
$env:PATH = "$(Split-Path $vswhere);$env:PATH"
$sheen = Join-Path $Sources 'src-sheen/SheenBidi-3.1.0'
$icu = Join-Path $Sources 'src-icu/icu/source/common'
$flags = '/nologo /c /O2 /Gy /MT /DNDEBUG /w'
$count = '/Dmalloc=counted_malloc /Dcalloc=counted_calloc /Drealloc=counted_realloc /Dfree=counted_free'
$defines = '/DU_COMMON_IMPLEMENTATION /DU_STATIC_IMPLEMENTATION /DU_DISABLE_RENAMING=1 /std:c++17'
New-Item -ItemType Directory -Force (Join-Path $native 'icu') | Out-Null
$commands = @(
    "cl $flags `"$PSScriptRoot/counted.c`" /Focounted.obj",
    "cl $flags $count /DSB_CONFIG_UNITY /I`"$sheen/Headers`" /I`"$sheen/Source`" `"$sheen/Source/SheenBidi.c`" /Fosheen.obj",
    "cl $flags $count $defines /MP4 /utf-8 /I`"$icu`" `"$icu/*.cpp`" `"$icu/../stubdata/stubdata.cpp`" /Foicu\",
    'lib /nologo /out:sheenbidi.lib sheen.obj counted.obj',
    'lib /nologo /out:icubidi.lib icu\*.obj counted.obj'
)
Push-Location $native
if (-not (Test-Path 'icubidi.lib')) {
    try { foreach ($command in $commands) { cmd /c "call `"$vcvars`" >nul && $command"; if ($LASTEXITCODE) { throw "failed: $command" } } } catch { Pop-Location; throw }
}
Pop-Location
foreach ($variant in $Variants) {
    dotnet publish $PSScriptRoot -c Release -r win-x64 -p:Variant=$variant "-p:BidiNative=$native" -o (Join-Path $Out $variant) -nodeReuse:false -v:q --nologo
    if ($LASTEXITCODE) { throw "publish $variant failed" }
    '{0}: {1:N0} bytes' -f $variant, (Get-Item (Join-Path $Out "$variant/BidiEngines.exe")).Length
}
