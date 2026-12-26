using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// A tray icon's menu as a Win32 menu (design §6.0.3, "トレイ", "メニュー"; §13.1, "アプリのメニューのデータ"): made again from the
/// app's entries at each <c>WM_CONTEXTMENU</c>, shown with <c>TrackPopupMenuEx</c>, and destroyed when it closes. An entry with an
/// action is enabled when the app's handlers would take the action at that moment (<c>CanDispatch</c>); an entry without one and a
/// submenu carry <c>Enabled</c>. Checks, separators, and submenus are the menu's own marks; no keys are shown, since the tray's
/// menu does not take them. The titles' access keys become Win32's <c>&amp;</c> (<see cref="AccessKeyMark.ToWin32"/>).
/// </summary>
internal sealed unsafe class Win32TrayMenu : IDisposable
{
    private readonly List<AppMenuItem> _choices = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32TrayMenu"/> class: makes the menu from the entries, reading each title, check,
    /// and whether it can be chosen now, and each enabled submenu's entries.
    /// </summary>
    /// <param name="items">The menu's entries.</param>
    /// <param name="canDispatch">Whether the app's handlers would take an action now.</param>
    /// <exception cref="InvalidOperationException">Windows could not make a menu or add an entry.</exception>
    public Win32TrayMenu(IReadOnlyList<AppMenuItem> items, Func<IAction, bool> canDispatch)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(canDispatch);
        Menu = Create();
        try
        {
            Fill(Menu, items, canDispatch);
        }
        catch
        {
            _ = DestroyMenu(Menu);
            throw;
        }
    }

    /// <summary>Gets the menu; destroying it destroys its submenus.</summary>
    public HMENU Menu { get; private set; }

    /// <summary>
    /// Gets or sets what shows a menu and returns the entry chosen (<c>TrackPopupMenuEx</c> with <c>TPM_RETURNCMD</c>), for the
    /// tests, which cannot leave the menu's modal loop: the menu, the flags, the point in screen coordinates, and the window.
    /// </summary>
    internal static delegate* managed<HMENU, uint, int, int, HWND, int> Tracker { get; set; } = &Track;

    /// <summary>
    /// Makes the menu, shows it, destroys it, and does what was chosen (design §6.0.3, "メニュー", "キー操作"): an action is sent
    /// after the menu closed, a command runs its callback, and a menu the keyboard opened and closed without a choice gives the
    /// focus back to the notification area (<c>NIM_SETFOCUS</c>).
    /// </summary>
    /// <param name="window">The host's hidden top-level window.</param>
    /// <param name="scope">The scope the entries are read in (<see cref="Make"/>).</param>
    /// <param name="items">The menu's entries.</param>
    /// <param name="canDispatch">Whether the app's handlers would take an action now.</param>
    /// <param name="dispatch">Sends an action to the app's handlers.</param>
    /// <param name="x">The point's x in screen coordinates.</param>
    /// <param name="y">The point's y.</param>
    /// <param name="keyboard">Whether the keyboard opened the menu.</param>
    /// <param name="returnFocus">Gives the focus back to the notification area.</param>
    [UiThreadOnly]
    public static void Open(
        HWND window,
        ScopeHandle scope,
        IReadOnlyList<AppMenuItem> items,
        Func<IAction, bool> canDispatch,
        Action<IAction> dispatch,
        int x,
        int y,
        bool keyboard,
        Action returnFocus
    )
    {
        AppMenuItem? chosen;
        using (Win32TrayMenu? menu = Make(scope, items, canDispatch))
        {
            // The app's scope ended (the app is closing): no menu opens.
            if (menu is null)
            {
                return;
            }

            chosen = menu.Chosen(Show(window, menu.Menu, x, y));
        }

        Act(chosen, keyboard, dispatch, returnFocus);
    }

    /// <summary>
    /// Makes the menu with <paramref name="scope"/> as the current scope (design §13, "題名と言語"): a title that reads the app's
    /// dictionaries finds them through the current scope, and <c>WM_CONTEXTMENU</c> comes from outside every scope.
    /// </summary>
    /// <param name="scope">A scope that sees the app's dictionaries, as the app's root scope does.</param>
    /// <param name="items">The menu's entries.</param>
    /// <param name="canDispatch">Whether the app's handlers would take an action now.</param>
    /// <returns>The menu; null when <paramref name="scope"/> has been disposed.</returns>
    /// <exception cref="InvalidOperationException">Windows could not make a menu or add an entry.</exception>
    [UiThreadOnly]
    public static Win32TrayMenu? Make(ScopeHandle scope, IReadOnlyList<AppMenuItem> items, Func<IAction, bool> canDispatch)
    {
        Win32TrayMenu? menu = null;
        _ = Scope.Run(scope, () => menu = new Win32TrayMenu(items, canDispatch));
        return menu;
    }

    /// <summary>Does what <see cref="Open"/> does once the menu has closed.</summary>
    /// <param name="chosen">The entry chosen; null for none.</param>
    /// <param name="keyboard">Whether the keyboard opened the menu.</param>
    /// <param name="dispatch">Sends an action to the app's handlers.</param>
    /// <param name="returnFocus">Gives the focus back to the notification area.</param>
    public static void Act(AppMenuItem? chosen, bool keyboard, Action<IAction> dispatch, Action returnFocus)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        ArgumentNullException.ThrowIfNull(returnFocus);
        switch (chosen)
        {
            case AppMenuAction entry:
                dispatch(entry.Action);
                break;
            case AppMenuCommand entry:
                entry.OnSelect?.Invoke();
                break;
            case null when keyboard:
                returnFocus();
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// Shows a menu at a point of the screen and returns the ID of the entry chosen, 0 for none. The window is put in front first
    /// and a <c>WM_NULL</c> is posted to it after, so that a click outside the menu closes it and the next menu does not close at
    /// once (Microsoft Learn, <c>TrackPopupMenu</c>, Remarks). The menu opens to the side Windows' setting says
    /// (<c>SM_MENUDROPALIGNMENT</c>). The menu's wait is outside every run of the developer tools (design §12.6), as the system
    /// menu's is: the user may keep it open for seconds, and what it sends after it closes runs in the run of the callback again.
    /// </summary>
    /// <param name="window">The window that owns the menu: the host's hidden top-level window.</param>
    /// <param name="menu">The menu.</param>
    /// <param name="x">The point's x in screen coordinates.</param>
    /// <param name="y">The point's y.</param>
    /// <returns>The chosen entry's ID, or 0.</returns>
    public static uint Show(HWND window, HMENU menu, int x, int y)
    {
        _ = SetForegroundWindow(window);
        int side = GetSystemMetrics(SM.SM_MENUDROPALIGNMENT) != 0 ? TPM.TPM_RIGHTALIGN : TPM.TPM_LEFTALIGN;
        WorkKind waiting = UiWork.Pause();
        int chosen = Tracker(menu, (uint)(side | TPM.TPM_RIGHTBUTTON | TPM.TPM_RETURNCMD | TPM.TPM_NONOTIFY), x, y, window);
        UiWork.Resume(waiting);
        _ = PostMessageW(window, WM.WM_NULL, 0, 0);
        return (uint)chosen;
    }

    /// <summary>Returns the entry of an ID the menu returned; null for 0 and for an ID it does not have.</summary>
    /// <param name="id">The ID.</param>
    /// <returns>The entry.</returns>
    public AppMenuItem? Chosen(uint id) => id >= 1 && id <= (uint)_choices.Count ? _choices[(int)id - 1] : null;

    /// <summary>Destroys the menu and its submenus. A second call does nothing.</summary>
    public void Dispose()
    {
        if (Menu != HMENU.NULL)
        {
            _ = DestroyMenu(Menu);
            Menu = HMENU.NULL;
        }
    }

    private static int Track(HMENU menu, uint flags, int x, int y, HWND window) => TrackPopupMenuEx(menu, flags, x, y, window, null);

    private static HMENU Create()
    {
        HMENU menu = CreatePopupMenu();
        return menu != HMENU.NULL ? menu : throw new InvalidOperationException("CreatePopupMenu failed for a tray menu.");
    }

    private static uint Marks(bool enabled, IReadOnlySignal<bool>? check) =>
        (uint)(MF.MF_STRING | (enabled ? 0 : MF.MF_GRAYED) | (check is not null && check.Get() ? MF.MF_CHECKED : 0));

    private static void Append(HMENU menu, uint flags, nuint id, string? text)
    {
        fixed (char* chars = text)
        {
            if (AppendMenuW(menu, flags, id, chars) == BOOL.FALSE)
            {
                throw new InvalidOperationException("AppendMenuW failed for a tray menu.");
            }
        }
    }

    private void Fill(HMENU menu, IReadOnlyList<AppMenuItem> items, Func<IAction, bool> canDispatch)
    {
        foreach (AppMenuItem item in items)
        {
            switch (item)
            {
                case AppMenuSeparator:
                    Append(menu, (uint)MF.MF_SEPARATOR, 0, null);
                    break;
                case AppMenuAction entry:
                    Append(menu, Marks(canDispatch(entry.Action), entry.Checked), Choice(entry), AccessKeyMark.ToWin32(entry.MarkedTitle()));
                    break;
                case AppMenuCommand entry:
                    Append(menu, Marks(entry.CanChoose, entry.Checked), Choice(entry), AccessKeyMark.ToWin32(entry.Title()));
                    break;
                case AppSubmenu entry:
                    // The submenu is added before it is filled, so that the menu destroys it with itself if a later entry fails.
                    HMENU submenu = Create();
                    try
                    {
                        Append(
                            menu,
                            (uint)(MF.MF_POPUP | (entry.Enabled ? 0 : MF.MF_GRAYED)),
                            (nuint)submenu.Value,
                            AccessKeyMark.ToWin32(entry.Title())
                        );
                    }
                    catch
                    {
                        _ = DestroyMenu(submenu);
                        throw;
                    }

                    // A submenu that cannot open does not read its entries.
                    if (entry.Enabled)
                    {
                        Fill(submenu, entry.Items(), canDispatch);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private nuint Choice(AppMenuItem entry)
    {
        _choices.Add(entry);
        return (nuint)_choices.Count;
    }
}
