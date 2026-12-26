using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The tray icon's menu as a Win32 menu (row D6, design §6.0.3, "メニュー"; §13.1, "アプリのメニューのデータ"): the entries' marks,
// titles, and IDs, what a choice does once the menu has closed, and the menu's wait outside the developer tools' runs. The menu
// is made and read, never shown.
[Collection(UiThreadGroup.Name)]
public sealed class Win32TrayMenuTests(UiThreadFixture ui)
{
    [ThreadStatic]
    private static List<WorkKind>? _duringMenu;

    /// <summary>
    /// Each kind of entry becomes its Win32 entry: an action enabled by <c>CanDispatch</c>, a command by whether it can be chosen,
    /// a submenu by <c>Enabled</c>; checks and separators are the menu's marks, and the access keys become <c>&amp;</c> (§13.1,
    /// "使えない項目", "チェック").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two actions, of which only the first can be dispatched.
    ///
    /// Steps:
    /// - Make a menu of: the first action titled "_Save &amp; Exit"; the second action; a command with a callback and a check that
    ///   reads true; a command with no callback; a separator; an enabled submenu "_More" with the first action; a disabled submenu
    ///   whose entries throw. Read each position's state and text, the submenu's, and the entries of IDs 0 to 5.
    ///
    /// Expected:
    /// - The states are: enabled; grayed; enabled and checked; grayed; a separator (which Windows also reports grayed and disabled); a popup; a grayed popup.
    /// - The texts are "&amp;Save &amp;&amp; Exit", "Second", "Checked", "State", "", "&amp;More", "Off".
    /// - The submenu holds the first action, enabled; the disabled submenu holds nothing.
    /// - IDs 1 to 5 are the entries in order of appearance, and 0 and 6 are none.
    /// </remarks>
    [Fact]
    public void Menu_HasEachEntrysMarks() => ui.Invoke(MakeAndRead);

    private static void MakeAndRead()
    {
        var first = new FirstAction();
        var second = new SecondAction();
        var save = new AppMenuAction(first) { Title = () => "_Save & Exit" };
        var other = new AppMenuAction(second) { Title = () => "Second" };
        var checkedCommand = new AppMenuCommand(() => "Checked") { OnSelect = () => { }, Checked = Signal.Create(true) };
        var state = new AppMenuCommand(() => "State");
        var inner = new AppMenuAction(first) { Title = () => "Inner" };
        AppMenuItem[] items =
        [
            save,
            other,
            checkedCommand,
            state,
            AppMenuSeparator.Instance,
            new AppSubmenu(() => "_More", () => [inner]),
            new AppSubmenu(() => "Off", () => throw new InvalidOperationException("A disabled submenu is not read.")) { Enabled = false },
        ];

        using var menu = new Win32TrayMenu(items, action => action == first);
        var states = new List<uint>();
        var texts = new List<string>();
        for (uint i = 0; i < (uint)GetMenuItemCount(menu.Menu); i++)
        {
            states.Add(State(menu.Menu, i));
            texts.Add(Text(menu.Menu, i));
        }

        HMENU more = GetSubMenu(menu.Menu, 5);
        HMENU off = GetSubMenu(menu.Menu, 6);

        uint grayed = MF.MF_GRAYED;

        // Windows reports a separator as grayed and disabled as well (read on Windows 11 26300).
        uint separator = (uint)(MF.MF_SEPARATOR | MF.MF_GRAYED | MF.MF_DISABLED);
        uint popup = MF.MF_POPUP;
        Assert.Equal([0u, grayed, (uint)MF.MF_CHECKED, grayed, separator, popup, popup | grayed], states);
        Assert.Equal(["&Save && Exit", "Second", "Checked", "State", string.Empty, "&More", "Off"], texts);
        Assert.Equal(1, GetMenuItemCount(more));
        Assert.Equal(("Inner", 0u), (Text(more, 0), State(more, 0)));
        Assert.Equal(0, GetMenuItemCount(off));
        Assert.Equal([null, save, other, checkedCommand, state, inner, null], [.. Enumerable.Range(0, 7).Select(id => menu.Chosen((uint)id))]);
    }

    /// <summary>
    /// The menu reads its titles and a submenu's entries in the app's scope, where a title that reads a dictionary finds it; made
    /// outside every scope, as <c>WM_CONTEXTMENU</c> comes, the same title throws; a scope that has ended makes no menu (design §13,
    /// "題名と言語").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A context that a scope provides with "Open", standing for the app's dictionaries; a command titled by the context, and a
    ///   submenu titled by it whose entry is titled by it as well.
    ///
    /// Steps:
    /// - Make the menu outside every scope; make it in the scope and read its texts; dispose the scope and make it again.
    ///
    /// Expected:
    /// - Outside every scope, making it throws <see cref="InvalidOperationException"/>.
    /// - In the scope, the texts are "Open" and "Open more", and the submenu's entry is "Open again".
    /// - Once the scope is disposed, no menu is made.
    /// </remarks>
    [Fact]
    public void Make_ReadsTheTitlesInTheAppsScope() =>
        ui.Invoke(() =>
        {
            var strings = new Context<string>();
            ScopeHandle app = default;
            ScopeHandle root = Scope.Create(() => _ = strings.Provide("Open", () =>
                {
                    app = Scope.Current;
                    return default;
                }));
            AppMenuItem[] items =
            [
                new AppMenuCommand(() => strings.Use()) { OnSelect = () => { } },
                new AppSubmenu(() => strings.Use() + " more", () => [new AppMenuCommand(() => strings.Use() + " again") { OnSelect = () => { } }]),
            ];

            _ = Assert.Throws<InvalidOperationException>(() => new Win32TrayMenu(items, _ => true));
            using (Win32TrayMenu? menu = Win32TrayMenu.Make(app, items, _ => true))
            {
                Assert.NotNull(menu);
                Assert.Equal(["Open", "Open more"], [Text(menu.Menu, 0), Text(menu.Menu, 1)]);
                Assert.Equal("Open again", Text(GetSubMenu(menu.Menu, 1), 0));
            }

            Scope.Dispose(root);
            Assert.Null(Win32TrayMenu.Make(app, items, _ => true));
        });

    /// <summary>
    /// After the menu closes, a chosen action is sent, a chosen command runs its callback, and a menu the keyboard opened and closed
    /// without a choice gives the focus back; one the mouse opened does not (design §6.0.3, "メニュー", "キー操作").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An action entry and a command entry that records its runs.
    ///
    /// Steps:
    /// - Act on the action from the mouse, the command from the keyboard, nothing from the keyboard, and nothing from the mouse.
    ///
    /// Expected:
    /// - The action was sent once, the command ran once, and the focus was given back once.
    /// </remarks>
    [Fact]
    public void Act_SendsRunsOrGivesTheFocusBack()
    {
        var action = new FirstAction();
        int runs = 0;
        int focus = 0;
        var sent = new List<IAction>();
        var command = new AppMenuCommand(() => "Run") { OnSelect = () => runs++ };

        Win32TrayMenu.Act(new AppMenuAction(action), keyboard: false, sent.Add, () => focus++);
        Win32TrayMenu.Act(command, keyboard: true, sent.Add, () => focus++);
        Win32TrayMenu.Act(null, keyboard: true, sent.Add, () => focus++);
        Win32TrayMenu.Act(null, keyboard: false, sent.Add, () => focus++);

        Assert.Equal([action], sent);
        Assert.Equal(1, runs);
        Assert.Equal(1, focus);
    }

    /// <summary>
    /// The menu's wait is outside every run of the developer tools, and the callback's run goes on after it (design §12.6): the user
    /// may keep the menu open for seconds, which is not work of the app.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The developer tools' runs recorded, and a run of a window's message going on; the menu's tracking replaced by one that notes
    ///   the kind of the run that goes on and returns the entry 3.
    ///
    /// Steps:
    /// - Show a menu.
    ///
    /// Expected:
    /// - No run while the menu waits; the entry 3 is returned, and the window's run goes on after it.
    /// </remarks>
    [Fact]
    public unsafe void Show_WaitsOutsideEveryRun() =>
        ui.Invoke(() =>
        {
            delegate* managed<HMENU, uint, int, int, HWND, int> tracker = Win32TrayMenu.Tracker;
            UiWork? before = UiWork.Current;
            _duringMenu = [];
            try
            {
                Win32TrayMenu.Tracker = &NoteMenu;
                UiWork.Current = new UiWork();
                Assert.True(UiWork.Begin(WorkKind.Window));

                uint chosen = Win32TrayMenu.Show(HWND.NULL, HMENU.NULL, 0, 0);

                Assert.Equal([WorkKind.None], _duringMenu);
                Assert.Equal(3u, chosen);
                Assert.Equal(WorkKind.Window, Running());
                UiWork.End();
            }
            finally
            {
                UiWork.Current = before;
                Win32TrayMenu.Tracker = tracker;
                _duringMenu = null;
            }
        });

    // The kind of the run that goes on.
    private static WorkKind Running()
    {
        WorkKind kind = UiWork.Pause();
        UiWork.Resume(kind);
        return kind;
    }

    private static int NoteMenu(HMENU menu, uint flags, int x, int y, HWND window)
    {
        _duringMenu!.Add(Running());
        return 3;
    }

    // The entry's marks; a popup's high byte is its number of entries (Microsoft Learn, GetMenuState).
    private static uint State(HMENU menu, uint position)
    {
        uint state = GetMenuState(menu, position, MF.MF_BYPOSITION);
        return (state & MF.MF_POPUP) != 0 ? state & 0xFF : state;
    }

    private static unsafe string Text(HMENU menu, uint position)
    {
        char* text = stackalloc char[64];
        int length = GetMenuStringW(menu, position, text, 64, MF.MF_BYPOSITION);
        return new string(text, 0, length);
    }

    private sealed class FirstAction : IAction;

    private sealed class SecondAction : IAction;
}
