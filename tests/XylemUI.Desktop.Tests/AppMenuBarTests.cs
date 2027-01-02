using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The menu bar made from an app's menu written as data (design §13.1, "The app's menu as data").
public sealed class AppMenuBarTests
{
    private static readonly string[] DisabledNames = ["Ping", "Other", "Connected", "Not now", "More"];

    /// <summary>
    /// A menu bar made from data makes a menu's entries each time it opens; an entry that names an action dispatches it from the
    /// node the focus was on, a callback entry runs its callback, and a text entry and a disabled menu are passed over.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu bar of three menus: "File", whose entries are an action entry that names <c>Ping</c>, a callback entry that logs
    ///   "log", a text entry with no callback, and a separator; "Off", which is not enabled; and "Edit", with one callback entry.
    ///   Below it, a focused box whose handler of <c>Ping</c> logs "ping". Each menu counts the times its entries are made.
    ///
    /// Steps:
    /// - Press F10, Down, and Enter; settle. Press F10, Down, Down, and Enter; settle. Press F10, Right, and Down; settle.
    ///
    /// Expected:
    /// - The log is "ping", then "log", and the focus is on the box after each Enter. The entries of "File" were made twice, those
    ///   of "Off" never, and those of "Edit" once, with a popup open at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuBarFromData_MakesEntriesWhenAMenuOpens_DispatchesAndRuns_AndPassesOverWhatCannotBeChosen()
    {
        var log = new List<string>();
        int file = 0;
        int off = 0;
        int edit = 0;
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element bar = MenuBar([
                    new AppSubmenu(
                        () => "File",
                        () =>
                        {
                            file++;
                            return
                            [
                                new AppMenuAction(new Ping()) { Title = () => "Ping" },
                                new AppMenuCommand(() => "Log") { OnSelect = () => log.Add("log") },
                                new AppMenuCommand(() => "Connected"),
                                AppMenuSeparator.Instance,
                            ];
                        }
                    ),
                    new AppSubmenu(
                        () => "Off",
                        () =>
                        {
                            off++;
                            return [new AppMenuCommand(() => "Never") { OnSelect = () => log.Add("never") }];
                        }
                    )
                    {
                        Enabled = false,
                    },
                    new AppSubmenu(
                        () => "Edit",
                        () =>
                        {
                            edit++;
                            return [new AppMenuCommand(() => "Undo") { OnSelect = () => log.Add("undo") }];
                        }
                    ),
                ]);
                focused = Box().Width(60).Height(20).Focusable().OnAction((in ActionEvent<Ping> _) => log.Add("ping"));
                return Column(bar, focused);
            },
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.PumpAndSettle();

        Press(app, Key.F10, Key.Down, Key.Enter);
        NodeHandle afterFirst = app.Tree.MainWindow.Focus.Focused;
        Press(app, Key.F10, Key.Down, Key.Down, Key.Enter);
        NodeHandle afterSecond = app.Tree.MainWindow.Focus.Focused;
        Press(app, Key.F10, Key.Right, Key.Down);

        Assert.Equal(["ping", "log"], log);
        Assert.Equal(focused.Node, afterFirst);
        Assert.Equal(focused.Node, afterSecond);
        Assert.Equal((2, 0, 1), (file, off, edit));
        Assert.NotEmpty(app.Popups);
    }

    /// <summary>
    /// The entries of a menu made from data are what the data says: an action entry is enabled while the action would be handled,
    /// a text entry, a callback entry that is not enabled, and a submenu that is not enabled are disabled, and a checked entry is
    /// read as a checked check item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu bar of one menu whose entries are: an action entry "Ping", which the focused box handles; an action entry "Other",
    ///   which no node handles; a text entry "Connected"; a callback entry "Not now" that is not enabled; a callback entry
    ///   "Checked" checked by a signal that is true; and a submenu "More" that is not enabled.
    ///
    /// Steps:
    /// - Press F10 and Down; settle; read each entry by its role and name.
    ///
    /// Expected:
    /// - "Ping" is enabled; "Other", "Connected", "Not now", and "More" are disabled; "Checked" is an enabled check item with the
    ///   Checked state.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuFromData_EntriesAreEnabledAndCheckedAsTheDataSays()
    {
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element bar = MenuBar([
                    new AppSubmenu(
                        () => "File",
                        () =>
                            [
                                new AppMenuAction(new Ping()) { Title = () => "Ping" },
                                new AppMenuAction(new Other()) { Title = () => "Other" },
                                new AppMenuCommand(() => "Connected"),
                                new AppMenuCommand(() => "Not now") { OnSelect = () => { }, Enabled = false },
                                new AppMenuCommand(() => "Checked") { OnSelect = () => { }, Checked = Signal.Create(true) },
                                new AppSubmenu(() => "More", () => []) { Enabled = false },
                            ]
                    ),
                ]);
                focused = Box().Width(60).Height(20).Focusable().OnAction((in ActionEvent<Ping> _) => { });
                return Column(bar, focused);
            },
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.PumpAndSettle();

        Press(app, Key.F10, Key.Down);
        bool[] disabled =
        [
            .. DisabledNames.Select(name => app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.MenuItem, name))).IsDisabled),
        ];
        AccessibilityNodeInfo check = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.MenuItemCheckBox, "Checked")));

        Assert.Equal([false, true, true, true, true], disabled);
        Assert.False(check.IsDisabled);
        Assert.True(check.States.HasFlag(SemanticsStates.Checked));
    }

    /// <summary>
    /// The titles an app writes in the data have access keys: Alt and the letter after <c>_</c> open a menu of the bar, in an
    /// English title and in a Japanese one, and the letter alone chooses an entry in the open menu. The names assistive technology
    /// reads have no mark, and a title an action entry takes from its action has no key and keeps its <c>_</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu bar of two menus: "_File", with a callback entry "_Save &amp; Exit" that logs "save" and an action entry with no
    ///   title that names <c>Under_Score</c>, which the focused box handles; and "編集(_E)", with a callback entry "元に戻す(_U)" that
    ///   logs "undo".
    ///
    /// Steps:
    /// - Press Alt+F; settle; read the names and access keys of the bar's items and of the open menu's entries; press S and settle.
    ///   Press Alt+E, settle, press U, and settle.
    ///
    /// Expected:
    /// - The bar's items are "File" with the key F and "編集(E)" with the key E; the entries are "Save &amp; Exit" with the key S
    ///   and the action's type name "Under_Score" with no key. The log is "save", then "undo".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TitlesWrittenInTheData_HaveAccessKeys_AndNamesWithoutTheMark()
    {
        var log = new List<string>();
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element bar = MenuBar([
                    new AppSubmenu(
                        () => "_File",
                        () => [new AppMenuCommand(() => "_Save & Exit") { OnSelect = () => log.Add("save") }, new AppMenuAction(new Under_Score())]
                    ),
                    new AppSubmenu(() => "編集(_E)", () => [new AppMenuCommand(() => "元に戻す(_U)") { OnSelect = () => log.Add("undo") }]),
                ]);
                focused = Box().Width(60).Height(20).Focusable().OnAction((in ActionEvent<Under_Score> _) => { });
                return Column(bar, focused);
            },
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        (string?, char?)[] items = [.. app.FindByRole(SemanticsRole.MenuItem).Select(e => app.AccessibilityOf(e)).Select(i => (i.Name, i.AccessKey))];
        Press(app, Key.S);
        _ = app.Keyboard.Press(Key.E, KeyModifiers.Alt);
        Press(app, Key.U);

        Assert.Equal([("File", 'F'), ("編集(E)", 'E'), ("Save & Exit", 'S'), ("Under_Score", null)], items);
        Assert.Equal(["save", "undo"], log);
    }

    /// <summary>
    /// Titles that read dictionaries follow the window's language: a menu's title the app reads from its own dictionary, and the
    /// title an action entry with no title takes from its action's dictionary entry. An action entry shows the keys of the row
    /// that asks for its action.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that supports en and ja, with the OS's language en-US. The action <c>Shut</c> is registered, its title the
    ///   primitives' <c>closeButtonLabel</c>. A menu bar of one menu titled <c>AppStrings.Greeting("_Ann")</c>, whose entries are an
    ///   action entry with no title that names <c>Shut</c>, and an action entry "Copy" that names <c>TextActions.Copy</c>. Below it,
    ///   a focused text field, which handles <c>Shut</c> too.
    ///
    /// Steps:
    /// - Read the bar's item. Press F10 and Down; read the entries; press Esc twice. Change the OS's language to ja-JP; settle; read
    ///   the bar's item. Press F10 and Down; read the entries.
    ///
    /// Expected:
    /// - In en, the bar's item is "Hello, Ann!" with the key A, and the entries are "Close" and "Copy", the latter with the
    ///   keyboard shortcut "Ctrl+C". In ja, the bar's item is "こんにちは、Ann さん" with the key A, and the first entry is "閉じる".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TitlesFromDictionaries_FollowTheLanguage_AndAnActionEntryShowsItsKeys()
    {
        ActionRegistry.Register("app_menu_bar_tests::Shut", typeof(Shut), static () => new Shut());
        ActionRegistry.Title(typeof(Shut), static () => PrimitiveStrings.Use().Get().CloseButtonLabel);
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element bar = MenuBar([
                    new AppSubmenu(
                        () => AppStrings.Use().Get().Greeting("_Ann"),
                        () => [new AppMenuAction(new Shut()), new AppMenuAction(new TextActions.Copy()) { Title = () => "Copy" }]
                    ),
                ]);
                focused = TextField(Signal.Create("abc")).Width(200).OnAction((in ActionEvent<Shut> _) => { });
                return Column(bar, focused);
            },
            new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.Ja], SystemLocales = ["en-US"] }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo englishBar = BarItem(app);
        Press(app, Key.F10, Key.Down);
        AccessibilityNodeInfo[] english = Entries(app);
        Press(app, Key.Escape, Key.Escape);
        app.SetSystemLocales(["ja-JP"]);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo japaneseBar = BarItem(app);
        Press(app, Key.F10, Key.Down);
        AccessibilityNodeInfo[] japanese = Entries(app);

        Assert.Equal(("Hello, Ann!", (char?)'A'), (englishBar.Name, englishBar.AccessKey));
        Assert.Equal(["Close", "Copy"], english.Select(e => e.Name));
        Assert.Equal([null, "Ctrl+C"], english.Select(e => e.KeyboardShortcut));
        Assert.Equal(("こんにちは、Ann さん", (char?)'A'), (japaneseBar.Name, japaneseBar.AccessKey));
        Assert.Equal("閉じる", japanese[0].Name);
    }

    /// <summary>
    /// A check of a menu made from data follows its signal while the menu is open, for an action entry and a callback entry.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu bar of one menu whose entries are an action entry "Ping", which the focused box handles, and a callback entry
    ///   "Wrap", both checked by one signal that is true.
    ///
    /// Steps:
    /// - Press F10 and Down; settle; read the entries' Checked states. Set the signal to false; settle; read them again.
    ///
    /// Expected:
    /// - Both are checked, then neither, with the menu still open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ChecksFromData_FollowTheirSignal_WhileTheMenuIsOpen()
    {
        Signal<bool> on = null!;
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                on = Signal.Create(true);
                Element bar = MenuBar([
                    new AppSubmenu(
                        () => "File",
                        () =>
                            [
                                new AppMenuAction(new Ping()) { Title = () => "Ping", Checked = on },
                                new AppMenuCommand(() => "Wrap") { OnSelect = () => { }, Checked = on },
                            ]
                    ),
                ]);
                focused = Box().Width(60).Height(20).Focusable().OnAction((in ActionEvent<Ping> _) => { });
                return Column(bar, focused);
            },
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(focused));
        _ = app.PumpAndSettle();

        Press(app, Key.F10, Key.Down);
        bool[] before = Checks(app);
        on.Set(false);
        _ = app.PumpAndSettle();
        bool[] after = Checks(app);

        Assert.Equal([true, true], before);
        Assert.Equal([false, false], after);
        Assert.NotEmpty(app.Popups);
    }

    private static AccessibilityNodeInfo BarItem(HeadlessApp app) => app.AccessibilityOf(app.FindByRole(SemanticsRole.MenuItem)[0]);

    // The entries of the open menu: the menu items after the bar's one item.
    private static AccessibilityNodeInfo[] Entries(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.MenuItem).Skip(1).Select(e => app.AccessibilityOf(e))];

    private static bool[] Checks(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.MenuItemCheckBox).Select(e => app.AccessibilityOf(e).States.HasFlag(SemanticsStates.Checked))];

    private static void Press(HeadlessApp app, params Key[] keys)
    {
        foreach (Key key in keys)
        {
            _ = app.Keyboard.Press(key);
        }

        _ = app.PumpAndSettle();
    }

    private sealed class Ping : IAction;

    private sealed class Other : IAction;

    private sealed class Shut : IAction;

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Naming",
        "CA1707:Identifiers should not contain underscores",
        Justification = "The name shows that a title taken from the action keeps its underscore."
    )]
    private sealed class Under_Score : IAction;
}
