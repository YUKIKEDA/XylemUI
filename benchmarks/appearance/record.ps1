# Row TH1 (6): the real-machine record. Starts the NativeAOT ThemeFollow sample, then every 250 ms reads the registry's
# AppsUseLightTheme, high contrast (SPI_GETHIGHCONTRAST), and the window's DWMWA_USE_IMMERSIVE_DARK_MODE (20); when one of them
# changes, and 1.5 s after (when the frame has settled), it saves a PNG of the window and writes a line of JSON.
# The owner switches light/dark and high contrast in Windows' settings meanwhile. Ends when the window closes or after -Seconds.
# Usage: pwsh -NoProfile -File benchmarks/appearance/record.ps1 -Exe <ThemeFollow.exe> -Out <dir> [-Seconds 300]
# The script is per-monitor DPI aware, so the window's rectangle and PrintWindow's picture are both in physical pixels. The
# record of 2026-11-28 (docs/benchmarks/th1-real-machine.md) was taken before that line was added, and its pictures of the
# second run are cut on the right.
param([Parameter(Mandatory)] [string] $Exe, [Parameter(Mandatory)] [string] $Out, [int] $Seconds = 300)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Th1Probe
{
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct HighContrast { public uint Size; public uint Flags; public IntPtr Scheme; }
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Rect value, int size);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfoW(uint action, uint param, ref HighContrast value, uint winIni);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 is (HANDLE)-4.
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect value);
    // PW_RENDERFULLCONTENT (2): the window's own content, also when another window covers it (DirectComposition included).
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    public static int DarkTitleBar(IntPtr hwnd) { int value; return DwmGetWindowAttribute(hwnd, 20, out value, 4) == 0 ? value : -1; }
    // DWMWA_EXTENDED_FRAME_BOUNDS (9): the window's rectangle on the screen without the invisible resize borders.
    public static Rect Bounds(IntPtr hwnd) { Rect value; DwmGetWindowAttribute(hwnd, 9, out value, 16); return value; }
    public static bool HighContrastOn()
    {
        var value = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>() };
        return SystemParametersInfoW(0x42, value.Size, ref value, 0) && (value.Flags & 1) != 0;
    }
}
'@

[Th1Probe]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null

function Read-AppsLight {
    $value = Get-ItemPropertyValue -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name AppsUseLightTheme -ErrorAction SilentlyContinue
    if ($null -eq $value) { return 1 } else { return [int]$value }
}

# The window's own pixels through PrintWindow, so a window over it (Settings, the contrast theme's "please wait") is not taken.
function Save-Window([IntPtr] $hwnd, [string] $path) {
    $r = New-Object Th1Probe+Rect
    [Th1Probe]::GetWindowRect($hwnd, [ref] $r) | Out-Null
    $width = $r.Right - $r.Left
    $height = $r.Bottom - $r.Top
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $dc = $graphics.GetHdc()
    [Th1Probe]::PrintWindow($hwnd, $dc, 2) | Out-Null
    $graphics.ReleaseHdc($dc)
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
}

$process = Start-Process -FilePath $Exe -PassThru
$deadline = (Get-Date).AddSeconds(10)
while ($process.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100; $process.Refresh() }
$hwnd = $process.MainWindowHandle
if ($hwnd -eq 0) { throw 'The window did not show within 10 s.' }
$log = Join-Path $Out 'record.jsonl'
$started = Get-Date
$last = $null
$pending = $null
$shot = 0
$end = $started.AddSeconds($Seconds)
while ((Get-Date) -lt $end -and [Th1Probe]::IsWindow($hwnd)) {
    $state = [ordered]@{ apps_light = (Read-AppsLight); high_contrast = [Th1Probe]::HighContrastOn(); dark_title_bar = [Th1Probe]::DarkTitleBar($hwnd) }
    $key = ($state.Values -join ',')
    $now = Get-Date
    if ($key -ne $last -or ($pending -and $now -ge $pending)) {
        $settled = $key -eq $last
        $shot++
        $png = Join-Path $Out ('{0:D3}.png' -f $shot)
        Start-Sleep -Milliseconds 100
        Save-Window $hwnd $png
        $line = [ordered]@{ ms = [int]($now - $started).TotalMilliseconds; settled = $settled; png = (Split-Path $png -Leaf) }
        foreach ($entry in $state.GetEnumerator()) { $line[$entry.Key] = $entry.Value }
        Add-Content -Path $log -Value (ConvertTo-Json $line -Compress) -Encoding utf8
        Write-Host (ConvertTo-Json $line -Compress)
        $pending = if ($settled) { $null } else { $now.AddMilliseconds(1500) }
        $last = $key
    }
    Start-Sleep -Milliseconds 250
}
if (-not $process.HasExited) { $process.CloseMainWindow() | Out-Null }
