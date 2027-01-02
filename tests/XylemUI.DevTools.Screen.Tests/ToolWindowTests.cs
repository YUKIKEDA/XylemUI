using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.DevToolsScreenTests;

// The window of the developer tools as a window (design §12.6, "道具の窓"): the key, that it is none of the app's, its colors, and its place.
[Collection(HotReloadGroup.Name)]
public sealed class ToolWindowTests
{
    /// <summary>
    /// F12 opens the window and closes it, in a window of the app and in the tools' own; the app, which has an action for the key, gets
    /// neither the press nor the release, and a key held down opens the window once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose keymap has an action for F12, with a focused box that counts the keys and the actions it gets.
    ///
    /// Steps:
    /// - Press F12 down, twice more as repeats, and up; press it again in the tools' window.
    /// - Press F11.
    ///
    /// Expected:
    /// - The window is open after the first, closed after the second; the app got nothing of F12, and F11's press and release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenKey_OpensAndCloses_AndTheAppGetsNothing()
    {
        int keys = 0;
        int actions = 0;
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Box()
                .Focusable()
                .TestId("box")
                .On(KeyEventKind.Down, EventPhase.Bubble, (in _) => keys++)
                .On(KeyEventKind.Up, EventPhase.Bubble, (in _) => keys++)
                .OnAction<Mark>((in _) => actions++)
        );
        _ = app.App.Keymap.Bind("f12", new Mark());
        app.App.Focus(app.App.Find("box"));

        Assert.True(app.App.Keyboard.Down(Key.F12));
        Assert.True(app.App.Keyboard.Down(Key.F12, isRepeat: true));
        Assert.True(app.App.Keyboard.Down(Key.F12, isRepeat: true));
        Assert.True(app.App.Keyboard.Up(Key.F12));
        _ = app.App.PumpAndSettle();
        HeadlessWindow opened = app.Window;
        Assert.True(opened.Keyboard.Down(Key.F12));
        _ = app.App.PumpAndSettle();

        // The window that had the key is gone: its release comes to the app.
        Assert.True(app.App.Keyboard.Up(Key.F12));
        Assert.Empty(app.App.ToolWindows);
        Assert.Null(app.Host.Screen);
        Assert.Equal((0, 0), (keys, actions));
        _ = app.App.Keyboard.Press(Key.F11);
        Assert.Equal(2, keys);
        _ = app.App.PumpAndSettle();
    }

    /// <summary>
    /// Another key opens the window when the app sets it, and with none no key does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with <see cref="DevToolsOptions.OpenKey"/> at Ctrl+Shift+D; one with it at <see langword="null"/>.
    ///
    /// Steps:
    /// - Press F12, then the key set.
    ///
    /// Expected:
    /// - Only the key set opens the window; in the second app none does.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenKey_IsTheAppsChoice()
    {
        var tools = new DevToolsOptions { AllowConnections = false, OpenKey = Keystroke.Parse("ctrl-shift-d") };
        await using (ScreenApp app = await ScreenApp.StartAsync(() => Box(), tools))
        {
            app.Toggle();
            Assert.Empty(app.App.ToolWindows);
            _ = app.App.Keyboard.Press(Key.D, KeyModifiers.Control | KeyModifiers.Shift);
            _ = app.App.PumpAndSettle();
            Assert.Single(app.App.ToolWindows);
        }

        await using ScreenApp none = await ScreenApp.StartAsync(() => Box(), new DevToolsOptions { AllowConnections = false, OpenKey = null });
        none.Toggle();
        Assert.Empty(none.App.ToolWindows);
    }

    /// <summary>
    /// The window is none of the app's: not in its list, nor in the tools', and the handlers of the whole app do not get its actions.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that binds an action to F11 and handles it for the whole app; the window open.
    ///
    /// Steps:
    /// - Read the lists of windows; press F11 in the tools' window, and in the app's.
    ///
    /// Expected:
    /// - One window in each list, the app's; the handler ran once, for the app's window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Window_IsNoneOfTheApps()
    {
        int actions = 0;
        await using ScreenApp app = await ScreenApp.StartAsync(() => Box().Focusable().TestId("box"));
        AppCore.Current!.AddActionHandler<Mark>((in _) => actions++, null);
        _ = app.App.Keymap.Bind("f11", new Mark());
        app.Toggle();

        Assert.Same(app.App.Core, Assert.Single(app.Host.Windows).Core);
        Assert.Single(app.App.Windows);
        Assert.Single(AppCore.Current!.Windows);
        _ = app.Window.Keyboard.Press(Key.F11);
        Assert.Equal(0, actions);
        _ = app.App.Keyboard.Press(Key.F11);
        Assert.Equal(1, actions);
    }

    /// <summary>
    /// The app ends with its last window though the tools' is open; with an explicit end, only the tools' window closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of each quit mode, with the tools' window open.
    ///
    /// Steps:
    /// - Close the app's window.
    ///
    /// Expected:
    /// - No window of the tools; the app ended in the first mode and goes on in the second.
    /// </remarks>
    /// <param name="mode">When the app ends.</param>
    /// <param name="ends">Whether it ended.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(QuitMode.LastWindowClosed, true)]
    [InlineData(QuitMode.Explicit, false)]
    public async Task LastWindowOfTheApp_TakesTheToolsAlong(QuitMode mode, bool ends)
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Box(), options: new HeadlessOptions { QuitMode = mode });
        app.Toggle();
        Assert.Single(app.App.ToolWindows);

        app.App.Windows[0].Close();
        _ = app.App.DrainQueue();

        Assert.Empty(app.App.ToolWindows);
        Assert.Equal(ends, app.App.ExitCode is not null);
    }

    /// <summary>
    /// The window has the OS's colors, whatever theme the app shows, and follows the OS.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A light OS; an app wrapped with a dark theme of its own; the window open.
    ///
    /// Steps:
    /// - Read whether each window's title bar is dark; turn the OS dark.
    ///
    /// Expected:
    /// - The tools' window is light at first and then dark; the app's stays dark.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Colors_AreTheOSs()
    {
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, accent: null);
        await using ScreenApp app = await ScreenApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(dark));
                return Box();
            },
            options: new HeadlessOptions
            {
                RootWrapper = FluentRoot.Wrap,
                SystemAppearance = new SystemAppearance(ColorScheme.Light, false, null, null),
            }
        );
        app.Toggle();
        Assert.Equal((true, false), (app.App.DarkTitleBar, app.Window.DarkTitleBar));

        app.App.SetSystemAppearance(new SystemAppearance(ColorScheme.Dark, false, null, null));
        _ = app.App.PumpAndSettle();
        Assert.Equal((true, true), (app.App.DarkTitleBar, app.Window.DarkTitleBar));
    }

    /// <summary>
    /// The window opens where it was when it closed, in another run of another app too, closed by the key or with the app.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with the window open, and a folder.
    ///
    /// Steps:
    /// - Move the window and close it; open it again and move it; end the app; open it in a new app with the same folder.
    ///
    /// Expected:
    /// - Each time the place and the size of the time before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Place_IsKept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "xylemui-test-" + Guid.NewGuid().ToString("N")[..12]);
        var first = new WindowPlacement(new ScreenPoint(100, 60), 640, 480, WindowState.Normal);
        var second = new WindowPlacement(new ScreenPoint(200, 90), 700, 500, WindowState.Maximized);
        try
        {
            await using (ScreenApp app = await ScreenApp.StartAsync(() => Box(), folder: folder))
            {
                app.Toggle();
                app.Window.MoveTo(first);
                app.Toggle();
                app.Toggle();
                Assert.Equal(first, app.Window.Placement);
                app.Window.MoveTo(second);

                // The frame graph follows its new end in the frame after the new size.
                _ = app.App.PumpAndSettle();
            }

            await using ScreenApp next = await ScreenApp.StartAsync(() => Box(), folder: folder);
            next.Toggle();
            Assert.Equal(second, next.Window.Placement);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A file that does not hold a place, and a folder that cannot be written, leave the window to open and close as without one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A folder whose <c>window.json</c> has each of the texts below; then a folder whose name is a file's.
    ///
    /// Steps:
    /// - Open the window and close it.
    ///
    /// Expected:
    /// - It opens with the size it has without a file, and nothing is reported.
    /// </remarks>
    /// <param name="text">The file's text; <see langword="null"/> for the folder that cannot be made.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"x\":1,\"y\":2,\"width\":0,\"height\":100}")]
    [InlineData("{\"x\":\"a\",\"y\":2,\"width\":100,\"height\":1e99}")]
    [InlineData(null)]
    public async Task Place_ThatCannotBeUsed_IsNone(string? text)
    {
        string folder = Path.Combine(Path.GetTempPath(), "xylemui-test-" + Guid.NewGuid().ToString("N")[..12]);
        if (text is null)
        {
            await File.WriteAllTextAsync(folder, "a file", TestContext.Current.CancellationToken);
        }
        else
        {
            _ = Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "window.json"), text, TestContext.Current.CancellationToken);
        }

        try
        {
            await using ScreenApp app = await ScreenApp.StartAsync(() => Box(), folder: folder);
            app.Toggle();
            Assert.Equal((1000f, 700f), (app.Window.Placement.Width, app.Window.Placement.Height));
            app.Toggle();
            Assert.Empty(app.App.ToolWindows);
        }
        finally
        {
            if (text is null)
            {
                File.Delete(folder);
            }
            else
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// A hot reload makes the app's windows again and leaves the tools' window as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept, as in an app that a hot reload can change; the window open.
    ///
    /// Steps:
    /// - Rebuild the windows.
    ///
    /// Expected:
    /// - The app's root ran again; the tools' window has the root it had, and shows the app's new parts.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HotReload_LeavesTheWindow()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        int runs = 0;
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
        {
            runs++;
            return Column(Box().TestId(runs == 1 ? "old" : "new"));
        });
        app.Toggle();
        app.Screen.Parts.Reveal(app.RowOf(app.App.Windows[0], app.App.Find("old")));
        ScopeHandle root = app.Window.Core.RootScope;

        HotReload.RebuildAll();
        _ = app.App.PumpAndSettle();

        Assert.Equal(2, runs);
        Assert.Equal(root, app.Window.Core.RootScope);
        Assert.Contains("#new", PartValues.LabelOf(app.RowOf(app.App.Windows[0], app.App.Find("new"))), StringComparison.Ordinal);
    }

    /// <summary>
    /// The accessibility tree that the tools made for an app's window goes when they close, with what read signals for it, so that the
    /// app's changes cost what they did before; opened again, the tools show the same.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that no assistive technology reads, with a figure whose drawn node has its name from a signal.
    ///
    /// Steps:
    /// - Open the tools' window, close it, change the signal and the figure's width, open the window again, and close it.
    ///
    /// Expected:
    /// - The app's window has an accessibility tree while the tools are open and none after either close; only while they are open does
    ///   something read the signal; the rows are the same both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Close_DropsTheAccessibilityTreeTheToolsMade()
    {
        var name = Signal.Create("a");
        var width = Signal.Create(20f);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
        {
            Element figure = Box()
                .Height(20)
                .TestId("figure")
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure })
                .AccessibleChildren(
                    (children, bounds) => children.Add(1, bounds, new AccessibilityInfo { Role = SemanticsRole.Image, Name = name.Get() })
                );
            _ = Effect.Create(() => figure.Width(width.Get()));
            return Column(figure);
        });
        UiTree tree = app.App.Core.Tree;
        Assert.False(tree.MainWindow.HasAccessibilityTree);

        app.Toggle();
        string[] rows = app.Rows();
        Assert.Equal((true, 1), (tree.MainWindow.AccessibilityActive, name.ObserverCount));
        app.Toggle();
        Assert.Equal((false, 0), (tree.MainWindow.HasAccessibilityTree, name.ObserverCount));

        name.Set("b");
        width.Set(30);
        _ = app.App.PumpAndSettle();
        Assert.False(tree.MainWindow.HasAccessibilityTree);

        app.Toggle();
        Assert.Equal((true, 1), (tree.MainWindow.AccessibilityActive, name.ObserverCount));
        Assert.Equal(rows, app.Rows());
        app.Toggle();
        Assert.Equal((false, 0), (tree.MainWindow.HasAccessibilityTree, name.ObserverCount));
    }

    /// <summary>
    /// The tools' window and the commands of a connected program read one accessibility tree, which goes when both are done.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that no assistive technology reads, and the commands on its windows.
    ///
    /// Steps:
    /// - Run <c>tree</c>, open the tools' window, and end the commands; run <c>tree</c> again, close the window, and end the commands.
    ///
    /// Expected:
    /// - The tree is the same until the last step, and then gone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibilityTree_IsHeldByTheWindowAndTheCommands()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Box());
        UiTree tree = app.App.Core.Tree;
        var commands = new DevToolsCommands(() => app.Host.Windows);
        var request = new DevToolsRequest();
        request.Read("{\"id\":1,\"command\":\"tree\"}"u8);
        Run();
        AccessibilityTree made = tree.MainWindow.Accessibility;
        app.Toggle();
        commands.Accessibility.Stop();
        Assert.Same(made, tree.MainWindow.Accessibility);

        Run();
        app.Toggle();
        Assert.Same(made, tree.MainWindow.Accessibility);
        commands.Accessibility.Stop();
        Assert.False(tree.MainWindow.HasAccessibilityTree);

        void Run()
        {
            using var json = new System.Text.Json.Utf8JsonWriter(Stream.Null);
            commands.Run(request, json);
        }
    }

    /// <summary>
    /// An accessibility tree that assistive technology reads stays when the tools close, whether it asked before they opened or while
    /// they were open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with a button.
    ///
    /// Steps:
    /// - Let a Platform make and take the tree, before the tools open or while they are open; close the tools; change the button's name.
    ///
    /// Expected:
    /// - The tree is the one the Platform took, and it hears of the change.
    /// </remarks>
    /// <param name="before">Whether the Platform asked before the tools opened.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Close_KeepsTheAccessibilityTreeAPlatformTook(bool before)
    {
        var width = Signal.Create(20f);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
        {
            Element button = Box().Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Save" });
            _ = Effect.Create(() => button.Width(width.Get()));
            return Column(button);
        });
        UiTree tree = app.App.Core.Tree;
        var bridge = new CountingBridge();
        if (!before)
        {
            app.Toggle();
        }

        // As Win32Accessibility does when UIA asks first.
        AccessibilityTree taken = tree.MainWindow.Accessibility;
        taken.Bridge = bridge;
        taken.Start();
        if (before)
        {
            app.Toggle();
        }

        app.Toggle();
        Assert.Empty(app.App.ToolWindows);
        Assert.True(tree.MainWindow.AccessibilityActive);
        Assert.Same(taken, tree.MainWindow.Accessibility);

        int told = bridge.Told;
        width.Set(30);
        _ = app.App.PumpAndSettle();
        Assert.True(bridge.Told > told);
    }

    /// <summary>
    /// Tab goes through the window's parts, and each says its name to assistive technology; the values are texts under theirs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose button "Save" has the focus, with the window open.
    ///
    /// Steps:
    /// - Press Tab until the focus is in the search field again; read the role and the name of each part it goes to, and the first four
    ///   texts under the values.
    ///
    /// Expected:
    /// - The search field, the four toggles, the button's row, the tab "Values", the link to the button's line in this file, the state
    ///   "Normal", the box "All parts of this line", a field for each value of the group "Style" by the value's name, the values, the bar
    ///   between the halves, which has the values' name as the part it sizes, "Pause", the frame graph, the bar over it, and the search
    ///   field again.
    /// - The values' texts are each value's name and then its text, in their order: the part's number, then its parent's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_GoesThroughTheParts_WhichHaveNames()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(Box().Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Save" }))
        );
        app.App.Focus(app.App.FindByRole(SemanticsRole.Button).Single());
        app.Toggle();
        UiTree tree = app.Window.Core.Tree;
        app.Window.Core.UiWindow.Accessibility.Start();
        var stops = new List<string>();
        var texts = new List<string>();
        while (stops.Count < 100 && (stops.Count < 2 || stops[^1] != stops[0]))
        {
            _ = app.Window.Keyboard.Press(Key.Tab);
            _ = app.App.PumpAndSettle();
            app.Window.Core.UiWindow.Accessibility.Update();
            AccessibilityNode at = app.Window.Core.UiWindow.Accessibility.Find(app.Window.Core.UiWindow.Focus.Focused)!;
            stops.Add($"{at.Role} \"{at.Name}\"");
            if (at is { Role: SemanticsRole.Group, Name: "Values" })
            {
                texts.AddRange(Texts(tree, at.Node).Take(4));
            }
        }

        Assert.Equal(
            [
                "SearchBox \"Search\"",
                "Button \"Select in app\"",
                "Button \"Keep popups open\"",
                "Button \"Show library parts\"",
                "Button \"Graph over app\"",
                "TreeItem \"Button \"Save\"\"",
                "TabItem \"Values\"",
            ],
            stops.Take(7)
        );
        Assert.StartsWith("Hyperlink \"ToolWindowTests.cs:", stops[7], StringComparison.Ordinal);
        Assert.Equal(
            [
                "TabItem \"Normal\"",
                "CheckBox \"All parts of this line\"",
                .. app.Screen.Styles.Entries.Get().Select(static entry => $"Edit \"{entry.Value.Name}\""),
                "Group \"Values\"",
                "Separator \"Values\"",
                "Button \"Pause\"",
                "Slider \"Frames\"",
                "Separator \"Frames\"",
                "SearchBox \"Search\"",
            ],
            stops.Skip(8)
        );
        Assert.Equal(["id", "1.1", "parent", "2.1"], texts);
    }

    // The texts below a node, in the order they are read.
    private static IEnumerable<string> Texts(UiTree tree, NodeHandle node)
    {
        if (tree.Nodes.GetRef(node).Text is { } leaf)
        {
            yield return leaf.Text.ToString();
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            foreach (string text in Texts(tree, child))
            {
                yield return text;
            }
        }
    }

    private sealed class Mark : IAction;

    private sealed class CountingBridge : IAccessibilityBridge
    {
        public int Told { get; private set; }

        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes) => Told += changes.Length;
    }
}
