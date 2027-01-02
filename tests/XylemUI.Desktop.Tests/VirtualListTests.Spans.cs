using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The items of a strip of spans in a list's rows (row V2D's third implementation PR, design §3.4, "列をまたぐ項目", the owner's answers
// of Issue #2021, comments 8087789595 and 8087951735): a strip makes the items whose span meets the list's visible part across and its
// cache extent, less the frozen columns' part, each at its place; and a child of an item can stay at the visible start of its span.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// A strip makes the items whose span meets the range only, each at its start and as wide as its length, and is as wide as its
    /// items reach.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 50 strips 20 high in a box 400 x 300 that scrolls along both axes, the cache extent 250; each strip with 1,000
    ///   items, the item i from i x 100 for 50.
    ///
    /// Steps:
    /// - Settle; count strip 0's items; read the box of its item 3, strip 0's width, and the largest position across.
    ///
    /// Expected:
    /// - 7 items (those that start before 650, the viewport's 400 and the cache's 250); the item at x 300 and 50 wide, as tall as its
    ///   own height 10; the strip 99,950 wide; the largest position 99,550.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces()
    {
        var scene = new SpanScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();

        Rect item = RectOf(app, "e0_3");

        Assert.Equal(7, CellsOf(app, "s0"));
        Assert.Equal((300f, 0f, 50f, 10f), (item.X, item.Y, item.Width, item.Height));
        Assert.Equal(99_950, RectOf(app, "s0").Width);
        Assert.Equal(99_550, scene.State.Scroll.MaxOffset.Get().X);
    }

    /// <summary>
    /// A strip with a border puts its items inside the whole pixels the border is drawn with (row W3, design §6.1.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/> at 150 %, each with a border of 1, which is
    ///   2 pixels: 4/3.
    ///
    /// Steps:
    /// - Settle; read the box of strip 0's item 3, and strip 0's width.
    ///
    /// Expected:
    /// - The item is 4/3 to the right of x 300 and 4/3 below the strip's top, 50 wide; the strip is 99,950 and two borders wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_StripWithABorder_PutsItsItemsInsideTheBordersPixels()
    {
        var scene = new SpanScene(border: 1);
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build, new HeadlessOptions { Scale = 1.5f });
        _ = app.PumpAndSettle();

        Rect item = RectOf(app, "e0_3");

        Assert.Equal(300 + (4 / 3f), item.X, 0.001f);
        Assert.Equal(4 / 3f, item.Y, 0.001f);
        Assert.Equal(50, item.Width);
        Assert.Equal(99_950 + (8 / 3f), RectOf(app, "s0").Width, 0.02f);
    }

    /// <summary>
    /// A scroll across that makes the same items makes and lays out nothing, and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, scrolled to 40 across and settled; the
    ///   items made counted; the tree's layout runs counted.
    ///
    /// Steps:
    /// - Wheel 4 px right, settle; wheel 4 px left, settle. Then 1,000 iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>: wheel 4 px right or left by the iteration's number, and settle.
    ///
    /// Expected:
    /// - The position moved and came back; no item made, no layout run; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_ScrollAcrossWithTheSameItems_DoesNothingAndAllocatesNothing()
    {
        var scene = new SpanScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        scene.State.Scroll.ScrollTo(new Vector2(40, 0));
        _ = app.PumpAndSettle();
        int made = scene.Made;
        int runs = 0;
        app.Tree.LayoutRunHook = _ => runs++;
        void Step(int index) => Wheel(app, new Vector2(index % 2 == 0 ? 4 : -4, 0));

        Step(0);
        float moved = scene.State.Scroll.Offset.Get().X;
        Step(1);

        Assert.Equal(44, moved);
        Assert.Equal(40, scene.State.Scroll.Offset.Get().X);
        Assert.Equal(made, scene.Made);
        Assert.Equal(0, runs);
        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// A scroll across that brings an item into the range makes only that item, keeps the nodes of the items that stay, and takes out
    /// those that leave; an item that ends at the range's start is not made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, settled; the items made counted.
    ///
    /// Steps:
    /// - Read the node of strip 0's item 3. Scroll to 60 across; settle; read the items made since, and the node. Scroll to 400;
    ///   settle; count strip 0's items, look for its items 1 and 2, and read the node and the box of its item 10.
    ///
    /// Expected:
    /// - At 60, one item made for each strip made (item 7, which starts at 700, before 710), the same node. At 400 (from 150 to 1,050):
    ///   9 items, 2 to 10; no item 1, which ends at 150; the same node of item 3; item 10 at x 1,000 in its strip.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_ScrollAcrossAnEdge_MakesOnlyTheNewItems()
    {
        var scene = new SpanScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        NodeHandle kept = app.Find("e0_3").Node;
        int strips = ChildrenOf(app, app.Tree.Nodes.GetRef(app.Find("s0").Node).Parent);
        int made = scene.Made;

        scene.State.Scroll.ScrollTo(new Vector2(60, 0));
        _ = app.PumpAndSettle();
        int firstMade = scene.Made - made;
        NodeHandle firstNode = app.Find("e0_3").Node;
        scene.State.Scroll.ScrollTo(new Vector2(400, 0));
        _ = app.PumpAndSettle();

        Assert.Equal(strips, firstMade);
        Assert.Equal(kept, firstNode);
        Assert.Equal(9, CellsOf(app, "s0"));
        Assert.Empty(app.FindAll("e0_1"));
        Assert.Single(app.FindAll("e0_2"));
        Assert.Equal(kept, app.Find("e0_3").Node);
        Assert.Equal(1_000, app.Tree.Nodes.GetRef(app.Find("e0_10").Node).Layout.Rect.X);
    }

    /// <summary>
    /// A strip of 100,000 items makes only those of the range, at the start and far into the strip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, strip 0 with 100,000 items, the item i
    ///   from i x 10 for 10.
    ///
    /// Steps:
    /// - Settle; count strip 0's items. Scroll to 500,000 across; settle; count them, and look for items 49,974, 49,975, 50,064, and
    ///   50,065.
    ///
    /// Expected:
    /// - 65 items at the start (to 650); 90 items far in (from 499,750 to 500,650): 49,975 to 50,064.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_AStripOf100000Items_MakesOnlyThoseOfTheRange()
    {
        var scene = new SpanScene(items: static row => row == 0 ? 100_000 : 10, place: static (_, i) => new SpanPlace(i * 10, 10));
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        int start = CellsOf(app, "s0");

        scene.State.Scroll.ScrollTo(new Vector2(500_000, 0));
        _ = app.PumpAndSettle();

        Assert.Equal(65, start);
        Assert.Equal(90, CellsOf(app, "s0"));
        Assert.Empty(app.FindAll("e0_49974"));
        Assert.Single(app.FindAll("e0_49975"));
        Assert.Single(app.FindAll("e0_50064"));
        Assert.Empty(app.FindAll("e0_50065"));
    }

    /// <summary>
    /// The places are read again when a signal they read changes, as a time scale's width, and the items move with no change of the
    /// items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, the item i from i x a scale for 50, the
    ///   scale a signal at 100.
    ///
    /// Steps:
    /// - Settle; set the scale to 200; settle; count strip 0's items, and read the place of its item 3 in the strip.
    ///
    /// Expected:
    /// - 4 items (those that start before 650: 0, 200, 400, and 600); item 3 at x 600.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_APlaceThatReadsASignal_IsReadAgainWhenItChanges()
    {
        Signal<float> scale = Signal.Create(100f);
        var scene = new SpanScene(place: (_, i) => new SpanPlace(i * scale.Get(), 50));
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();

        scale.Set(200);
        _ = app.PumpAndSettle();

        Assert.Equal(4, CellsOf(app, "s0"));
        Assert.Equal(600, app.Tree.Nodes.GetRef(app.Find("e0_3").Node).Layout.Rect.X);
    }

    /// <summary>
    /// An item of length 0 is made while its start is in the range, which holds its start and not its end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, strip 0 with two items of length 0, item
    ///   0 at -250 and item 1 at 650; the range from -250 to 650.
    ///
    /// Steps:
    /// - Settle; look for the two items. Scroll to 1 across (the range from -249 to 651); settle; look for them.
    ///
    /// Expected:
    /// - At 0, item 0 alone; at 1, item 1 alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_AnItemOfLengthZero_IsMadeWhileItsStartIsInTheRange()
    {
        var scene = new SpanScene(items: static _ => 2, place: static (_, i) => new SpanPlace(i == 0 ? -250 : 650, 0));
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        (int, int) before = (app.FindAll("e0_0").Count, app.FindAll("e0_1").Count);

        scene.State.Scroll.ScrollTo(new Vector2(1, 0));
        _ = app.PumpAndSettle();

        Assert.Equal((1, 0), before);
        Assert.Equal((0, 1), (app.FindAll("e0_0").Count, app.FindAll("e0_1").Count));
    }

    /// <summary>
    /// A place whose start is not finite, or whose length is negative or not finite, throws, and the error goes to the app's report
    /// of errors, as a render's does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 400 x 300 that scrolls along both axes, holding a vertical list of one row: a column of three strips, each with one
    ///   item, at (NaN, 10), (0, -1), and (0, infinity).
    ///
    /// Steps:
    /// - Settle; take the errors reported.
    ///
    /// Expected:
    /// - Three, each an <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_ABadPlace_Throws()
    {
        var state = new VirtualListState();
        SpanPlace[] bad = [new(float.NaN, 10), new(0, -1), new(0, float.PositiveInfinity)];
        Element Strip(SpanPlace place) =>
            Box().VirtualSpans(state, Signal.Create<IReadOnlyList<int>>([0]), static i => i, _ => place, static _ => Box());
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(400)
                .Height(300)
                .Overflow(Overflow.Scroll, Overflow.Scroll)
                .VirtualFor(
                    Signal.Create<IReadOnlyList<int>>([0]),
                    static r => r,
                    _ => Column(Strip(bad[0]), Strip(bad[1]), Strip(bad[2])),
                    state,
                    new VirtualOptions { Axis = ScrollAxis.Vertical }
                )
        );
        _ = app.PumpAndSettle();

        IReadOnlyList<ErrorReport> reports = app.TakeExceptions();

        Assert.Equal(3, reports.Count);
        Assert.All(reports, r => Assert.IsType<InvalidOperationException>(r.Exception));
    }

    /// <summary>
    /// An item with the focus stays after its span leaves the range, neither laid out nor drawn, and is the same node when it comes
    /// back; it goes when the focus leaves it outside the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, whose items of strip 0 are focusable;
    ///   settled; the focus on item 1 (from 100 for 50), whose node is read.
    ///
    /// Steps:
    /// - Scroll to 2,000 across (the range from 1,750 to 2,650); settle; count strip 0's items, and read the kept item's node and
    ///   rectangle and the place of item 20. Scroll back to 0; settle; read the node and its place. Scroll to 2,000 again; settle; move
    ///   the focus to item 20; settle; look for item 1.
    ///
    /// Expected:
    /// - 10 items (the range's 9, items 18 to 26, and the kept one); the same node, with an empty rectangle; item 20 at x 2,000. Back
    ///   at 0: the same node, at x 100. After the focus moved: no item 1, and 9 items.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_AFocusedItemOutsideTheRange_StaysAndComesBackTheSameNode()
    {
        var scene = new SpanScene(decorate: static (row, _, item) => row == 0 ? item.Focusable() : item);
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.Find("e0_1")));
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find("e0_1").Node;

        scene.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        int itemsAway = CellsOf(app, "s0");
        NodeHandle keptAway = app.Find("e0_1").Node;
        Rect rectAway = app.Tree.Nodes.GetRef(keptAway).Layout.Rect;
        float item20 = app.Tree.Nodes.GetRef(app.Find("e0_20").Node).Layout.Rect.X;
        scene.State.Scroll.ScrollTo(Vector2.Zero);
        _ = app.PumpAndSettle();
        NodeHandle back = app.Find("e0_1").Node;
        float backX = app.Tree.Nodes.GetRef(back).Layout.Rect.X;
        scene.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.Find("e0_20")));
        _ = app.PumpAndSettle();

        Assert.Equal(10, itemsAway);
        Assert.Equal(node, keptAway);
        Assert.Equal(default, rectAway);
        Assert.Equal(2_000, item20);
        Assert.Equal(node, back);
        Assert.Equal(100, backX);
        Assert.Empty(app.FindAll("e0_1"));
        Assert.Equal(9, CellsOf(app, "s0"));
    }

    /// <summary>
    /// The items made are the strip's children in the items' order, not in the order of their starts, and Tab and the
    /// accessibility tree follow that order (design §3.4, "列をまたぐ項目", derived from the decision of Issue #1788).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, strip 0 with 3 focusable items, each a
    ///   group for assistive technology, the item i from (2 − i) x 100 for 50: their starts fall as their indices rise.
    ///
    /// Steps:
    /// - Settle; read strip 0's children, and the places of the items' nodes among their parent's children in the accessibility tree.
    ///   Focus item 0; press Tab twice, reading the focused node after each press.
    ///
    /// Expected:
    /// - The children e0_0, e0_1, e0_2, at x 200, 100, 0; the accessibility nodes in the same order; Tab goes to e0_1, then e0_2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_TheItemsOrder_IsTheChildrenTabAndReadingOrder_NotTheStartsOrder()
    {
        var scene = new SpanScene(
            items: static row => row == 0 ? 3 : 10,
            place: static (r, i) => r == 0 ? new SpanPlace((2 - i) * 100, 50) : new SpanPlace(i * 100, 50),
            decorate: static (row, i, item) =>
                row == 0 ? item.Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = $"item {i}" }) : item
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        var children = new List<(string?, float)>();
        for (
            NodeHandle child = app.Tree.Nodes.GetRef(app.Find("s0").Node).FirstChild;
            !child.IsNone;
            child = app.Tree.Nodes.GetRef(child).NextSibling
        )
        {
            children.Add((app.Tree.TestIdOf(child), app.Tree.Nodes.GetRef(child).Layout.Rect.X));
        }

        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode[] nodes = [.. Enumerable.Range(0, 3).Select(i => tree.Find(app.Find($"e0_{i}").Node)!)];
        int[] places = [.. nodes.Select(node => node.Parent!.Children.IndexOf(node))];
        Assert.True(app.Focus(app.Find("e0_0")));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle first = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle second = app.Tree.MainWindow.Focus.Focused;

        Assert.Equal([("e0_0", 200f), ("e0_1", 100f), ("e0_2", 0f)], children);
        Assert.Same(nodes[0].Parent, nodes[2].Parent);
        Assert.True(places[0] < places[1] && places[1] < places[2]);
        Assert.Equal((app.Find("e0_1").Node, app.Find("e0_2").Node), (first, second));
    }

    /// <summary>
    /// From right to left, a strip's starts count from its left, as a table's columns do (design §3.4, "列をまたぐ項目", derived): the
    /// item at the start 0 is at the strip's left, and the items are not mirrored.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/> in the locale "ar", whose text runs from
    ///   right to left.
    ///
    /// Steps:
    /// - Settle; read the boxes in the window of strip 0 and of its items 0 and 1.
    ///
    /// Expected:
    /// - Item 0 at the strip's left, item 1 100 to its right, each 50 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_RightToLeft_CountTheStartsFromTheStripsLeft()
    {
        var scene = new SpanScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Localization.Locale.Provide(Signal.Create(Locale.Parse("ar")), scene.Build));
        _ = app.PumpAndSettle();

        Rect strip = app.Frames.WindowBox(app.Find("s0").Node);
        Rect item0 = app.Frames.WindowBox(app.Find("e0_0").Node);
        Rect item1 = app.Frames.WindowBox(app.Find("e0_1").Node);

        Assert.Equal((strip.X, 50f), (item0.X, item0.Width));
        Assert.Equal((strip.X + 100, 50f), (item1.X, item1.Width));
    }

    /// <summary>
    /// An item whose KeepAlive signal is true stays outside the range; the frame after the signal turns false takes it out, and the
    /// item is made anew when it comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, whose item 1 of strip 0 is kept by a signal
    ///   that is true; settled; its node read.
    ///
    /// Steps:
    /// - Scroll to 2,000 across; settle; read the item's node. Set the signal false; settle; look for it and count strip 0's items.
    ///   Scroll back to 0; settle; read the item's node.
    ///
    /// Expected:
    /// - The same node outside the range; none after the signal turned false, with 9 items; back at 0, a new node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_AKeptItemGoes_WhenItsSignalTurnsFalse()
    {
        Signal<bool> keep = Signal.Create(true);
        var scene = new SpanScene(decorate: (row, i, item) => row == 0 && i == 1 ? item.KeepAlive(keep) : item);
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find("e0_1").Node;

        scene.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        NodeHandle away = app.Find("e0_1").Node;
        keep.Set(false);
        _ = app.PumpAndSettle();
        int found = app.FindAll("e0_1").Count;
        int items = CellsOf(app, "s0");
        scene.State.Scroll.ScrollTo(Vector2.Zero);
        _ = app.PumpAndSettle();

        Assert.Equal(node, away);
        Assert.Equal(0, found);
        Assert.Equal(9, items);
        Assert.NotEqual(node, app.Find("e0_1").Node);
    }

    /// <summary>
    /// An item that holds the pointer's capture stays outside the range while the button is down, and goes after its release, which
    /// asks for a frame for that.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, whose item 1 of strip 0 captures the
    ///   pointer on a press; settled; its node read.
    ///
    /// Steps:
    /// - Press on the item and hold; scroll to 2,000 across; settle; read the item's node. Release; read whether a frame is asked for;
    ///   settle; look for the item.
    ///
    /// Expected:
    /// - The same node while the button is down; a frame asked for; none after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_AnItemHoldingTheCapture_StaysUntilTheRelease()
    {
        var scene = new SpanScene(
            decorate: static (row, i, item) =>
                row == 0 && i == 1 ? item.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(item)) : item
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find("e0_1").Node;
        (int x, int y) = app.CenterOf(app.Find("e0_1"));

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        scene.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        NodeHandle held = app.Find("e0_1").Node;
        app.Pointer.Up();
        bool asked = app.Frames.IsFrameRequested;
        _ = app.PumpAndSettle();

        Assert.Equal(node, held);
        Assert.True(asked);
        Assert.Empty(app.FindAll("e0_1"));
    }

    /// <summary>
    /// With the list's first column frozen, the range of a strip in the next column starts at the frozen column's end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, each the cell of the second of two columns
    ///   (200 and 100,000 wide) of its row, the first column frozen.
    ///
    /// Steps:
    /// - Scroll to 1,000 across; settle; look for strip 0's items 7, 8, 14, and 15.
    ///
    /// Expected:
    /// - The range is from 750 to 1,450 in the strip (the position 1,000, past the frozen 200, less the cache's 250, and the strip at
    ///   200 in its row): no item 7, which ends at 750; items 8 and 14; no item 15, which starts at 1,500.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_WithAFrozenColumn_TheRangeStartsAtItsEnd()
    {
        var scene = new SpanScene(frozen: true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();

        scene.State.Scroll.ScrollTo(new Vector2(1_000, 0));
        _ = app.PumpAndSettle();

        Assert.Equal((0, 1, 1, 0), (app.FindAll("e0_7").Count, app.FindAll("e0_8").Count, app.FindAll("e0_14").Count, app.FindAll("e0_15").Count));
    }

    /// <summary>
    /// A child marked to stay at the visible start of its item does not move while the item's start shows, stays at the viewport's
    /// start after it, and leaves with the item's end; a press where it is drawn goes to it, and its box for assistive technology is
    /// where it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_StripMakesTheItemsThatMeetTheRange_AtTheirPlaces"/>, strip 0 with one item from 300 for 200
    ///   (the other strips keep the list as wide as theirs), holding a title 50 x 10 marked to stay, which logs its presses and is a group for assistive technology.
    ///
    /// Steps:
    /// - Settle; read the title's window box. Scroll to 350 across; settle; read the box and the box for assistive technology. Scroll to
    ///   352, which makes no item; settle; read both boxes; click the title's center. Scroll to 460; settle; read the window box.
    ///
    /// Expected:
    /// - At 0, x 300; at 350, x 0 in both boxes; at 352, x 0 in both; the press logged by the title; at 460, x -10 (the title's end at
    ///   the item's end, 40).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_APinnedChild_StaysAtTheVisibleStart_WhereItIsHitAndRead()
    {
        var log = new List<string>();
        var scene = new SpanScene(
            items: static row => row == 0 ? 1 : 1_000,
            place: static (r, i) => r == 0 ? new SpanPlace(300, 200) : new SpanPlace(i * 100, 50),
            title: () =>
                Box()
                    .Width(50)
                    .Height(10)
                    .TestId("title")
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "title" })
                    .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add("title"))
                    .PinToSpanStart()
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        float start = RectOf(app, "title").X;

        scene.State.Scroll.ScrollTo(new Vector2(350, 0));
        _ = app.PumpAndSettle();
        (float, float) stuck = (RectOf(app, "title").X, app.AccessibilityOf(app.Find("title")).Bounds.X);
        scene.State.Scroll.ScrollTo(new Vector2(352, 0));
        _ = app.PumpAndSettle();
        (float, float) within = (RectOf(app, "title").X, app.AccessibilityOf(app.Find("title")).Bounds.X);
        app.Pointer.Click(app.Find("title"));
        _ = app.PumpAndSettle();
        scene.State.Scroll.ScrollTo(new Vector2(460, 0));
        _ = app.PumpAndSettle();

        Assert.Equal(300, start);
        Assert.Equal((0f, 0f), stuck);
        Assert.Equal((0f, 0f), within);
        Assert.Equal(["title"], log);
        Assert.Equal(-10, RectOf(app, "title").X);
    }

    /// <summary>
    /// With the list's first column frozen, a pinned child stays at the frozen column's end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_WithAFrozenColumn_TheRangeStartsAtItsEnd"/> (the strip at 200 in its row, after the frozen
    ///   column), strip 0 with the item and the title of <see cref="Spans_APinnedChild_StaysAtTheVisibleStart_WhereItIsHitAndRead"/>.
    ///
    /// Steps:
    /// - Settle; scroll to 350 across; settle; read the title's window box.
    ///
    /// Expected:
    /// - x 200, the frozen column's end (the item at 500 in the row, 150 in the viewport, its title moved by 50).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_APinnedChildWithAFrozenColumn_StaysAtItsEnd()
    {
        var scene = new SpanScene(
            frozen: true,
            items: static row => row == 0 ? 1 : 1_000,
            place: static (r, i) => r == 0 ? new SpanPlace(300, 200) : new SpanPlace(i * 100, 50),
            title: static () => Box().Width(50).Height(10).TestId("title").PinToSpanStart()
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();

        scene.State.Scroll.ScrollTo(new Vector2(350, 0));
        _ = app.PumpAndSettle();

        Assert.Equal(200, RectOf(app, "title").X);
    }

    /// <summary>
    /// A scroll across with a pinned child that moves lays nothing out and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_APinnedChild_StaysAtTheVisibleStart_WhereItIsHitAndRead"/>, scrolled to 400 across and settled;
    ///   the tree's layout runs counted.
    ///
    /// Steps:
    /// - 20 wheels of 4 px right or left by turns, each settled; then 1,000 such iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>.
    ///
    /// Expected:
    /// - No layout run; the title at x 0 after an even number of wheels; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_ScrollWithAPinnedChild_LaysNothingOutAndAllocatesNothing()
    {
        var scene = new SpanScene(
            items: static row => row == 0 ? 1 : 1_000,
            place: static (r, i) => r == 0 ? new SpanPlace(300, 200) : new SpanPlace(i * 100, 50),
            title: static () => Box().Width(50).Height(10).TestId("title").PinToSpanStart()
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        scene.State.Scroll.ScrollTo(new Vector2(400, 0));
        _ = app.PumpAndSettle();
        int runs = 0;
        app.Tree.LayoutRunHook = _ => runs++;
        void Step(int index) => Wheel(app, new Vector2(index % 2 == 0 ? 4 : -4, 0));

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.Equal(0, runs);
        Assert.Equal(0, RectOf(app, "title").X);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    // 50 strips 20 high in a box 400 x 300 that scrolls along both axes (the list's cache extent 250): each strip the row itself, or,
    // with a frozen column, the cell of the second of two columns (200 and 100,000 wide) of a table's row, the first frozen. Strip r
    // has the test ID "s{r}" and the given number of items, 1,000 unless given; the item i is a box 10 high from i x 100 for 50 unless
    // placed otherwise, with the test ID "e{r}_{i}"; an item of strip 0 holds the title when one is given. The items made are
    // counted.
    private sealed class SpanScene(
        Func<int, int>? items = null,
        Func<int, int, SpanPlace>? place = null,
        Func<int, int, Element, Element>? decorate = null,
        Func<Element>? title = null,
        bool frozen = false,
        float border = 0
    )
    {
        private readonly Signal<IReadOnlyList<int>> _rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 50)]);

        public VirtualListState State { get; } = new();

        public int Made { get; private set; }

        public Element Build()
        {
            VirtualColumns? columns = null;
            if (frozen)
            {
                columns = new VirtualColumns(State) { FrozenCount = 1 };
                columns.SetWidths([200, 100_000]);
            }

            IReadOnlySignal<IReadOnlyList<int>> both = Signal.Create<IReadOnlyList<int>>([0, 1]);
            return Box()
                .Width(400)
                .Height(300)
                .Overflow(Overflow.Scroll, Overflow.Scroll)
                .VirtualFor(
                    _rows,
                    static r => r,
                    row =>
                    {
                        int r = row.Get();
                        if (columns is null)
                        {
                            return Strip(r).Height(20);
                        }

                        return Box()
                            .Height(20)
                            .VirtualCells(columns, both, static c => c, column => column.Get() == 0 ? Box().TestId($"name{r}") : Strip(r));
                    },
                    State,
                    new VirtualOptions { Axis = ScrollAxis.Vertical, CacheExtent = 250 }
                );
        }

        private Element Strip(int r)
        {
            int count = items?.Invoke(r) ?? 1_000;
            IReadOnlySignal<IReadOnlyList<int>> all = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, count)]);
            Element strip = Box().TestId($"s{r}");
            strip = border > 0 ? strip.Border(new BorderWidths(border), new Paint(Color.FromRgb(0))) : strip;
            return strip.VirtualSpans(
                State,
                all,
                static i => i,
                i => place?.Invoke(r, i) ?? new SpanPlace(i * 100, 50),
                item =>
                {
                    int i = item.Get();
                    Made++;
                    Element made = title is null || r != 0 ? Box().Height(10) : Box(title()).Height(10);
                    made = made.TestId($"e{r}_{i}");
                    return decorate is null ? made : decorate(r, i, made);
                }
            );
        }
    }
}
