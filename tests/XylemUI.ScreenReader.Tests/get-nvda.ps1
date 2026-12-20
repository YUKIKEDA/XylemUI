# Makes the portable NVDA that the screen-reader tests run (Issue #1444), from the installer that nvda.lock pins. NVDA is GPL-2.0
# and is not in the repository: the installer is downloaded from download.nvaccess.org into vendor/.cache once, checked against the
# lock's SHA-256 and the NV Access Authenticode signature, and turned into a portable copy in vendor/.cache/nvda-<version>. A copy
# made before from the same lock is kept. build.ps1 runs this before the tests; a failed download or check throws, and the gate
# stops there: a gate that cannot run the speech checks does not pass (Issue #1444, "NVDA を落とせない時").
# Usage: pwsh -File tests/XylemUI.ScreenReader.Tests/get-nvda.ps1   (prints the portable copy's folder)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path

$lock = @{}
foreach ($line in Get-Content (Join-Path $PSScriptRoot "nvda.lock")) {
    if ($line -match '^\s*(#|$)') {
        continue
    }

    $key, $value = $line -split '\s+', 2
    $lock[$key] = $value.Trim()
}
foreach ($key in "version", "sha256", "url", "signer") {
    if (-not $lock[$key]) {
        throw "nvda.lock has no $key."
    }
}

$cache = Join-Path $root "vendor/.cache"
$portable = Join-Path $cache "nvda-$($lock.version)"
$marker = Join-Path $portable ".xylem-nvda"
if ((Test-Path $marker) -and (Get-Content $marker -Raw).Trim() -eq $lock.sha256) {
    $portable
    return
}

function Test-Installer([string] $path) {
    $hash = (Get-FileHash -Algorithm SHA256 $path).Hash.ToLowerInvariant()
    if ($hash -ne $lock.sha256) {
        throw "$path has SHA-256 $hash, not the $($lock.sha256) that nvda.lock pins."
    }

    $signature = Get-AuthenticodeSignature -LiteralPath $path
    if ($signature.Status -ne "Valid" -or $signature.SignerCertificate.Subject -ne $lock.signer) {
        throw "$path is not signed by NV Access: status $($signature.Status), signer '$($signature.SignerCertificate.Subject)'."
    }
}

New-Item -ItemType Directory -Force $cache | Out-Null
$installer = Join-Path $cache "nvda_$($lock.version).exe"
if (-not (Test-Path $installer)) {
    # download.nvaccess.org is a single host: three tries, then the error stops the gate.
    for ($try = 1; ; $try++) {
        try {
            Write-Host "    downloading $($lock.url) (try $try)"
            Invoke-WebRequest -Uri $lock.url -OutFile "$installer.part"
            break
        }
        catch {
            Remove-Item -Force "$installer.part" -ErrorAction SilentlyContinue
            if ($try -ge 3) {
                throw "NVDA could not be downloaded from $($lock.url): $($_.Exception.Message)"
            }

            Start-Sleep -Seconds (5 * $try)
        }
    }

    Test-Installer "$installer.part"
    Move-Item -Force "$installer.part" $installer
}

Test-Installer $installer

# The installer makes the portable copy and exits; it starts no screen reader and changes no system setting.
Remove-Item -Recurse -Force $portable -ErrorAction SilentlyContinue
$process = Start-Process -FilePath $installer -ArgumentList "--create-portable-silent", "--portable-path=$portable" -PassThru -Wait -WindowStyle Hidden
if ($process.ExitCode -ne 0 -or -not (Test-Path (Join-Path $portable "nvda.exe"))) {
    throw "The NVDA installer made no portable copy in $portable (exit code $($process.ExitCode))."
}

Set-Content -NoNewline -Path $marker -Value $lock.sha256
$portable
