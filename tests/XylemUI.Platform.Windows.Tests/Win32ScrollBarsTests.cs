using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// Whether Windows hides the scroll bars (row B10, design §13.1, "The scroll group"): UISettings' AutoHideScrollBars, which "Always
// show scrollbars" in Windows' accessibility settings turns off. No test changes a setting of Windows.
[Collection(UiThreadGroup.Name)]
public sealed class Win32ScrollBarsTests(UiThreadFixture ui)
{
    /// <summary>
    /// Reading gives the machine's setting whatever the value before, the same as the value WinUI falls back to when it cannot ask
    /// UISettings.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The machine's setting, read here apart from the host as WinUI's fallback reads it: the DWORD <c>DynamicScrollbars</c> of
    ///   <c>HKEY_CURRENT_USER\Control Panel\Accessibility</c> with <c>RegGetValueW</c>, true when it is missing
    ///   (microsoft-ui-xaml <c>3f2cbed9</c>, <c>controls/dev/ScrollView/ScrollViewLightup.cpp</c>, lines 29 to 40).
    ///
    /// Steps:
    /// - Read with the value before false, then with true.
    ///
    /// Expected:
    /// - Both readings give the registry's value.
    /// </remarks>
    [Fact]
    public void ReadAutoHide_EitherValueBefore_GivesTheMachinesSetting() =>
        ui.Invoke(() =>
        {
            bool expected = DynamicScrollbars();

            bool fromFalse = Win32ScrollBars.ReadAutoHide(false);
            bool fromTrue = Win32ScrollBars.ReadAutoHide(true);

            Assert.Equal(expected, fromFalse);
            Assert.Equal(expected, fromTrue);
        });

    // Whether Windows hides the scroll bars as the registry keeps it for the current user: 0 while "Always show scrollbars" is on,
    // and hiding when the value is missing.
    private static unsafe bool DynamicScrollbars()
    {
        uint value = 0;
        uint size = sizeof(uint);
        int result;
        fixed (
            char* key = @"Control Panel\Accessibility",
                name = "DynamicScrollbars"
        )
        {
            result = RegGetValueW(HKEY.HKEY_CURRENT_USER, key, name, RRF.RRF_RT_REG_DWORD, null, &value, &size);
        }

        // ERROR_FILE_NOT_FOUND and ERROR_SUCCESS (winerror.h); TerraFX's ERROR type and Windows.ERROR are ambiguous here.
        const int fileNotFound = 2;
        const int success = 0;
        if (result == fileNotFound)
        {
            return true;
        }

        Assert.Equal(success, result);
        return value != 0;
    }
}
