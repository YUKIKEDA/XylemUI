using TerraFX.Interop.WinRT;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Reads whether Windows hides the scroll bars (design §13.1, "The scroll group", row B10): <c>UISettings</c>'
/// <c>IUISettings5::get_AutoHideScrollBars</c>, false while "Always show scrollbars" is on in Windows' accessibility settings. WinUI's
/// <c>ScrollView</c> reads the same (microsoft-ui-xaml <c>3f2cbed9</c>, <c>controls/dev/ScrollView/ScrollViewLightup.cpp</c>, lines
/// 96 to 99), and so does zed (v1.25.3, <c>crates/gpui_windows/src/platform.rs</c>, lines 1650 to 1653).
/// </summary>
internal static unsafe class Win32ScrollBars
{
    /// <summary>
    /// Returns whether Windows hides the scroll bars; <paramref name="before"/> when <c>UISettings</c> cannot be made, has no
    /// <c>IUISettings5</c> (a Windows before 10 version 1903), or the call fails.
    /// </summary>
    /// <param name="before">The value before the read.</param>
    /// <returns>Whether the scroll bars hide.</returns>
    public static bool ReadAutoHide(bool before)
    {
        IUISettings5* settings = Win32UISettings.Query<IUISettings5>();
        if (settings is null)
        {
            return before;
        }

        byte value;
        int result = settings->get_AutoHideScrollBars(&value);
        _ = settings->Release();
        return result < 0 ? before : value != 0;
    }
}
