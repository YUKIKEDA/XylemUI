# Puts ja-JP first among the user's languages on a CI runner, so that the samples NVDA reads choose their Japanese words, as on the
# Japanese system the checklists were written on (Issue #1444). It changes the user's settings: run it on a runner only, never
# on a person's machine. It fails unless a new process then reads ja-JP first from GetUserPreferredUILanguages, which is what a
# window resolves its locale from (Win32UiLanguage).

$ErrorActionPreference = "Stop"

function Get-PreferredLanguages {
    # A new process, as a sample is one.
    $script = @'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Mui {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetUserPreferredUILanguages(uint flags, out uint count, char[] buffer, ref uint length);
    public static string Read() {
        uint count, length = 0;
        GetUserPreferredUILanguages(8, out count, null, ref length);
        var buffer = new char[length];
        GetUserPreferredUILanguages(8, out count, buffer, ref length);
        return new string(buffer).TrimEnd('\0').Replace('\0', ',');
    }
}
"@
[Mui]::Read()
'@
    return (pwsh -NoProfile -Command $script)
}

Write-Host "Before: $(Get-PreferredLanguages)"

# GetUserPreferredUILanguages lists only the UI languages that are installed, and the runner has English alone: on 2026-12-19 the
# list stayed en-US after both changes below. The language pack comes from Windows Update.
if (-not (Get-InstalledLanguage -Language ja-JP -ErrorAction SilentlyContinue)) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    Install-Language -Language ja-JP -ExcludeFeatures | Out-Null
    Write-Host "Install-Language ja-JP: $([int]$watch.Elapsed.TotalSeconds) s"
}

$list = New-WinUserLanguageList ja-JP
$list.Add("en-US")
Set-WinUserLanguageList -LanguageList $list -Force
Write-Host "After Set-WinUserLanguageList: $(Get-PreferredLanguages)"

$read = Get-PreferredLanguages
if (-not $read.StartsWith("ja")) {
    Set-ItemProperty -Path "HKCU:\Control Panel\Desktop" -Name PreferredUILanguages -Type MultiString -Value @("ja-JP")
    $read = Get-PreferredLanguages
    Write-Host "After PreferredUILanguages: $read"
}

if (-not $read.StartsWith("ja")) {
    throw "GetUserPreferredUILanguages gives '$read', not ja-JP first."
}
