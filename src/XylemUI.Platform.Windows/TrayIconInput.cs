using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// What a tray icon's version 4 callback does (design §6.0.3, "トレイ", "キー操作"): <c>NIN_SELECT</c> and <c>NIN_KEYSELECT</c>
/// call <c>Invoked</c> once for each choice, and <c>WM_CONTEXTMENU</c> opens the menu at the point it carries, saying whether the
/// keyboard opened it: the mouse's sends <c>WM_RBUTTONUP</c> just before, as Chromium reads it (<c>status_tray_win.cc</c>, the
/// cases <c>WM_RBUTTONUP</c> and <c>WM_CONTEXTMENU</c>). A choice that
/// Windows reports twice calls it once:
/// <list type="bullet">
/// <item>A double click sends <c>NIN_SELECT</c> for each release, with <c>WM_LBUTTONDBLCLK</c> between them; the second is not a
/// new choice. Qt reads it the same way (<c>qwindowssystemtrayicon.cpp</c> lines 378 to 388).</item>
/// <item>Enter sends <c>NIN_KEYSELECT</c> twice; Space sends it once. Microsoft Learn's <c>Shell_NotifyIconW</c> does not say
/// so; OpenJDK's note does, and it keeps the first of two that come in the same millisecond (<c>awt_TrayIcon.cpp</c> lines 418 to
/// 429). Here the second is the one that comes within the double-click time of the first with no other choice between
/// (decided, PR #1912 comment 8088159113).</item>
/// </list>
/// </summary>
internal sealed class TrayIconInput
{
    private bool _skipSelect;
    private ushort _keyIcon;
    private long? _keyTime;
    private ushort? _mouseMenu;

    /// <summary>Gets or sets what a choice of an icon calls, with the icon's ID.</summary>
    public Action<ushort>? Invoked { get; set; }

    /// <summary>
    /// Gets or sets what opens an icon's menu, with the icon's ID, the point in screen coordinates, and whether the keyboard opened
    /// it.
    /// </summary>
    public Action<ushort, int, int, bool>? OpenMenu { get; set; }

    /// <summary>Reads one callback.</summary>
    /// <param name="icon">The icon's ID.</param>
    /// <param name="trayEvent">The event, the low word of the callback's <c>lParam</c>.</param>
    /// <param name="x">The point's x in screen coordinates.</param>
    /// <param name="y">The point's y.</param>
    /// <param name="now">The time of the callback, in milliseconds.</param>
    /// <param name="doubleClickTime">The double-click time, in milliseconds (<c>GetDoubleClickTime</c>).</param>
    public void Receive(ushort icon, uint trayEvent, int x, int y, long now, uint doubleClickTime)
    {
        switch (trayEvent)
        {
            case WM.WM_LBUTTONDBLCLK:
                _skipSelect = true;
                _keyTime = null;
                break;
            case NIN_SELECT:
                _keyTime = null;
                if (_skipSelect)
                {
                    _skipSelect = false;
                }
                else
                {
                    Invoked?.Invoke(icon);
                }

                break;
            case NIN_KEYSELECT:
                _skipSelect = false;
                if (_keyTime is { } first && _keyIcon == icon && now - first <= doubleClickTime)
                {
                    _keyTime = null;
                }
                else
                {
                    (_keyIcon, _keyTime) = (icon, now);
                    Invoked?.Invoke(icon);
                }

                break;
            case WM.WM_RBUTTONUP:
                _mouseMenu = icon;
                break;
            case WM.WM_LBUTTONDOWN or WM.WM_RBUTTONDOWN:
                _mouseMenu = null;
                break;
            case WM.WM_CONTEXTMENU:
                bool keyboard = _mouseMenu != icon;
                (_skipSelect, _keyTime, _mouseMenu) = (false, null, null);
                OpenMenu?.Invoke(icon, x, y, keyboard);
                break;
            default:
                break;
        }
    }
}
