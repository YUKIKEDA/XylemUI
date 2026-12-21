using System.Globalization;
using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The grid view (row B4's twelfth implementation PR, design §13.1, "GridView") over a headless window of 800 × 600. The grid's box is
// at (0, 20) and 200 × 200, under a focusable 50 × 20 box; its tiles are 4 a line, 50 × 20 each, so that item i is at
// (50 (i % 4), 20 + 20 (i / 4)) in the window and ten lines show. The items are the strings "i0" to "i99" unless a test gives others.
public sealed class GridViewTests
{
    private static readonly string[] BandProbes = ["i2", "i3", "i398", "i399", "i1"];
    private static readonly string[] DragProbes = ["i1", "i3", "i4", "i7"];

    /// <summary>
    /// The arrows along a line move to the item before and after, on to the next line at a line's end and back at its start, and stop
    /// at the first item (design §13.1, "GridView", G2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid, i0 focused.
    ///
    /// Steps:
    /// - Left, Right, Right, Right, Right, Left; read the focused item and the selection after each.
    ///
    /// Expected:
    /// - i0 [] (stopped at the first item); i1 [i1]; i2 [i2]; i3 [i3]; i4 [i4], on the next line; i3 [i3].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ArrowsAlongALine_GoOnToTheNextLine_AndStopAtTheFirst()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);

        string[] seen = scene.Keys(
            (Key.Left, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Left, KeyModifiers.None)
        );

        Assert.Equal(["i0 []", "i1 [i1]", "i2 [i2]", "i3 [i3]", "i4 [i4]", "i3 [i3]"], seen);
    }

    /// <summary>
    /// The arrows across the lines move by the number of tiles in a line and stop at the first and the last line; Control only moves,
    /// Shift selects the range of the items' order from the anchor (design §13.1, "GridView", G3 and G7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of the 100 items, i1 focused.
    ///
    /// Steps:
    /// - Up, Down, Ctrl+Down, Shift+Down, Up; read after each.
    ///
    /// Expected:
    /// - i1 [] (the first line); i5 [i5]; i9 [i5]; i13 [i5 i6 i7 i8 i9 i10 i11 i12 i13], the range from the anchor i5; i9 [i9].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ArrowsAcross_MoveByALine_ControlOnlyMoves_ShiftSelectsTheRange()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focus: "i1");

        string[] seen = scene.Keys(
            (Key.Up, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.Control),
            (Key.Down, KeyModifiers.Shift),
            (Key.Up, KeyModifiers.None)
        );

        Assert.Equal(["i1 []", "i5 [i5]", "i9 [i5]", "i13 [i5 i6 i7 i8 i9 i10 i11 i12 i13]", "i9 [i9]"], seen);
    }

    /// <summary>
    /// Down to a short last line with no item at the place goes to its last item, the place is remembered, and Up goes back to it;
    /// Down from the last line stops (design §13.1, "GridView", G3 and G5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of 42 items (the last line holds i40 and i41), i39 focused.
    ///
    /// Steps:
    /// - Down, Down, Up, Up; read the focused item after each.
    ///
    /// Expected:
    /// - i41, i41 (stopped), i39 (the remembered place, not i37 below i41), i35.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShortLastLine_GoesToItsLastItem_AndTheRememberedPlaceComesBack()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, items: Items(42), focus: "i39");

        string[] seen = scene.Focused(Key.Down, Key.Down, Key.Up, Key.Up);

        Assert.Equal(["i41", "i41", "i39", "i35"], seen);
    }

    /// <summary>
    /// The place the moves across remember is let go by an arrow along a line, Home, End, a press, and typing, and kept by Space
    /// (design §13.1, "GridView", G5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of 42 items with TextOf, i39 focused.
    ///
    /// Steps:
    /// - Down (to i41), Left (to i40), Up; read the focus. Focus i39 again; Down, Home, End (i41), Up; read. Focus i39; Down; press
    ///   i41; Up; read. Focus i39; Down; Space; Up; read. Focus i39; Down; type "i40" (to i40); Up; read.
    ///
    /// Expected:
    /// - i36 (i40's place); i37 (i41's place); i37; i39 (Space kept the place); i36 (i40's place, not i39's).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RememberedPlace_LetGoByOtherMovesAndAPress_KeptBySpace()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string> { TextOf = s => s },
            items: Items(42),
            focus: "i39"
        );

        string[] left = scene.Focused(Key.Down, Key.Left, Key.Up);
        scene.FocusItem("i39");
        string[] ends = scene.Focused(Key.Down, Key.Home, Key.End, Key.Up);
        scene.FocusItem("i39");
        _ = scene.Focused(Key.Down);
        scene.App.Pointer.Click(scene.Row("i41"));
        _ = scene.App.PumpAndSettle();
        string[] pressed = scene.Focused(Key.Up);
        scene.FocusItem("i39");
        string[] space = scene.Focused(Key.Down, Key.Space, Key.Up);
        scene.FocusItem("i39");
        _ = scene.Focused(Key.Down);
        _ = scene.App.Keyboard.Type("i40");
        _ = scene.App.PumpAndSettle();
        string typed = scene.FocusedText();
        string[] afterTyping = scene.Focused(Key.Up);

        Assert.Equal("i36", left[^1]);
        Assert.Equal(["i41", "i0", "i41", "i37"], ends);
        Assert.Equal(["i37"], pressed);
        Assert.Equal("i39", space[^1]);
        Assert.Equal("i40", typed);
        Assert.Equal(["i36"], afterTyping);
    }

    /// <summary>
    /// An item that cannot be chosen is passed for the item of the same line whose place is nearest, read in the move's direction so
    /// that of two as near the first read is taken, as WinUI's ItemsView does; a line with none that can be chosen is passed for the
    /// next (the owner's answer to the GridView question 1, Issue #1095's comment 7906488679).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid whose items i5 and i8 to i11 cannot be chosen, i1 focused.
    ///
    /// Steps:
    /// - Down, Down, Up; read the focus after each.
    ///
    /// Expected:
    /// - i4 (i5 cannot be chosen; i4 and i6 are as near, and i4 is read first going down; a move on at the same place would reach i9);
    ///   i13 (the line of i8 to i11 has none, and the place of i1 is remembered); i6 (going up, i7 is read first, then i6, nearer).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ItemThatCannotBeChosen_NearestOfTheLineIsTaken_ALineWithNoneIsPassed()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            new ListBoxOptions<string, string> { IsEnabled = s => s is not ("i5" or "i8" or "i9" or "i10" or "i11") },
            focus: "i1"
        );

        string[] seen = scene.Focused(Key.Down, Key.Down, Key.Up);

        Assert.Equal(["i4", "i13", "i6"], seen);
    }

    /// <summary>
    /// In a grid in groups, a group's last line can be short: Down with no item at the place goes to that line's last item, and the
    /// keys pass over the headers (the owner's answer to the GridView question 2, Issue #1095's comment 7906488679; design §13.1,
    /// "GridView", G8).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of 24 items in groups of 6 (each group a full line, then a line of two), a header 20 high before each group;
    ///   i2 focused.
    ///
    /// Steps:
    /// - Down, Down, Up, Up; read the focus after each.
    ///
    /// Expected:
    /// - i5 (the last item of g0's short line, not i8 in the next group); i8 (past g1's header, at the remembered place); i5; i2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_AGroupsShortLine_GoesToItsLastItem_AndHeadersArePassed()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, items: Items(24), groups: 6, focus: "i2");

        string[] seen = scene.Focused(Key.Down, Key.Down, Key.Up, Key.Up);

        Assert.Equal(["i5", "i8", "i5", "i2"], seen);
    }

    /// <summary>
    /// Home and End go to the first and the last item; PageDown and PageUp move by the lines that show, at the place in the line
    /// (design §13.1, "GridView", G6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of the 100 items, i1 focused; ten lines show.
    ///
    /// Steps:
    /// - PageDown, PageDown, PageUp, End, Home; read the focus after each.
    ///
    /// Expected:
    /// - i41 (ten lines down); i81; i41; i99; i0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HomeEndAndThePages_MoveByTheLinesThatShow_AtThePlace()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, focus: "i1");

        string[] seen = scene.Focused(Key.PageDown, Key.PageDown, Key.PageUp, Key.End, Key.Home);

        Assert.Equal(["i41", "i81", "i41", "i99", "i0"], seen);
    }

    /// <summary>
    /// A grid that scrolls across has its lines down the box: the up and the down arrows move along a line, and the left and the right
    /// arrows across the lines (design §13.1, "GridView", G7; the context <c>GridView horizontal</c>).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of the 100 items with the orientation Horizontal, its box 200 × 200 and 4 tiles a line, each 20 wide; i0 focused.
    ///
    /// Steps:
    /// - Down, Right, Up, Left; read the focus after each.
    ///
    /// Expected:
    /// - i1, i5, i4, i0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_UpAndDownAlong_LeftAndRightAcross()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, horizontal: true);

        string[] seen = scene.Focused(Key.Down, Key.Right, Key.Up, Key.Left);

        Assert.Equal(["i1", "i5", "i4", "i0"], seen);
    }

    /// <summary>
    /// Alt and an arrow along a line ask to move the row one place; Alt and an arrow across the lines ask to move it to where the
    /// focus would go, as many places as a line holds or to the end from a line above a short last line (design §13.1, "GridView",
    /// PR #1505's proposal 11, and the owner's answer in Issue #1095's comment 7906488679); the selected rows move together.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid of 42 items whose OnMove records the request, i5 focused.
    ///
    /// Steps:
    /// - Alt+Right, Alt+Down, Alt+Up, Alt+Left; focus i38, Alt+Down; select i1 and i2 and focus i2, Alt+Down. Read each request.
    ///
    /// Expected:
    /// - [i5] before i7; [i5] before i10 (it lands at index 9, where Down goes); [i5] before i1 (index 1); [i5] before i4; [i38] at
    ///   the end (Down goes to i41, the last item); [i1 i2] before i7 (four places on).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrows_AskToMoveAlongByOne_AndAcrossToWhereTheFocusGoes()
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, items: Items(42), focus: "i5");

        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Alt);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        scene.FocusItem("i38");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        scene.Selection.Select("i1");
        scene.Selection.Select("i2");
        scene.FocusItem("i2");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);

        Assert.Equal(["[i5] i7", "[i5] i10", "[i5] i1", "[i5] i4", "[i38] end", "[i1 i2] i7"], asked);
    }

    /// <summary>
    /// A rubber band selects the tiles its rectangle meets, the places in the line it spans in each line it meets, and not the items
    /// between them in the order (design §13.1, "GridView", G9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of 30 items (8 lines, the last holding i28 and i29), whose room below the lines is the grid's own.
    ///
    /// Steps:
    /// - Press at (60, 210), below the lines at the second place; move to (140, 70), over the third line at the third place; read the
    ///   selection; release.
    ///
    /// Expected:
    /// - The second and third places of the lines 2 to 7: [i9 i10 i13 i14 i17 i18 i21 i22 i25 i26 i29].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_SelectsTheTilesTheRectangleMeets()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, items: Items(30), focus: null);

        scene.App.Pointer.Move(60, 210);
        scene.App.Pointer.Down(PointerButton.Left);
        scene.App.Pointer.Move(140, 70);
        _ = scene.App.PumpAndSettle();
        string selected = scene.SelectionText();
        scene.App.Pointer.Up(PointerButton.Left);

        Assert.Equal("[i9 i10 i13 i14 i17 i18 i21 i22 i25 i26 i29]", selected);
    }

    /// <summary>
    /// A rubber band takes the tiles it meets that are not made, counted from the lines' cache and the places across (design §13.1,
    /// "GridView", G9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of 400 items (100 lines, 2,000 long) whose box has a padding of 20 at its right, the grid's own room beside
    ///   every line; tiles 45 wide. i0 focused, so that the press on the room keeps the focus in the grid and scrolls nowhere.
    ///
    /// Steps:
    /// - Scroll to 1,800 (the last ten lines show); press in the room at (190, 210), beside the last line; scroll back to 0, which
    ///   takes out the last lines' tiles; read whether i399's tile is made; move to (100, 30), over the first line at the third place;
    ///   read the selection's count.
    ///
    /// Expected:
    /// - i399's tile is not made; the third and fourth places of all 100 lines: 200 items, with i2, i3, i398, and i399, and not i1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_TakesTheTilesNotMade()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, items: Items(400), paddingRight: 20);

        scene.ScrollTo(1_800);
        scene.App.Pointer.Move(190, 210);
        scene.App.Pointer.Down(PointerButton.Left);
        scene.ScrollTo(0);
        bool made = scene.HasRow("i399");
        scene.App.Pointer.Move(100, 30);
        int count = scene.Selection.Count;
        bool[] some = [.. BandProbes.Select(scene.Selection.PeekSelected)];
        scene.App.Pointer.Up(PointerButton.Left);
        _ = scene.App.PumpAndSettle();

        Assert.False(made);
        Assert.Equal(200, count);
        Assert.Equal([true, true, true, true, false], some);
    }

    /// <summary>
    /// A drag over the grid puts the place by the halves of the tile under the pointer along its line, and the tiles between move to
    /// the tile one place on: the dragged one to the place's tile (the owner's answer in Issue #1095's comment 7906488679).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid with OnMove that records the request and a preview of its own.
    ///
    /// Steps:
    /// - Drag i1 (75, 30) to (160, 50), the first half of i7 across; read the transforms of i1, i3, i4, and i7; release; read the
    ///   request.
    ///
    /// Expected:
    /// - i1 moved to i6's tile (+50, +20), i3 to i2's (−50, 0), i4 to i3's (+150, −20), i7 not moved; [i1] before i7.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_PlaceByTheTilesHalves_TilesBetweenMoveAPlace()
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
            MovePreview = _ => Box().Width(10).Height(10),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, focus: null);

        scene.App.Pointer.Move(75, 30);
        scene.App.Pointer.Down(PointerButton.Left);
        scene.App.Pointer.Move(110, 40);
        scene.App.Pointer.Move(160, 50);
        _ = scene.App.PumpAndSettle();
        Vector2[] shifts = [.. DragProbes.Select(scene.Shift)];
        scene.App.Pointer.Up(PointerButton.Left);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new Vector2(50, 20), new Vector2(-50, 0), new Vector2(150, -20), Vector2.Zero], shifts);
        Assert.Equal(["[i1] i7"], asked);
    }

    /// <summary>
    /// The grid is a list box to assistive technology, its tiles list box items placed among the items, and in groups each group a
    /// group named by its header, the places counted in it (design §13.1, "GridView", G1 and G8).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of the 100 items; a grid of 24 items in groups of 6.
    ///
    /// Steps:
    /// - Read the role and states of the first grid and the role and place of i5; read the place of i8 and the group of g1 in the
    ///   second.
    ///
    /// Expected:
    /// - ListBox, Multiselectable; ListBoxItem 6th. i8 the 3rd of g1, a group named g1 of 6.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_AListBox_PlacesAmongTheItems_OrInTheGroup()
    {
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Extended, focus: null))
        {
            AccessibilityNodeInfo grid = scene.App.AccessibilityOf(scene.Box);
            AccessibilityNodeInfo item = scene.App.AccessibilityOf(scene.Row("i5"));

            Assert.Equal((SemanticsRole.ListBox, true), (grid.Role, grid.States.HasFlag(SemanticsStates.Multiselectable)));
            Assert.Equal((SemanticsRole.ListBoxItem, 6), (item.Role, item.PositionInSet));
        }

        await using (Scene scene = await Scene.StartAsync(SelectionMode.Extended, items: Items(24), groups: 6, focus: null))
        {
            AccessibilityTree tree = scene.App.AccessibilityTree();
            AccessibilityNode group = tree.Find(scene.App.Tree.Nodes.GetRef(scene.Row("h:g1").Node).Parent)!;
            AccessibilityNodeInfo item = scene.App.AccessibilityOf(scene.Row("i8"));

            Assert.Equal((SemanticsRole.Group, "g1", 6), (group.Role, group.Name, group.SizeOfSet));
            Assert.Equal(3, item.PositionInSet);
        }
    }

    /// <summary>
    /// The arrows along and across the lines, alone and with Control, Shift, and both, allocate nothing in steady state inside the
    /// tiles made, in a grid and in a grid in groups whose moves cross headers and the groups' short lines (design §13.1, "GridView",
    /// "測ること": a frame that makes no row allocates 0 B; the pages, which make rows, are measured in the scene tilegrid --gridview).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of the 100 items, i0 focused; an extended grid of 100 items in groups of 6, i0 focused.
    ///
    /// Steps:
    /// - Warm up, then 1,000 steps each by turns: Down, Shift+Right, Ctrl+Left, Up, Ctrl+Down, Shift+Down, Ctrl+Up, Ctrl+Shift+Up,
    ///   which end where they began; and in the groups Down, Down, Up, Up.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowsAndPages_AllocateNothing()
    {
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Extended))
        {
            void Step(int i)
            {
                (Key key, KeyModifiers modifiers) = (i & 7) switch
                {
                    0 => (Key.Down, KeyModifiers.None),
                    1 => (Key.Right, KeyModifiers.Shift),
                    2 => (Key.Left, KeyModifiers.Control),
                    3 => (Key.Up, KeyModifiers.None),
                    4 => (Key.Down, KeyModifiers.Control),
                    5 => (Key.Down, KeyModifiers.Shift),
                    6 => (Key.Up, KeyModifiers.Control),
                    _ => (Key.Up, KeyModifiers.Control | KeyModifiers.Shift),
                };
                _ = scene.App.Keyboard.Press(key, modifiers);
                _ = scene.App.PumpAndSettle();
            }

            for (int i = 0; i < 200; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        }

        await using (Scene scene = await Scene.StartAsync(SelectionMode.Extended, groups: 6))
        {
            void Step(int i)
            {
                _ = scene.App.Keyboard.Press((i & 3) < 2 ? Key.Down : Key.Up);
                _ = scene.App.PumpAndSettle();
            }

            for (int i = 0; i < 200; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        }
    }

    /// <summary>
    /// The grid's arguments: null ones throw, and tiles the grid does not take throw as <c>VirtualFor</c> throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless window whose root function makes the grid.
    ///
    /// Steps:
    /// - Make a grid with null tiles; make one with tiles of <c>Columns</c> and <c>TileStretch.None</c>.
    ///
    /// Expected:
    /// - ArgumentNullException; ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_NullOrTilesNotTaken_Throw()
    {
        var items = Signal.Create<IReadOnlyList<string>>(["a"]);
        var selection = new SelectionModel<string>(SelectionMode.Single);
        Exception? missing = null;
        Exception? wrong = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            missing = Record.Exception(() => GridView(items, s => s, selection, _ => Box(), null!));
            wrong = Record.Exception(() =>
                GridView(
                    items,
                    s => s,
                    selection,
                    _ => Box(),
                    new TileLayout
                    {
                        Columns = 2,
                        TileExtent = 10,
                        Stretch = TileStretch.None,
                    }
                )
            );
            return Box();
        });

        Assert.IsType<ArgumentNullException>(missing);
        Assert.IsType<ArgumentException>(wrong);
    }

    private static string[] Items(int count) => [.. Enumerable.Range(0, count).Select(i => $"i{i}")];

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<NodeHandle, string> _names = [];

        private Scene(Signal<IReadOnlyList<string>> items, SelectionModel<string> selection)
        {
            Items = items;
            Selection = selection;
        }

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; }

        public SelectionModel<string> Selection { get; }

        public Element Box { get; private set; }

        public static async Task<Scene> StartAsync(
            SelectionMode mode,
            ListBoxOptions<string, string>? options = null,
            string[]? items = null,
            string? focus = "i0",
            int groups = 0,
            bool horizontal = false,
            float paddingRight = 0
        )
        {
            var list = Signal.Create<IReadOnlyList<string>>(items ?? Items(100));
            var scene = new Scene(list, new SelectionModel<string>(mode));
            if (horizontal)
            {
                options = (options ?? new ListBoxOptions<string, string>()) with { Orientation = SemanticsOrientation.Horizontal };
            }

            var tiles = new TileLayout { Columns = 4, TileExtent = 20 };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                Element before = Elements.Box().Width(50).Height(20).Focusable();
                scene.Box = (
                    groups > 0
                        ? GridView(list, s => s, scene.Selection, scene.MakeTile, s => GroupOf(s, groups), scene.MakeHeader, tiles, options)
                        : GridView(list, s => s, scene.Selection, scene.MakeTile, tiles, options)
                )
                    .Width(200)
                    .Height(200)
                    .Padding(0, 0, paddingRight, 0);
                return Column(before, scene.Box);
            });
            _ = scene.App.PumpAndSettle();
            if (focus is not null)
            {
                scene.FocusItem(focus);
            }

            return scene;
        }

        public void FocusItem(string item)
        {
            _ = App.Focus(Row(item));
            _ = App.PumpAndSettle();
        }

        // The focused item, and the selection, after each key.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i].Key, keys[i].Modifiers);
                _ = App.PumpAndSettle();
                seen[i] = $"{FocusedText()} {SelectionText()}";
            }

            return seen;
        }

        // The focused item after each key.
        public string[] Focused(params Key[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i]);
                _ = App.PumpAndSettle();
                seen[i] = FocusedText();
            }

            return seen;
        }

        public string SelectionText() => "[" + string.Join(' ', Selection.SelectedKeys(Items.Get(), s => s)) + "]";

        public string FocusedText() => _names.TryGetValue(App.Tree.Focus.Focused, out string? name) ? name : "other";

        public Element Row(string item) => _rows[item];

        public bool HasRow(string item) => _rows.TryGetValue(item, out Element row) && App.Tree.Nodes.IsAlive(row.Node);

        // The translation the grid wrote on an item's tile.
        public Vector2 Shift(string item) => App.Tree.Nodes.GetRef(Row(item).Node).Visual?.Transform is { } m ? m.Translation : Vector2.Zero;

        public void ScrollTo(float offset)
        {
            App.Tree.ScrollStateOf(Box.Node)!.ScrollTo(new Vector2(0, offset));
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private static string GroupOf(string item, int size) =>
            "g" + (int.Parse(item.AsSpan(1), CultureInfo.InvariantCulture) / size).ToString(CultureInfo.InvariantCulture);

        private Element MakeHeader(string group)
        {
            Element header = Elements.Box().Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Name = group });
            _rows["h:" + group] = header;
            return header;
        }

        // No text: a text needs HarfBuzz, which the headless tests on Linux and macOS do not load. The grid gives a tile its size.
        private Element MakeTile(ListRowLook<string> look)
        {
            string name = look.Item.Get();
            Element tile = Elements.Box();
            _rows[name] = tile;
            _names[tile.Node] = name;
            return tile;
        }
    }
}
