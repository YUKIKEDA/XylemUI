using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Reads whether Windows' group policy forbids showing a password field's text (design §13.1, "文字の入力の組", "見せるボタンのキーとポリシー"):
/// the <c>DWORD</c> <c>DisablePasswordReveal</c> under <c>SOFTWARE\Policies\Microsoft\Windows\CredUI</c>, read from
/// <c>HKEY_LOCAL_MACHINE</c> when that key opens, else from <c>HKEY_CURRENT_USER</c>, as WinUI's <c>PasswordBox</c> reads it
/// (microsoft-ui-xaml <c>3f2cbed9</c>, <c>dxaml/xcp/core/native/text/Controls/PasswordBox.cpp</c>, lines 584 to 611).
/// </summary>
internal static unsafe class Win32PasswordReveal
{
    /// <summary>
    /// Returns whether the policy forbids showing a password: a value other than 0. Neither key opening, or the key that opens having
    /// no such value, allows it, as in WinUI; a value that is there but cannot be read as a <c>DWORD</c> keeps
    /// <paramref name="before"/>.
    /// </summary>
    /// <param name="before">The value before the read.</param>
    /// <returns>Whether showing a password is forbidden.</returns>
    public static bool ReadDisabled(bool before)
    {
        bool disabled = before;
        return Read(HKEY.HKEY_LOCAL_MACHINE, ref disabled) || Read(HKEY.HKEY_CURRENT_USER, ref disabled) ? disabled : false;
    }

    // Opens the policy's key under a root: false when it does not open. Else the value: false when there is none, and unchanged when
    // it cannot be read.
    private static bool Read(HKEY root, ref bool disabled)
    {
        HKEY key;
        fixed (char* path = @"SOFTWARE\Policies\Microsoft\Windows\CredUI")
        {
            if (RegOpenKeyExW(root, path, 0, KEY.KEY_READ, &key) != TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS)
            {
                return false;
            }
        }

        try
        {
            uint value = 0;
            uint size = sizeof(uint);
            fixed (char* name = "DisablePasswordReveal")
            {
                int result = RegGetValueW(key, null, name, RRF.RRF_RT_REG_DWORD, null, &value, &size);
                if (result == TerraFX.Interop.Windows.ERROR.ERROR_SUCCESS)
                {
                    disabled = value != 0;
                }
                else if (result == TerraFX.Interop.Windows.ERROR.ERROR_FILE_NOT_FOUND)
                {
                    disabled = false;
                }
            }

            return true;
        }
        finally
        {
            _ = RegCloseKey(key);
        }
    }
}
