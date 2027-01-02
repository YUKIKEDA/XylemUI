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
public sealed partial class GridViewTests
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
    /// Shift selects the range of the items' order from the anchor (design §13.1, "GridView", G3 and G7); the same from a list signal.
    /// </summary>
    /// <param name="spliced">Whether the grid reads a list signal (the overload of <c>ListSignal</c>).</param>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of the 100 items, i1 focused, from a signal of the list or from a list signal.
    ///
    /// Steps:
    /// - Up, Down, Ctrl+Down, Shift+Down, Up; read after each.
    ///
    /// Expected:
    /// - i1 [] (the first line); i5 [i5]; i9 [i5]; i13 [i5 i6 i7 i8 i9 i10 i11 i12 i13], the range from the anchor i5; i9 [i9].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ArrowsAcross_MoveByALine_ControlOnlyMoves_ShiftSelectsTheRange(bool spliced)
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focus: "i1", spliced: spliced);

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
    /// The place the moves across remember is kept by Alt and the arrows across, which move the item with the focus to the place
    /// remembered, and let go when the focus leaves the grid and comes back (design §13.1, "GridView", G5, and details 1 and 2 of the
    /// owner's decision, Issue #1095's comment 7908694696).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid of 42 items (the last line holds i40 and i41) whose OnMove records the request, i39 focused.
    ///
    /// Steps:
    /// - Down (to i41), Alt+Down (no line below), Up; read the focus. Focus i39; Down; Alt+Up; read the request. Focus i39; Down;
    ///   Shift+Tab (out of the grid), Tab (back to i41), Up; read the focus after Tab and after Up.
    ///
    /// Expected:
    /// - i39 (the place kept); [i41] before i39 (moved to where the focus goes from the remembered place, not before i37); i41, then
    ///   i37 (the place let go).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RememberedPlace_KeptByAltArrows_LetGoWhenTheFocusLeaves()
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, items: Items(42), focus: "i39");

        _ = scene.Focused(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        string[] kept = scene.Focused(Key.Up);
        scene.FocusItem("i39");
        _ = scene.Focused(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        scene.FocusItem("i39");
        _ = scene.Focused(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        string[] back = scene.Focused(Key.Tab, Key.Up);

        Assert.Equal(["i39"], kept);
        Assert.Equal(["[i41] i39"], asked);
        Assert.Equal(["i41", "i37"], back);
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
    /// "GridView", G8); the same from a list signal.
    /// </summary>
    /// <param name="spliced">Whether the grid reads a list signal (the overload of <c>ListSignal</c> with groups).</param>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of 24 items in groups of 6 (each group a full line, then a line of two), a header 20 high before each group;
    ///   i2 focused; from a signal of the list or from a list signal.
    ///
    /// Steps:
    /// - Down, Down, Up, Up; read the focus after each.
    ///
    /// Expected:
    /// - i5 (the last item of g0's short line, not i8 in the next group); i8 (past g1's header, at the remembered place); i5; i2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Groups_AGroupsShortLine_GoesToItsLastItem_AndHeadersArePassed(bool spliced)
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, items: Items(24), groups: 6, focus: "i2", spliced: spliced);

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
    /// PageDown and PageUp stop at the last and the first line, and do nothing when the item they would reach is the focused one
    /// (design §13.1, "GridView", G6, and detail 3 of the owner's decision, Issue #1095's comment 7908694696).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of the 100 items (25 lines), i85 focused; ten lines show.
    ///
    /// Steps:
    /// - PageDown, PageDown; Home, Right, Right (to i2); PageUp. Read the focus and the selection after each.
    ///
    /// Expected:
    /// - i97 [i97] (stopped at the last line, at the place); i97 [i97] (no move); i2 [i2] (the first line: no move).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pages_StopAtTheEnds_AndDoNothingOnTheFocusedItem()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, focus: "i85");

        string[] down = scene.Keys((Key.PageDown, KeyModifiers.None), (Key.PageDown, KeyModifiers.None));
        _ = scene.Focused(Key.Home, Key.Right, Key.Right);
        string[] up = scene.Keys((Key.PageUp, KeyModifiers.None));

        Assert.Equal(["i97 [i97]", "i97 [i97]"], down);
        Assert.Equal(["i2 [i2]"], up);
    }

    /// <summary>
    /// A page that reaches a line whose item at the place cannot be chosen takes the nearest item of the line that can, as the arrows
    /// across do (design §13.1, "GridView", G6, detail 3 of the owner's decision, Issue #1095's comment 7908694696, and question 1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of the 100 items whose i41 cannot be chosen, i1 focused; ten lines show.
    ///
    /// Steps:
    /// - PageDown, PageUp; read the focus after each.
    ///
    /// Expected:
    /// - i40 (i40 and i42 are as near, and i40 is read first going down); i1 (the page kept the place it started from, as the arrows
    ///   across do, and not i0 below i40).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pages_ToALineWithAnItemThatCannotBeChosen_TakeTheNearest()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            new ListBoxOptions<string, string> { IsEnabled = s => s != "i41" },
            focus: "i1"
        );

        string[] seen = scene.Focused(Key.PageDown, Key.PageUp);

        Assert.Equal(["i40", "i1"], seen);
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
    /// Alt and an arrow across count the items that cannot be chosen: the item moves by the places of the line, where the focus's move
    /// would pass over such an item (design §13.1, "GridView", "動かす量", the author's proposal 1 in Issue #1095's comment 7906488679).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid of the 100 items whose i9 cannot be chosen, OnMove records the request, i5 focused.
    ///
    /// Steps:
    /// - Down; read the focus. Focus i5; Alt+Down; read the request.
    ///
    /// Expected:
    /// - i8 (Down passes over i9: i8 and i10 are as near, i8 read first); [i5] before i10 (index 9, the line's place, i9 counted).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrowsAcross_CountTheItemsThatCannotBeChosen()
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            IsEnabled = s => s != "i9",
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, focus: "i5");

        string[] down = scene.Focused(Key.Down);
        scene.FocusItem("i5");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["i8"], down);
        Assert.Equal(["[i5] i10"], asked);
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
    /// With a move transition the tiles slide across the grid to their shifts, along both axes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid with OnMove that records the request, a preview of its own, and a slide of 100 ms, linear.
    ///
    /// Steps:
    /// - Drag i1 (75, 30) to (160, 50), the first half of i7 across; a frame; 50 ms; read the drawn shifts of i3 and i4; settle; read
    ///   them; press Esc; release; settle.
    ///
    /// Expected:
    /// - i3 at (−25, 0) and i4 at (+75, −10) halfway; (−50, 0) and (+150, −20) at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_WithAMoveTransition_TilesSlideAcrossTheGrid()
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
            MovePreview = _ => Box().Width(10).Height(10),
            MoveTransition = new MoveTransition(TimeSpan.FromMilliseconds(100), Curve.Linear),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, focus: null);

        scene.App.Pointer.Move(75, 30);
        scene.App.Pointer.Down(PointerButton.Left);
        scene.App.Pointer.Move(110, 40);
        scene.App.Pointer.Move(160, 50);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        Vector2[] half = [scene.Drawn("i3"), scene.Drawn("i4")];
        _ = scene.App.PumpAndSettle();
        Vector2[] end = [scene.Drawn("i3"), scene.Drawn("i4")];
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up(PointerButton.Left);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new Vector2(-25, 0), new Vector2(75, -10)], half);
        Assert.Equal([new Vector2(-50, 0), new Vector2(150, -20)], end);
        Assert.Empty(asked);
    }

    /// <summary>
    /// The second half of a tile puts the place after it; past the last tile of a line the place is the line's end; and a drag back
    /// moves the tiles between on, the one at a line's end to the next line's start (the author's proposal 2, Issue #1095's comment
    /// 7906488679).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid of 10 items (lines i0 to i3, i4 to i7, and i8 and i9) with OnMove that records the request and a preview of
    ///   its own.
    ///
    /// Steps:
    /// - Drag i1 (75, 30) to (190, 50), the second half of i7; read the shifts of i1 and i7; release. Drag i1 to (150, 70), past i9,
    ///   the last line's last tile; read the shifts of i1 and i8; release. Drag i6 (125, 50) to (60, 30), the first half of i1; read
    ///   the shifts of i6, i3, and i1; release. Read the requests.
    ///
    /// Expected:
    /// - i1 to i7's tile (+100, +20), i7 to i6's (−50, 0); i1 to i9's tile (0, +40), i8 to i7's (+150, −20); i6 to i1's tile
    ///   (−50, −20), i3 to i4's on the next line (−150, +20), i1 to i2's (+50, 0); [i1] before i8, [i1] at the end, [i6] before i1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_SecondHalf_PastTheLastTile_AndBack_ToTheNextLine()
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
            MovePreview = _ => Box().Width(10).Height(10),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, items: Items(10), focus: null);

        Vector2[] after = scene.Drag((75, 30), (190, 50), "i1", "i7");
        Vector2[] end = scene.Drag((75, 30), (150, 70), "i1", "i8");
        Vector2[] back = scene.Drag((125, 50), (60, 30), "i6", "i3", "i1");

        Assert.Equal([new Vector2(100, 20), new Vector2(-50, 0)], after);
        Assert.Equal([new Vector2(0, 40), new Vector2(150, -20)], end);
        Assert.Equal([new Vector2(-50, -20), new Vector2(-150, 20), new Vector2(50, 0)], back);
        Assert.Equal(["[i1] i8", "[i1] end", "[i6] i1"], asked);
    }

    /// <summary>
    /// Over an item that takes a line the place is decided by the halves across, as in a list box (the author's proposal 2, Issue
    /// #1095's comment 7906488679).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid of 10 items whose i4 takes a line (20 high, at y 40 to 60), with OnMove that records the request and a preview
    ///   of its own.
    ///
    /// Steps:
    /// - Drag i1 (75, 30) to (100, 45), the first half of i4 across; release. Drag i1 to (100, 55), the second half; release. Read the
    ///   requests.
    ///
    /// Expected:
    /// - [i1] before i4; [i1] before i5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OverAnItemThatTakesALine_ByTheHalvesAcross()
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
            MovePreview = _ => Box().Width(10).Height(10),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, items: Items(10), focus: null, fullLine: i => i == 4);

        _ = scene.Drag((75, 30), (100, 45));
        _ = scene.Drag((75, 30), (100, 55));

        Assert.Equal(["[i1] i4", "[i1] i5"], asked);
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
    /// The arrows along and across the lines, alone and with Control, Shift, and both, the pages, and Alt and the arrows across
    /// allocate nothing in steady state inside the tiles made, in a grid and in a grid in groups whose moves cross headers and the
    /// groups' short lines (design §13.1, "GridView", "測ること": a frame that makes no row allocates 0 B).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of the 100 items, i0 focused; an extended grid of 100 items in groups of 6, i0 focused; an extended grid of
    ///   40 items, all of whose ten lines show and are made, with an OnMove that does nothing, i1 focused.
    ///
    /// Steps:
    /// - Warm up, then 1,000 steps each by turns: Down, Shift+Right, Ctrl+Left, Up, Ctrl+Down, Shift+Down, Ctrl+Up, Ctrl+Shift+Up,
    ///   which end where they began; in the groups Down, Down, Up, Up; in the grid of 40 PageDown (to i37), Alt+Down, PageUp (to i1),
    ///   Alt+Up.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowsPagesAndAltArrows_AllocateNothing()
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

        var still = new ListBoxOptions<string, string> { OnMove = static (_, _) => { } };
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Extended, still, items: Items(40), focus: "i1"))
        {
            void Step(int i)
            {
                (Key key, KeyModifiers modifiers) = (i & 3) switch
                {
                    0 => (Key.PageDown, KeyModifiers.None),
                    1 => (Key.Down, KeyModifiers.Alt),
                    2 => (Key.PageUp, KeyModifiers.None),
                    _ => (Key.Up, KeyModifiers.Alt),
                };
                _ = scene.App.Keyboard.Press(key, modifiers);
                _ = scene.App.PumpAndSettle();
            }

            for (int i = 0; i < 200; i++)
            {
                Step(i);
            }

            string focused = scene.FocusedText();
            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
            Assert.Equal("i1", focused);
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
        private Func<int, bool>? _fullLine;

        private Scene(IReadOnlySignal<IReadOnlyList<string>> items, SelectionModel<string> selection)
        {
            Items = items;
            Selection = selection;
        }

        public HeadlessApp App { get; private set; } = null!;

        public IReadOnlySignal<IReadOnlyList<string>> Items { get; }

        public SelectionModel<string> Selection { get; }

        public Element Box { get; private set; }

        public static async Task<Scene> StartAsync(
            SelectionMode mode,
            ListBoxOptions<string, string>? options = null,
            string[]? items = null,
            string? focus = "i0",
            int groups = 0,
            bool horizontal = false,
            float paddingRight = 0,
            bool spliced = false,
            Func<int, bool>? fullLine = null
        )
        {
            string[] all = items ?? Items(100);
            var list = Signal.Create<IReadOnlyList<string>>(all);
            ListSignal<string, string>? splices = spliced ? Signal.CreateList<string, string>(all, static s => s) : null;
            var scene = new Scene(splices ?? (IReadOnlySignal<IReadOnlyList<string>>)list, new SelectionModel<string>(mode));
            if (horizontal)
            {
                options = (options ?? new ListBoxOptions<string, string>()) with { Orientation = SemanticsOrientation.Horizontal };
            }

            var tiles = new TileLayout
            {
                Columns = 4,
                TileExtent = 20,
                FullLine = fullLine,
            };
            scene._fullLine = fullLine;
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                Element before = Elements.Box().Width(50).Height(20).Focusable();
                scene.Box = (
                    (splices, groups > 0) switch
                    {
                        ({ } s, true) => GridView(s, scene.Selection, scene.MakeTile, i => GroupOf(i, groups), scene.MakeHeader, tiles, options),
                        ({ } s, false) => GridView(s, scene.Selection, scene.MakeTile, tiles, options),
                        (null, true) => GridView(
                            list,
                            s => s,
                            scene.Selection,
                            scene.MakeTile,
                            s => GroupOf(s, groups),
                            scene.MakeHeader,
                            tiles,
                            options
                        ),
                        (null, false) => GridView(list, s => s, scene.Selection, scene.MakeTile, tiles, options),
                    }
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

        public string FocusedText() => _names.TryGetValue(App.Tree.MainWindow.Focus.Focused, out string? name) ? name : "other";

        public Element Row(string item) => _rows[item];

        public bool HasRow(string item) => _rows.TryGetValue(item, out Element row) && App.Tree.Nodes.IsAlive(row.Node);

        // The translation the grid wrote on an item's tile.
        public Vector2 Shift(string item) => App.Tree.Nodes.GetRef(Row(item).Node).Visual?.Transform is { } m ? m.Translation : Vector2.Zero;

        // The shift a frame drew: the transition's value on the screen, or the tile's own transform.
        public Vector2 Drawn(string item) =>
            App.Tree.Nodes.GetRef(Row(item).Node).Visual?.Transitions?.ShownTransform is { } m ? m.Translation : Shift(item);

        // A drag from a point to another, through a point between them: the shifts of the items read before the release.
        public Vector2[] Drag((int X, int Y) from, (int X, int Y) to, params string[] items)
        {
            App.Pointer.Move(from.X, from.Y);
            App.Pointer.Down(PointerButton.Left);
            App.Pointer.Move((from.X + to.X) / 2, (from.Y + to.Y) / 2);
            App.Pointer.Move(to.X, to.Y);
            _ = App.PumpAndSettle();
            Vector2[] shifts = [.. items.Select(Shift)];
            App.Pointer.Up(PointerButton.Left);
            _ = App.PumpAndSettle();
            return shifts;
        }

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
            if (_fullLine is { } full && full(int.Parse(name.AsSpan(1), CultureInfo.InvariantCulture)))
            {
                // An item that takes a line is measured along it.
                _ = tile.Height(20);
            }

            _rows[name] = tile;
            _names[tile.Node] = name;
            return tile;
        }
    }
}
