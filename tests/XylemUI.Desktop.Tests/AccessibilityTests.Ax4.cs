using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row AX4 adds to the accessibility tree (design §4.4.1, "The shape of AX4"), read in a headless app: a table's numbers and
// sort, the shortcuts and access keys, and the scrolling actions.
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// A table's numbers, counts, and spans are 0 or more: a negative one throws, given to a new table or by a with expression.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Give each of the six numbers -1, to a new table and by a with expression on a table of zeros; give each 0 and 3.
    ///
    /// Expected:
    /// - 12 throws of ArgumentOutOfRangeException naming the number; 0 and 3 are kept.
    /// </remarks>
    [Fact]
    public void Table_NegativeNumbers_Throw()
    {
        var zero = new SemanticsTable();
        Func<int, SemanticsTable>[] made =
        [
            v => new SemanticsTable { RowIndex = v },
            v => new SemanticsTable { ColumnIndex = v },
            v => new SemanticsTable { RowCount = v },
            v => new SemanticsTable { ColumnCount = v },
            v => new SemanticsTable { RowSpan = v },
            v => new SemanticsTable { ColumnSpan = v },
            v => zero with { RowIndex = v },
            v => zero with { ColumnIndex = v },
            v => zero with { RowCount = v },
            v => zero with { ColumnCount = v },
            v => zero with { RowSpan = v },
            v => zero with { ColumnSpan = v },
        ];
        string[] names = ["RowIndex", "ColumnIndex", "RowCount", "ColumnCount", "RowSpan", "ColumnSpan"];

        for (int i = 0; i < made.Length; i++)
        {
            Assert.Equal(names[i % 6], Assert.Throws<ArgumentOutOfRangeException>(() => made[i](-1)).ParamName);
            Assert.Equal(new SemanticsTable(), made[i](0));
            Assert.NotEqual(new SemanticsTable(), made[i](3));
        }
    }

    /// <summary>
    /// A node's table numbers are written from 0, its counts, spans, and sort as given, and a value left 0 or None is not written;
    /// the app's values win over the part's value by value, and the part's fill the rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A cell with the row 3, the column 2, the counts 10 and 4, the spans 2 and 3, and the sort Descending; a cell with an empty
    ///   table; a cell whose part gives the row 1 and the column 2 and whose app gives the row 5 and the sort Ascending.
    ///
    /// Steps:
    /// - Read each cell's node and what the testing library reads of it.
    ///
    /// Expected:
    /// - The first: the row 2 and the column 1 from 0, the counts 10 and 4, the spans 2 and 3, Descending; read back as 3, 2, 10, 4,
    ///   2, 3, Descending. The second: the indices -1, the counts and spans 0, None. The third: the row 4 from 0, the column 1 from 0,
    ///   Ascending.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Table_IsWrittenFromZero_AndTheAppWinsValueByValue()
    {
        Element full = default;
        Element empty = default;
        Element both = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            full = Cell(
                new SemanticsTable
                {
                    RowIndex = 3,
                    ColumnIndex = 2,
                    RowCount = 10,
                    ColumnCount = 4,
                    RowSpan = 2,
                    ColumnSpan = 3,
                    SortDirection = SemanticsSortDirection.Descending,
                }
            );
            empty = Cell(new SemanticsTable());
            both = Cell(new SemanticsTable { RowIndex = 5, SortDirection = SemanticsSortDirection.Ascending });
            return Column(full, empty, both);
        });
        app.Tree.SetPartAccessibility(
            both.Node,
            new AccessibilityInfo
            {
                Table = new SemanticsTable { RowIndex = 1, ColumnIndex = 2 },
            }
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode a = tree.Find(full.Node)!;
        AccessibilityNode b = tree.Find(empty.Node)!;
        AccessibilityNode c = tree.Find(both.Node)!;
        AccessibilityNodeInfo read = app.AccessibilityOf(full);

        Assert.Equal(
            (2, 1, 10, 4, 2, 3, SemanticsSortDirection.Descending),
            (a.RowIndex, a.ColumnIndex, a.RowCount, a.ColumnCount, a.RowSpan, a.ColumnSpan, a.SortDirection)
        );
        Assert.Equal(
            (3, 2, 10, 4, 2, 3, SemanticsSortDirection.Descending),
            (read.RowIndex, read.ColumnIndex, read.RowCount, read.ColumnCount, read.RowSpan, read.ColumnSpan, read.SortDirection)
        );
        Assert.Equal(
            (-1, -1, 0, 0, 0, 0, SemanticsSortDirection.None),
            (b.RowIndex, b.ColumnIndex, b.RowCount, b.ColumnCount, b.RowSpan, b.ColumnSpan, b.SortDirection)
        );
        Assert.Equal((4, 1, SemanticsSortDirection.Ascending), (c.RowIndex, c.ColumnIndex, c.SortDirection));
    }

    /// <summary>
    /// A virtualized list's row of the role Row takes its item's index plus 1 as its row number, or the list's function's number;
    /// the row's own number wins, and a row of another role takes none; the numbers follow a scroll.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 200 x 300 that scrolls down with a virtualized list of 1,000 rows of the role Row, 20 high, item 0's row giving the row
    ///   number 99; beside it a list of 100 rows of the role Row whose function gives the index plus 2; and a list of 100 rows of the
    ///   role ListItem. The tree made.
    ///
    /// Steps:
    /// - Read the first list's rows; scroll it to 4,000; settle; read them again. Read the other two lists' rows.
    ///
    /// Expected:
    /// - Item 0's row is 99 and each other row is its item plus 1, before and after the scroll, whose first row is past 180; the
    ///   second list's rows are their items plus 2; the third list's rows have no row number.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VirtualRows_TakeTheirIndex_OrTheListsNumber()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        Signal<IReadOnlyList<int>> few = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var state = new VirtualListState();
        Element list = default;
        Element offset = default;
        Element plain = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            list = Scrolling()
                .VirtualFor(
                    items,
                    static i => i,
                    static item =>
                        Box()
                            .Height(20)
                            .TestId($"row{item.Get()}")
                            .Accessible(
                                Computed.Create(() =>
                                    new AccessibilityInfo
                                    {
                                        Role = SemanticsRole.Row,
                                        Table = item.Get() == 0 ? new SemanticsTable { RowIndex = 99 } : null,
                                    }
                                )
                            ),
                    state
                );
            offset = Scrolling()
                .VirtualFor(
                    few,
                    static i => i,
                    static item => Box().Height(20).TestId($"row{item.Get()}").Accessible(new AccessibilityInfo { Role = SemanticsRole.Row }),
                    null,
                    new VirtualOptions { AccessibleRowIndex = static i => i + 2 }
                );
            plain = Scrolling()
                .VirtualFor(
                    few,
                    static i => i,
                    static item => Box().Height(20).TestId($"row{item.Get()}").Accessible(new AccessibilityInfo { Role = SemanticsRole.ListItem })
                );
            return Row(list, offset, plain);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        bool before = Numbered(tree.Find(list.Node)!, 1);
        bool zero = tree.Find(list.Node)!.Children.Single(r => app.Tree.TestIdOf(r.Node) == "row0").RowIndex == 98;

        state.Scroll.ScrollTo(new Vector2(0, 4_000));
        _ = app.PumpAndSettle();
        AccessibilityNode scrolled = tree.Find(list.Node)!;

        Assert.True(before);
        Assert.True(zero);
        Assert.True(Numbered(scrolled, 1));
        Assert.InRange(scrolled.Children[0].RowIndex, 180, 1_000);
        Assert.True(Numbered(tree.Find(offset.Node)!, 2));
        Assert.All(tree.Find(plain.Node)!.Children, row => Assert.Equal(-1, row.RowIndex));

        // Each row but item 0's holds its item plus the list's number less 1, the index AccessKit counts from 0.
        bool Numbered(AccessibilityNode box, int add) =>
            box.Children.Count > 0
            && box.Children.All(row =>
                app.Tree.TestIdOf(row.Node) is { } id && ((id == "row0" && add == 1) || row.RowIndex == int.Parse(id[3..]) + add - 1)
            );
    }

    /// <summary>
    /// A menu item of an action has the keys its menu shows as its shortcut, in the same words, and follows the keymap; the app's
    /// shortcut wins, and an empty one leaves none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three items that name <c>Ping</c> in the window's column: one plain, one whose app gives the shortcut "F5", one whose app gives
    ///   an empty shortcut; <c>ctrl-p</c> bound to <c>Ping</c>. The tree made.
    ///
    /// Steps:
    /// - Read the three nodes' shortcuts. Take the row out; settle; read the first. Bind <c>ctrl-shift-k</c>; settle; read it.
    ///
    /// Expected:
    /// - "Ctrl+P", "F5", none; then none; then "Ctrl+Shift+K".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuItemOfAnAction_HasItsKeys_AsItsShortcut()
    {
        Element plain = default;
        Element given = default;
        Element cleared = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                plain = MenuItem(new Ping(), _ => Box().Width(100).Height(20));
                given = MenuItem(new Ping(), _ => Box().Width(100).Height(20)).Accessible(new AccessibilityInfo { KeyboardShortcut = "F5" });
                cleared = MenuItem(new Ping(), _ => Box().Width(100).Height(20))
                    .Accessible(new AccessibilityInfo { KeyboardShortcut = string.Empty });
                return Column(plain, given, cleared);
            },
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        KeyBinding row = app.Keymap.Bind("ctrl-p", new Ping());
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        (string?, string?, string?) first = (
            app.AccessibilityOf(plain).KeyboardShortcut,
            app.AccessibilityOf(given).KeyboardShortcut,
            app.AccessibilityOf(cleared).KeyboardShortcut
        );

        Assert.True(app.Keymap.Remove(row));
        _ = app.PumpAndSettle();
        string? removed = app.AccessibilityOf(plain).KeyboardShortcut;
        _ = app.Keymap.Bind("ctrl-shift-k", new Ping());
        _ = app.PumpAndSettle();
        string? bound = app.AccessibilityOf(plain).KeyboardShortcut;

        Assert.Equal(("Ctrl+P", "F5", (string?)null), first);
        Assert.Null(removed);
        Assert.Equal("Ctrl+Shift+K", bound);
    }

    /// <summary>
    /// The node an access text's key acts on has its character as its access key: a button holding it, the target of a label holding
    /// it, a menu item holding it, also while disabled; the app's key wins, and a node no key acts on has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "_Save"; a label "_Name" for a text field; a disabled button "_Off"; a button "_Go" whose app gives the access key Q;
    ///   a button "Plain" with no access text. The tree made.
    ///
    /// Steps:
    /// - Read each node's access key: the buttons', the field's, and the label's.
    ///
    /// Expected:
    /// - S, N, O, Q, none; the label itself has none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessText_GivesItsKey_ToTheNodeItActsOn()
    {
        Element save = default;
        Element field = default;
        Element label = default;
        Element off = default;
        Element go = default;
        Element plain = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            save = Button(AccessText("_Save"), () => { });
            field = TextField(Signal.Create(string.Empty)).Width(100);
            label = Label(AccessText("_Name"), field);
            off = Button(AccessText("_Off"), () => { }).Disabled();
            go = Button(AccessText("_Go"), () => { }).Accessible(new AccessibilityInfo { AccessKey = 'Q' });
            plain = Button(Elements.Text("Plain"), () => { });
            return Column(save, label, field, off, go, plain);
        });
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        Assert.Equal(new char?[] { 'S', 'N', 'O', 'Q', null }, new[] { save, field, off, go, plain }.Select(e => app.AccessibilityOf(e).AccessKey));
        Assert.Null(app.Tree.MainWindow.Accessibility.Find(label.Node)?.AccessKey);
    }

    /// <summary>
    /// A label made after its target's node was written marks the target, which takes the key; disposing the label takes it away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text field and a Show of a label "_Name" for it whose condition is false; the tree made.
    ///
    /// Steps:
    /// - Read the field's access key; set the condition true; settle; read it; set it false; settle; read it.
    ///
    /// Expected:
    /// - None, N, none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Label_MadeOrRemovedLater_MarksItsTarget()
    {
        Element field = default;
        var shown = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            field = TextField(Signal.Create(string.Empty)).Width(100);
            return Column(field, Show(shown, () => Label(AccessText("_Name"), field)));
        });
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        char? before = app.AccessibilityOf(field).AccessKey;

        shown.Set(true);
        _ = app.PumpAndSettle();
        char? made = app.AccessibilityOf(field).AccessKey;
        shown.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal(((char?)null, (char?)'N'), (before, made));
        Assert.Null(app.AccessibilityOf(field).AccessKey);
    }

    /// <summary>
    /// A scroll container offers the scrolling it can do now: the directions it can move in and a jump while it has room, which change
    /// as it moves; a disabled one offers none, and one with no room offers none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 100 x 100 that scrolls both ways holding a box 300 x 300; a disabled one like it; one 100 x 100 that scrolls down
    ///   holding a box 50 high. The tree made.
    ///
    /// Steps:
    /// - Read the first box's actions; scroll it to (50, 50); settle; read; scroll it to its end (200, 200); settle; read. Read the
    ///   others'.
    ///
    /// Expected:
    /// - Down, Right, and SetOffset; then all five; then Up, Left, and SetOffset. The disabled box and the short one: none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollContainer_OffersTheDirectionsItCanMoveIn()
    {
        var state = new ScrollState();
        Element box = default;
        Element disabled = default;
        Element shorter = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = Both(state);
            disabled = Both(new ScrollState()).Disabled();
            shorter = Box(Box().Height(50)).Width(100).Height(100).Overflow(Overflow.Visible, Overflow.Scroll);
            return Column(box, disabled, shorter);
        });
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityScrollActions start = app.AccessibilityOf(box).ScrollActions;

        state.ScrollTo(new Vector2(50, 50));
        _ = app.PumpAndSettle();
        AccessibilityScrollActions middle = app.AccessibilityOf(box).ScrollActions;
        state.ScrollTo(new Vector2(200, 200));
        _ = app.PumpAndSettle();

        Assert.Equal(AccessibilityScrollActions.Down | AccessibilityScrollActions.Right | AccessibilityScrollActions.SetOffset, start);
        Assert.Equal(
            AccessibilityScrollActions.Up
                | AccessibilityScrollActions.Down
                | AccessibilityScrollActions.Left
                | AccessibilityScrollActions.Right
                | AccessibilityScrollActions.SetOffset,
            middle
        );
        Assert.Equal(
            AccessibilityScrollActions.Up | AccessibilityScrollActions.Left | AccessibilityScrollActions.SetOffset,
            app.AccessibilityOf(box).ScrollActions
        );
        Assert.Equal(AccessibilityScrollActions.None, app.AccessibilityOf(disabled).ScrollActions);
        Assert.Equal(AccessibilityScrollActions.None, app.AccessibilityOf(shorter).ScrollActions);
    }

    /// <summary>
    /// A scrolling request moves the container it names by an item (50) or a page (0.8 of the viewport), up and left toward the start,
    /// and leaves the containers outside alone at its end; a jump goes to the point, brought into the range, and NaN is dropped; a
    /// disabled container does not move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 200 x 200 that scrolls down holding a box 100 x 100 that scrolls both ways, which holds a box 300 x 300 and is 300 below
    ///   the outer box's top; the outer box at 0; a disabled box like the inner one. The tree made.
    ///
    /// Steps:
    /// - On the inner box: ScrollDown by an item, by a page, ScrollUp by an item, ScrollRight by a page, ScrollLeft by an item, reading
    ///   the position after each; SetScrollOffset (10, 1,000); (NaN, 0); ScrollDown by a page at the end; SetScrollOffset (-5, 20). On
    ///   the disabled box: ScrollDown by an item.
    ///
    /// Expected:
    /// - (0, 50), (0, 130), (0, 80), (80, 80), (30, 80); (10, 200); (10, 200); (10, 200) with the outer box at 0; (0, 20). The
    ///   disabled box at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollRequests_MoveTheNamedContainer_ByTheirUnit()
    {
        var inner = new ScrollState();
        var outer = new ScrollState();
        var off = new ScrollState();
        Element box = default;
        Element disabled = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = Both(inner);
            disabled = Both(off).Disabled();
            return Column(
                Box(Column(Box().Height(300), box, Box().Height(300)))
                    .Width(200)
                    .Height(200)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .ScrollState(outer),
                disabled
            );
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode node = tree.Find(box.Node)!;
        var seen = new List<Vector2>();
        void Scroll(ScrollStep line, SemanticsScrollUnit unit)
        {
            tree.Scroll(node, line, unit, app.Input);
            seen.Add(inner.OffsetValue);
        }

        Scroll(ScrollStep.LineDown, SemanticsScrollUnit.Item);
        Scroll(ScrollStep.LineDown, SemanticsScrollUnit.Page);
        Scroll(ScrollStep.LineUp, SemanticsScrollUnit.Item);
        Scroll(ScrollStep.LineRight, SemanticsScrollUnit.Page);
        Scroll(ScrollStep.LineLeft, SemanticsScrollUnit.Item);
        tree.SetScrollOffset(node, new Vector2(10, 1_000), app.Input);
        seen.Add(inner.OffsetValue);
        tree.SetScrollOffset(node, new Vector2(float.NaN, 0), app.Input);
        seen.Add(inner.OffsetValue);
        Scroll(ScrollStep.LineDown, SemanticsScrollUnit.Page);
        Vector2 outside = outer.OffsetValue;
        tree.SetScrollOffset(node, new Vector2(-5, 20), app.Input);
        seen.Add(inner.OffsetValue);
        tree.Scroll(tree.Find(disabled.Node)!, ScrollStep.LineDown, SemanticsScrollUnit.Item, app.Input);
        _ = app.PumpAndSettle();

        Assert.Equal([new(0, 50), new(0, 130), new(0, 80), new(80, 80), new(30, 80), new(10, 200), new(10, 200), new(10, 200), new(0, 20)], seen);
        Assert.Equal(Vector2.Zero, outside);
        Assert.Equal(Vector2.Zero, off.OffsetValue);
    }

    /// <summary>
    /// A node with handlers of scrolling offers those actions always, also a scroll container at its end, and a request calls the
    /// handler with its unit or point in place of moving the container; a disabled node's handlers are not called.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of the role Figure with handlers of the five actions that record them; a box 100 x 100 that scrolls down holding a box 50
    ///   high, with a handler of ScrollDown; a disabled box with a handler of ScrollUp. The tree made.
    ///
    /// Steps:
    /// - Read the actions of the three. Ask the figure for ScrollUp by a page, ScrollDown by an item, ScrollLeft by an item,
    ///   ScrollRight by a page, SetScrollOffset (3, 4), and SetScrollOffset (NaN, 1); ask the container for ScrollDown by a page; ask
    ///   the disabled box for ScrollUp.
    ///
    /// Expected:
    /// - The figure offers all five; the container offers Down; the disabled box offers Up. The records: "up Page", "down Item", "left
    ///   Item", "right Page", "offset <3, 4>", then the container's "box Page"; its position stays 0; nothing from the disabled box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollHandlers_AreOffered_AndTakeTheRequests()
    {
        var log = new List<string>();
        var state = new ScrollState();
        Element figure = default;
        Element box = default;
        Element disabled = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            figure = Box()
                .Width(100)
                .Height(40)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure })
                .OnScrollUp(u => log.Add($"up {u}"))
                .OnScrollDown(u => log.Add($"down {u}"))
                .OnScrollLeft(u => log.Add($"left {u}"))
                .OnScrollRight(u => log.Add($"right {u}"))
                .OnSetScrollOffset(p => log.Add($"offset {p}"));
            box = Box(Box().Height(50))
                .Width(100)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .ScrollState(state)
                .OnScrollDown(u => log.Add($"box {u}"));
            disabled = Box()
                .Width(100)
                .Height(40)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure })
                .OnScrollUp(u => log.Add($"disabled {u}"))
                .Disabled();
            return Column(figure, box, disabled);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode node = tree.Find(figure.Node)!;
        (AccessibilityScrollActions, AccessibilityScrollActions, AccessibilityScrollActions) offered = (
            app.AccessibilityOf(figure).ScrollActions,
            app.AccessibilityOf(box).ScrollActions,
            app.AccessibilityOf(disabled).ScrollActions
        );

        tree.Scroll(node, ScrollStep.LineUp, SemanticsScrollUnit.Page, app.Input);
        tree.Scroll(node, ScrollStep.LineDown, SemanticsScrollUnit.Item, app.Input);
        tree.Scroll(node, ScrollStep.LineLeft, SemanticsScrollUnit.Item, app.Input);
        tree.Scroll(node, ScrollStep.LineRight, SemanticsScrollUnit.Page, app.Input);
        tree.SetScrollOffset(node, new Vector2(3, 4), app.Input);
        tree.SetScrollOffset(node, new Vector2(float.NaN, 1), app.Input);
        tree.Scroll(tree.Find(box.Node)!, ScrollStep.LineDown, SemanticsScrollUnit.Page, app.Input);
        tree.Scroll(tree.Find(disabled.Node)!, ScrollStep.LineUp, SemanticsScrollUnit.Item, app.Input);

        Assert.Equal(
            (
                AccessibilityScrollActions.Up
                    | AccessibilityScrollActions.Down
                    | AccessibilityScrollActions.Left
                    | AccessibilityScrollActions.Right
                    | AccessibilityScrollActions.SetOffset,
                AccessibilityScrollActions.Down,
                AccessibilityScrollActions.Up
            ),
            offered
        );
        Assert.Equal(["up Page", "down Item", "left Item", "right Page", $"offset {new Vector2(3, 4)}", "box Page"], log);
        Assert.Equal(Vector2.Zero, state.OffsetValue);
    }

    // A cell of a table with the values given.
    private static Element Cell(SemanticsTable table) =>
        Box().Width(40).Height(10).Accessible(new AccessibilityInfo { Role = SemanticsRole.Cell, Table = table });

    // A box 200 x 300 that scrolls down, for a virtualized list.
    private static Element Scrolling() => Box().Width(200).Height(300).Overflow(Overflow.Visible, Overflow.Scroll);

    // A box 100 x 100 that scrolls both ways with a state, holding a box 300 x 300.
    private static Element Both(ScrollState state) =>
        Box(Box().Width(300).Height(300)).Width(100).Height(100).Overflow(Overflow.Scroll, Overflow.Scroll).ScrollState(state);

    /// <summary>
    /// The accessibility stage of a scroll of a virtualized table that swaps a row of the role Row allocates only the node it makes for
    /// the row that comes in: the row's index is on the node, and the row makes no side object for it (PR #1301's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A virtualized list of 10,000 rows 20 high, each a box of the role Row with no name, in a box 200 x 300 that scrolls, scrolled
    ///   to 1,000, which lays out rows 37 to 77; the tree made.
    ///
    /// Steps:
    /// - 1,040 frames, the first 40 to warm up: scroll to 1,020 or 1,000 by the frame's number, which takes out row 37 and makes row
    ///   78, or the other way round; materialize the rows and run the layout pass as a frame does; then count the bytes this thread
    ///   allocates in the accessibility stage, and read whether the list's last child is another node and its row index.
    /// - Count what one node allocates when made.
    /// - End a background GC in progress (<see cref="PerformanceAssert.EndBackgroundGc"/>) before the first counted frame, and before the count of
    ///   what one node allocates.
    ///
    /// Expected:
    /// - In each of the 1,000 measured frames the list's last child is another node, with the index of row 78 or 77 (from 0), and the
    ///   stage allocates exactly one node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ScrollSwappingARowOfTheRoleRow_AllocatesOnlyTheNewNode()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10_000)]);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(300)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(items, static i => i, static _ => Box().Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Row }), state)
        );
        _ = app.PumpAndSettle();
        state.Scroll.ScrollTo(new Vector2(0, 1_000));
        _ = app.PumpAndSettle();
        AccessibilityTree accessibility = app.AccessibilityTree();
        AccessibilityNode list = accessibility.Root!.Children[0];
        UiTree tree = app.Tree;
        var bytes = new long[1_000];
        int swaps = 0;
        int numbered = 0;
        for (int i = -40; i < bytes.Length; i++)
        {
            AccessibilityNode last = list.Children[^1];
            state.Scroll.ScrollTo(new Vector2(0, (i & 1) == 0 ? 1_020 : 1_000));
            _ = tree.Materialize(0);
            LayoutEngine.RunLayoutPass(tree);
            for (int round = 1; round <= 8 && tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(tree);
            }

            if (i == 0)
            {
                PerformanceAssert.EndBackgroundGc();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            tree.MainWindow.UpdateAccessibility();
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (i >= 0)
            {
                bytes[i] = after - before;
                swaps += list.Children[^1] != last ? 1 : 0;
                numbered += list.Children[^1].RowIndex == ((i & 1) == 0 ? 78 : 77) ? 1 : 0;
            }
        }

        _ = app.PumpAndSettle();
        long node = Allocated(static () => new AccessibilityNode(new AccessibilityNodeId(1), default));

        Assert.Equal((1_000, 1_000, node, node), (swaps, numbered, bytes.Min(), bytes.Max()));
    }

    /// <summary>
    /// The access key of an access text in a menu item, a submenu item, a menu bar's item, or a split button's primary part is on the
    /// node the key acts on: the item, the bar's item before and while its bar is selected, the split button and not its primary part.
    /// A node that takes the focus does not take the key of a node under it that takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu bar with an item "_File"; a menu item "_Open"; a submenu item "_Recent"; a split button whose primary part holds
    ///   "_Go"; a group that takes the focus, focused, holding a group that takes the focus with the text "_Inner". The tree made.
    ///
    /// Steps:
    /// - Read the keys of the bar's item, the menu item, the submenu item, the split button, the inner group, the split button's
    ///   primary part, and the box. Press F10, which selects the bar; settle; read the bar's item's key.
    ///
    /// Expected:
    /// - F, O, R, G, I, none, none; the bar selected, and F.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessText_GivesItsKey_ToMenuItemsBarItemsAndSplitButtons()
    {
        Element file = default;
        Element open = default;
        Element recent = default;
        Element split = default;
        Element start = default;
        Element inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                file = MenuBarItem(AccessText("_File"), static () => Column(MenuItem(Elements.Text("New"), static () => { })));
                open = MenuItem(AccessText("_Open"), static () => { });
                recent = SubmenuItem(AccessText("_Recent"), static () => Column(MenuItem(Elements.Text("One"), static () => { })));
                split = SplitButton(AccessText("_Go"), static () => { }, Signal.Create(false), static () => Box().Width(50).Height(20));
                inner = Box(AccessText("_Inner")).Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
                start = Box(inner).Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
                return Column(MenuBar(file), open, recent, split, start);
            },
            new HeadlessOptions { Width = 400, Height = 300 }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(start));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        NodeHandle primary = app.Tree.Nodes.GetRef(split.Node).FirstChild;
        char?[] before = [.. new[] { file, open, recent, split, inner }.Select(e => app.AccessibilityOf(e).AccessKey)];
        (char?, char?) none = (tree.Find(primary)?.AccessKey, app.AccessibilityOf(start).AccessKey);

        _ = app.Keyboard.Press(Key.F10);
        _ = app.PumpAndSettle();
        bool selected = app.Tree.MainWindow.Focus.Focused == file.Node;
        char? after = app.AccessibilityOf(file).AccessKey;

        Assert.Equal(new char?[] { 'F', 'O', 'R', 'G', 'I' }, before);
        Assert.Equal(((char?)null, (char?)null), none);
        Assert.True(selected);
        Assert.Equal('F', after);
    }

    /// <summary>
    /// A menu item of an action writes its keys again in the words of the new locale when the app's locale changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that supports ja and en, the OS's language ja; a menu item that names <c>Ping</c>; <c>ctrl-left</c> bound to
    ///   <c>Ping</c>. The tree made.
    ///
    /// Steps:
    /// - Read the item's shortcut. Change the OS's language to en; settle; read it.
    ///
    /// Expected:
    /// - "Ctrl+左", then "Ctrl+Left".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuItemOfAnAction_WritesItsKeysAgain_WhenTheLocaleChanges()
    {
        Element item = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => item = MenuItem(new Ping(), static _ => Box().Width(100).Height(20)),
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja, CldrLocales.En], SystemLocales = ["ja"] }
        );
        _ = app.Keymap.Bind("ctrl-left", new Ping());
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        string? japanese = app.AccessibilityOf(item).KeyboardShortcut;

        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();

        Assert.Equal(("Ctrl+左", "Ctrl+Left"), (japanese, app.AccessibilityOf(item).KeyboardShortcut));
    }

    /// <summary>
    /// The close button of the selected tab of a set of tabs has the keys of <c>tabs::Close</c> as its shortcut, in the words its
    /// tooltip shows; another tab's has none, and the shortcut follows the selection and the keymap.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A set of tabs "a" and "b", "a" selected, every tab closable, each close button a 10 x 10 box. The tree made.
    ///
    /// Steps:
    /// - Read both close buttons' shortcuts. Select "b"; settle; read them. Bind <c>ctrl-w</c> to <c>tabs::Close</c> in the tabs'
    ///   context; settle; read "b"'s.
    ///
    /// Expected:
    /// - ("Ctrl+F4", none), then (none, "Ctrl+F4"), then "Ctrl+W" (the row added later is the one shown).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabCloseButton_HasTheCloseKeys_OnTheSelectedTab()
    {
        var buttons = new Dictionary<string, Element>();
        Signal<string> selected = Signal.Create("a");
        Element Look(TabLook<string> look)
        {
            buttons[look.Item.Get()] = look.CloseButton!.Value;
            return Row(Box().Width(40).Height(20), look.CloseButton.Value);
        }

        var options = new TabStripOptions<string>
        {
            IsClosable = static _ => true,
            CloseRequested = static _ => { },
            CloseButton = static () => Box().Width(10).Height(10),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Tabs(Signal.Create<IReadOnlyList<string>>(["a", "b"]), static s => s, selected, Look, static _ => Box().Width(50).Height(20), options)
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        (string?, string?) first = (app.AccessibilityOf(buttons["a"]).KeyboardShortcut, app.AccessibilityOf(buttons["b"]).KeyboardShortcut);

        selected.Set("b");
        _ = app.PumpAndSettle();
        (string?, string?) moved = (app.AccessibilityOf(buttons["a"]).KeyboardShortcut, app.AccessibilityOf(buttons["b"]).KeyboardShortcut);
        _ = app.Keymap.Bind("ctrl-w", new TabsActions.Close(), PrimitiveKeyBindings.TabsContext);
        _ = app.PumpAndSettle();

        Assert.Equal(("Ctrl+F4", (string?)null), first);
        Assert.Equal(((string?)null, "Ctrl+F4"), moved);
        Assert.Equal("Ctrl+W", app.AccessibilityOf(buttons["b"]).KeyboardShortcut);
    }

    /// <summary>
    /// Of two labels for one field, the field takes the key of the one made first; when that label goes, the other's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text field; a Show of a label "_First" for it, then a Show of a label "_Second" for it, both conditions true. The tree
    ///   made.
    ///
    /// Steps:
    /// - Read the field's access key; set the first condition false; settle; read it.
    ///
    /// Expected:
    /// - F, then S.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoLabels_ForOneField_GiveTheFirstOnesKey_ThenTheOthers()
    {
        Element field = default;
        var shown = Signal.Create(true);
        var always = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            field = TextField(Signal.Create(string.Empty)).Width(100);
            return Column(Show(shown, () => Label(AccessText("_First"), field)), Show(always, () => Label(AccessText("_Second"), field)), field);
        });
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        char? first = app.AccessibilityOf(field).AccessKey;

        shown.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal(('F', 'S'), (first, app.AccessibilityOf(field).AccessKey));
    }

    private sealed class Ping : IAction;
}
