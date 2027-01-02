using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The annotated scroll bar (row B10, design §13.1, "The shape of the annotated scroll bar") in a headless window of 800 × 600, on the
// virtual clock. Unless a test says otherwise, a scroll view of 200 × 200 at the top left holds a box 800 high, so the largest
// position is 600 and the content's whole length 800, and the bar stands at its right, 200 high: the track is 200 long (a quarter of
// the content), the thumb 50, and the room it moves in 150. The labels' column is at the track's left, with labels or none, 44 wide
// unless a label is wider, so the track is at x = 244 to 256. The labels, the ghost, and the detail label are boxes: no text is shaped.
public sealed class AnnotatedScrollBarTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan Frame = 10 * Ms;
    private static readonly Color Red = new(1, 0, 0, 1);
    private static readonly Color Blue = new(0, 0, 1, 1);
    private static readonly Func<ScrollLabel, Element> BoxLabel = static _ => Box().Width(30).Height(20);
    private static readonly Func<ScrollBarArrow, ScrollBarLook, Element> Arrow = static (_, _) => Box().Height(12);

    /// <summary>
    /// By default the bar always shows and is expanded, keeping its room; the labels' column is beside the track, as wide as the
    /// widest label and no narrower than 44, and there with no labels too (design §13.1, item 6, PR #1379's question 1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with no labels, with labels but nothing to make them, with a label 30 wide, and with labels 30 and 60 wide.
    ///
    /// Steps:
    /// - Read the bar's state and width, and the track's box in the bar.
    ///
    /// Expected:
    /// - Expanded each time. No labels, nothing to make them, or a label 30 wide: 56 wide, the track at 44. Labels 30 and 60 wide:
    ///   72 wide, the track at 60. The track is 12 × 200 each time.
    /// </remarks>
    /// <param name="widest">The widest label's width; 0 for no labels, −1 for labels with nothing to make them.</param>
    /// <param name="width">The bar's width expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, 56f)]
    [InlineData(-1, 56f)]
    [InlineData(30, 56f)]
    [InlineData(60, 72f)]
    public async Task Default_IsAlwaysExpanded_WithTheLabelsColumnBeside(int widest, float width)
    {
        AnnotatedScrollBarOptions options = widest switch
        {
            0 => new(),
            < 0 => new() { Labels = Labels(0, 400) },
            _ => new() { Labels = Labels(0, 400), Label = label => Box().Width(label.Position == 0 ? 30 : widest).Height(20) },
        };
        await using Scene scene = await Scene.StartAsync(options);

        Rect track = scene.BoxInBar(scene.Area);

        Assert.Equal(ScrollBarState.Expanded, scene.BarState);
        Assert.Equal(width, scene.Rect(scene.Bar.Node).Width);
        Assert.Equal(new Rect(width - 12, 0, 12, 200), track);
    }

    /// <summary>
    /// A bar that hides is never thin: it shows expanded at a scroll, with its marks and labels, and hides them with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a bar that hides, one mark, and one label.
    ///
    /// Steps:
    /// - Read the state, whether the labels hide, and the marks drawn. Send a wheel of (0, 50) over the content; settle a frame;
    ///   read the same. Pump 2 s; read the same.
    ///
    /// Expected:
    /// - Hidden, hidden, none; expanded, shown, one; hidden, hidden, none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoHide_ShowsExpanded_AndHidesTheMarksAndLabelsWithTheBar()
    {
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Bar = new ScrollBarOptions { Visibility = ScrollBarVisibility.AutoHide },
                Marks = Marks(new ScrollMark(0, 40, 0)),
                Mark = static _ => new ScrollMarkLook(Red, 0, 4, 0),
                Labels = Labels(0),
                Label = BoxLabel,
            }
        );
        var seen = new List<(ScrollBarState, bool, int)>();
        void Read() => seen.Add((scene.BarState, scene.Hidden(scene.LabelsColumn), scene.Marks().Count));

        Read();
        scene.Wheel(100, 100, 50);
        scene.App.Pump(Frame);
        Read();
        scene.App.Pump(TimeSpan.FromSeconds(2));
        _ = scene.App.PumpAndSettle();
        Read();

        Assert.Equal([(ScrollBarState.Hidden, true, 0), (ScrollBarState.Expanded, false, 1), (ScrollBarState.Hidden, true, 0)], seen);
    }

    /// <summary>
    /// A press on the track or on the labels jumps there, the thumb's start at the pointer, and drags from there with no grab until
    /// the release, kept in the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a label.
    ///
    /// Steps:
    /// - For the track (x = 250) and the labels (x = 220): press at y = 100; read the position; move to y = 130, 500, and −50,
    ///   reading the position after each; release; move to y = 100; read the position; scroll back to 0.
    ///
    /// Expected:
    /// - 400 (100 of the room of 150), 520, 600, 0; 0 after the release. The same for both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_OnTheTrackOrTheLabels_JumpsThere_AndDragsWithNoGrab()
    {
        await using Scene scene = await Scene.StartAsync(new() { Labels = Labels(0), Label = BoxLabel });
        var seen = new List<float>();

        foreach (int x in new[] { 250, 220 })
        {
            scene.App.Pointer.Move(x, 100);
            scene.App.Pointer.Down();
            seen.Add(scene.Position);
            foreach (int y in new[] { 130, 500, -50 })
            {
                scene.App.Pointer.Move(x, y);
                seen.Add(scene.Position);
            }

            scene.App.Pointer.Up();
            scene.App.Pointer.Move(x, 100);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.Position);
            scene.State.ScrollTo(Vector2.Zero);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal([400, 520, 600, 0, 0, 400, 520, 600, 0, 0], seen);
    }

    /// <summary>
    /// A press beside an arrow, where the labels' column ends, does nothing: it neither jumps nor drags.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with arrows 12 high and a label; the position at 100.
    ///
    /// Steps:
    /// - Press at (210, 5), beside the start arrow, and at (210, 195), beside the end one; after each, read the position, move to
    ///   (250, 150) on the track, read the position, and release.
    ///
    /// Expected:
    /// - 100 each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_BesideAnArrow_DoesNothing()
    {
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Bar = Arrows(),
                Labels = Labels(0),
                Label = BoxLabel,
            }
        );
        scene.State.ScrollTo(new Vector2(0, 100));
        _ = scene.App.PumpAndSettle();
        var seen = new List<float>();

        foreach (int y in new[] { 5, 195 })
        {
            scene.App.Pointer.Move(210, y);
            scene.App.Pointer.Down();
            seen.Add(scene.Position);
            scene.App.Pointer.Move(250, 150);
            seen.Add(scene.Position);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal([100, 100, 100, 100], seen);
    }

    /// <summary>
    /// The arrows move an eighth of the viewport, or the options' small change, and repeat as a scroll bar's do.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with arrows 12 high, with no small change and with a small change of 10; the position at 100.
    ///
    /// Steps:
    /// - Press and release the start arrow (y = 6), then the end arrow (y = 194), reading the position after each. Press the end
    ///   arrow; run frames for 290 ms, 10 ms, and 50 ms, reading the position after the press and each; release.
    ///
    /// Expected:
    /// - No small change: 75, 100; 125, 125, 150, 175. A small change of 10: 90, 100; 110, 110, 120, 130.
    /// </remarks>
    /// <param name="small">The small change, or 0 for none.</param>
    /// <param name="step">The step expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, 25)]
    [InlineData(10, 10)]
    public async Task Arrows_MoveAnEighthOfTheViewport_OrTheSmallChange_AndRepeat(double small, float step)
    {
        await using Scene scene = await Scene.StartAsync(new() { Bar = Arrows(), SmallChange = small > 0 ? small : null });
        scene.State.ScrollTo(new Vector2(0, 100));
        _ = scene.App.PumpAndSettle();
        var seen = new List<float>();

        foreach (int y in new[] { 6, 194 })
        {
            scene.App.Pointer.Move(250, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.Position);
        }

        scene.App.Pointer.Down();
        seen.Add(scene.Position);
        foreach (int ms in new[] { 290, 10, 50 })
        {
            Frames(scene.App, ms * Ms);
            seen.Add(scene.Position);
        }

        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([100 - step, 100, 100 + step, 100 + step, 100 + (2 * step), 100 + (3 * step)], seen);
    }

    /// <summary>
    /// Before each write the bar asks Scrolling with the position, kept in the range, and the kind of the move; a refusal keeps the
    /// position and the press, whose next move asks again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with arrows 12 high (the track at y = 12, 176 long; the thumb 44; the room 132) and a Scrolling that refuses
    ///   until it is told.
    ///
    /// Steps:
    /// - Press the track at y = 78; read the capture; move to y = 111 and 400; release. Press and release the start arrow and the
    ///   end arrow. Read what was asked and the position. Let Scrolling accept; press the end arrow; release; read the same. Scroll
    ///   to 590; press the end arrow; release; read the same.
    ///
    /// Expected:
    /// - Asked (300, Press), (450, Drag), (600, Drag), (0, ArrowStart), (25, ArrowEnd); the capture held; the position 0. Then
    ///   (25, ArrowEnd) once more, and the position 25. Then (600, ArrowEnd), kept in the range, and the position 600.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scrolling_IsAskedBeforeEachWrite_AndCanKeepThePosition()
    {
        var asked = new List<(double, AnnotatedScrollBarScrollKind)>();
        bool accept = false;
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Bar = Arrows(),
                Scrolling = (at, kind) =>
                {
                    asked.Add((at, kind));
                    return accept;
                },
            }
        );

        scene.App.Pointer.Move(250, 78);
        scene.App.Pointer.Down();
        bool captured = !scene.App.Input.Capture.IsNone;
        scene.App.Pointer.Move(250, 111);
        scene.App.Pointer.Move(250, 400);
        scene.App.Pointer.Up();
        foreach (int y in new[] { 6, 194 })
        {
            scene.App.Pointer.Move(250, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Up();
        }

        _ = scene.App.PumpAndSettle();
        (double, AnnotatedScrollBarScrollKind)[] refused = [.. asked];
        float kept = scene.Position;
        accept = true;
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        float accepted = scene.Position;
        scene.State.ScrollTo(new Vector2(0, 590));
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.True(captured);
        Assert.Equal(
            [
                (300, AnnotatedScrollBarScrollKind.Press),
                (450, AnnotatedScrollBarScrollKind.Drag),
                (600, AnnotatedScrollBarScrollKind.Drag),
                (0, AnnotatedScrollBarScrollKind.ArrowStart),
                (25, AnnotatedScrollBarScrollKind.ArrowEnd),
            ],
            refused
        );
        Assert.Equal(0, kept);
        Assert.Equal((25, AnnotatedScrollBarScrollKind.ArrowEnd), asked[^2]);
        Assert.Equal(25, accepted);
        Assert.Equal((600, AnnotatedScrollBarScrollKind.ArrowEnd), asked[^1]);
        Assert.Equal(7, asked.Count);
        Assert.Equal(600, scene.Position);
    }

    /// <summary>
    /// Each label is moved to its share of the track, and from the last back, a label that leaves the column hides, one that reaches
    /// the last one kept hides, and the first, reaching it, stays and hides that one instead unless it is the last label (WinUI's
    /// rule), vertical and horizontal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, vertical or horizontal, with labels 20 long along the bar (the column 200 long), at the positions of each case.
    ///
    /// Steps:
    /// - For each case: set the labels; settle; read each label's place along the bar and whether it shows.
    ///
    /// Expected:
    /// - 0, 60, 400, 760: at 0, 15, 100, 190; shown, hidden (the first stays), shown, hidden (it leaves the column).
    /// - 0, 40: at 0, 10; hidden (the second is the last), shown.
    /// - −40, 400: at −10, 100; hidden (it leaves the column), shown.
    /// </remarks>
    /// <param name="horizontal">Whether the bar is horizontal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Labels_MoveToTheirShares_AndHideByWinUIsRule(bool horizontal)
    {
        Signal<IReadOnlyList<ScrollLabel>> labels = Signal.Create<IReadOnlyList<ScrollLabel>>([]);
        await using Scene scene = await Scene.StartAsync(
            new() { Labels = labels, Label = horizontal ? static _ => Box().Width(20).Height(10) : static _ => Box().Width(30).Height(20) },
            horizontal
        );
        var seen = new List<(float, bool)[]>();

        foreach (double[] at in new[] { new double[] { 0, 60, 400, 760 }, [0, 40], [-40, 400] })
        {
            labels.Set([.. at.Select(static p => new ScrollLabel(p, string.Empty))]);
            _ = scene.App.PumpAndSettle();
            seen.Add([.. scene.LabelCells().Select(cell => (scene.Placed(cell, horizontal), !scene.Hidden(cell)))]);
        }

        Assert.Equal<(float, bool)>([(0, true), (15, false), (100, true), (190, false)], seen[0]);
        Assert.Equal<(float, bool)>([(0, false), (10, true)], seen[1]);
        Assert.Equal<(float, bool)>([(-10, false), (100, true)], seen[2]);
    }

    /// <summary>
    /// Where the text runs right to left, a vertical bar's labels are at the track's right, its arrows at its left, and its marks
    /// start across the track from its right edge; a change of the locale moves them back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene in "ar", with arrows 12 high, a label 30 wide (the column 44 wide), and a mark of a look 4 wide 2 from the
    ///   content's side.
    ///
    /// Steps:
    /// - Read the track's and the labels' column's x in the bar, the label's x in the column, the start arrow's x, and the mark's x
    ///   in the track. Set the locale to "en-US"; settle; read the same.
    ///
    /// Expected:
    /// - "ar": the track at 0, the column at 12, the label at 0, the arrow at 0, the mark at 6. "en-US": 44, 0, 14, 44, 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RightToLeft_PutsTheLabelsRight_TheArrowsLeft_AndTheMarksFromTheRight()
    {
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Bar = Arrows(),
                Labels = Labels(0),
                Label = BoxLabel,
                Marks = Marks(new ScrollMark(400, 440, 0)),
                Mark = static _ => new ScrollMarkLook(Red, 2, 4, 0),
            },
            locale: "ar"
        );
        (float, float, float, float, float) Read() =>
            (
                scene.BoxInBar(scene.Area).X,
                scene.BoxInBar(scene.LabelsColumn).X,
                scene.Rect(scene.LabelCells()[0]).X,
                scene.BoxInBar(scene.App.Tree.Nodes.GetRef(scene.Bar.Node).FirstChild).X,
                scene.Marks()[0].X
            );

        (float, float, float, float, float) rtl = Read();
        scene.Locale.Set(XylemUI.Locale.Parse("en-US"));
        _ = scene.App.PumpAndSettle();
        (float, float, float, float, float) ltr = Read();

        Assert.Equal((0f, 12f, 0f, 0f, 6f), rtl);
        Assert.Equal((44f, 0f, 14f, 44f, 2f), ltr);
    }

    /// <summary>
    /// The marks are drawn by one node at their shares of the track, joined as zed joins its markers, with each kind's look asked
    /// once a join; a change of the marks, of a signal a look reads, or of the track's length joins them again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with two marks of kind 0 that join and one of kind 1, whose look reads a color signal; settled.
    ///
    /// Steps:
    /// - Read the rectangles drawn and the looks asked. Set the color to blue; settle; read the same. Add a mark of kind 0 at 600 to
    ///   680; settle; read the rectangles. Make the row, and with it the track, 400 high (the range kept); settle; read the last rectangle.
    ///
    /// Expected:
    /// - (0, 0, 4, 12) red and (0, 25, 4, 5) red. The same in blue after two more asks, one a kind. Then a third rectangle,
    ///   (0, 150, 4, 20); on the longer track, (0, 300, 4, 40).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Marks_AreDrawnByOneNode_AndJoinAgainWhenTheyOrTheirLooksChange()
    {
        Signal<Color> color = Signal.Create(Red);
        int asks = 0;
        Signal<IReadOnlyList<ScrollMark>> marks = Signal.Create<IReadOnlyList<ScrollMark>>([
            new ScrollMark(0, 40, 0),
            new ScrollMark(44, 48, 0),
            new ScrollMark(100, 120, 1),
        ]);
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Marks = marks,
                Mark = _ =>
                {
                    asks++;
                    return new ScrollMarkLook(color.Get(), 0, 4, 0);
                },
            }
        );

        List<FillRectCommand> first = scene.Marks();
        int firstAsks = asks;
        color.Set(Blue);
        _ = scene.App.PumpAndSettle();
        List<FillRectCommand> recolored = scene.Marks();
        int recoloredAsks = asks;
        marks.Set([.. marks.Peek(), new ScrollMark(600, 680, 0)]);
        _ = scene.App.PumpAndSettle();
        FillRectCommand added = scene.Marks()[2];
        _ = scene.Root.Height(400);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new FillRectCommand(0, 0, 4, 12, Red), new FillRectCommand(0, 25, 4, 5, Red)], first);
        Assert.Equal([new FillRectCommand(0, 0, 4, 12, Blue), new FillRectCommand(0, 25, 4, 5, Blue)], recolored);
        Assert.Equal(2, recoloredAsks - firstAsks);
        Assert.Equal(new FillRectCommand(0, 150, 4, 20, Blue), added);
        Assert.Equal(new FillRectCommand(0, 300, 4, 40, Blue), scene.Marks()[^1]);
    }

    /// <summary>
    /// While a mouse or a pen is over the track or the labels' column, empty or not, and holds nothing, a ghost of the thumb shows
    /// where a press would put it, kept in the room; a press, a touch, leaving, and a hidden bar hide it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a ghost and no labels: the labels' column is empty, at x = 200 to 244.
    ///
    /// Steps:
    /// - Move the mouse to (250, 100) and to (220, 190); press; release; move to (50, 100); reading after each whether the ghost
    ///   shows and its place. A pen hovers at (250, 40); read the same; it leaves. A touch moves to (250, 80) with no contact, as
    ///   a hovering digitizer reports it; read the same; it leaves.
    ///
    /// Expected:
    /// - Shown at 100; shown at 150 (kept in the room); hidden; shown at 150; hidden. The pen: shown at 40. The touch: hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ghost_ShowsWhereAPressWouldPutTheThumb_ForAMouseOrAPen()
    {
        await using Scene scene = await Scene.StartAsync(new() { Ghost = static _ => Box() });
        var seen = new List<(bool, float)>();
        void Read()
        {
            _ = scene.App.PumpAndSettle();
            bool shown = !scene.Hidden(scene.Ghost.Node);
            seen.Add((shown, shown ? scene.Placed(scene.Ghost.Node, horizontal: false) : 0));
        }

        scene.App.Pointer.Move(250, 100);
        Read();
        scene.App.Pointer.Move(220, 190);
        Read();
        scene.App.Pointer.Down();
        Read();
        scene.App.Pointer.Up();
        Read();
        scene.App.Pointer.Move(50, 100);
        Read();
        scene.Send(PointerInputKind.Move, 250, 40, PointerType.Pen, contact: false);
        Read();
        scene.Send(PointerInputKind.Move, 50, 40, PointerType.Pen, contact: false);
        scene.Send(PointerInputKind.Move, 250, 80, PointerType.Touch, contact: false);
        Read();
        scene.Send(PointerInputKind.Move, 50, 80, PointerType.Touch, contact: false);

        Assert.Equal([(true, 100f), (true, 150f), (false, 0f), (true, 150f), (false, 0f), (true, 40f), (false, 0f)], seen);
    }

    /// <summary>
    /// On a container that snaps (design §3.4.1, "スナップ", question 56), the bar asks Scrolling for the border an arrow goes to,
    /// and a refusal keeps the position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with arrows 12 high, its view given a snap of no interval (borders every 200; largest position 600), and a
    ///   Scrolling that refuses until it is told.
    ///
    /// Steps:
    /// - Press and release the end arrow; read what was asked and the position. Let Scrolling accept; press and release it again;
    ///   read the same.
    ///
    /// Expected:
    /// - Asked (200, ArrowEnd), not the arrow's 25, and the position 0. Then (200, ArrowEnd) again, and the position 200.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scrolling_OnASnappingView_IsAskedForTheBorder()
    {
        var asked = new List<(double, AnnotatedScrollBarScrollKind)>();
        bool accept = false;
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Bar = Arrows(),
                Scrolling = (at, kind) =>
                {
                    asked.Add((at, kind));
                    return accept;
                },
            },
            snap: true
        );

        scene.App.Pointer.Move(250, 194);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (double, AnnotatedScrollBarScrollKind)[] refused = [.. asked];
        float kept = scene.Position;
        accept = true;
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([(200, AnnotatedScrollBarScrollKind.ArrowEnd)], refused);
        Assert.Equal(0, kept);
        Assert.Equal((200, AnnotatedScrollBarScrollKind.ArrowEnd), asked[^1]);
        Assert.Equal(200, scene.Position);
    }

    /// <summary>
    /// After a press or a drag the options refused, the ghost does not show until the pointer leaves the bar or presses again
    /// (design §13.1, "The shape of the annotated scroll bar", items 7 and 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a ghost and a <see cref="AnnotatedScrollBarOptions.Scrolling"/> that refuses every move until told.
    ///
    /// Steps:
    /// - Move the mouse to (250, 100); press; release with no move; move to (250, 120); move out to (50, 100) and back to
    ///   (250, 100); press and release; then let the moves through, and press and release. Read after each whether the ghost shows.
    ///
    /// Expected:
    /// - Shown; hidden (pressed); hidden (refused); hidden (refused, the pointer still over); shown (it left and came back); hidden
    ///   (refused again); shown (a press that was let through).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ghost_StaysHiddenAfterARefusedPress_UntilThePointerLeavesOrPressesAgain()
    {
        bool refuse = true;
        await using Scene scene = await Scene.StartAsync(new() { Ghost = static _ => Box(), Scrolling = (_, _) => !refuse });
        var seen = new List<bool>();
        void Read()
        {
            _ = scene.App.PumpAndSettle();
            seen.Add(!scene.Hidden(scene.Ghost.Node));
        }

        scene.App.Pointer.Move(250, 100);
        Read();
        scene.App.Pointer.Down();
        Read();
        scene.App.Pointer.Up();
        Read();
        scene.App.Pointer.Move(250, 120);
        Read();
        scene.App.Pointer.Move(50, 100);
        scene.App.Pointer.Move(250, 100);
        Read();
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        Read();
        refuse = false;
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        Read();

        Assert.Equal([true, false, false, false, true, false, true], seen);
    }

    /// <summary>
    /// A drag and an arrow's press the options refused hide the ghost as a refused press on the track does: it does not show until
    /// the pointer leaves the bar (design §13.1, "The shape of the annotated scroll bar", items 7 and 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a ghost. Drag: a <see cref="AnnotatedScrollBarOptions.Scrolling"/> that lets the press through and refuses
    ///   every drag. Arrow: arrows 12 high (the track at y = 12 to 188) and a Scrolling that refuses every move.
    ///
    /// Steps:
    /// - Drag: move the mouse to (250, 100); press; move to (250, 120); release; move to (250, 130). Arrow: move the mouse to the
    ///   end arrow (250, 194); press; release; move to (250, 100), over the track. Read whether the ghost shows and what was
    ///   refused. Move out to (50, 100) and back to (250, 100); read whether the ghost shows.
    ///
    /// Expected:
    /// - Drag: hidden, a drag refused. Arrow: hidden, an end arrow refused. Then shown (it left and came back).
    /// </remarks>
    /// <param name="arrow">Whether the move refused is an arrow's rather than a drag.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ghost_StaysHiddenAfterARefusedDragOrArrow_UntilThePointerLeaves(bool arrow)
    {
        var refused = new List<AnnotatedScrollBarScrollKind>();
        var options = new AnnotatedScrollBarOptions
        {
            Ghost = static _ => Box(),
            Scrolling = (_, kind) =>
            {
                if (!arrow && kind == AnnotatedScrollBarScrollKind.Press)
                {
                    return true;
                }

                refused.Add(kind);
                return false;
            },
        };
        await using Scene scene = await Scene.StartAsync(arrow ? options with { Bar = Arrows() } : options);

        if (arrow)
        {
            scene.App.Pointer.Move(250, 194);
            scene.App.Pointer.Down();
            scene.App.Pointer.Up();
            scene.App.Pointer.Move(250, 100);
        }
        else
        {
            scene.App.Pointer.Move(250, 100);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(250, 120);
            scene.App.Pointer.Up();
            scene.App.Pointer.Move(250, 130);
        }

        _ = scene.App.PumpAndSettle();
        bool afterRefusal = !scene.Hidden(scene.Ghost.Node);
        scene.App.Pointer.Move(50, 100);
        scene.App.Pointer.Move(250, 100);
        _ = scene.App.PumpAndSettle();

        Assert.False(afterRefusal);
        Assert.Equal(arrow ? AnnotatedScrollBarScrollKind.ArrowEnd : AnnotatedScrollBarScrollKind.Drag, refused[0]);
        Assert.False(scene.Hidden(scene.Ghost.Node));
    }

    /// <summary>
    /// A touch that lifts after a refused press leaves the bar with its finger, and its leaving ends the refusal: the mouse that
    /// comes over the track next shows the ghost (design §13.1, "The shape of the annotated scroll bar", items 7 and 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a ghost and a <see cref="AnnotatedScrollBarOptions.Scrolling"/> that refuses every move.
    ///
    /// Steps:
    /// - A touch presses at (250, 100) and lifts there; read how many moves were asked. Move the mouse to (250, 120); read whether
    ///   the ghost shows.
    ///
    /// Expected:
    /// - One move asked (the touch's press, refused); the ghost shows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ghost_ShowsForTheMouse_AfterATouchsRefusedPressLifts()
    {
        int asked = 0;
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Ghost = static _ => Box(),
                Scrolling = (_, _) =>
                {
                    asked++;
                    return false;
                },
            }
        );

        scene.Send(PointerInputKind.Down, 250, 100, PointerType.Touch, contact: true);
        scene.Send(PointerInputKind.Up, 250, 100, PointerType.Touch, contact: false);
        _ = scene.App.PumpAndSettle();
        int touched = asked;
        scene.App.Pointer.Move(250, 120);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1, touched);
        Assert.False(scene.Hidden(scene.Ghost.Node));
    }

    /// <summary>
    /// While the pointer is over the track or the labels' column, empty or not, or holds the bar, the detail label follows it in a
    /// popup, given the position of the content under it; it is made once an opening, and closes when the pointer leaves or lets go
    /// outside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a detail label and no labels: the labels' column is empty, at x = 200 to 244.
    ///
    /// Steps:
    /// - Move the mouse to (250, 100); read the popups, the position given, the anchor's place, and the labels made. Move to
    ///   (220, 150), over the empty column; read the same. Press; move to (50, 180); read the same. Release; read the popups. Move back to (250, 20); read
    ///   the popups and the labels made.
    ///
    /// Expected:
    /// - One, 400, 100, one made. One, 600, 150, one. One, 720, 180, one (held outside). None. One, two made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Detail_FollowsThePointer_WhileOverOrHeld()
    {
        int made = 0;
        IReadOnlySignal<double>? given = null;
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Detail = at =>
                {
                    (given, made) = (at, made + 1);
                    return Box().Width(30).Height(10);
                },
            }
        );
        var seen = new List<(int, double, float, int)>();
        void Read()
        {
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.App.Popups.Count, Math.Round(given?.Get() ?? -1, 3), scene.Placed(scene.Anchor, horizontal: false), made));
        }

        scene.App.Pointer.Move(250, 100);
        Read();
        scene.App.Pointer.Move(220, 150);
        Read();
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(50, 180);
        Read();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        int afterRelease = scene.App.Popups.Count;
        scene.App.Pointer.Move(250, 20);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([(1, 400.0, 100f, 1), (1, 600.0, 150f, 1), (1, 720.0, 180f, 1)], seen);
        Assert.Equal((0, 1, 2), (afterRelease, scene.App.Popups.Count, made));
    }

    /// <summary>
    /// The ghost and the detail label show over the track and the labels' column together, WinUI's PART_VerticalGrid, and hide
    /// when the pointer leaves it: onto an arrow, beside an arrow, or out of the bar (PR #1378's comment 7842416354).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with arrows 12 high, a ghost, a detail label, and no labels: the empty labels' column at x = 200 to 244, the
    ///   track at x = 244 to 256 from y = 12 to 188, the arrows above and below it.
    ///
    /// Steps:
    /// - Move the mouse to (220, 100) over the labels' column, to (250, 6) on the start arrow, back to (220, 100), to (220, 194)
    ///   beside the end arrow, to (250, 100) over the track, and to (50, 100) out of the bar; read after each whether the ghost
    ///   shows and how many popups are open.
    ///
    /// Expected:
    /// - Shown and one; hidden and none; shown and one; hidden and none; shown and one; hidden and none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GhostAndDetail_ShowOverTheTrackAndTheLabelsColumn_AndHideOffIt()
    {
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Bar = Arrows(),
                Ghost = static _ => Box(),
                Detail = static _ => Box().Width(30).Height(10),
            }
        );
        var seen = new List<(bool, int)>();

        foreach ((int x, int y) in new[] { (220, 100), (250, 6), (220, 100), (220, 194), (250, 100), (50, 100) })
        {
            scene.App.Pointer.Move(x, y);
            _ = scene.App.PumpAndSettle();
            seen.Add((!scene.Hidden(scene.Ghost.Node), scene.App.Popups.Count));
        }

        Assert.Equal([(true, 1), (false, 0), (true, 1), (false, 0), (true, 1), (false, 0)], seen);
    }

    /// <summary>
    /// The detail label takes no pointer, as WinUI's tooltip (ToolTip_Partial.cpp line 129): a mouse that moves up the track, under
    /// the label just placed above it, stays over the bar, and the label stays open, made once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a detail label 30 × 10.
    ///
    /// Steps:
    /// - Move the mouse to (250, 100), then up by 5 to y = 60, settling after each; read the popups and the labels made.
    ///
    /// Expected:
    /// - One popup and one label made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Detail_TakesNoPointer_SoAMoveUpKeepsItOpen()
    {
        int made = 0;
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Detail = _ =>
                {
                    made++;
                    return Box().Width(30).Height(10);
                },
            }
        );

        for (int y = 100; y >= 60; y -= 5)
        {
            scene.App.Pointer.Move(250, y);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal((1, 1), (scene.App.Popups.Count, made));
    }

    /// <summary>
    /// A touch puts the detail label 22 above the finger, and lifting it closes the label; on a horizontal bar, the label is at the
    /// pointer's x, at the track's top for a mouse and 22 above a touch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, vertical or horizontal (the bar 12 high below the view, at y = 200), with a detail label.
    ///
    /// Steps:
    /// - A touch presses at 100 along the track and 6 into it; read the popups and the anchor's place; it lifts; read the popups.
    ///   Move the mouse to the same point; read the anchor's place.
    ///
    /// Expected:
    /// - Vertical: one, (0, 78); none; (0, 100). Horizontal: one, (100, −16); none; (100, 0).
    /// </remarks>
    /// <param name="horizontal">Whether the bar is horizontal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Detail_StandsAboveATouch_AndClosesWhenItLifts(bool horizontal)
    {
        await using Scene scene = await Scene.StartAsync(new() { Detail = static _ => Box().Width(30).Height(10) }, horizontal);
        (int x, int y) = horizontal ? (100, 206) : (250, 100);

        scene.Send(PointerInputKind.Down, x, y, PointerType.Touch, contact: true);
        _ = scene.App.PumpAndSettle();
        (int, Vector2) touched = (scene.App.Popups.Count, scene.Translation(scene.Anchor));
        scene.Send(PointerInputKind.Up, x, y, PointerType.Touch, contact: false);
        _ = scene.App.PumpAndSettle();
        int lifted = scene.App.Popups.Count;
        scene.App.Pointer.Move(x, y);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, horizontal ? new Vector2(100, -16) : new Vector2(0, 78)), touched);
        Assert.Equal(0, lifted);
        Assert.Equal(horizontal ? new Vector2(100, 0) : new Vector2(0, 100), scene.Translation(scene.Anchor));
    }

    /// <summary>
    /// A disabled bar hides the ghost and the detail label, and a press on it moves nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with a ghost and a detail label; the mouse at (250, 100), both shown.
    ///
    /// Steps:
    /// - Disable the bar; settle; read whether the ghost shows and the popups. Press; release; read the position.
    ///
    /// Expected:
    /// - Hidden, none; 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disabled_HidesTheGhostAndTheDetail_AndAPressMovesNothing()
    {
        await using Scene scene = await Scene.StartAsync(new() { Ghost = static _ => Box(), Detail = static _ => Box().Width(30).Height(10) });
        scene.App.Pointer.Move(250, 100);
        _ = scene.App.PumpAndSettle();
        (bool, int) before = (!scene.Hidden(scene.Ghost.Node), scene.App.Popups.Count);

        scene.App.Tree.SetDisabled(scene.Bar.Node, true);
        _ = scene.App.PumpAndSettle();
        (bool, int) after = (!scene.Hidden(scene.Ghost.Node), scene.App.Popups.Count);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, 1), before);
        Assert.Equal((false, 0), after);
        Assert.Equal(0, scene.Position);
    }

    /// <summary>
    /// Assistive technology sees one scroll bar with its range and no children; the labels and the marks are not in the tree, even
    /// labels the app gave a role.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with marks, and labels whose boxes are groups named "label".
    ///
    /// Steps:
    /// - Read the scroll bars and the groups in the accessibility tree, and the first bar's node.
    ///
    /// Expected:
    /// - One bar: role ScrollBar, vertical, no children, range 0 to 600 at 0 with the steps 50 and 160. No group.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_SeesTheScrollBarAlone()
    {
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Labels = Labels(0, 400),
                Label = static _ => Box().Width(30).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "label" }),
                Marks = Marks(new ScrollMark(0, 40, 0)),
                Mark = static _ => new ScrollMarkLook(Red, 0, 4, 0),
            }
        );

        Assert.Empty(scene.App.FindByRole(SemanticsRole.Group));
        AccessibilityNodeInfo bar = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.ScrollBar)));

        Assert.Equal((SemanticsRole.ScrollBar, SemanticsOrientation.Vertical, 0), (bar.Role, bar.Orientation, bar.ChildCount));
        Assert.Equal(new SemanticsRange(0, 600, 0, 50, 160), bar.Range!.Value with { LargeStep = Math.Round(bar.Range!.Value.LargeStep, 3) });
    }

    /// <summary>
    /// Over a virtualized list, the marks' and the labels' positions are rows, the detail label is given the row under the pointer
    /// with its fraction, and Scrolling is still given positions of the content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 rows 20 high in a box 200 high (the content 2,000; the track 200; the thumb 30, its least length; the room
    ///   170), with the bar
    ///   beside it; a mark at rows 50.5 to 51.5 (half of row 50 to half of row 51), a label at row 25, a detail label, and a Scrolling that accepts.
    ///
    /// Steps:
    /// - Read the mark's rectangle and the label's place. Move the mouse to (250, 105); read the row given. Press; read what
    ///   Scrolling was given.
    ///
    /// Expected:
    /// - The mark at 101, 2 long; the label at 50. Row 52.5. The position 1,111.76 (105 of the room of 170, of 1,800).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VirtualList_ReadsPositionsAsRows()
    {
        var list = new VirtualListState();
        IReadOnlySignal<double>? given = null;
        var asked = new List<double>();
        Element bar = default;
        IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var options = new AnnotatedScrollBarOptions
        {
            Marks = Marks(new ScrollMark(50.5, 51.5, 0)),
            Mark = static _ => new ScrollMarkLook(Red, 0, 4, 0),
            Labels = Labels(25),
            Label = static _ => Box().Width(10).Height(10),
            Detail = at =>
            {
                given = at;
                return Box().Width(30).Height(10);
            },
            Scrolling = (at, _) =>
            {
                asked.Add(at);
                return true;
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element rows = Box()
                .Width(200)
                .Height(200)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(items, static item => item, static _ => Box().Height(20), list);
            return Row(rows, bar = AnnotatedScrollBar(list, SemanticsOrientation.Vertical, options)).Height(200);
        });
        _ = app.PumpAndSettle();
        NodeHandle middle = app.Tree.Nodes.GetRef(bar.Node).FirstChild;
        NodeHandle column = app.Tree.Nodes.GetRef(middle).FirstChild;
        NodeHandle area = app.Tree.Nodes.GetRef(column).NextSibling;
        NodeHandle marks = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(area).FirstChild).NextSibling;
        NodeHandle label = app.Tree.Nodes.GetRef(column).FirstChild;

        FillRectCommand mark = Assert.Single(DrawMarks(app, marks));
        float labelAt = app.Tree.Nodes.GetRef(label).Visual?.Transform?.M32 ?? 0;
        app.Pointer.Move(250, 105);
        _ = app.PumpAndSettle();
        double row = given!.Get();
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((101f, 2f), (mark.Y, mark.Height));
        Assert.Equal(50, labelAt);
        Assert.Equal(52.5, row, 3);
        Assert.Equal(105.0 / 170 * 1800, Assert.Single(asked), 2);
    }

    /// <summary>
    /// The wheel's frames over a bar with 50 labels and 10,000 marks lay nothing out and allocate nothing, and neither do the
    /// moves of the detail label.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 50 labels, 10,000 marks of two kinds, a ghost, and a detail label; warmed up with each iteration.
    ///
    /// Steps:
    /// - A wheel of (0, 50) over the content; read whether a layout is asked for; settle.
    /// - With the mouse over the content, 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c> of a wheel of
    ///   (0, 50) and one of (0, −50), settled after each; then, with the detail label open, of the mouse moved to (250, 100) and
    ///   (250, 101) over the track, settled after each.
    ///
    /// Expected:
    /// - No layout asked for; no allocation either way.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_WheelAndDetail_AllocateNothing()
    {
        ScrollMark[] marks = [.. Enumerable.Range(0, 10_000).Select(static i => new ScrollMark(i * 0.08, (i * 0.08) + 0.04, i % 2))];
        double[] at = [.. Enumerable.Range(0, 50).Select(static i => i * 16.0)];
        await using Scene scene = await Scene.StartAsync(
            new()
            {
                Labels = Labels(at),
                Label = static _ => Box().Width(10).Height(4),
                Marks = Marks(marks),
                Mark = static kind => new ScrollMarkLook(kind == 0 ? Red : Blue, kind * 4, 4, 1),
                Ghost = static _ => Box(),
                Detail = static _ => Box().Width(30).Height(10),
            }
        );

        void Wheel(int i)
        {
            scene.Wheel(100, 100, 50);
            _ = scene.App.PumpAndSettle();
            scene.Wheel(100, 100, -50);
            _ = scene.App.PumpAndSettle();
        }

        void Detail(int i)
        {
            scene.App.Pointer.Move(250, 100);
            _ = scene.App.PumpAndSettle();
            scene.App.Pointer.Move(250, 101);
            _ = scene.App.PumpAndSettle();
        }

        scene.Wheel(100, 100, 50);
        bool laidOut = scene.App.Tree.MainWindow.LayoutRoots.Count > 0;
        _ = scene.App.PumpAndSettle();
        for (int i = 0; i < 100; i++)
        {
            Detail(i);
            scene.App.Pointer.Move(100, 100);
            Wheel(i);
        }

        _ = scene.App.PumpAndSettle();
        Assert.False(laidOut);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Wheel);
        scene.App.Pointer.Move(250, 100);
        _ = scene.App.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(1_000, Detail);
    }

    private static Signal<IReadOnlyList<ScrollLabel>> Labels(params double[] at) =>
        Signal.Create<IReadOnlyList<ScrollLabel>>([.. at.Select(static p => new ScrollLabel(p, string.Empty))]);

    private static Signal<IReadOnlyList<ScrollMark>> Marks(params ScrollMark[] marks) => Signal.Create<IReadOnlyList<ScrollMark>>(marks);

    private static ScrollBarOptions Arrows() => new() { Visibility = ScrollBarVisibility.Always, Arrow = Arrow };

    private static void Frames(HeadlessApp app, TimeSpan duration)
    {
        for (TimeSpan left = duration; left > TimeSpan.Zero; left -= Frame)
        {
            app.Pump(left < Frame ? left : Frame);
        }
    }

    // The rectangles the marks' node draws over its box.
    private static List<FillRectCommand> DrawMarks(HeadlessApp app, NodeHandle marks)
    {
        ref UiNode node = ref app.Tree.Nodes.GetRef(marks);
        var list = new DisplayList();
        node.Visual!.Draw!(new DrawingContext(list, marks), new Rect(0, 0, node.Layout.Rect.Width, node.Layout.Rect.Height));
        var rects = new List<FillRectCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.FillRect)
            {
                rects.Add(reader.ReadFillRect());
            }
        }

        return rects;
    }

    // A scroll view of 200 × 200 at the top left with the bar beside it: at its right, 200 high, or below it, 200 wide.
    private sealed class Scene : IAsyncDisposable
    {
        private ScrollBarLook _look;

        private Scene() { }

        public HeadlessApp App { get; private set; } = null!;

        public ScrollState State { get; } = new();

        public Signal<Locale> Locale { get; private set; } = null!;

        public Element Bar { get; private set; }

        // The row or the column that holds the view and the bar.
        public Element Root { get; private set; }

        public Element Thumb { get; private set; }

        public Element Ghost { get; private set; }

        public ScrollBarState BarState => _look.State.Get();

        public float Position => Horizontal ? State.Offset.Get().X : State.Offset.Get().Y;

        public bool Horizontal { get; private set; }

        // The track's pieces: the track, the marks, the ghost, the anchor, and the thumb.
        public NodeHandle Area => App.Tree.Nodes.GetRef(Thumb.Node).Parent;

        // The node the detail label's popup is anchored to: the piece before the thumb.
        public NodeHandle Anchor
        {
            get
            {
                NodeHandle before = default;
                for (NodeHandle at = App.Tree.Nodes.GetRef(Area).FirstChild; at != Thumb.Node; at = App.Tree.Nodes.GetRef(at).NextSibling)
                {
                    before = at;
                }

                return before;
            }
        }

        // The labels' grid: the track's sibling in the middle of the bar.
        public NodeHandle LabelsColumn
        {
            get
            {
                NodeHandle first = App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Area).Parent).FirstChild;
                return first == Area ? App.Tree.Nodes.GetRef(Area).NextSibling : first;
            }
        }

        public static async Task<Scene> StartAsync(
            AnnotatedScrollBarOptions options,
            bool horizontal = false,
            string locale = "en-US",
            bool snap = false
        )
        {
            var scene = new Scene { Horizontal = horizontal, Locale = Signal.Create(XylemUI.Locale.Parse(locale)) };
            bool looked = false;
            AnnotatedScrollBarOptions made = options with
            {
                Bar = options.Bar with
                {
                    Track = look =>
                    {
                        if (!looked)
                        {
                            (scene._look, looked) = (look, true);
                        }

                        return Box();
                    },
                    Thumb = _ => scene.Thumb = Box(),
                },
                Ghost = options.Ghost is { } ghost ? look => scene.Ghost = ghost(look) : null,
            };
            scene.App = await HeadlessApp.StartAsync(() => Localization.Locale.Provide(scene.Locale, () =>
                {
                    SemanticsOrientation orientation = horizontal ? SemanticsOrientation.Horizontal : SemanticsOrientation.Vertical;
                    if (horizontal)
                    {
                        Element view = ScrollView(Box().Width(800).Height(10), scene.State)
                            .Width(200)
                            .Height(200)
                            .Overflow(Overflow.Scroll, Overflow.Scroll);
                        return scene.Root = Column(view, scene.Bar = AnnotatedScrollBar(scene.State, orientation, made)).Width(200);
                    }

                    Element content = ScrollView(Box().Height(800), scene.State).Width(200).Height(200);
                    if (snap)
                    {
                        _ = content.ScrollSnap();
                    }

                    return scene.Root = Row(content, scene.Bar = AnnotatedScrollBar(scene.State, orientation, made)).Height(200);
                }));
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public Rect Rect(NodeHandle node) => App.Tree.Nodes.GetRef(node).Layout.Rect;

        // A piece's box in the bar's box.
        public Rect BoxInBar(NodeHandle piece)
        {
            Rect box = Rect(piece);
            for (NodeHandle at = App.Tree.Nodes.GetRef(piece).Parent; at != Bar.Node; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                Rect parent = Rect(at);
                box = box with { X = box.X + parent.X, Y = box.Y + parent.Y };
            }

            return box;
        }

        public bool Hidden(NodeHandle node) => App.Tree.Nodes.GetRef(node).HidesSubtree;

        public Vector2 Translation(NodeHandle node) => App.Tree.Nodes.GetRef(node).Visual?.Transform?.Translation ?? Vector2.Zero;

        // A node's place along the bar: its box's start moved by its transform.
        public float Placed(NodeHandle node, bool horizontal)
        {
            Rect box = Rect(node);
            Vector2 moved = Translation(node);
            return horizontal ? box.X + moved.X : box.Y + moved.Y;
        }

        public NodeHandle[] LabelCells()
        {
            var cells = new List<NodeHandle>();
            for (NodeHandle at = App.Tree.Nodes.GetRef(LabelsColumn).FirstChild; !at.IsNone; at = App.Tree.Nodes.GetRef(at).NextSibling)
            {
                cells.Add(at);
            }

            return [.. cells];
        }

        public List<FillRectCommand> Marks() => DrawMarks(App, App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Area).FirstChild).NextSibling);

        public void Wheel(int x, int y, float delta) =>
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: new Vector2(0, delta)
                )
            );

        // A touch or a pen in contact holds the left button.
        public void Send(PointerInputKind kind, int x, int y, PointerType type, bool contact) =>
            App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    contact ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    App.Time.Elapsed,
                    type,
                    PointerId: type == PointerType.Touch ? 1 : 2
                )
            );

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
