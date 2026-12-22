using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The list box's rows dragged while the app changes the items (design §13.1, "Reordering"; Issue #1568): the place is shown again
// from where the pointer is, with no move of the pointer. The scene is the one of the drags (ListBoxTests.Drag.cs): the list's box is
// at y 20, and the row of item n is at y 20 + 20 n while the list is not scrolled.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// When the app changes the items during a drag, the layout after the change shows the place again from where the pointer is, with
    /// no move of the pointer: every made row's shift is the one of the place a release asks for (design §13.1, "Reordering"; the
    /// owner's answer in PR #1567's comment 7949797167, Issue #1568).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own, whose handler records the requests and moves the items.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (y 135); settle. The app takes i0 out; settle, the pointer still; read the shifts of i1 to i7.
    ///   Release; settle; read the request and the first seven items.
    ///
    /// Expected:
    /// - y 135 is now i6's second half, the place before i7: i1 0, i2 +80, i3 to i6 −20, i7 0. "i2 > i7"; i1 i3 i4 i5 i6 i2 i7.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ItemsTakenOutMeanwhile_ShowThePlaceAgain()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set([.. scene.Items.Get().Skip(1)]);
        _ = scene.App.PumpAndSettle();
        string shifts = Shifts(scene, "i1 i2 i3 i4 i5 i6 i7");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("i1 0, i2 80, i3 -20, i4 -20, i5 -20, i6 -20, i7 0", shifts);
        Assert.Equal(["i2 > i7"], moves);
        Assert.Equal("i1 i3 i4 i5 i6 i2 i7", Head(scene, 7));
    }

    /// <summary>
    /// A horizontal list shows the place again across when the app puts an item in during a drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A horizontal multiple list (rows 20 wide from x 0) with a preview of its own; the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (x 115); settle. The app puts "a" after i2; settle, the pointer still; read the shifts across of
    ///   i1 to i5 and a. Release; settle.
    ///
    /// Expected:
    /// - x 115 is now i4's second half, the place before i5: i1 0, i2 +60, i3 −20, i4 −20, i5 0, a −20. "i2 > i5".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_InAHorizontalList_ItemPutInMeanwhile_ShowsThePlaceAgain()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, horizontal: true, preview: true);

        Press(scene, 50, 40);
        scene.App.Pointer.Move(60, 40);
        scene.App.Pointer.Move(115, 40);
        _ = scene.App.PumpAndSettle();
        List<string> items = [.. scene.Items.Get()];
        items.Insert(3, "a");
        scene.Items.Set(items);
        _ = scene.App.PumpAndSettle();
        string shifts = string.Join(", ", "i1 i2 i3 i4 i5 a".Split(' ').Select(i => $"{i} {(TransformOf(scene, i) is { } m ? m.M31 : 0)}"));
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("i1 0, i2 60, i3 -20, i4 -20, i5 0, a -20", shifts);
        Assert.Equal(["i2 > i5"], moves);
    }

    /// <summary>
    /// An item put in before the rows that show keeps them where they are (the list keeps its anchor in view, design §3.4): the place
    /// under the still pointer is the one it was, read with the scroll the layout wrote, in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own; the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (y 135); settle. The app puts "a" first; settle, the pointer still; read the scroll position and
    ///   the shifts of i1 to i6. Release; settle.
    ///
    /// Expected:
    /// - Scrolled by a row (20); i1 0, i2 +60, i3 to i5 −20, i6 0, as before the change; "i2 > i6".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ItemPutInBeforeTheRowsShown_KeepsThePlace()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set(["a", .. scene.Items.Get()]);
        _ = scene.App.PumpAndSettle();
        float scrolled = scroll.Offset.Get().Y;
        string shifts = Shifts(scene, "i1 i2 i3 i4 i5 i6");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(20, scrolled, 0.01f);
        Assert.Equal("i1 0, i2 60, i3 -20, i4 -20, i5 -20, i6 0", shifts);
        Assert.Equal(["i2 > i6"], moves);
    }

    /// <summary>
    /// With the pointer off the list (after a leave), a change of the items shows no place: the rows stay at their own places, and a
    /// release there asks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own; the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (y 135), then off the list to the right (x 300, y 135); settle. The app takes i0 out; settle, the
    ///   pointer still; read the rows shifted. Release; settle.
    ///
    /// Expected:
    /// - No row shifted; no request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OffTheList_ItemsTakenOutMeanwhile_ShowNoPlace()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        scene.App.Pointer.Move(300, 135);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set([.. scene.Items.Get().Skip(1)]);
        _ = scene.App.PumpAndSettle();
        string shifted = Shifted(scene);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(string.Empty, shifted);
        Assert.Empty(moves);
    }

    /// <summary>
    /// When the dragged item leaves the items during the drag, the drag goes on with no row shifted, and its release asks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own; the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (y 135); settle. The app takes i2 out; settle; read the rows shifted and whether the list is
    ///   still dragged over. Release; settle.
    ///
    /// Expected:
    /// - No row shifted; the list is dragged over; no request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_DraggedItemTakenOutMeanwhile_GoesOn_AndAsksNothing()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set([.. scene.Items.Get().Where(i => i != "i2")]);
        _ = scene.App.PumpAndSettle();
        string shifted = Shifted(scene);
        bool over = (scene.App.Tree.Nodes.GetRef(scene.Box.Node).Pseudo & PseudoState.DragOver) != 0;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(string.Empty, shifted);
        Assert.True(over);
        Assert.Empty(moves);
    }

    /// <summary>
    /// While the list scrolls by itself at its edge, an item put in shows the place again too: the dragged row shows where the release
    /// puts it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own (10 × 10), whose handler records the requests and moves the items.
    ///
    /// Steps:
    /// - Press on i2 at y 61 (the preview starts 1 above the pointer), move to y 71, then to y 215, where the preview is 4 past the
    ///   bottom; pump five frames of 16 ms; read the scroll position. The app puts "a" first; pump a frame of 16 ms; read where i2
    ///   shows (its box's y and its shift). Release; settle; read where i2 is.
    ///
    /// Expected:
    /// - The list scrolled; i2 shows where the release put it; one request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_AtTheEdge_ItemPutInMeanwhile_ShowsWhereTheReleasePutsIt()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        Press(scene, 10, 61);
        scene.App.Pointer.Move(10, 71);
        scene.App.Pointer.Move(10, 215);
        for (int i = 0; i < 5; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        float scrolled = scroll.Offset.Get().Y;
        scene.Items.Set(["a", .. scene.Items.Get()]);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        float shown = scene.App.Tree.Nodes.GetRef(scene.Row("i2").Node).Layout.Rect.Y + (TransformOf(scene, "i2")?.M32 ?? 0);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        float put = scene.App.Tree.Nodes.GetRef(scene.Row("i2").Node).Layout.Rect.Y;

        Assert.True(scrolled > 0, $"scrolled {scrolled}");
        Assert.Equal(put, shown, 0.01f);
        _ = Assert.Single(moves);
    }

    /// <summary>
    /// A change of the items that also moves the list's box shows the place under the pointer where it is in the window, not where
    /// it was in the box: the place shown is the one a release asks for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a box 40 tall shown by a signal (hidden first), then a multiple list 200 × 200 at y 0, with a preview of its own;
    ///   the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 (y 50) to y 60, then to i5's second half (y 115); settle. In one batch the app takes i0 out and shows the box, so
    ///   that the list is at y 40; settle, the pointer still; read the shifts of i1 to i5 along y. Release; settle.
    ///
    /// Expected:
    /// - y 115 is now 75 in the list, i4's second half, the place before i5: i1 0, i2 +40, i3 −20, i4 −20, i5 0. "i2 > i5".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ItemsChangeAndTheListMoves_ShowsThePlaceUnderThePointer()
    {
        var moves = new List<string>();
        Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 100).Select(i => $"i{i}")]);
        Signal<bool> above = Signal.Create(false);
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => moves.Add(string.Join(' ', keys) + " > " + (target.AtEnd ? "end" : target.Before)),
            MovePreview = _ => Box().Width(10).Height(10),
        };
        var rows = new Dictionary<string, Element>();
        Element Look(ListRowLook<string> look)
        {
            Element row = Box().Width(200).Height(20);
            rows[look.Item.Get()] = row;
            return row;
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Show(above, () => Box().Width(50).Height(40)),
                ListBox(items, s => s, new SelectionModel<string>(SelectionMode.Multiple), Look, options).Width(200).Height(200)
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(10, 50);
        app.Pointer.Down();
        app.Pointer.Move(10, 60);
        app.Pointer.Move(10, 115);
        _ = app.PumpAndSettle();
        ReactiveRuntime.Batch(() =>
        {
            items.Set([.. items.Get().Skip(1)]);
            above.Set(true);
        });
        _ = app.PumpAndSettle();
        string shifts = string.Join(
            ", ",
            "i1 i2 i3 i4 i5".Split(' ').Select(i => $"{i} {(app.Tree.Nodes.GetRef(rows[i].Node).Visual?.Transform is { } m ? m.M32 : 0)}")
        );
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal("i1 0, i2 40, i3 -20, i4 -20, i5 0", shifts);
        Assert.Equal(["i2 > i5"], moves);
    }

    /// <summary>
    /// A wheel over the list during a drag moves the rows under the still pointer: the place shown is the one a release asks for
    /// (the author's proposal, which waits for the owner: PR #1577).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own, whose handler records the requests and moves the items.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (y 135); settle. Turn the wheel down over the list (50); settle; read the scroll position and
    ///   where i2 shows (its box's y and its shift). Release; settle; read where i2 is.
    ///
    /// Expected:
    /// - The list scrolled; i2 shows where the release put it; one request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_WheelMeanwhile_ShowsWhereTheReleasePutsIt()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
        WheelAt(scene.App, 10, 135, 50);
        _ = scene.App.PumpAndSettle();
        float scrolled = scroll.Offset.Get().Y;
        float shown = scene.App.Tree.Nodes.GetRef(scene.Row("i2").Node).Layout.Rect.Y + (TransformOf(scene, "i2")?.M32 ?? 0);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        float put = scene.App.Tree.Nodes.GetRef(scene.Row("i2").Node).Layout.Rect.Y;

        Assert.True(scrolled > 0, $"scrolled {scrolled}");
        Assert.Equal(put, shown, 0.01f);
        _ = Assert.Single(moves);
    }

    /// <summary>
    /// During a drag, the frames that place again allocate nothing in the steady state: a scroll of the list (ScrolledInDrag), and
    /// a change of the items with the layout after it (the watcher's AfterLayout), each with a change of the place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own and a cache extent that holds all its rows, so that no scroll and no change of
    ///   the items makes or drops one; i2 dragged to y 135; two lists of the same items, the second with i0 and i1 swapped.
    ///
    /// Steps:
    /// - Warm up 100 rounds. Then 1,000 scrolls in the measuring helper, to 20 or back to 0 by the index, each with a settle. Then
    ///   1,000 frames in the measuring helper, each after the one list or the other is written unmeasured (the app's change).
    ///
    /// Expected:
    /// - No allocation; no request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_PlaceAgainInADrag_AllocatesNothing()
    {
        var moves = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => moves.Add(string.Join(' ', keys)),
            MovePreview = _ => Box().Width(10).Height(10),
            Virtual = new VirtualOptions { CacheExtent = 2_500 },
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;
        string[] first = [.. scene.Items.Get()];
        string[] second = [first[1], first[0], .. first[2..]];
        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();

        void Scroll(int i)
        {
            scroll.ScrollTo((i & 1) == 0 ? new Vector2(0, 20) : Vector2.Zero);
            _ = scene.App.PumpAndSettle();
        }

        void Write(int i) => scene.Items.Set((i & 1) == 0 ? second : first);

        void Frame(int i) => _ = scene.App.PumpAndSettle();

        for (int i = 0; i < 100; i++)
        {
            Scroll(i);
            Write(i);
            Frame(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Scroll);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Write, Frame);
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Empty(moves);
    }

    // A turn of the wheel at a point, the left button held (a drag goes on).
    private static void WheelAt(HeadlessApp app, int x, int y, float delta) =>
        app.Input.Handle(
            new PointerInput(
                PointerInputKind.Wheel,
                x,
                y,
                PointerButton.None,
                PointerButtons.Left,
                KeyModifiers.None,
                0,
                app.Time.Elapsed,
                PointerType.Mouse,
                Delta: new Vector2(0, delta)
            )
        );
}
