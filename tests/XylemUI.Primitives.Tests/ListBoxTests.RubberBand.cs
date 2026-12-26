using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Primitives.Tests;

// The list box's rubber band (row B4, design §13.1, "Rubber band selection"). The list's box is at (0, 20) in the window and 200 ×
// 200; with five items its rows end 100 into it, and the room below them is the list's own. A list given a padding of 20 at its right
// has its own room there beside every row.
public sealed partial class ListBoxTests
{
    private static readonly string[] FiveItems = ["i0", "i1", "i2", "i3", "i4"];

    /// <summary>
    /// A drag from the list's own room selects the rows the rectangle meets: in an extended list they replace the selection, with
    /// Control they are added, with Shift taken out, and with both toggled; in a multiple list they are added, whatever the modifiers;
    /// a single list has no band.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of five items in the mode of the case, with the selection of the case.
    ///
    /// Steps:
    /// - Press at (100, 210), below the rows, with the case's modifiers; move to (100, 50), over the row of i1; release. Read the
    ///   selection.
    ///
    /// Expected:
    /// - The case's selection.
    /// </remarks>
    /// <param name="mode">The list's mode.</param>
    /// <param name="preset">The items selected before, the last the anchor.</param>
    /// <param name="modifiers">The modifiers of the press.</param>
    /// <param name="expected">The selection after.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Extended, "i0 i2", KeyModifiers.None, "[i1 i2 i3 i4]")]
    [InlineData(SelectionMode.Extended, "i0 i2", KeyModifiers.Control, "[all]")]
    [InlineData(SelectionMode.Extended, "i0 i2", KeyModifiers.Shift, "[i0]")]
    [InlineData(SelectionMode.Extended, "i0 i2", KeyModifiers.Control | KeyModifiers.Shift, "[i0 i1 i3 i4]")]
    [InlineData(SelectionMode.Multiple, "i0 i2", KeyModifiers.None, "[all]")]
    [InlineData(SelectionMode.Multiple, "i0 i2", KeyModifiers.Shift, "[all]")]
    [InlineData(SelectionMode.Single, "i2", KeyModifiers.None, "[i2]")]
    public async Task RubberBand_SelectsTheRowsItMeets_ByTheModeAndTheModifiers(
        SelectionMode mode,
        string preset,
        KeyModifiers modifiers,
        string expected
    )
    {
        await using Scene scene = await Scene.StartAsync(mode, focusFirst: false, items: FiveItems);
        scene.Preset(preset);

        Band(scene, (100, 210), modifiers, (100, 50));
        scene.App.Pointer.Up(PointerButton.Left, modifiers);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(expected, scene.SelectionText());
    }

    /// <summary>
    /// The selection follows each move of the band: rows the band leaves go back to what they were before it took them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of five items with i0 and i2 selected.
    ///
    /// Steps:
    /// - With Control, press at (100, 210); move to (100, 50), then (100, 90) over i3, then (100, 215) below the rows; read after each
    ///   move; release. Do the same with no modifier.
    ///
    /// Expected:
    /// - With Control: every item; [i0 i2 i3 i4]; [i0 i2]. With none: [i1 i2 i3 i4]; [i3 i4]; [].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_SelectionFollowsEachMove_AndRowsLeftGoBack()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, items: FiveItems);
        string[] Drag(KeyModifiers modifiers)
        {
            scene.Preset("i0 i2");
            var seen = new string[3];
            Band(scene, (100, 210), modifiers, (100, 50));
            seen[0] = scene.SelectionText();
            scene.App.Pointer.Move(100, 90, modifiers);
            seen[1] = scene.SelectionText();
            scene.App.Pointer.Move(100, 215, modifiers);
            seen[2] = scene.SelectionText();
            scene.App.Pointer.Up(PointerButton.Left, modifiers);
            _ = scene.App.PumpAndSettle();
            scene.Selection.Clear();
            return seen;
        }

        string[] added = Drag(KeyModifiers.Control);
        string[] replaced = Drag(KeyModifiers.None);

        Assert.Equal(["[all]", "[i0 i2 i3 i4]", "[i0 i2]"], added);
        Assert.Equal(["[i1 i2 i3 i4]", "[i3 i4]", "[]"], replaced);
    }

    /// <summary>
    /// In a list that keeps to its bottom, the band starts in the space over the rows and takes the rows where they show, not where
    /// they would be with no space.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of five items with <see cref="VirtualOptions.BottomAligned"/>: its rows are 120 to 220 in the window.
    ///
    /// Steps:
    /// - Press at (100, 30), in the space; move to (100, 110), still over the rows, then to (100, 170), over i2; read after each move;
    ///   release.
    ///
    /// Expected:
    /// - []; then [i0 i1 i2].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_InABottomAlignedList_TakesTheRowsWhereTheyShow()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string> { Virtual = new VirtualOptions { BottomAligned = true } },
            focusFirst: false,
            items: FiveItems
        );

        Band(scene, (100, 30), KeyModifiers.None, (100, 110));
        string space = scene.SelectionText();
        scene.App.Pointer.Move(100, 170, KeyModifiers.None);
        string rows = scene.SelectionText();
        scene.App.Pointer.Up(PointerButton.Left, KeyModifiers.None);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("[]", "[i0 i1 i2]"), (space, rows));
    }

    /// <summary>
    /// The band starts only past the drag size, only from the list's own room, and only while <see cref="ListBoxOptions{T,
    /// TKey}.RubberBand"/> is on; a press on the list's room keeps the focus in the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of five items, i0 selected and focused.
    ///
    /// Steps:
    /// - Press at (100, 210), move to (102, 208), within the drag size; read the selection and the focus; release. Press on the row of
    ///   i1 and move to (100, 90); release; read. In a list with the band off, press at (100, 210) and move to (100, 50); release; read.
    ///
    /// Expected:
    /// - [i0], focus on i0. [i1] (the press on the row). [i0] in the list with the band off.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_StartsPastTheDragSize_FromTheListsRoom_WhileOn()
    {
        string withinSize;
        string focus;
        string fromRow;
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Extended, items: FiveItems, select: "i0"))
        {
            Band(scene, (100, 210), KeyModifiers.None, (102, 208));
            (withinSize, focus) = (scene.SelectionText(), scene.FocusedText());
            scene.App.Pointer.Up();
            Band(scene, (100, 50), KeyModifiers.None, (100, 90));
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
            fromRow = scene.SelectionText();
        }

        await using Scene off = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string> { RubberBand = false },
            items: FiveItems,
            select: "i0"
        );
        Band(off, (100, 210), KeyModifiers.None, (100, 50));
        off.App.Pointer.Up();
        _ = off.App.PumpAndSettle();

        Assert.Equal(("[i0]", "i0"), (withinSize, focus));
        Assert.Equal("[i1]", fromRow);
        Assert.Equal("[i0]", off.SelectionText());
    }

    /// <summary>
    /// The band's look, given by <see cref="ListBoxOptions{T, TKey}.RubberBandLook"/>, is drawn over the rows as the band's rectangle
    /// while the band lasts, takes no pointer, and is not in the accessibility tree; it is hidden after the release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of five items with a band's look.
    ///
    /// Steps:
    /// - Press at (100, 210) and move to (60, 50); settle; read the look's box in the window, the node hit at (80, 90), and whether the
    ///   accessibility tree has the look. Release; read the look's box.
    ///
    /// Expected:
    /// - (60, 50, 40, 160); the row of i3 hit; no node for the look. After: an empty box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_LookIsTheRectangle_OverTheRows_WhileItLasts()
    {
        Element look = default;
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string> { RubberBandLook = () => look = Box() },
            focusFirst: false,
            items: FiveItems
        );

        Band(scene, (100, 210), KeyModifiers.None, (60, 50));
        _ = scene.App.PumpAndSettle();
        Rect during = scene.App.Frames.WindowBox(look.Node);
        NodeHandle hit = scene.App.Frames.List.HitTest(80, 90);
        AccessibilityNode? node = scene.App.AccessibilityTree().Find(look.Node);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        Rect after = scene.App.Tree.Nodes.GetRef(look.Node).Layout.Rect;

        Assert.Equal(new Rect(60, 50, 40, 160), during);
        Assert.Equal(scene.Row("i3").Node, hit);
        Assert.Null(node);
        Assert.Equal(0, after.Width * after.Height);
    }

    /// <summary>
    /// The band meets the rows across too: a band that stays in the room beside the rows selects none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 100 items with a padding of 20 at its right (rows 180 wide), i0 selected.
    ///
    /// Steps:
    /// - Press at (190, 30), in the padding; move to (195, 150); read. Move to (100, 150); read; release.
    ///
    /// Expected:
    /// - [] (the band replaces the selection with no row); [i0 i1 i2 i3 i4 i5 i6] (rows 0 to 6, content 10 to 130).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_BesideTheRows_MeetsNone()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, select: "i0", focusFirst: false, paddingRight: 20);

        Band(scene, (190, 30), KeyModifiers.None, (195, 150));
        string beside = scene.SelectionText();
        scene.App.Pointer.Move(100, 150);
        string over = scene.SelectionText();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[]", beside);
        Assert.Equal("[i0 i1 i2 i3 i4 i5 i6]", over);
    }

    /// <summary>
    /// Past an edge the list scrolls by itself as DD1's drag does, by the distance past it (at most 20) times 50 a second, and the
    /// band takes the rows the scroll brings, made or not; back inside, the scroll stops.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 100 items with a padding of 20 at its right.
    ///
    /// Steps:
    /// - Press at (190, 30), move to (100, 230), 10 past the bottom; pump five frames of 16 ms; read the scroll position and the
    ///   selection. Move to (100, 200); pump a frame; read the position. Release.
    ///
    /// Expected:
    /// - 32 (the first frame starts the clock; four of 16 ms at 500 a second); rows 0 to 12 (the band ends at 210 + 32 = 242). Then 32
    ///   still.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_PastAnEdge_ScrollsByItself_AndTakesTheRowsItBrings()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, paddingRight: 20);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        Band(scene, (190, 30), KeyModifiers.None, (100, 230));
        for (int i = 0; i < 5; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        float scrolled = scroll.Offset.Get().Y;
        string selected = scene.SelectionText();
        scene.App.Pointer.Move(100, 200);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        float stopped = scroll.Offset.Get().Y;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(32, scrolled, 0.01f);
        Assert.Equal("[i0 i1 i2 i3 i4 i5 i6 i7 i8 i9 i10 i11 i12]", selected);
        Assert.Equal(32, stopped, 0.01f);
    }

    /// <summary>
    /// A band held past the bottom scrolls the list to its end and then stops ticking (Issue #1241): the frames settle while the button
    /// is still down, and the band holds the last row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 100 items (it scrolls 1,800) with a padding of 20 at its right.
    ///
    /// Steps:
    /// - Press at (190, 30), move to (100, 230), 10 past the bottom; settle, the button still down; read the scroll position and
    ///   whether i99 is selected; release.
    ///
    /// Expected:
    /// - The settle ends; the position is 1,800, and i99 is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_HeldPastTheEnd_StopsThere_AndSettles()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, paddingRight: 20);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        Band(scene, (190, 30), KeyModifiers.None, (100, 230));
        _ = scene.App.PumpAndSettle();
        float scrolled = scroll.Offset.Get().Y;
        bool last = scene.Selection.IsSelected("i99");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1800, scrolled, 0.01f);
        Assert.True(last);
    }

    /// <summary>
    /// A band stopped at the end of the list starts scrolling again when the pointer goes past the other edge (Issue #1241).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 100 items (it scrolls 1,800) with a padding of 20 at its right.
    ///
    /// Steps:
    /// - Press at (190, 30), move to (100, 230), 10 past the bottom; settle, the button down. Move to (100, 10), 10 above the top;
    ///   pump five frames of 16 ms; read the scroll position; release.
    ///
    /// Expected:
    /// - Less than 1,800: the band's scroll started again toward the start.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_StoppedAtTheEnd_StartsAgainPastTheOtherEdge()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, paddingRight: 20);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        Band(scene, (190, 30), KeyModifiers.None, (100, 230));
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(100, 10);
        for (int i = 0; i < 5; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        float back = scroll.Offset.Get().Y;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.True(back < 1800, $"The band's scroll did not start again: {back}.");
    }

    /// <summary>
    /// Moving the band among the rows made, and its scroll at an edge, allocate nothing in the steady state (design §13.1, "What the
    /// implementation PRs measure" 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 100 items with a padding of 20 at its right, a band's look, and a cache extent that holds all its rows,
    ///   so that no scroll makes or drops one; a press at (190, 30) and a band to (100, 120); warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move to (100, 120) or (100, 160) by the
    ///   iteration's number, and settle. Then move past the bottom to (100, 230) and pump 1,000 frames of 16 ms in those windows,
    ///   moving back to (100, 120) and settling every 20th. Release.
    ///
    /// Expected:
    /// - No allocation in either.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_SteadyState_MovesAndEdgeScroll_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string>
            {
                RubberBandLook = static () => Box(),
                Virtual = new VirtualOptions { CacheExtent = 2_500 },
            },
            focusFirst: false,
            paddingRight: 20
        );
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;
        Band(scene, (190, 30), KeyModifiers.None, (100, 120));

        void Move(int i)
        {
            scene.App.Pointer.Move(100, (i & 1) == 0 ? 120 : 160);
            _ = scene.App.PumpAndSettle();
        }

        // Every 20th frame goes back to the top, so that the scroll never reaches the end.
        void Scroll(int i)
        {
            if ((i % 20) == 0)
            {
                scene.App.Pointer.Move(100, 120);
                scroll.ScrollTo(Vector2.Zero);
                _ = scene.App.PumpAndSettle();
                scene.App.Pointer.Move(100, 230);
            }

            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 100; i++)
        {
            Move(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Move);
        for (int i = 0; i < 100; i++)
        {
            Scroll(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Scroll);
        scene.App.Pointer.Move(100, 120);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
    }

    /// <summary>
    /// The band passes over the rows that cannot be chosen, and only a mouse starts it: a touch or a pen dragged from the list's
    /// room selects nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of five items where i2 cannot be chosen.
    ///
    /// Steps:
    /// - With the mouse, press at (100, 210), move to (100, 50), release; read the selection. With a touch, then a pen: down at
    ///   (100, 210), move to (100, 50), up; read the selection after each.
    ///
    /// Expected:
    /// - [i1 i3 i4]; the same after the touch and after the pen.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_PassesRowsThatCannotBeChosen_AndOnlyAMouseStartsIt()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string> { IsEnabled = s => s != "i2" },
            focusFirst: false,
            items: FiveItems
        );

        Band(scene, (100, 210), KeyModifiers.None, (100, 50));
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        string mouse = scene.SelectionText();
        string[] others = new string[2];
        PointerType[] types = [PointerType.Touch, PointerType.Pen];
        for (int i = 0; i < types.Length; i++)
        {
            scene.Touch(PointerInputKind.Down, 100, 210, types[i]);
            scene.Touch(PointerInputKind.Move, 100, 50, types[i]);
            scene.Touch(PointerInputKind.Up, 100, 50, types[i]);
            others[i] = scene.SelectionText();
        }

        Assert.Equal("[i1 i3 i4]", mouse);
        Assert.Equal(["[i1 i3 i4]", "[i1 i3 i4]"], others);
    }

    /// <summary>
    /// A click on the list's own room, with no drag, changes no selection and invokes nothing; the focus stays on the list's row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of five items with an invoke action, i0 selected and focused.
    ///
    /// Steps:
    /// - Click at (100, 210), below the rows; double-click there. Read the selection, the items invoked, and the focus.
    ///
    /// Expected:
    /// - [i0]; none invoked; the focus on i0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_ClickOnTheListsRoom_ChangesNothing()
    {
        var invoked = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string> { OnInvoke = invoked.Add },
            items: FiveItems,
            select: "i0"
        );

        scene.App.Pointer.Move(100, 210);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[i0]", scene.SelectionText());
        Assert.Empty(invoked);
        Assert.Equal("i0", scene.FocusedText());
    }

    /// <summary>
    /// In a horizontal list the band meets the rows along the horizontal axis, and only where it also meets them along the vertical
    /// one; past the end edge the list scrolls by itself across, as a vertical list does down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended horizontal list of 100 items, its rows 20 wide and 180 high, with a padding of 20 at its bottom: the list's own
    ///   room below the rows, from 200 to 220 in the window.
    ///
    /// Steps:
    /// - Press at (10, 210), below the row of i0; move to (70, 205), still below the rows; read the selection. Move to (70, 100); read
    ///   the selection. Move to (210, 100), 10 past the right edge; pump five frames of 16 ms; read the scroll position across and the
    ///   selection. Release.
    ///
    /// Expected:
    /// - [] (the band spans the rows from 0 to 80 across but not their height); [i0 i1 i2 i3] (the rows from 0 to 80 across); 32 across (the first frame starts the clock, four of 16 ms at 500 a second);
    ///   rows 0 to 12 (the band ends at 210 + 32 = 242).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RubberBand_Horizontal_MeetsTheRowsAcross_AndScrollsPastTheEndEdge()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, horizontal: true);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        Band(scene, (10, 210), KeyModifiers.None, (70, 205));
        string below = scene.SelectionText();
        scene.App.Pointer.Move(70, 100);
        string across = scene.SelectionText();
        scene.App.Pointer.Move(210, 100);
        for (int i = 0; i < 5; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        float scrolled = scroll.Offset.Get().X;
        string selected = scene.SelectionText();
        scene.App.Pointer.Move(100, 100);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[]", below);
        Assert.Equal("[i0 i1 i2 i3]", across);
        Assert.Equal(32, scrolled, 0.01f);
        Assert.Equal("[i0 i1 i2 i3 i4 i5 i6 i7 i8 i9 i10 i11 i12]", selected);
    }

    // A press at a point with modifiers, and a move to another.
    private static void Band(Scene scene, (int X, int Y) from, KeyModifiers modifiers, (int X, int Y) to)
    {
        scene.App.Pointer.Move(from.X, from.Y, modifiers);
        scene.App.Pointer.Down(PointerButton.Left, modifiers);
        scene.App.Pointer.Move(to.X, to.Y, modifiers);
    }
}
