<#
.SYNOPSIS
Runs the page variant of WebViewSpike on a PC with a screen and prints what it saw (row WV1, design §5.0.6).

.DESCRIPTION
Starts WebViewSpike.exe with --report, which opens one window of 800 x 600 for a few seconds, shows a WebView2 page under a line of
XylemUI's text through the seam of row NV1, writes its report, and closes. Nothing is clicked or typed. The report has the runtime, the
times to the environment, the controller, and the page, the page's message and its title through a script, and two pixels of the
screen: page_shown is yes when the page's pixel is its gray (#404040) and the line's is not. The window must not be covered.

With -Mode, the page variant puts a green swap chain of the spike's own in the layer instead of the page (WebPage.cs): control-frame
inside the frame, control-late a second after it, which the window's site commits when the spike tells it (Issue #2436).
control_shown is yes when the page's pixel is that green.

.PARAMETER Exe
The published WebViewSpike.exe of the page variant (measure.ps1 publishes it under OutRoot/page).

.PARAMETER Mode
page (the default), control-frame, or control-late; with the part variant's exe (measure.ps1 publishes it under OutRoot/part), the
mode is not read, and the report has the controller's states and page_shown; with pointer, the part variant's exe gives the page
the OS's mouse, wheel, touch, and pen input and writes what the page saw of each (PointerCheck.cs). That run moves the mouse, clicks,
and presses Escape on the screen. With keys, it gives the page Tab, letters, and the IME, then Edge the IME, and writes where the
focus went and where the IME's windows are (KeysCheck.cs); that run presses keys on the screen and opens Edge.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Exe,

    [ValidateSet('page', 'control-frame', 'control-late', 'pointer', 'keys')]
    [string]$Mode = 'page'
)

$ErrorActionPreference = 'Stop'
$report = Join-Path ([System.IO.Path]::GetTempPath()) "webviewspike-$PID.txt"
if (Test-Path $report) { Remove-Item $report }
$arguments = @('--report', "`"$report`"", '--mode', $Mode)
if ($Mode -eq 'pointer') { $arguments += '--pointer' }
if ($Mode -eq 'keys') { $arguments += '--keys' }
$process = Start-Process -FilePath $Exe -ArgumentList $arguments -PassThru
if (-not $process.WaitForExit(120000)) {
    $process.Kill()
    throw 'WebViewSpike did not close in 120 s.'
}

if (-not (Test-Path $report)) { throw "WebViewSpike exited with $($process.ExitCode) and wrote no report." }
Get-Content $report
"exit $($process.ExitCode)"
Remove-Item $report
