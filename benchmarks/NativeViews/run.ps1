# Spike NV0: runs the five parts one after another, each in its own process and window, each closing by itself.
#
#   pwsh -File run.ps1 --until 20 [--loader <WebView2Loader.dll>] [--parts flip,overlay,webview,keys,uia]
#
# --until is the seconds of each part (default 20). Without --loader only flip and overlay run (they need no WebView2).
# Length: 5 x --until plus about 5 s of WebView2 start for each of webview, keys and uia: about 115 s at --until 20.
# A part that hangs is ended by its own watchdog 45 s past --until, so the longest run is 5 x (--until + 45) s.
# Part keys sends keys with SendInput only while its own window is the foreground window; it opens and closes the IME
# with the Kanji key. Nothing else on the screen is touched. The lines go to the console and to .dev/logs/nv0-*.log.
$ErrorActionPreference = 'Stop'
$until = '20'
$loader = $null
$parts = @('flip', 'overlay', 'webview', 'keys', 'uia')
for ($i = 0; $i -lt $args.Count; $i++) {
    switch ($args[$i]) {
        '--until' { $until = $args[++$i] }
        '--loader' { $loader = (Resolve-Path $args[++$i]).Path }
        '--parts' { $parts = $args[++$i] -split ',' }
        default { throw "Unknown argument: $($args[$i])" }
    }
}

$exe = Join-Path $PSScriptRoot 'bin/Release/net10.0/NativeViews.exe'
if (-not (Test-Path $exe)) { throw "Build first: $exe is missing." }
$dump = Join-Path $PSScriptRoot 'uia-dump.ps1'
$logs = Join-Path $PSScriptRoot '../../.dev/logs'
New-Item -ItemType Directory -Force $logs | Out-Null
$log = Join-Path $logs ('nv0-{0}.log' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

$started = Get-Date
foreach ($part in $parts) {
    $arguments = @($part, '--until', $until)
    if ($part -in @('webview', 'keys', 'uia')) {
        if ($null -eq $loader) {
            "part_skipped part=$part reason=no_loader" | Tee-Object -FilePath $log -Append
            continue
        }
        $arguments += @('--loader', $loader)
    }
    if ($part -eq 'uia') { $arguments += @('--dump', $dump) }
    & $exe @arguments 2>&1 | Tee-Object -FilePath $log -Append
    "part_exit part=$part code=$LASTEXITCODE" | Tee-Object -FilePath $log -Append
}
"run_end seconds={0:0} log={1}" -f ((Get-Date) - $started).TotalSeconds, $log | Tee-Object -FilePath $log -Append
