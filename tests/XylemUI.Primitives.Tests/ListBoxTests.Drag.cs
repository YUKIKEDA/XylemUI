using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The list box's rows dragged to move them (design §13.1, "Reordering"; §7, "Drag and drop"): the place a release asks for, the gap
// the rows open meanwhile, the rows that move, the ways a drag ends with no move, and the preview. The list's box is at y 20 (after the
// 20 tall box before it), so the row of item n is at y 20 + 20 n while the list is not scrolled. The drags hold the left button and
// move past the drag size first (the headless size is 4).
public sealed partial class ListBoxTests
{
    /// <summary>
    /// A row dragged down asks, at its release, to move before the item after the half of the row it is over; meanwhile the rows
    /// between move up by its length and it shows at the place; after the drop every row is back at its own place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with nothing selected, a preview of its own (so that the scene's rows stay), whose handler moves the items.
    ///
    /// Steps:
    /// - Press on i2 (y 70), move to y 80, then to the second half of i5 (y 135); read the shifts of i1 to i6. Release; settle; read
    ///   the request, the first seven items, and every made row's shift.
    ///
    /// Expected:
    /// - i1 0, i2 +60, i3 -20, i4 -20, i5 -20, i6 0. "i2 > i6"; i0 i1 i3 i4 i5 i2 i6; no row shifted.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_Down_OpensTheGap_AndAsksForThePlace()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
        string shifts = Shifts(scene, "i1 i2 i3 i4 i5 i6");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("i1 0, i2 60, i3 -20, i4 -20, i5 -20, i6 0", shifts);
        Assert.Equal(["i2 > i6"], moves);
        Assert.Equal("i0 i1 i3 i4 i5 i2 i6", Head(scene, 7));
        Assert.Equal(string.Empty, Shifted(scene));
    }

    /// <summary>
    /// A row dragged up asks to move before the item whose first half it is over; the rows between move down by its length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of a drag down.
    ///
    /// Steps:
    /// - Press on i5 (y 130), move to y 120, then to the first half of i2 (y 65); read the shifts of i1 to i6. Release; settle.
    ///
    /// Expected:
    /// - i1 0, i2 +20, i3 +20, i4 +20, i5 -60, i6 0. "i5 > i2".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_Up_OpensTheGap_AndAsksForThePlace()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true);

        Press(scene, 10, 130);
        scene.App.Pointer.Move(10, 120);
        scene.App.Pointer.Move(10, 65);
        _ = scene.App.PumpAndSettle();
        string shifts = Shifts(scene, "i1 i2 i3 i4 i5 i6");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("i1 0, i2 20, i3 20, i4 20, i5 -60, i6 0", shifts);
        Assert.Equal(["i5 > i2"], moves);
    }

    /// <summary>
    /// A selected row dragged with no modifier moves every selected row, in the order of the items, and the selection stays as it
    /// was: the press's up, which would select the row alone, gives no click after a drag. The preview gets the keys that move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list whose i3 and then i1 are selected, with a preview that records the keys it gets; the handler records the
    ///   requests and does not move the items.
    ///
    /// Steps:
    /// - Press on i3 (y 90), move to y 100, then to the second half of i6 (y 155); release; settle.
    ///
    /// Expected:
    /// - The preview got "i1 i3"; "i1 i3 > i7"; the selection is [i1 i3].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OfASelectedRow_MovesEverySelectedRow_AndKeepsTheSelection()
    {
        var moves = new List<string>();
        var previews = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, apply: false, previews: previews);
        scene.Preset("i3 i1");

        Press(scene, 10, 90);
        scene.App.Pointer.Move(10, 100);
        scene.App.Pointer.Move(10, 155);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["i1 i3"], previews);
        Assert.Equal(["i1 i3 > i7"], moves);
        Assert.Equal("[i1 i3]", scene.SelectionText());
    }

    /// <summary>
    /// A drag released outside the list, a drag cancelled with Esc, and a drag released at its own place ask nothing, and the rows go
    /// back to their places.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own; the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half, then below the list (y 300), where the list scrolls by itself to its end; settle, the button
    ///   still down (the scroll stops asking for frames at the end, Issue #1241); read the rows shifted; release; Home, which
    ///   brings the list back to its start. Drag i2 to i5's second half, press Esc, release. Drag i2 to i2's second half (y 75, after
    ///   y 85), and release. Drag i2 to i2's first half (y 65, after y 85), and release. Settle and read the rows shifted after each
    ///   release.
    ///
    /// Expected:
    /// - No request; no row shifted once the pointer left the list, and none after each release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OutsideCancelledOrInPlace_AsksNothing()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true);
        var shifted = new List<string>();

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        scene.App.Pointer.Move(10, 300);
        _ = scene.App.PumpAndSettle();
        shifted.Add(Shifted(scene));
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        shifted.Add(Shifted(scene));
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.PumpAndSettle();

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        shifted.Add(Shifted(scene));

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 85);
        scene.App.Pointer.Move(10, 75);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        shifted.Add(Shifted(scene));

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 85);
        scene.App.Pointer.Move(10, 65);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        shifted.Add(Shifted(scene));

        Assert.Empty(moves);
        Assert.Equal([string.Empty, string.Empty, string.Empty, string.Empty, string.Empty], shifted);
    }

    /// <summary>
    /// The place a drag asks for counts the list's scroll position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own, scrolled to its end with End (i90 at y 20); the handler records the requests.
    ///
    /// Steps:
    /// - Press on i92 (y 70), move to y 80, then to the second half of i95 (y 135); release.
    ///
    /// Expected:
    /// - "i92 > i96".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_InAScrolledList_CountsTheScroll()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.PumpAndSettle();

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["i92 > i96"], moves);
    }

    /// <summary>
    /// The place a drag asks for starts at the rows' start, past the list's padding.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list 200 × 240 with a padding of 40 at its top, at y 0, whose handler records the requests.
    ///
    /// Steps:
    /// - Press on i2 (y 90), move to y 100, then to the second half of i5 (y 155); release.
    ///
    /// Expected:
    /// - "i2 > i6" (counted from the list's border box, y 155 would be the second half of i7).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_CountsTheListsPadding()
    {
        var moves = new List<string>();
        Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 100).Select(i => $"i{i}")]);
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => moves.Add(string.Join(' ', keys) + " > " + (target.AtEnd ? "end" : target.Before)),
            MovePreview = _ => Box().Width(10).Height(10),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                ListBox(items, s => s, new SelectionModel<string>(SelectionMode.Multiple), _ => Box().Width(200).Height(20), options)
                    .Width(200)
                    .Height(240)
                    .Padding(0, 40, 0, 0)
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(10, 90);
        app.Pointer.Down();
        app.Pointer.Move(10, 100);
        app.Pointer.Move(10, 155);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(["i2 > i6"], moves);
    }

    /// <summary>
    /// A horizontal list moves its rows across: the place is found along x, and the rows shift along x.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A horizontal multiple list (rows 20 wide from x 0) with a preview of its own; the handler records the requests.
    ///
    /// Steps:
    /// - Press on i2 (x 50, y 40), move to x 60, then to the second half of i5 (x 115); read i3's and i2's shifts; release.
    ///
    /// Expected:
    /// - i3 moved by (-20, 0), i2 by (60, 0); "i2 > i6".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_InAHorizontalList_MovesAcross()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, horizontal: true, preview: true);

        Press(scene, 50, 40);
        scene.App.Pointer.Move(60, 40);
        scene.App.Pointer.Move(115, 40);
        _ = scene.App.PumpAndSettle();
        Matrix3x2? three = TransformOf(scene, "i3");
        Matrix3x2? two = TransformOf(scene, "i2");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(Matrix3x2.CreateTranslation(-20, 0), three);
        Assert.Equal(Matrix3x2.CreateTranslation(60, 0), two);
        Assert.Equal(["i2 > i6"], moves);
    }

    /// <summary>
    /// A row made while a drag goes on takes its shift for the drag's place at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own; the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (y 135); the app puts a new item "n" after i3; settle; read n's shift.
    ///
    /// Expected:
    /// - n, between the dragged row and the place, is moved up by a row's length.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ARowMadeMeanwhile_TakesItsShift()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
        List<string> items = [.. scene.Items.Get()];
        items.Insert(4, "n");
        scene.Items.Set(items);
        _ = scene.App.PumpAndSettle();
        Matrix3x2? made = TransformOf(scene, "n");
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(Matrix3x2.CreateTranslation(0, -20), made);
    }

    /// <summary>
    /// With no preview of the app's, the preview is the row's look made again for the dragged item, with whether it is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list whose i2 is selected, with no MovePreview; the scene's look records each item it makes a look for.
    ///
    /// Steps:
    /// - Count the looks made for i2; drag i2 past the drag size; settle; count again; read the last look's selected value.
    ///
    /// Expected:
    /// - One more look of i2, selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_WithNoPreview_MakesTheRowsLookAgain()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, apply: false);
        scene.Preset("i2");
        int before = scene.LooksOf("i2");

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        _ = scene.App.PumpAndSettle();
        int after = scene.LooksOf("i2");
        bool selected = scene.LastLookSelected;
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(before + 1, after);
        Assert.True(selected);
    }

    /// <summary>
    /// A row of one list dropped on another list asks neither list to move anything: a list takes its own rows' drags only, so the
    /// other list is no drop target and has no drag-over state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two lists of 100 rows side by side (x 0 and x 200), each 200 × 200 with a handler that records its requests.
    ///
    /// Steps:
    /// - Press on the first list's i2 (x 10, y 50), move to y 60, then to the second list's i5 (x 210, y 115); read the second list's
    ///   drag-over state; release; settle.
    ///
    /// Expected:
    /// - No drag-over state; neither list asked anything.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OntoAnotherList_AsksNothing()
    {
        var moves = new List<string>();
        Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 100).Select(i => $"i{i}")]);
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => moves.Add(string.Join(' ', keys)),
            MovePreview = _ => Box().Width(10).Height(10),
        };
        Element second = default;
        Element MakeList() =>
            ListBox(items, s => s, new SelectionModel<string>(SelectionMode.Multiple), _ => Box().Width(200).Height(20), options)
                .Width(200)
                .Height(200);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element first = MakeList();
            second = MakeList();
            return Row(first, second);
        });
        _ = app.PumpAndSettle();

        app.Pointer.Move(10, 50);
        app.Pointer.Down();
        app.Pointer.Move(10, 60);
        app.Pointer.Move(210, 115);
        bool over = (app.Tree.Nodes.GetRef(second.Node).Pseudo & PseudoState.DragOver) != 0;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.False(over);
        Assert.Empty(moves);
    }

    /// <summary>
    /// The moves of a drag over the list allocate nothing in the steady state, those that change the place and those that do not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own, i2 dragged to y 135 (the place before i6).
    ///
    /// Steps:
    /// - Warm up 100 steps; then 1,000 steps in the measuring helper: by the step's index, to y 155 (before i7), y 135 (before i6),
    ///   y 137, and y 135 (no change of place), each with a settle. Then read the shift of i6.
    ///
    /// Expected:
    /// - No allocation; i6 is not moved (the place is before i6).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DragMoves_AllocateNothing()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);
        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();

        void Step(int i)
        {
            scene.App.Pointer.Move(
                10,
                (i & 3) switch
                {
                    0 => 155,
                    2 => 137,
                    _ => 135,
                }
            );
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, i => Step(i + 1_000_000));
        Matrix3x2? six = TransformOf(scene, "i6");
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Null(six);
        Assert.Empty(moves);
    }

    /// <summary>
    /// The release that ends a drag over the list, which asks for the move and closes the drag's preview, allocates nothing in the
    /// steady state: the preview's root leaves without an input part (row Q24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list whose handler of moves counts the requests and moves nothing, with the default preview (the row's look made
    ///   again).
    ///
    /// Steps:
    /// - Warm up 100 drags. Then 1,000 runs in the measuring helper, each prepared unmeasured (press i3 at y 70, move to y 80 and to
    ///   y 135, settle) and measured from the release to the settle after it.
    ///
    /// Expected:
    /// - No allocation; one request for each drag: the warm-up's 100 and every run the helper returns.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DragRelease_AllocatesNothing()
    {
        int moves = 0;
        var options = new ListBoxOptions<string, string> { OnMove = (keys, target) => moves++ };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options);

        void Prepare(int i)
        {
            Press(scene, 10, 70);
            scene.App.Pointer.Move(10, 80);
            scene.App.Pointer.Move(10, 135);
            _ = scene.App.PumpAndSettle();
        }

        void Release(int i)
        {
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Prepare(i);
            Release(i);
        }

        int runs = PerformanceAssert.DoesNotAllocate(1_000, Prepare, Release);

        Assert.Equal(100 + runs, moves);
    }

    private static void Press(Scene scene, int x, int y)
    {
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
    }

    private static Matrix3x2? TransformOf(Scene scene, string item) => scene.App.Tree.Nodes.GetRef(scene.Row(item).Node).Visual?.Transform;

    // Each item's shift along y, as "item shift".
    private static string Shifts(Scene scene, string items) =>
        string.Join(", ", items.Split(' ').Select(i => $"{i} {(TransformOf(scene, i) is { } m ? m.M32 : 0)}"));

    // The made rows that have a transform.
    private static string Shifted(Scene scene) =>
        string.Join(' ', scene.Items.Get().Where(i => scene.HasRow(i) && TransformOf(scene, i) is not null));
}
