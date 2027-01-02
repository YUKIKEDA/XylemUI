using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The breadcrumb bar (row B5's sixth PR, design §13.1, "The navigation group", "BreadcrumbBar") in a headless window of 800 × 600.
// Unless a test says otherwise, the items are "r", "a", "b", "c", and "d", "r" the root and "d" the current page. Each item's look is
// a box of 50 × 20 that holds its text, the "…" button's content a box of 30 × 20, and each separator a box of 10 × 20, so that an
// item with its separator takes 60, the last item 50, and the "…" button with its separator 40. A focusable "editor" box of 60 × 20
// comes before the bar, which lies in a box whose width the test sets, and another focusable box, "other", after it.
public sealed class BreadcrumbBarTests
{
    /// <summary>
    /// The items that do not fit are hidden from the root on, the root among them, and the last item always shows; the "…" button
    /// shows while an item is hidden (design §13.1, "BreadcrumbBar", Q13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 300 wide.
    ///
    /// Steps:
    /// - Read the hidden items and whether the "…" button is hidden at 300, 200, 100, and 40.
    ///
    /// Expected:
    /// - At 300: none hidden, the button hidden. At 200: "r", "a", "b" (the button 40, "d" 50, "c" 60 fit in 150); at 100: "r" to
    ///   "c"; at 40: "r" to "c" still, as "d" is kept though it does not fit. The button shows at each of these.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_HidesFromTheRoot_AndKeepsTheLast()
    {
        await using Scene scene = await Scene.StartAsync(width: 300);
        var seen = new List<(string, bool)>();
        foreach (float width in (float[])[300, 200, 100, 40])
        {
            scene.Width.Set(width);
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.Hidden(), scene.IsHidden(scene.Ellipsis)));
        }

        Assert.Equal([(string.Empty, true), ("rab", false), ("rabc", false), ("rabc", false)], seen);
    }

    /// <summary>
    /// The "…" button opens a list below it of the hidden items, the one nearest the current page first, made with the item's look
    /// as not the current one; a click of an item there closes the list and calls the click with the item and its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 200 wide, so "r", "a", and "b" are hidden.
    ///
    /// Steps:
    /// - Click the "…" button; settle; read the items of the list, their roles and their looks' current state, and where the list
    ///   lies against the button. Click the list's "a"; settle; read the clicks and whether the list is open.
    ///
    /// Expected:
    /// - "b", "a", "r", list items, none current; the list's top at or below the button's bottom. The
    ///   click ("a", 1), and the list closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EllipsisList_ShowsTheHiddenItems_NearestFirst_AndAClickClosesIt()
    {
        await using Scene scene = await Scene.StartAsync(width: 200);
        scene.Made.Clear();
        scene.App.Pointer.Click(scene.Ellipsis);
        _ = scene.App.PumpAndSettle();
        (Element Node, BreadcrumbItemLook<string> Look)[] list = [.. scene.Made];
        string names = string.Concat(list.Select(m => m.Look.Item.Get()));
        bool anyCurrent = list.Any(m => m.Look.IsCurrent.Get());
        SemanticsRole[] roles = [.. list.Select(m => scene.App.AccessibilityOf(m.Node).Role)];
        Rect button = scene.App.Tree.GetRect(scene.Ellipsis.Node);
        Rect first = scene.App.AccessibilityOf(list[0].Node).Bounds;
        Rect anchor = scene.App.AccessibilityOf(scene.Ellipsis).Bounds;
        scene.App.Pointer.Click(list[1].Node);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("bar", names);
        Assert.False(anyCurrent);
        Assert.All(roles, role => Assert.Equal(SemanticsRole.ListItem, role));
        Assert.True(first.Y >= anchor.Y + button.Height, $"The list at {first}, the button at {anchor}.");
        Assert.Equal([("a", 1)], scene.Clicks);
        Assert.False(scene.App.AccessibilityOf(scene.Ellipsis).IsExpanded);
    }

    /// <summary>
    /// The "…" button's list lies below it, centered on it (WinUI's FlyoutPlacementMode::Bottom, BreadcrumbBarItem.cpp line 522; the
    /// owner's answer to question C5 on PR #1494); a list with no room on the left slides into the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 200 wide, so "r", "a", and "b" are hidden; the "…" button 30 wide and the list's items 50 wide.
    ///   Then the same with a box 100 wide left of the bar.
    ///
    /// Steps:
    /// - In each, click the "…" button; settle; read where the list's first item lies against the button.
    ///
    /// Expected:
    /// - With the box, the item's top at the button's bottom and its middle at the button's middle. Without it, the item's top at
    ///   the button's bottom and its left at the window's left edge.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EllipsisList_IsCenteredBelowTheButton_AndSlidesIntoTheWindow()
    {
        (Rect Item, Rect Button) centered = await ReadList(indent: 100);
        (Rect Item, Rect Button) edge = await ReadList(indent: 0);

        Assert.Equal(centered.Button.Y + centered.Button.Height, centered.Item.Y, 0.5);
        Assert.Equal(centered.Button.X + (centered.Button.Width / 2), centered.Item.X + (centered.Item.Width / 2), 0.5);
        Assert.Equal(edge.Button.Y + edge.Button.Height, edge.Item.Y, 0.5);
        Assert.Equal(0, edge.Item.X, 0.5);

        static async Task<(Rect Item, Rect Button)> ReadList(float indent)
        {
            await using Scene scene = await Scene.StartAsync(width: 200, indent: indent);
            scene.Made.Clear();
            scene.App.Pointer.Click(scene.Ellipsis);
            _ = scene.App.PumpAndSettle();
            return (scene.App.AccessibilityOf(scene.Made[0].Node).Bounds, scene.App.AccessibilityOf(scene.Ellipsis).Bounds);
        }
    }

    /// <summary>
    /// The "…" button's list flips above the button when there is no room for it below, still centered on it, as WinUI's popup falls
    /// back from Bottom to Top (the owner's answer to question C5 on PR #1494).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 200 wide, so "r", "a", and "b" are hidden, with a box 100 wide left of it; a box 540 high above
    ///   the editor, so that the bar lies from 560 to 580 in the window 600 high and the list of three items 20 high has 20 below it.
    ///
    /// Steps:
    /// - Click the "…" button; settle; read where the list's items lie against the button.
    ///
    /// Expected:
    /// - Three items, each above the button; the lowest item's bottom at the button's top, and its middle at the button's middle.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EllipsisList_WithNoRoomBelow_FlipsAboveTheButton()
    {
        await using Scene scene = await Scene.StartAsync(width: 200, indent: 100, above: 540);
        scene.Made.Clear();
        scene.App.Pointer.Click(scene.Ellipsis);
        _ = scene.App.PumpAndSettle();
        Rect button = scene.App.AccessibilityOf(scene.Ellipsis).Bounds;
        Rect[] list = [.. scene.Made.Select(m => scene.App.AccessibilityOf(m.Node).Bounds)];
        Rect lowest = list.MaxBy(static r => r.Y);

        Assert.Equal(560, button.Y, 0.5);
        Assert.Equal(3, list.Length);
        Assert.All(list, r => Assert.True(r.Y + r.Height <= button.Y + 0.5, $"{r} is not above {button}"));
        Assert.Equal(button.Y, lowest.Y + lowest.Height, 0.5);
        Assert.Equal(button.X + (button.Width / 2), lowest.X + (lowest.Width / 2), 0.5);
    }

    /// <summary>
    /// A press, Enter, and Space on an item, the last one too, call the click with the item and its place; Enter on an item of the
    /// "…" button's list does too and closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 200 wide.
    ///
    /// Steps:
    /// - Click "d"; focus "c" and press Enter, then Space. Focus the "…" button, press Enter, then Down and Enter in the list; read
    ///   the clicks and whether the list is open.
    ///
    /// Expected:
    /// - ("d", 4), ("c", 3), ("c", 3), ("a", 1); the list closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Items_Click_WithTheirPlaces_TheLastOneToo()
    {
        await using Scene scene = await Scene.StartAsync(width: 200);
        scene.App.Pointer.Click(scene.Item("d"));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Item("c"));
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Space);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Ellipsis);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([("d", 4), ("c", 3), ("c", 3), ("a", 1)], scene.Clicks);
        Assert.False(scene.App.AccessibilityOf(scene.Ellipsis).IsExpanded);
    }

    /// <summary>
    /// Tab stops once in the bar: from outside at the "…" button while it shows, else at the first item shown; the left and the
    /// right arrows move the focus between the button and the items shown and stop at the ends, where the action goes on to the
    /// ancestors; Shift+Tab leaves from the item that has the focus, and Tab comes back to the button (design §13.1, the table of
    /// the keys, Q14 and PR #1262's question 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 200 wide ("r", "a", "b" hidden). The editor focused. The box around the bar counts the bar's
    ///   actions that reach it.
    ///
    /// Steps:
    /// - Tab; Right; Right; Right; Left; Left; Left; Right; Shift+Tab; Tab; read the focus after each. Make the bar 300 wide; focus
    ///   the editor; Tab; read the focus.
    ///
    /// Expected:
    /// - "…", "c", "d", "d", "c", "…", "…", "c", "editor", "…"; then "r". The box got FocusNext at "d" and FocusPrevious at "…",
    ///   and nothing else.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_StopOnce_AndTheArrowsStopAtTheEnds()
    {
        await using Scene scene = await Scene.StartAsync(width: 200);
        _ = scene.App.Focus(scene.Editor);
        var seen = new List<string>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedName());
        }

        Press(Key.Tab);
        foreach (Key key in (Key[])[Key.Right, Key.Right, Key.Right, Key.Left, Key.Left, Key.Left, Key.Right])
        {
            Press(key);
        }

        Press(Key.Tab, KeyModifiers.Shift);
        Press(Key.Tab);
        scene.Width.Set(300);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Editor);
        Press(Key.Tab);

        Assert.Equal(["…", "c", "d", "d", "c", "…", "…", "c", "editor", "…", "r"], seen);
        Assert.Equal(["FocusNext", "FocusPrevious"], scene.Reached);
    }

    /// <summary>
    /// The arrows with Shift, and Home and End, are not the bar's: the key goes on to the ancestors and the focus stays (design
    /// §13.1, "測ること", the keys with Shift; PR #1262's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 300 wide, "b" focused. The box around the bar counts the keys that reach it and the bar's actions.
    ///
    /// Steps:
    /// - Shift+Left; Shift+Right; Home; End; read the focus after each.
    ///
    /// Expected:
    /// - "b" each time; the box got the four keys and no action.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_WithShift_AndHomeAndEnd_GoOnToTheAncestors()
    {
        await using Scene scene = await Scene.StartAsync(width: 300);
        _ = scene.App.Focus(scene.Item("b"));
        _ = scene.App.PumpAndSettle();
        var seen = new List<string>();
        (Key, KeyModifiers)[] presses =
        [
            (Key.Left, KeyModifiers.Shift),
            (Key.Right, KeyModifiers.Shift),
            (Key.Home, KeyModifiers.None),
            (Key.End, KeyModifiers.None),
        ];
        foreach ((Key key, KeyModifiers modifiers) in presses)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedName());
        }

        Assert.Equal(["b", "b", "b", "b"], seen);
        Assert.Equal([Key.Left, Key.Right, Key.Home, Key.End], scene.Keys);
        Assert.Empty(scene.Reached);
    }

    /// <summary>
    /// An item hidden while it has the focus gives it to the "…" button (design §13.1, "Overflow の仕組み", PR #1262's question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 300 wide; "b" focused.
    ///
    /// Steps:
    /// - Make the bar 200 wide; settle; read the focus.
    ///
    /// Expected:
    /// - The "…" button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenFocusedItem_GivesTheFocusToTheEllipsis()
    {
        await using Scene scene = await Scene.StartAsync(width: 300);
        _ = scene.App.Focus(scene.Item("b"));
        scene.Width.Set(200);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("…", scene.FocusedName());
    }

    /// <summary>
    /// An item is found by its place: when the items change, the node at a place stays, with its focus, and its look's item takes
    /// the new item; an item that becomes the last becomes the current page, with no separator.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items "r", "a", "b"; the bar 300 wide; "b" focused.
    ///
    /// Steps:
    /// - Read "a"'s current state, as its look and as assistive technology reads it, and whether its separator is hidden. Set the
    ///   items to "r", "a", "x"; settle; read the node at place 2, its look's item, and the focus. Set them to "r", "a"; settle;
    ///   read the same of "a".
    ///
    /// Expected:
    /// - "a" not current (None), its separator shown. Then the same node, "x", focused. Then "a" current (Page), its separator
    ///   hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Items_AreFoundByTheirPlaces()
    {
        await using Scene scene = await Scene.StartAsync(width: 300, items: ["r", "a", "b"]);
        Element third = scene.Item("b");
        _ = scene.App.Focus(third);
        (bool, SemanticsCurrent, bool) middle = scene.ReadCurrent("a");
        scene.Items.Set(["r", "a", "x"]);
        _ = scene.App.PumpAndSettle();
        bool same = scene.Item("x").Node == third.Node;
        bool focused = scene.App.Tree.MainWindow.Focus.Focused == third.Node;
        scene.Items.Set(["r", "a"]);
        _ = scene.App.PumpAndSettle();
        (bool, SemanticsCurrent, bool) last = scene.ReadCurrent("a");

        Assert.True(same);
        Assert.True(focused);
        Assert.Equal((true, SemanticsCurrent.Page, true), last);
        Assert.Equal((false, SemanticsCurrent.None, false), middle);
    }

    /// <summary>
    /// Assistive technology reads the bar as a navigation landmark, each item as a button with the name its look gives, the last as the
    /// current page, and the "…" button as a button named "More" that opens and closes; the separators are not read (design §13.1,
    /// the table of roles).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar 200 wide.
    ///
    /// Steps:
    /// - Read the bar, "c", "d", the "…" button, and a separator.
    ///
    /// Expected:
    /// - Navigation with no name; Button "c" not current; Button "d" current Page; Button "More", closed; the separator not in the
    ///   accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsANavigationOfButtons()
    {
        await using Scene scene = await Scene.StartAsync(width: 200);
        AccessibilityNodeInfo bar = scene.App.AccessibilityOf(scene.Bar);
        AccessibilityNodeInfo c = scene.App.AccessibilityOf(scene.Item("c"));
        AccessibilityNodeInfo d = scene.App.AccessibilityOf(scene.Item("d"));
        AccessibilityNodeInfo more = scene.App.AccessibilityOf(scene.Ellipsis);

        Assert.Equal((SemanticsRole.Navigation, null), (bar.Role, bar.Name));
        Assert.Equal((SemanticsRole.Button, "c", SemanticsCurrent.None), (c.Role, c.Name, c.Current));
        Assert.Equal((SemanticsRole.Button, "d", SemanticsCurrent.Page), (d.Role, d.Name, d.Current));
        Assert.Equal((SemanticsRole.Button, "More", (bool?)false), (more.Role, more.Name, more.IsExpanded));
        _ = Assert.Throws<InvalidOperationException>(() => scene.App.AccessibilityOf(scene.Separators[0]));
    }

    /// <summary>
    /// With no separator in the options, no item has one. (The "…" text with no icon is read by
    /// UiaTests.BreadcrumbBar_IsReadByUiaAsAGroupOfButtons: a text needs HarfBuzz, which this project does not load on Linux and
    /// macOS.)
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A bar of the items "r" and "a" with an icon for the "…" button and no separator, 30 wide, so that "r" is hidden.
    ///
    /// Steps:
    /// - Read the children of the box that holds "r".
    ///
    /// Expected:
    /// - One child, "r"'s look; the box hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoSeparator_LeavesEachItemAlone()
    {
        Element bar = default;
        Element root = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box(
                    bar = BreadcrumbBar(
                        Signal.Create<IReadOnlyList<string>>(["r", "a"]),
                        look =>
                        {
                            Element made = Look(look);
                            if (look.Item.Get() == "r")
                            {
                                root = made;
                            }

                            return made;
                        },
                        static (_, _) => { },
                        new BreadcrumbBarOptions { EllipsisIcon = static () => Box().Width(10).Height(20) }
                    )
                )
                .Width(30)
        );
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;
        NodeHandle rootSlot = tree.Nodes.GetRef(root.Node).Parent;

        Assert.Equal(1, Children(tree, rootSlot));
        Assert.True(tree.Nodes.GetRef(rootSlot).HidesSubtree);
    }

    /// <summary>
    /// The frames of a resize that hides and shows items, and those of the arrows along the bar, allocate nothing in the steady state
    /// (design §13.1, "測ること", item 5, "BreadcrumbBar の左右と幅の変化"), with no accessibility tree. The window's width drives
    /// the bar's here: a width set on a node copies its style, an allocation of the app's, not of the bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The five items; the bar as wide as a window 300 wide; warmed up with 100 rounds of the steps.
    ///
    /// Steps:
    /// - In the windows of <c>PerformanceAssert.DoesNotAllocate</c>: 1,000 window widths of 300 and 200 in turn (three items hidden
    ///   and shown), each settled; then, at 300 with "b" focused, 1,000 presses of Right and Left in turn, each settled.
    ///
    /// Expected:
    /// - No allocation; "c" focused after the last Right, and "r", "a", "b" hidden after a frame at 200.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ResizeAndArrows_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(width: 300, fillWindow: true);

        void Resize(int i)
        {
            scene.App.Resize((i & 1) == 0 ? 200 : 300, 100);
            _ = scene.App.PumpAndSettle();
        }

        void Arrow(int i)
        {
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? Key.Right : Key.Left);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Resize(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Resize);
        Resize(0);
        string hidden = scene.Hidden();
        Resize(1);
        _ = scene.App.Focus(scene.Item("b"));
        for (int i = 0; i < 100; i++)
        {
            Arrow(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("rab", hidden);
        Assert.Equal("c", scene.FocusedName());
    }

    /// <summary>
    /// The bar refuses null arguments, and is made only where a scope is current.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Call the bar with each argument null, then with all set and no scope.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> for each null; <see cref="InvalidOperationException"/> with no scope.
    /// </remarks>
    [UiFact]
    public void Arguments_AreChecked()
    {
        IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>([]);
        Func<BreadcrumbItemLook<string>, Element> look = static _ => Box();
        Action<string, int> click = static (_, _) => { };

        _ = Assert.Throws<ArgumentNullException>(() => BreadcrumbBar(null!, look, click));
        _ = Assert.Throws<ArgumentNullException>(() => BreadcrumbBar(items, null!, click));
        _ = Assert.Throws<ArgumentNullException>(() => BreadcrumbBar(items, look, null!));
        _ = Assert.Throws<InvalidOperationException>(() => BreadcrumbBar(items, look, click));
    }

    // An item's look: a box with no text, as a text needs HarfBuzz, which this project does not load on Linux and macOS; named by
    // the item it shows.
    private static Element Look(BreadcrumbItemLook<string> look) =>
        Box().Width(50).Height(20).Accessible(Computed.Create(() => new AccessibilityInfo { Name = look.Item.Get() }));

    private static int Children(UiTree tree, NodeHandle node)
    {
        int count = 0;
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            count++;
        }

        return count;
    }

    // A window with the editor, the bar in a box whose width the test sets, and another focusable box.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly bool _fillWindow;
        private readonly float _indent;
        private readonly float _above;

        private Scene(float width, IReadOnlyList<string> items, bool fillWindow, float indent, float above) =>
            (Width, Items, _fillWindow, _indent, _above) = (Signal.Create(width), Signal.Create(items), fillWindow, indent, above);

        public HeadlessApp App { get; private set; } = null!;

        public Signal<float> Width { get; }

        public Signal<IReadOnlyList<string>> Items { get; }

        public Element Editor { get; private set; }

        public Element Other { get; private set; }

        public Element Bar { get; private set; }

        public Element Ellipsis { get; private set; }

        // Every look made, in the order made: the bar's and the list's.
        public List<(Element Node, BreadcrumbItemLook<string> Look)> Made { get; } = [];

        // The separators made, in the order made.
        public List<Element> Separators { get; } = [];

        public List<(string Item, int Index)> Clicks { get; } = [];

        // The names of the bar's actions that reached the box around it.
        public List<string> Reached { get; } = [];

        // The keys that reached the box around the bar.
        public List<Key> Keys { get; } = [];

        // With fillWindow, the bar is as wide as the window, which starts as wide as the width, 100 high. With an indent, a box that
        // wide is left of the bar. With above, a box that high is above the editor.
        public static async Task<Scene> StartAsync(
            float width,
            IReadOnlyList<string>? items = null,
            bool fillWindow = false,
            float indent = 0,
            float above = 0
        )
        {
            var scene = new Scene(width, items ?? ["r", "a", "b", "c", "d"], fillWindow, indent, above);
            scene.App = await HeadlessApp.StartAsync(scene.Build, fillWindow ? new HeadlessOptions { Width = width, Height = 100 } : null);
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // The bar's item whose look shows the item now.
        public Element Item(string name) => InBar().Last(m => m.Look.Item.Get() == name).Node;

        // The bar's items the layout hid, in order.
        public string Hidden() => string.Concat(InBar().Where(m => IsHidden(m.Node)).Select(m => m.Look.Item.Get()));

        // Whether the node or an ancestor hides its subtree.
        public bool IsHidden(Element element)
        {
            for (NodeHandle at = element.Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.Tree.Nodes.GetRef(at).HidesSubtree)
                {
                    return true;
                }
            }

            return false;
        }

        public string FocusedName()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            if (focused == Editor.Node)
            {
                return "editor";
            }

            if (focused == Other.Node)
            {
                return "other";
            }

            if (focused == Ellipsis.Node)
            {
                return "…";
            }

            foreach ((Element node, BreadcrumbItemLook<string> look) in InBar())
            {
                if (node.Node == focused)
                {
                    return look.Item.Get();
                }
            }

            return "?";
        }

        // An item's current state, as its look and as assistive technology reads it, and whether its separator is hidden.
        public (bool Look, SemanticsCurrent Read, bool SeparatorHidden) ReadCurrent(string name)
        {
            Element item = Item(name);
            BreadcrumbItemLook<string> look = InBar().Last(m => m.Node.Node == item.Node).Look;
            NodeHandle separator = App.Tree.Nodes.GetRef(item.Node).NextSibling;
            return (look.IsCurrent.Get(), App.AccessibilityOf(item).Current, App.Tree.Nodes.GetRef(separator).HidesSubtree);
        }

        // The looks made for the bar's items that are alive, in the order made; the list's lie in its popup, outside the bar.
        private IEnumerable<(Element Node, BreadcrumbItemLook<string> Look)> InBar() =>
            Made.Where(m => App.Tree.Nodes.IsAlive(m.Node.Node) && IsIn(m.Node.Node, Bar.Node));

        private bool IsIn(NodeHandle node, NodeHandle ancestor)
        {
            for (NodeHandle at = node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
        }

        private Element Build()
        {
            Editor = Box().Width(60).Height(20).Focusable();
            Other = Box().Width(60).Height(20).Focusable();
            Bar = BreadcrumbBar(
                Items,
                look =>
                {
                    Element made = Look(look);
                    Made.Add((made, look));
                    return made;
                },
                (item, index) => Clicks.Add((item, index)),
                new BreadcrumbBarOptions
                {
                    EllipsisIcon = () => Box().Width(30).Height(20),
                    Separator = () =>
                    {
                        Element separator = Box().Width(10).Height(20);
                        Separators.Add(separator);
                        return separator;
                    },
                }
            );
            UiTree tree = Bar.Tree!;
            Ellipsis = new Element(tree, tree.Nodes.GetRef(tree.Nodes.GetRef(Bar.Node).FirstChild).FirstChild);
            Element holder = Box(Bar)
                .OnActionsOf<BreadcrumbBarAction>((in ActionEvent<BreadcrumbBarAction> e) => Reached.Add(e.Action.GetType().Name))
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => Keys.Add(e.Key));
            if (!_fillWindow)
            {
                _ = Effect.Create(() => holder.Width(Width.Get()));
            }

            Element line = _indent > 0 ? Row(Box().Width(_indent).Height(20), holder) : holder;
            return _above > 0 ? Column(Box().Height(_above), Editor, line, Other) : Column(Editor, line, Other);
        }
    }
}
