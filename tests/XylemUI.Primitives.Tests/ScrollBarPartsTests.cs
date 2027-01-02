using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The parts that put scroll bars over their own scroll container (row B10, design §13.1, "The parts that take scroll bars"): the
// list box, the tree, and the select's list. In a headless window of 800 × 600, whose OS setting hides scroll bars. Each part holds
// 100 rows 20 high in a box of 200 × 200, so the largest position is 1,800.
public sealed class ScrollBarPartsTests
{
    private static readonly IReadOnlyList<string> Hundred = [.. Enumerable.Range(0, 100).Select(i => $"i{i}")];

    /// <summary>
    /// A list box puts a vertical bar over its box, which its options show as they say: by the OS's setting by default, never with
    /// <see cref="ScrollBarVisibility.Never"/>, and always with <see cref="ScrollBarVisibility.Always"/>, keeping its room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of 100 rows: with no options, with a bar that never shows, and with one that always shows.
    ///
    /// Steps:
    /// - Read the scroll bars in the accessibility tree, the parent and the orientation of the first, and the width of the first row.
    ///
    /// Expected:
    /// - No options: one bar, a child of the list's box, vertical; the row 200 wide (the hidden bar lies over the rows). Never: no
    ///   bar; the row 200 wide. Always: one bar; the row 188 wide (the bar's 12 kept at the right).
    /// </remarks>
    /// <param name="visibility">The visibility the options give, or <see langword="null"/> for no options.</param>
    /// <param name="bars">The scroll bars expected in the accessibility tree.</param>
    /// <param name="rowWidth">The first row's width expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(null, 1, 200f)]
    [InlineData(ScrollBarVisibility.Never, 0, 200f)]
    [InlineData(ScrollBarVisibility.Always, 1, 188f)]
    public async Task ListBox_PutsItsBar_AsItsOptionsSay(ScrollBarVisibility? visibility, int bars, float rowWidth)
    {
        ListBoxOptions<string, string>? options = visibility is { } v
            ? new ListBoxOptions<string, string> { ScrollBars = new ScrollBarOptions { Visibility = v } }
            : null;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = ListBox(Signal.Create(Hundred), s => s, new SelectionModel<string>(SelectionMode.Single), Row, options).Width(200).Height(200)
        );
        _ = app.PumpAndSettle();

        IReadOnlyList<Element> found = app.FindByRole(SemanticsRole.ScrollBar);
        Element first = app.FindByRole(SemanticsRole.ListBoxItem)[0];

        Assert.Equal(bars, found.Count);
        if (bars > 0)
        {
            Assert.Equal(box.Node, app.Tree.Nodes.GetRef(found[0].Node).Parent);
            Assert.Equal(SemanticsOrientation.Vertical, app.AccessibilityOf(found[0]).Orientation);
        }

        Assert.Equal(rowWidth, app.Tree.GetRect(first.Node).Width);
    }

    /// <summary>
    /// A press on a list box's bar scrolls the list and leaves its focus and its selection alone: the list's own presses (selecting
    /// a row, starting a rubber band) do not see it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of 100 rows of the single mode with a bar that always shows (its thumb 30 long at the top), the row "i0" focused
    ///   and selected.
    ///
    /// Steps:
    /// - Press the track at (194, 150), below the thumb, and release it; settle.
    ///
    /// Expected:
    /// - The position is 160 (a page of 0.8 times the 200 viewport); the focus is on "i0", and the selection is "i0" alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListBox_PressOnTheBar_ScrollsAndKeepsTheFocusAndSelection()
    {
        var selection = new SelectionModel<string>(SelectionMode.Single);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = ListBox(
                    Signal.Create(Hundred),
                    s => s,
                    selection,
                    Row,
                    new ListBoxOptions<string, string> { ScrollBars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Always } }
                )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        NodeHandle row = app.FindByRole(SemanticsRole.ListBoxItem)[0].Node;
        _ = app.Focus(new Element(app.Tree, row));
        selection.Select("i0");
        _ = app.PumpAndSettle();

        app.Pointer.Move(194, 150);
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(160, app.Tree.ScrollOffsetOf(box.Node).Y);
        Assert.Equal(row, app.Tree.MainWindow.Focus.Focused);
        Assert.Equal((1, true), (selection.Count, selection.IsSelected("i0")));
    }

    /// <summary>
    /// A tree puts a vertical bar over its box, and passes its options' bars on to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree of 100 roots with no children: with no options, and with a bar that never shows.
    ///
    /// Steps:
    /// - Read the scroll bars in the accessibility tree, and the parent of the first.
    ///
    /// Expected:
    /// - No options: one bar, a child of the tree's box. Never: none.
    /// </remarks>
    /// <param name="never">Whether the options give a bar that never shows.</param>
    /// <param name="bars">The scroll bars expected in the accessibility tree.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Tree_PutsItsBar_AsItsOptionsSay(bool never, int bars)
    {
        IReadOnlySignal<IReadOnlyList<string>> none = Signal.Create<IReadOnlyList<string>>([]);
        TreeOptions<string, string>? options = never
            ? new TreeOptions<string, string> { ScrollBars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Never } }
            : null;
        Element tree = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            tree = Tree(
                    Signal.Create(Hundred),
                    s => s,
                    _ => none,
                    _ => false,
                    Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                    new SelectionModel<string>(SelectionMode.Single),
                    s => s,
                    _ => Box().Height(20),
                    options
                )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();

        IReadOnlyList<Element> found = app.FindByRole(SemanticsRole.ScrollBar);

        Assert.Equal(bars, found.Count);
        if (bars > 0)
        {
            Assert.Equal(tree.Node, app.Tree.Nodes.GetRef(found[0].Node).Parent);
        }
    }

    /// <summary>
    /// A virtualized list's bar is a child of the list in the accessibility tree, beside the rows it lays out: in a list box after its
    /// rows, as the node tree orders them; in a tree, which nests its rows, as its only child, its rows following in its outline
    /// (design §13.1, "The parts that take scroll bars"; design §4.4.1, "Virtualized lists").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of 100 rows 20 high, 200 × 200, with a bar that always shows; a tree of 100 roots with no children, the same.
    ///
    /// Steps:
    /// - Read the roles of the list box's children in the accessibility tree; read the roles of the tree's children and of its
    ///   outline.
    ///
    /// Expected:
    /// - The list box: list box items (the rows it lays out, at least the 10 that fill it), then one scroll bar, the last. The tree: one
    ///   scroll bar; its outline: tree items only, at least 10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Lists_HoldTheirBar_AmongTheirChildren_InTheAccessibilityTree()
    {
        var always = new ScrollBarOptions { Visibility = ScrollBarVisibility.Always };
        IReadOnlySignal<IReadOnlyList<string>> none = Signal.Create<IReadOnlyList<string>>([]);
        Element box = default;
        Element tree = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = ListBox(
                    Signal.Create(Hundred),
                    s => s,
                    new SelectionModel<string>(SelectionMode.Single),
                    Row,
                    new ListBoxOptions<string, string> { ScrollBars = always }
                )
                .Width(200)
                .Height(200);
            tree = Tree(
                    Signal.Create(Hundred),
                    s => s,
                    _ => none,
                    _ => false,
                    Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                    new SelectionModel<string>(SelectionMode.Single),
                    s => s,
                    _ => Box().Height(20),
                    new TreeOptions<string, string> { ScrollBars = always }
                )
                .Width(200)
                .Height(200);
            return XylemUI.Elements.Row(box, tree);
        });
        _ = app.PumpAndSettle();

        AccessibilityTree accessibility = app.AccessibilityTree();
        AccessibilityNode list = accessibility.Find(box.Node)!;
        AccessibilityNode nested = accessibility.Find(tree.Node)!;
        SemanticsRole[] listRoles = [.. list.Children.Select(c => c.Role)];
        SemanticsRole[] treeRoles = [.. nested.Children.Select(c => c.Role)];
        SemanticsRole[] outlineRoles = [.. nested.Outline.Select(c => c.Role)];

        Assert.Equal(SemanticsRole.ScrollBar, listRoles[^1]);
        Assert.InRange(listRoles.Length - 1, 10, 100);
        Assert.All(listRoles[..^1], role => Assert.Equal(SemanticsRole.ListBoxItem, role));
        Assert.Equal([SemanticsRole.ScrollBar], treeRoles);
        Assert.InRange(outlineRoles.Length, 10, 100);
        Assert.All(outlineRoles, role => Assert.Equal(SemanticsRole.TreeItem, role));
    }

    /// <summary>
    /// A select puts a vertical bar over its open list, as its options say.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of 20 options 20 high (400 in all, past the list's most height of 200), focused: with no options, and with a bar
    ///   that never shows.
    ///
    /// Steps:
    /// - Open the list with Enter; read the scroll bars in the accessibility tree, and whether the first is a child of the list.
    ///
    /// Expected:
    /// - No options: one bar, a child of the list (the node of the list box role). Never: none.
    /// </remarks>
    /// <param name="never">Whether the options give a bar that never shows.</param>
    /// <param name="bars">The scroll bars expected in the accessibility tree.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Select_PutsABarOverItsList_AsItsOptionsSay(bool never, int bars)
    {
        string[] many = [.. Enumerable.Range(0, 20).Select(i => $"o{i}")];
        SelectOptions<string>? options = never
            ? new SelectOptions<string> { ScrollBars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Never } }
            : null;
        Element select = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            select = Select(Signal.Create("o0"), many, _ => Box().Width(60).Height(20), options).Width(150)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(select);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        IReadOnlyList<Element> found = app.FindByRole(SemanticsRole.ScrollBar);

        Assert.Equal(bars, found.Count);
        if (bars > 0)
        {
            Assert.Equal(app.FindByRole(SemanticsRole.ListBox)[0].Node, app.Tree.Nodes.GetRef(found[0].Node).Parent);
        }
    }

    /// <summary>
    /// A wheel over a list box or a tree with its bar allocates nothing in the steady state, with the accessibility tree made: the
    /// bar's thumb moves and its range is read again on each frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box, or a tree, of 100 rows with a bar that always shows, scrolled to 400; the accessibility tree is made.
    ///
    /// Steps:
    /// - Warm up 100 steps; then 1,000 steps in the measuring helper: a wheel of 7 down or up over the rows by the step's index, a
    ///   settle, and the accessibility tree brought up to date. Read the position.
    ///
    /// Expected:
    /// - No allocation; the position is 400 or 407.
    /// </remarks>
    /// <param name="tree">Whether the part is a tree (a list that nests its rows) rather than a list box.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SteadyState_WheelWithTheBar_AllocatesNothing(bool tree)
    {
        var bars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Always };
        IReadOnlySignal<IReadOnlyList<string>> none = Signal.Create<IReadOnlyList<string>>([]);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = (
                tree
                    ? Tree(
                        Signal.Create(Hundred),
                        s => s,
                        _ => none,
                        _ => false,
                        Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                        new SelectionModel<string>(SelectionMode.Single),
                        s => s,
                        _ => Box().Height(20),
                        new TreeOptions<string, string> { ScrollBars = bars }
                    )
                    : ListBox(
                        Signal.Create(Hundred),
                        s => s,
                        new SelectionModel<string>(SelectionMode.Single),
                        Row,
                        new ListBoxOptions<string, string> { ScrollBars = bars }
                    )
            )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        app.Tree.ScrollStateOf(box.Node)!.ScrollTo(new Vector2(0, 400));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        void Step(int i)
        {
            app.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    100,
                    100,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    app.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: new Vector2(0, (i & 1) == 0 ? 7 : -7)
                )
            );
            _ = app.PumpAndSettle();
            _ = app.AccessibilityTree();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

        Assert.InRange(app.Tree.ScrollOffsetOf(box.Node).Y, 400, 407);
    }

    /// <summary>
    /// In right-to-left text, a list box's bar that always shows keeps its room at the left: the rows start after it, and the rubber
    /// band's look, placed in the rows' coordinates, still covers the rectangle the pointer drew (design §13.1, "The side of the bars
    /// in right-to-left text", question 18).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the locale "ar", an extended list box of 200 × 200 holding five rows 20 high (100 in all), with a band's look and a bar
    ///   that always shows (12 of room).
    ///
    /// Steps:
    /// - Read the first row's box. Press at (150, 180), below the rows, move to (60, 50), and settle; read the
    ///   look's box in the window. Release.
    ///
    /// Expected:
    /// - The row (12, 0, 188, 20), after the room (the rows do not fill the list, so the bar does not show, but its room stays); the
    ///   look (60, 50, 90, 130), from the press to the pointer.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListBox_RightToLeft_KeepsTheBarsRoomAtTheLeft_AndTheBandWhereItIsDrawn()
    {
        Element look = default;
        var options = new ListBoxOptions<string, string>
        {
            ScrollBars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Always },
            RubberBandLook = () => look = Box(),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Localization.Locale.Provide(Signal.Create(Locale.Parse("ar")), () =>
                ListBox(
                        Signal.Create<IReadOnlyList<string>>(["i0", "i1", "i2", "i3", "i4"]),
                        s => s,
                        new SelectionModel<string>(SelectionMode.Extended),
                        Row,
                        options
                    )
                    .Width(200)
                    .Height(200)
            )
        );
        _ = app.PumpAndSettle();

        Rect row = app.Tree.GetRect(app.FindByRole(SemanticsRole.ListBoxItem)[0].Node);
        app.Pointer.Move(150, 180);
        app.Pointer.Down(PointerButton.Left);
        app.Pointer.Move(60, 50);
        _ = app.PumpAndSettle();
        Rect band = app.Frames.WindowBox(look.Node);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(new Rect(12, 0, 188, 20), row);
        Assert.Equal(new Rect(60, 50, 90, 130), band);
    }

    private static Element Row(ListRowLook<string> look) => Box().Height(20);
}
