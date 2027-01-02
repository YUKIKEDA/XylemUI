using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The set of tabs (row B3, design §13.1, "The container group") in a headless window: Control+Tab and its kin, where the focus goes,
// the panels assistive technology reads, a set of tabs in another, the items changing, the arguments, and the steady state. Each tab
// is a box of 40 × 20; the content of "a", "b", and "d" holds two focusable boxes, "x" and "y", and the content of "c" none.
public sealed class TabsTests
{
    private static readonly string[] Abcd = ["a", "b", "c", "d"];

    /// <summary>
    /// Control+Tab and Control+Page Down select the next tab that can be chosen, and Control+Shift+Tab and Control+Page Up the one
    /// before, round the ends, from the content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "b" not enabled, "a" selected, the focus on "a"'s "x".
    ///
    /// Steps:
    /// - Ctrl+Tab, Ctrl+PageDown, Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+PageUp; read the selection after each.
    ///
    /// Expected:
    /// - c, d, a, d, c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlKeys_SelectTheNextAndThePrevious_RoundTheEnds()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string> { IsEnabled = s => s != "b" });
        _ = scene.App.Focus(scene.X["a"]);
        var seen = new List<string>();

        (Key Key, KeyModifiers Modifiers)[] presses =
        [
            (Key.Tab, KeyModifiers.Control),
            (Key.PageDown, KeyModifiers.Control),
            (Key.Tab, KeyModifiers.Control),
            (Key.Tab, KeyModifiers.Control | KeyModifiers.Shift),
            (Key.PageUp, KeyModifiers.Control),
        ];
        foreach ((Key key, KeyModifiers modifiers) in presses)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.Selected.Peek());
        }

        Assert.Equal(["c", "d", "a", "d", "c"], seen);
    }

    /// <summary>
    /// When the focus was in the content, it goes to the node of the new content that had it last, else to its first node that can
    /// take it, else to the selected tab; when it was on a tab, it goes to the selected tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected, the focus on "a"'s "y".
    ///
    /// Steps:
    /// - Ctrl+Tab; read the focus. Ctrl+Shift+Tab; read. Ctrl+Tab twice; read. Focus the tab "c"; Ctrl+Tab; read.
    ///
    /// Expected:
    /// - "b"'s "x"; "a"'s "y"; the tab "c"; the tab "d".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_GoesToTheNewContent_ElseToTheTab()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>());
        _ = scene.App.Focus(scene.Y["a"]);
        var seen = new List<string>();
        void Press(KeyModifiers modifiers)
        {
            _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Control | modifiers);
            _ = scene.App.PumpAndSettle();
        }

        Press(KeyModifiers.None);
        seen.Add(scene.Focused());
        Press(KeyModifiers.Shift);
        seen.Add(scene.Focused());
        Press(KeyModifiers.None);
        Press(KeyModifiers.None);
        seen.Add(scene.Focused());
        _ = scene.App.Focus(scene.TabBoxes["c"]);
        Press(KeyModifiers.None);
        seen.Add(scene.Focused());

        Assert.Equal(["b.x", "a.y", "tab c", "tab d"], seen);
    }

    /// <summary>
    /// With a motion, Ctrl+Tab gives the focus at once to the next content, which waits while the content that leaves goes out, and
    /// assistive technology reads the next panel alone (Issue #1428). Ctrl+Shift+Tab back to the content that leaves gives that
    /// content back the focus, on the node that had it last, and its panel back to assistive technology (design §13.1, "Stepper",
    /// question 5, the owner's answer in PR #1266).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected, a linear fade of 100 ms between contents, the focus on "a"'s "y".
    ///
    /// Steps:
    /// - Ctrl+Tab; 3 frames of 1/60 s, while "a" leaves; read the focus, whether assistive technology reads "a"'s panel, and the
    ///   role of "b"'s. Ctrl+Shift+Tab; settle; read the selection, the focus, and the role of "a"'s panel.
    ///
    /// Expected:
    /// - "b"'s "x" while "a" leaves, "a"'s panel not read, "b"'s a TabPanel; "a" selected, "a"'s "y" focused, and "a"'s panel a
    ///   TabPanel at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_ComesBack_WhenTheSelectionComesBackWhileTheContentLeaves()
    {
        await using Scene scene = await Scene.StartAsync(
            new TabStripOptions<string>(),
            stack: new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        _ = scene.App.Focus(scene.Y["a"]);

        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Control);
        for (int i = 0; i < 3; i++)
        {
            scene.App.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        string leaving = scene.Focused();
        bool aRead = Record.Exception(() => scene.App.AccessibilityOf(scene.PanelOf("a"))) is null;
        SemanticsRole bRole = scene.App.AccessibilityOf(scene.PanelOf("b")).Role;
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("b.x", false, SemanticsRole.TabPanel), (leaving, aRead, bRole));
        Assert.Equal(
            ("a", "a.y", SemanticsRole.TabPanel),
            (scene.Selected.Peek(), scene.Focused(), scene.App.AccessibilityOf(scene.PanelOf("a")).Role)
        );
    }

    /// <summary>
    /// Assistive technology reads each content made as the panel of its tab: the tab controls the panel, and the panel is named by
    /// the tab; a tab whose content is not made yet controls nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected.
    ///
    /// Steps:
    /// - Read "a"'s tab and panel and "b"'s tab. Select "b"; read "b"'s tab and panel.
    ///
    /// Expected:
    /// - "a"'s panel is a TabPanel named by "a"'s tab, which controls it; "b"'s tab controls nothing; then the same for "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_LinksEachTabAndItsPanel()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>());
        string Read(string k)
        {
            Element panel = scene.PanelOf(k);
            AccessibilityNodeInfo tab = scene.App.AccessibilityOf(scene.TabBoxes[k]);
            AccessibilityNodeInfo info = scene.App.AccessibilityOf(panel);
            return $"{info.Role} named by {(Assert.Single(info.LabelledBy).Node == scene.TabBoxes[k].Node ? k : "other")}"
                + $" controlled {(Assert.Single(tab.Controls).Node == panel.Node ? "yes" : "no")}";
        }

        string a = Read("a");
        int bControls = scene.App.AccessibilityOf(scene.TabBoxes["b"]).Controls.Count;
        scene.Selected.Set("b");
        _ = scene.App.PumpAndSettle();
        string b = Read("b");

        Assert.Equal(("TabPanel named by a controlled yes", 0, "TabPanel named by b controlled yes"), (a, bControls, b));
    }

    /// <summary>
    /// An inner set of tabs takes Control+Tab first, and leaves it to the outer one when it has no other tab that can be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An outer set of tabs "o1" and "o2"; "o1"'s content is an inner set of tabs "p" and "q", "p" selected, with a focusable box
    ///   in each content. The focus in "p"'s content.
    ///
    /// Steps:
    /// - Ctrl+Tab; read the outer and the inner selection. Set the inner items to "q" alone; Ctrl+Tab; read.
    ///
    /// Expected:
    /// - o1 q; then o2 q.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InnerTabs_TakeTheKeysFirst()
    {
        var outerItems = Signal.Create<IReadOnlyList<string>>(["o1", "o2"]);
        var outerSelected = Signal.Create("o1");
        var innerItems = Signal.Create<IReadOnlyList<string>>(["p", "q"]);
        var innerSelected = Signal.Create("p");
        var boxes = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Tabs(
                outerItems,
                s => s,
                outerSelected,
                _ => Box().Width(40).Height(20),
                outer =>
                    outer.Get() == "o1"
                        ? Tabs(
                            innerItems,
                            s => s,
                            innerSelected,
                            _ => Box().Width(40).Height(20),
                            inner => boxes[inner.Get()] = Box().Width(50).Height(20).Focusable()
                        )
                        : boxes[outer.Get()] = Box().Width(50).Height(20).Focusable()
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(boxes["p"]);

        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        string first = $"{outerSelected.Peek()} {innerSelected.Peek()}";
        innerItems.Set(["q"]);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        string second = $"{outerSelected.Peek()} {innerSelected.Peek()}";

        Assert.Equal(("o1 q", "o2 q"), (first, second));
    }

    /// <summary>
    /// The tabs and the content follow the items: when the selected item leaves, the tab after it is selected and its content shows,
    /// and the content of the item that left is freed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "b" selected.
    ///
    /// Steps:
    /// - Remove "b" from the items; read the selection, whether "b"'s content is alive, and whether "c"'s panel shows.
    ///
    /// Expected:
    /// - c; freed; shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ItemsChange_SelectTheNextAndShowItsContent()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "b");
        Element b = scene.Contents["b"];

        scene.Items.Set(["a", "c", "d"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            ("c", false, false),
            (scene.Selected.Peek(), scene.App.Tree.Nodes.IsAlive(b.Node), scene.App.Tree.Nodes.GetRef(scene.PanelOf("c").Node).Layout.Style.Hidden)
        );
    }

    /// <summary>
    /// The arguments are checked when the set is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a set of tabs with each argument null in turn.
    ///
    /// Expected:
    /// - ArgumentNullException naming items, key, selected, tab, and content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        var items = Signal.Create<IReadOnlyList<string>>(Abcd);
        var selected = Signal.Create("a");
        var names = new List<string?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Exception?[] errors =
            [
                Record.Exception(() => Tabs<string, string>(null!, s => s, selected, _ => Box(), _ => Box())),
                Record.Exception(() => Tabs<string, string>(items, null!, selected, _ => Box(), _ => Box())),
                Record.Exception(() => Tabs(items, s => s, null!, _ => Box(), _ => Box())),
                Record.Exception(() => Tabs(items, s => s, selected, null!, _ => Box())),
                Record.Exception(() => Tabs(items, s => s, selected, _ => Box(), null!)),
            ];
            names.AddRange(errors.Select(e => Assert.IsType<ArgumentNullException>(e).ParamName));
            return Box();
        });

        Assert.Equal(["items", "key", "selected", "tab", "content"], names);
    }

    /// <summary>
    /// Control+Tab to a tab whose content is made allocates nothing in the steady state (design §13.1, "What the implementation PRs
    /// measure").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected, the focus in "a"'s content; warmed up with the iterations, so every content is made.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Ctrl+Tab, or Ctrl+Shift+Tab by the
    ///   iteration's number, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ControlTab_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>());
        _ = scene.App.Focus(scene.X["a"]);

        void Step(int i)
        {
            _ = scene.App.Keyboard.Press(Key.Tab, (i & 7) < 5 ? KeyModifiers.Control : KeyModifiers.Control | KeyModifiers.Shift);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// The content of a set of tabs or a stepper fills the height the strip leaves, so that a list in it scrolls; where the set has no
    /// height, it is as tall as its content (the owner's decision in Issue #2003).
    /// </summary>
    /// <param name="stepper">Whether the part is a stepper.</param>
    /// <param name="orientation">Which way the strip runs.</param>
    /// <param name="height">The height of the column the part is in; 0 for none.</param>
    /// <param name="expected">The list's height.</param>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 wide, 300 high or as tall as its content, with the part and no size set on it. One tab of 40 x 20, whose
    ///   content is a list of 100 rows of 20.
    ///
    /// Steps:
    /// - Read the heights of the tab and the list, and how far the list scrolls.
    ///
    /// Expected:
    /// - 20; 280 under the tab and 300 beside it, in the column of 300, or 2,000 in the other; the rest of 2,000.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, SemanticsOrientation.Horizontal, 300, 280)]
    [InlineData(false, SemanticsOrientation.Vertical, 300, 300)]
    [InlineData(false, SemanticsOrientation.Horizontal, 0, 2_000)]
    [InlineData(false, SemanticsOrientation.Vertical, 0, 2_000)]
    [InlineData(true, SemanticsOrientation.Horizontal, 300, 280)]
    [InlineData(true, SemanticsOrientation.Vertical, 300, 300)]
    [InlineData(true, SemanticsOrientation.Horizontal, 0, 2_000)]
    [InlineData(true, SemanticsOrientation.Vertical, 0, 2_000)]
    public async Task Content_FillsTheHeightTheStripLeaves(bool stepper, SemanticsOrientation orientation, float height, float expected)
    {
        IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(["a"]);
        IReadOnlySignal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        Signal<string> selected = Signal.Create("a");
        Element tab = default;
        Element list = default;
        Element Tab() => tab = Box().Width(40).Height(20);
        Element List() => list = ListBox(rows, static i => i, new SelectionModel<int>(SelectionMode.Single), static _ => Box().Width(40).Height(20));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element column = Column(
                    stepper
                        ? Stepper(items, static s => s, selected, _ => Tab(), _ => List(), new StepperOptions<string> { Orientation = orientation })
                        : Tabs(items, static s => s, selected, _ => Tab(), _ => List(), new TabStripOptions<string> { Orientation = orientation })
                )
                .Width(400);
            return Row(height > 0 ? column.Height(height) : column).AlignItems(AlignItems.Start);
        });
        _ = app.PumpAndSettle();

        Assert.Equal(
            (20f, expected, 2_000 - expected),
            (app.Tree.GetRect(tab.Node).Height, app.Tree.GetRect(list.Node).Height, app.Tree.ScrollStateOf(list.Node)!.MaxOffset.Get().Y)
        );
    }

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; } = Signal.Create<IReadOnlyList<string>>(Abcd);

        public Signal<string> Selected { get; private set; } = null!;

        public Dictionary<string, Element> TabBoxes { get; } = [];

        public Dictionary<string, Element> Contents { get; } = [];

        public Dictionary<string, Element> X { get; } = [];

        public Dictionary<string, Element> Y { get; } = [];

        // The scene: the set of tabs alone.
        public static async Task<Scene> StartAsync(TabStripOptions<string> options, string selected = "a", StackOptions? stack = null)
        {
            var scene = new Scene { Selected = Signal.Create(selected) };
            scene.App = await HeadlessApp.StartAsync(() =>
                Tabs(
                    scene.Items,
                    s => s,
                    scene.Selected,
                    look => scene.TabBoxes[look.Item.Get()] = Box().Width(40).Height(20),
                    item =>
                    {
                        string k = item.Get();
                        if (k == "c")
                        {
                            return scene.Contents[k] = Box().Width(50).Height(20);
                        }

                        scene.X[k] = Box().Width(50).Height(20).Focusable();
                        scene.Y[k] = Box().Width(50).Height(20).Focusable();
                        return scene.Contents[k] = Column(scene.X[k], scene.Y[k]);
                    },
                    options,
                    stack
                )
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // A content's panel: its parent.
        public Element PanelOf(string k) => new(App.Tree, App.Tree.Nodes.GetRef(Contents[k].Node).Parent);

        // The focused node: a tab as "tab k", a box of a content as "k.x" or "k.y", else "other".
        public string Focused()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            foreach (string k in Abcd)
            {
                if (TabBoxes.TryGetValue(k, out Element tab) && tab.Node == focused)
                {
                    return $"tab {k}";
                }

                if (X.TryGetValue(k, out Element x) && x.Node == focused)
                {
                    return $"{k}.x";
                }

                if (Y.TryGetValue(k, out Element y) && y.Node == focused)
                {
                    return $"{k}.y";
                }
            }

            return "other";
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
