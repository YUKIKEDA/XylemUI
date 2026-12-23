using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The rows a drag moves, told to the look (ListRowLook.IsMoving), and the slides of ListBoxOptions.MoveTransition (design §13.1,
// "Reordering", the owner's decisions 8 and 12 in Issue #1095). The list's box is at y 20, so the row of item n is at y 20 + 20 n; the
// slides are 100 ms and linear, so a row 20 from its target is 10 from it at half of them. The frames are pumped by hand: a settle
// would run every slide to its end.
public sealed partial class ListBoxTests
{
    private static readonly MoveTransition Linear100 = new(TimeSpan.FromMilliseconds(100), Curve.Linear);

    /// <summary>
    /// A drag tells the looks of the rows it moves, from its start to its end: the selected rows when the dragged row is selected,
    /// else the dragged row alone; a drop, Esc, and a release outside the list all end it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with a preview of its own whose handler moves the items; i1 and i3 selected.
    ///
    /// Steps:
    /// - Drag i3 (y 90) to y 100; read the moving rows of i0 to i5. Release over i6's second half; read them. Drag i0, which is not
    ///   selected, and read them; press Esc and read them. Drag i0 again, move below the window's list to x 300, release there, and
    ///   read them.
    ///
    /// Expected:
    /// - "i1 i3" during the first drag, none after the drop; "i0" during the second, none after Esc; none after the release outside.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IsMoving_MarksTheRowsADragMoves_UntilItEnds()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, preview: true);
        scene.Preset("i1 i3");
        const string rows = "i0 i1 i2 i3 i4 i5 i6";

        Press(scene, 10, 90);
        scene.App.Pointer.Move(10, 100);
        _ = scene.App.PumpAndSettle();
        string dragging = scene.MovingOf(rows);
        scene.App.Pointer.Move(10, 155);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        string dropped = scene.MovingOf(rows);

        Press(scene, 10, 30);
        scene.App.Pointer.Move(10, 40);
        _ = scene.App.PumpAndSettle();
        string alone = scene.MovingOf(rows);
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        string cancelled = scene.MovingOf(rows);

        Press(scene, 10, 30);
        scene.App.Pointer.Move(10, 40);
        scene.App.Pointer.Move(300, 40);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("i1 i3", string.Empty), (dragging, dropped));
        Assert.Equal(("i0", string.Empty), (alone, cancelled));
        Assert.Equal(string.Empty, scene.MovingOf(rows));
    }

    /// <summary>
    /// The preview made from the look of the dragged row is told it moves; a row made while the drag goes on, for a selected item
    /// that moves, is told so when it is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list whose drags preview the look of the row, with i2 and i95 selected; the handler records the requests.
    ///
    /// Steps:
    /// - Drag i2 (y 70) to y 80; read the last look made for i2 (the preview). Move below the list (y 300), where it scrolls by itself
    ///   to its end; settle; read the look of i95, made meanwhile. Press Esc; release; read it again.
    ///
    /// Expected:
    /// - The preview's IsMoving is true; i95's row is made during the drag and moving; after Esc it is not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IsMoving_IsTrue_ForThePreview_AndForARowMadeDuringTheDrag()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, apply: false);
        scene.Preset("i2 i95");
        int looks = scene.LooksOf("i2");

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        _ = scene.App.PumpAndSettle();
        bool preview = scene.LooksOf("i2") == looks + 1 && scene.MovingSignal("i2").Get();
        bool madeBefore = scene.HasRow("i95");
        scene.App.Pointer.Move(10, 300);
        _ = scene.App.PumpAndSettle();
        bool made = scene.HasRow("i95") && scene.MovingSignal("i95").Get();
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.True(preview);
        Assert.False(madeBefore);
        Assert.True(made);
        Assert.False(scene.MovingSignal("i95").Get());
    }

    /// <summary>
    /// The rows of a list with groups, which moves none, are never told they move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list in groups with a handler of moves and a slide of 100 ms.
    ///
    /// Steps:
    /// - Press on i2's row (y 90, under g0's header) and drag to y 160; settle; read the moving rows and the request; release.
    ///
    /// Expected:
    /// - No row moving; no request; no row has a transition.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IsMoving_AndSlides_NeverInAListWithGroups()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, groups: true, slide: Linear100);

        Press(scene, 10, 90);
        scene.App.Pointer.Move(10, 100);
        scene.App.Pointer.Move(10, 160);
        _ = scene.App.PumpAndSettle();
        string moving = scene.MovingOf("i0 i1 i2 i3 i4 i5");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(string.Empty, moving);
        Assert.Empty(moves);
        Assert.DoesNotContain("i0 i1 i2 i3 i4 i5".Split(' '), i => TransitionsOf(scene, i) is not null);
    }

    /// <summary>
    /// With a move transition the rows slide to the gap of a drag; after a drop the app answered in the call, they are at their new
    /// places at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own and a slide of 100 ms, linear; the handler moves the items.
    ///
    /// Steps:
    /// - Drag i2 (y 70) to y 80, then to i5's second half (y 135); a frame; read the drawn shift of i3 and i2; 50 ms; read them; settle;
    ///   read them. Release; a frame; read the drawn shifts of i3, i4, and i2 and whether any row still moves.
    ///
    /// Expected:
    /// - 0 and 0 on the first frame, −10 and +30 at 50 ms, −20 and +60 at the end; after the drop every drawn shift is 0 on the first
    ///   frame, and the order is i0 i1 i3 i4 i5 i2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slide_ToTheGap_AndAtOnceAfterADropTheAppAnswered()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true, slide: Linear100);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        scene.App.Pump(TimeSpan.Zero);
        string start = Drawn(scene, "i3 i2");
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        string half = Drawn(scene, "i3 i2");
        _ = scene.App.PumpAndSettle();
        string end = Drawn(scene, "i3 i2");
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.FromMilliseconds(16));

        Assert.Equal(("i3 0, i2 0", "i3 -10, i2 30", "i3 -20, i2 60"), (start, half, end));
        Assert.Equal("i3 0, i4 0, i2 0", Drawn(scene, "i3 i4 i2"));
        Assert.Equal("i0 i1 i3 i4 i5 i2", Head(scene, 6));
        Assert.Equal(string.Empty, Shifted(scene));
    }

    /// <summary>
    /// After Esc, after a release outside the list, and after a drop the app does not answer in the call, the rows slide back; items
    /// the app writes while they slide put them at their places at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own and a slide of 100 ms, linear; the handler records the requests and does not move
    ///   the items.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half; settle; press Esc; release; 50 ms; read the drawn shift of i3; settle. Drag i2 there again;
    ///   settle; move to x 300 (out of the list); 50 ms; read i3; release; settle. Drag i2 there again; settle; release (the handler
    ///   asks, the items stay); 50 ms; read i3; write the moved items; a frame; read i3 and i2.
    ///
    /// Expected:
    /// - i3 at −10 at half of each slide back; after the items are written, i3 and i2 at 0 at once, and no row moves.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slide_Back_AfterEscOutsideOrAnUnansweredDrop_AndAtOnceWhenTheItemsCome()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true, slide: Linear100);

        DragToTheGap(scene);
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        string escaped = Drawn(scene, "i3");
        _ = scene.App.PumpAndSettle();

        DragToTheGap(scene);
        scene.App.Pointer.Move(300, 135);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        string outside = Drawn(scene, "i3");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        DragToTheGap(scene);
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        string unanswered = Drawn(scene, "i3");
        scene.Items.Set(Moved(scene.Items.Peek(), ["i2"], new MoveTarget<string>("i6", AtEnd: false)));
        scene.App.Pump(TimeSpan.FromMilliseconds(16));

        Assert.Equal(("i3 -10", "i3 -10", "i3 -10"), (escaped, outside, unanswered));
        Assert.Equal(["i2 > i6"], moves);
        Assert.Equal("i3 0, i2 0", Drawn(scene, "i3 i2"));
        Assert.Equal(string.Empty, Shifted(scene));
    }

    /// <summary>
    /// A drag that starts while rows slide back goes on from where they are.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the slides back.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half; settle; Esc; release; 50 ms (i3 at −10). Drag i7 (y 160) to y 150, then to i3's first half
    ///   (y 85); a frame; 50 ms; read i3; settle; read i3 and i7.
    ///
    /// Expected:
    /// - i3 at +5 at half of the new slide (from −10 to +20), then +20; i7 at −80.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slide_ASecondDrag_GoesOnFromWhereTheRowsAre()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true, slide: Linear100);

        DragToTheGap(scene);
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        Press(scene, 10, 160);
        scene.App.Pointer.Move(10, 150);
        scene.App.Pointer.Move(10, 85);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        string half = Drawn(scene, "i3");
        _ = scene.App.PumpAndSettle();
        string end = Drawn(scene, "i3 i7");
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("i3 5", "i3 20, i7 -80"), (half, end));
    }

    /// <summary>
    /// A row made while a drag goes on takes its shift at once and slides back with the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the slides back.
    ///
    /// Steps:
    /// - Drag i2 (y 70) to y 80, then below the list (y 300), where it scrolls by itself to its end; settle, the button down; read
    ///   whether i95's row is made. Move back into the list (y 215, the second half of i98); settle; read i95's drawn shift. Press
    ///   Esc; release; a frame; 50 ms; read i95's drawn shift.
    ///
    /// Expected:
    /// - i95's row is made during the drag, at −20; at half of the slide back it is at −10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slide_ARowMadeDuringTheDrag_SlidesBackWithTheOthers()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true, slide: Linear100);
        bool before = scene.HasRow("i95");

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 300);
        _ = scene.App.PumpAndSettle();
        bool made = scene.HasRow("i95");
        scene.App.Pointer.Move(10, 215);
        _ = scene.App.PumpAndSettle();
        string shifted = Drawn(scene, "i95");
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        string half = Drawn(scene, "i95");
        _ = scene.App.PumpAndSettle();

        Assert.Equal((false, true), (before, made));
        Assert.Equal(("i95 -20", "i95 -10"), (shifted, half));
    }

    /// <summary>
    /// With the OS's reduced motion the rows take their shifts at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the slides to the gap, with reduced motion.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half; a frame; read i3. Esc; release; a frame; read i3.
    ///
    /// Expected:
    /// - i3 at −20, then at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slide_WithReducedMotion_MovesAtOnce()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(
            SelectionMode.Multiple,
            moves,
            preview: true,
            slide: Linear100,
            app: new HeadlessOptions { ReduceMotion = true }
        );

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        scene.App.Pump(TimeSpan.Zero);
        string shifted = Drawn(scene, "i3");
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.Zero);

        string back = Drawn(scene, "i3");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("i3 -20", "i3 0"), (shifted, back));
    }

    /// <summary>
    /// A frame in which only the slides move allocates nothing and runs no layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own and a slide of 100 s, so that it lasts every measured frame.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half; a frame; warm up 200 frames of 16 ms; measure 1,000 frames of 16 ms, reading the layout passes
    ///   of each.
    ///
    /// Expected:
    /// - No allocation; no frame ran a layout pass; i3's drawn shift moved.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slide_Frames_AllocateNothing_AndRunNoLayout()
    {
        var moves = new List<string>();
        var slow = new MoveTransition(TimeSpan.FromSeconds(100), Curve.Linear);
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, preview: true, slide: slow);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        scene.App.Pump(TimeSpan.Zero);
        int layouts = 0;
        void Frame(int i)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            layouts += scene.App.Frames.LayoutPasses;
        }

        for (int i = 0; i < 200; i++)
        {
            Frame(i);
        }

        layouts = 0;
        _ = PerformanceAssert.DoesNotAllocate(1_000, Frame);

        Assert.Equal(0, layouts);
        Assert.NotEqual("i3 0", Drawn(scene, "i3"));
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromSeconds(200));
        _ = scene.App.PumpAndSettle();
    }

    /// <summary>
    /// A move transition's duration is more than 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with a slide of 0 and of −1 ms.
    ///
    /// Expected:
    /// - Each throws ArgumentOutOfRangeException.
    /// </remarks>
    [Fact]
    public void MoveTransition_OfNoDuration_Throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ListBoxOptions<string, string> { MoveTransition = new MoveTransition(TimeSpan.Zero, Curve.Linear) }
        );
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ListBoxOptions<string, string> { MoveTransition = new MoveTransition(TimeSpan.FromMilliseconds(-1), Curve.Linear) }
        );
    }

    // Drags i2 to the second half of i5 and settles there, the button down.
    private static void DragToTheGap(Scene scene)
    {
        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
    }

    private static NodeTransitions? TransitionsOf(Scene scene, string item) => scene.App.Tree.Nodes.GetRef(scene.Row(item).Node).Visual?.Transitions;

    // Each item's drawn shift along y, as "item shift": the transition's value on the screen, or the row's own transform.
    private static string Drawn(Scene scene, string items) =>
        string.Join(
            ", ",
            items
                .Split(' ')
                .Select(i =>
                {
                    Matrix3x2? shown = TransitionsOf(scene, i) is { } t ? t.ShownTransform : TransformOf(scene, i);
                    return $"{i} {(shown is { } m ? m.M32 : 0)}";
                })
        );
}
