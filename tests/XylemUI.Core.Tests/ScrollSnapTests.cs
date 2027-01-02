using System.Numerics;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// A scroll container's snap to the borders of its pages (design §3.4.1, "スナップ", row B4's third implementation PR, questions 52 to
// 58 on Issue #1095): the borders, the wheel and its pause, the release of a touch's and a touchpad's drag by Flutter's default
// spring, the keys' steps, the moves that do not snap, and a viewport that changes. The inputs are made as the Win32 window gives
// them, at times the test chooses, on a clock the test moves.
[Collection(UiThreadGroup.Name)]
public sealed class ScrollSnapTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    private static readonly float[] Forward = [0f, 99.6f, 99.4f, 98.9f, 120f, 800f, 850f];
    private static readonly float[] Backward = [100f, 100.4f, 100.6f, 101.1f, 850f, 0f];
    private static readonly float[] Near = [0f, 49f, 51f, 810f, 840f];
    private static readonly float[] Heights = [50f, 0f, 100f];
    private static readonly float[] FromZero = [0f, 80f, 100f];
    private static readonly float[] Scales = [1f, 2f];

    /// <summary>
    /// The borders are the multiples of the interval from 0 and the end of the range: the next one along a direction is the first
    /// more than one physical pixel (1/s logical pixels) past the position, and the nearest one may be the end when the end is no
    /// multiple (PR #1420's answer (c)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An interval of 100 and a range that ends at 850; the slack of a scale of 1 (1 logical pixel) and of 2 (0.5).
    ///
    /// Steps:
    /// - With each slack, ask for the next border from 0, 99.6, 99.4, 98.9, 120, 800, and 850 toward the end, and from 100, 100.4,
    ///   100.6, 101.1, 850, and 0 toward 0; ask for the nearest border to 0, 49, 51, 810, and 840.
    ///
    /// Expected:
    /// - Scale 1, toward the end: 100, 200, 200, 100, 200, 850, 850; toward 0: 0, 0, 0, 100, 800, 0.
    /// - Scale 2, toward the end: 100, 200, 100, 100, 200, 850, 850; toward 0: 0, 0, 100, 100, 800, 0.
    /// - Nearest: 0, 0, 100, 800, 850.
    /// </remarks>
    [Fact]
    public void Borders_AreTheIntervalsMultiplesAndTheRangesEnd()
    {
        float one = SnapPoints.SlackFor(1);
        float two = SnapPoints.SlackFor(2);

        Assert.Equal(1f, one);
        Assert.Equal(0.5f, two);
        Assert.Equal([100f, 200f, 200f, 100f, 200f, 850f, 850f], Forward.Select(p => SnapPoints.Next(p, 1, 100, 850, one)));
        Assert.Equal([0f, 0f, 0f, 100f, 800f, 0f], Backward.Select(p => SnapPoints.Next(p, -1, 100, 850, one)));
        Assert.Equal([100f, 200f, 100f, 100f, 200f, 850f, 850f], Forward.Select(p => SnapPoints.Next(p, 1, 100, 850, two)));
        Assert.Equal([0f, 0f, 100f, 100f, 800f, 0f], Backward.Select(p => SnapPoints.Next(p, -1, 100, 850, two)));
        Assert.Equal([0f, 0f, 100f, 800f, 850f], Near.Select(p => SnapPoints.Nearest(p, 100, 850)));
    }

    /// <summary>
    /// A wheel's next border takes the window's scale: a container that stopped less than one physical pixel short of a border
    /// counts as on it (PR #1420's answer (c)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval; one scene at a scale of 1 and
    ///   one at 2. Each drawn once.
    ///
    /// Steps:
    /// - In each, put the position at 99.3 (0.7 logical pixels short of 100); run a frame; turn the wheel 1 down.
    ///
    /// Expected:
    /// - At a scale of 1 (0.7 physical pixels short) the position is 200; at 2 (1.4 physical pixels short) it is 100.
    /// </remarks>
    [Fact]
    public void Wheel_LessThanAPhysicalPixelShortOfABorder_MovesPastIt() =>
        ui.Invoke(() =>
        {
            var positions = new List<float>();
            foreach (float scale in Scales)
            {
                var scene = new Scene(scale: scale, interval: 0);
                scene.Draw();
                scene.ScrollTo(new Vector2(0, 99.3f));
                scene.Frames(1);
                scene.Wheel(1, scene.Milliseconds);
                positions.Add(scene.Offset.Y);
            }

            Assert.Equal([200f, 100f], positions);
        });

    /// <summary>
    /// The interval is a finite number above 0, or none for the viewport's size; a later call changes it, and the snap stays when the
    /// app attaches another scroll state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high. Drawn once.
    ///
    /// Steps:
    /// - Call <c>ScrollSnap</c> with 0, −1, NaN, and infinity. Call it with 30, then with none; attach a new scroll state; turn the
    ///   wheel 1 down.
    ///
    /// Expected:
    /// - Each of the four throws <see cref="ArgumentOutOfRangeException"/> for <c>interval</c>. The wheel moves the new state to 100,
    ///   the viewport's height, not 30.
    /// </remarks>
    [Fact]
    public void ScrollSnap_TakesAFiniteIntervalAboveZero_AndStaysWithANewState() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            scene.Draw();
            var box = new Element(scene.Tree, scene.Container);
            foreach (float bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Equal("interval", Assert.Throws<ArgumentOutOfRangeException>(() => box.ScrollSnap(bad)).ParamName);
            }

            _ = box.ScrollSnap(30);
            _ = box.ScrollSnap();
            var state = new ScrollState();
            _ = box.ScrollState(state);
            scene.Wheel(1, 0);

            Assert.Equal(100f, state.OffsetValue.Y);
        });

    /// <summary>
    /// A wheel goes to the next border in its direction at once, whatever its amount; a wheel the same way less than 200 ms after the
    /// axis's last one is taken without moving, the time is kept even then, and a wheel the other way moves at once (question 53,
    /// WinUI's FlipView).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once. An outer handler logs
    ///   the wheels that reach the root.
    ///
    /// Steps:
    /// - Wheels at the times given in ms, of the amounts given: 100 at 0, 100 at 100, 100 at 250, 100 at 500, −100 at 550, 3 at 1,000,
    ///   from position 0.
    ///
    /// Expected:
    /// - Positions after each: 100, 100, 100, 200, 100, 200 (the 3 of a touchpad moves a whole page). No frame runs between them.
    ///   No wheel reaches the root.
    /// </remarks>
    [Fact]
    public void Wheel_GoesToTheNextBorder_AndPausesTheSameWayFor200Milliseconds() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            int outside = 0;
            scene.Tree.AddPointerHandler(scene.Root, PointerEventKind.Wheel, EventPhase.Bubble, (in PointerEvent _) => outside++);
            scene.Draw();

            var positions = new List<float>();
            foreach ((float amount, double at) in new[] { (100f, 0.0), (100f, 100), (100f, 250), (100f, 500), (-100f, 550), (3f, 1_000) })
            {
                scene.Wheel(amount, at);
                positions.Add(scene.Offset.Y);
            }

            Assert.Equal([100f, 100f, 100f, 200f, 100f, 200f], positions);
            Assert.Equal(0, outside);
        });

    /// <summary>
    /// A wheel the pause holds stops there and does not reach an outer scroll container; a wheel at the end of the range goes on to it,
    /// as a container that does not snap passes it on (WinUI's FlipView leaves such a wheel unhandled).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An outer box 200 x 100 whose height scrolls, holding a column 1,000 high; at its top an inner box 200 x 100 whose height
    ///   scrolls, holding a column 300 high, with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - Wheels of 100 down at 0, 100, 400, and 700 ms, then one at 1,000 ms.
    ///
    /// Expected:
    /// - The inner box goes to 100 at 0; the wheel at 100 is held and the outer box stays at 0; 400 goes to 200; 700 finds the inner
    ///   box at its end and moves the outer one 100; the one at 1,000 moves the outer one again.
    /// </remarks>
    [Fact]
    public void Wheel_HeldStaysInside_AtTheEndGoesOut() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(contentHeight: 1_000);
            NodeHandle inner = Box(scene.Tree, scene.Content, Scene.At(0, 0, 200, 100) with { OverflowY = Overflow.Scroll });
            _ = Box(scene.Tree, inner, new LayoutStyle { Width = Length.Px(200), Height = Length.Px(300) });
            scene.Tree.SetScrollSnap(inner, 0);
            scene.Draw();

            var log = new List<(float Inner, float Outer)>();
            foreach (double at in new[] { 0.0, 100, 400, 700, 1_000 })
            {
                scene.Wheel(100, at);
                log.Add((scene.Tree.ScrollOffsetOf(inner).Y, scene.Offset.Y));
            }

            Assert.Equal([(100f, 0f), (100f, 0f), (200f, 0f), (200f, 100f), (200f, 200f)], log);
        });

    /// <summary>
    /// A vertical wheel passes over a container that snaps and scrolls only across; one that asked for the wheel across
    /// (<see cref="SnapPoints.WheelAcross"/>, as the flip view does after WinUI's FlipView, row B4's implementation 10, question 66)
    /// takes it as a horizontal one: the next border, the same pause, and at the end of the range the wheel goes on outward.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An outer box 200 x 100 whose height scrolls, holding a column 1,000 high; at its top an inner box 200 x 100 whose width
    ///   only scrolls, holding a row 600 wide (range 400), with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - A vertical wheel of 100 down at 0 ms. Ask for the wheel across; wheels of 100 down at 1,000, 1,100, 1,400, and 1,700 ms.
    ///
    /// Expected:
    /// - (inner x, outer y): (0, 100) before; then (200, 100), held (200, 100), (400, 100), and at the end (400, 200).
    /// </remarks>
    [Fact]
    public void VerticalWheel_GoesAcrossOnlyWhenAsked() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(contentHeight: 1_000);
            NodeHandle inner = Box(scene.Tree, scene.Content, Scene.At(0, 0, 200, 100) with { OverflowX = Overflow.Scroll });
            _ = Box(scene.Tree, inner, new LayoutStyle { Width = Length.Px(600), Height = Length.Px(100) });
            scene.Tree.SetScrollSnap(inner, 0);
            scene.Draw();

            var log = new List<(float Inner, float Outer)>();
            scene.Wheel(100, 0);
            log.Add((scene.Tree.ScrollOffsetOf(inner).X, scene.Offset.Y));
            scene.Tree.SetSnapWheelAcross(inner);
            foreach (double at in new[] { 1_000.0, 1_100, 1_400, 1_700 })
            {
                scene.Wheel(100, at);
                log.Add((scene.Tree.ScrollOffsetOf(inner).X, scene.Offset.Y));
            }

            Assert.Equal([(0f, 100f), (200f, 100f), (200f, 100f), (400f, 100f), (400f, 200f)], log);
        });

    /// <summary>
    /// The end of the range is a border when it is no multiple, and a given interval sets the borders on each axis the container
    /// scrolls along; with none, each axis's interval is its viewport's size (question 58).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 200 x 100 that scrolls on both axes, holding content 1,000 x 950 (ranges 800 and 850).
    ///
    /// Steps:
    /// - With no interval: put the position at (0, 800) and turn the wheel (50, 50) at 0 ms, then (0, −50) at 1,000 ms. With an
    ///   interval of 30: put the position at (45, 45) and turn the wheel (−1, 1) at 2,000 ms.
    ///
    /// Expected:
    /// - (200, 850): the width's interval is 200 and the height's end is 850; then (200, 800). With 30: (30, 60).
    /// </remarks>
    [Fact]
    public void Wheel_OnBothAxes_StopsOnTheEndAndOnAGivenInterval() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(contentHeight: 950, contentWidth: 1_000, horizontal: true, interval: 0);
            scene.Draw();

            scene.ScrollTo(new Vector2(0, 800));
            scene.Wheel(new Vector2(50, 50), 0);
            Vector2 first = scene.Offset;
            scene.Wheel(new Vector2(0, -50), 1_000);
            Vector2 second = scene.Offset;
            scene.Tree.SetScrollSnap(scene.Container, 30);
            scene.ScrollTo(new Vector2(45, 45));
            scene.Wheel(new Vector2(-1, 1), 2_000);

            Assert.Equal(new Vector2(200, 850), first);
            Assert.Equal(new Vector2(200, 800), second);
            Assert.Equal(new Vector2(30, 60), scene.Offset);
        });

    /// <summary>
    /// A release that passes the conditions of a fling moves to the next border in its direction, even one nearer the border behind,
    /// by Flutter's default spring from the release's position and velocity, and ends exactly on the border (questions 54 and 55).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - A touch moves up 10 every 10 ms five times (1,000 a second) and is released; run the frames until none is asked for.
    ///
    /// Expected:
    /// - The release is at 30, nearer 0. The first frame keeps it; each later frame is at the overdamped spring of mass 0.5,
    ///   stiffness 100, and damping 1.1 × 2√50 from 30 at 1,000 a second toward 100, within half a pixel; the last is exactly 100,
    ///   and no frame is asked for after it.
    /// </remarks>
    [Fact]
    public void Release_Flinging_SpringsToTheNextBorder() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            float released = scene.Swipe(fromY: 90, steps: 5, step: -10, milliseconds: 10);
            Assert.Equal(30f, released);

            // The overdamped spring's solution: x(t) = a e^(r1 t) + b e^(r2 t) around the border.
            double mass = 0.5;
            double stiffness = 100;
            double damping = 1.1 * 2 * Math.Sqrt(mass * stiffness);
            double root = Math.Sqrt((damping * damping) - (4 * mass * stiffness));
            double r1 = (-damping + root) / (2 * mass);
            double r2 = (-damping - root) / (2 * mass);
            double x0 = released - 100;
            double a = (1_000 - (r2 * x0)) / (r1 - r2);
            double b = x0 - a;

            scene.Frames(1);
            Assert.Equal(released, scene.Offset.Y);
            int frames = 0;
            while (scene.Scheduler.Pending && frames < 200)
            {
                scene.Frames(1);
                frames++;
                if (scene.Offset.Y != 100)
                {
                    double t = frames * 0.016;
                    Assert.Equal(100 + (a * Math.Exp(r1 * t)) + (b * Math.Exp(r2 * t)), scene.Offset.Y, 0.5);
                }
            }

            Assert.Equal(100f, scene.Offset.Y);
            Assert.InRange(frames, 5, 100);
        });

    /// <summary>
    /// A release that does not pass the conditions of a fling moves to the nearer border: on past half a page, back before it. The
    /// conditions are the fling's: past 50 a second, and past 18 logical pixels over the positions the velocity read (question 55).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scale of 2; the box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - Each drag starts with three moves of 10 up 1 ms apart (the position then 10) and waits 100 ms. Then: 50 moves of 1 up every
    ///   40 ms (25 a second), released at 60; 30 such moves, released at 40; 8 moves of 1.5 up every 10 ms (150 a second, 10.5 over
    ///   the positions read), released at 22; 8 moves of 3 up every 10 ms (300 a second, 21 over them), released at 34. Run the
    ///   frames after each until none is asked for, then put the position back at 0.
    ///
    /// Expected:
    /// - 100, 0, 0, 100.
    /// </remarks>
    [Fact]
    public void Release_NotFlinging_GoesToTheNearerBorder() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(scale: 2, interval: 0);
            scene.Draw();
            var ends = new List<float>();
            var releases = new List<float>();
            double start = 0;
            foreach ((int steps, float step, double milliseconds) in new[] { (50, -1f, 40.0), (30, -1f, 40.0), (8, -1.5f, 10.0), (8, -3f, 10.0) })
            {
                releases.Add(scene.Swipe(fromY: 90, steps, step, milliseconds, start, preDrag: true));
                scene.Settle();
                ends.Add(scene.Offset.Y);
                scene.ScrollTo(Vector2.Zero);
                start = scene.Milliseconds + 1_000;
            }

            Assert.Equal([60f, 40f, 22f, 34f], releases);
            Assert.Equal([100f, 0f, 0f, 100f], ends);
        });

    /// <summary>
    /// A release moves at most one page, however fast: a fling of 8,000 a second from 200 stops on 300 (WinUI's MandatorySingle,
    /// Flutter's PageScrollPhysics).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 10,000 high, with a snap of no interval; the position at 200. Drawn once.
    ///
    /// Steps:
    /// - Three moves of 10 up 1 ms apart, a wait of 100 ms, then five moves of 6 up every 0.3 ms (20,000 a second, cut to 8,000);
    ///   release; run the frames until none is asked for.
    ///
    /// Expected:
    /// - The position ends at 300.
    /// </remarks>
    [Fact]
    public void Release_AFastFling_MovesOnePage() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(contentHeight: 10_000, scale: 10, interval: 0);
            scene.Draw();
            scene.ScrollTo(new Vector2(0, 200));
            scene.Frames(1);
            _ = scene.Swipe(fromY: 90, steps: 5, step: -6, milliseconds: 0.3, start: 1_000, preDrag: true);
            scene.Settle();

            Assert.Equal(300f, scene.Offset.Y);
        });

    /// <summary>
    /// A touchpad's pan ends as a touch's release does: its fling becomes the spring to the next border.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - A pan starts at (50, 50) at 0 ms; five updates of 10 up every 10 ms; it ends at 50 ms; run the frames until none is asked
    ///   for.
    ///
    /// Expected:
    /// - The position is 30 at the end (the first two updates pass the slop and move nothing), and ends at 100.
    /// </remarks>
    [Fact]
    public void PanEnd_OfATouchpad_SpringsToTheNextBorder() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            scene.Pan(PointerInputKind.PanStart, default, 0);
            for (int i = 1; i <= 5; i++)
            {
                scene.Pan(PointerInputKind.PanUpdate, new Vector2(0, -10), i * 10);
            }

            float released = scene.Offset.Y;
            scene.Time.Advance(TimeSpan.FromMilliseconds(50) - scene.Time.Elapsed);
            scene.Pan(PointerInputKind.PanEnd, default, 50);
            scene.Settle();

            Assert.Equal(30f, released);
            Assert.Equal(100f, scene.Offset.Y);
        });

    /// <summary>
    /// The spring stops as a fling does: a wheel on the container stops it and goes to the next border from where it is, and a
    /// capture lost during a drag still moves to the nearer border.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - A fast release at 30 as in the fling's test; run two frames; turn the wheel 100 down; run three frames. Then put the
    ///   position at 0; a touch drags it to 70 slowly and loses its capture; run the frames until none is asked for.
    ///
    /// Expected:
    /// - After the wheel the position is 100 (the next border past the spring's position, between 30 and 100) and no frame is asked
    ///   for: the spring stopped. After the lost capture it is 100.
    /// </remarks>
    [Fact]
    public void Spring_StoppedByAWheel_AndALostCaptureSnaps() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            _ = scene.Swipe(fromY: 90, steps: 5, step: -10, milliseconds: 10);
            scene.Frames(2);
            float moving = scene.Offset.Y;
            scene.Wheel(100, scene.Milliseconds);
            scene.Frames(3);
            (float, bool) afterWheel = (scene.Offset.Y, scene.Scheduler.Pending);

            scene.ScrollTo(Vector2.Zero);
            scene.Frames(1);
            double now = scene.Milliseconds + 1_000;
            scene.Touch(PointerInputKind.Down, 1, 50, 90, now);
            for (int i = 1; i <= 9; i++)
            {
                scene.Touch(PointerInputKind.Move, 1, 50, 90 - (i * 10), now + (i * 200));
            }

            float dragged = scene.Offset.Y;
            scene.Input.Handle(
                new PointerInput(
                    PointerInputKind.CaptureLost,
                    50,
                    0,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.FromMilliseconds(now + 2_000),
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true
                )
            );
            scene.Settle();

            Assert.InRange(moving, 30.5f, 99.5f);
            Assert.Equal((100f, false), afterWheel);
            Assert.Equal(70f, dragged);
            Assert.Equal(100f, scene.Offset.Y);
        });

    /// <summary>
    /// A key's line and page go to the next border in their direction, and the start and the end stay the range's ends; whether a
    /// step can move agrees (question 56).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 950 high (range 850), with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - From 0: a line down, a page down; put the position at 250, a page up, a line up; the end; a line down.
    ///
    /// Expected:
    /// - 100, 200; 200, 100; 850; at 850 a line down cannot move and does not.
    /// </remarks>
    [Fact]
    public void Keys_GoToTheNextBorder() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(contentHeight: 950, interval: 0);
            scene.Draw();
            var positions = new List<float>();
            void Step(ScrollStep step)
            {
                _ = scene.Input.ScrollByStep(scene.Container, step);
                positions.Add(scene.Offset.Y);
            }

            Step(ScrollStep.LineDown);
            Step(ScrollStep.PageDown);
            scene.ScrollTo(new Vector2(0, 250));
            Step(ScrollStep.PageUp);
            Step(ScrollStep.LineUp);
            Step(ScrollStep.ToEnd);
            bool can = scene.Input.CanScrollFrom(scene.Container, ScrollStep.LineDown);
            Step(ScrollStep.LineDown);

            Assert.Equal([100f, 200f, 200f, 100f, 850f, 850f], positions);
            Assert.False(can);
        });

    /// <summary>
    /// The app's scroll, assistive technology's SetScrollOffset, and a reveal of the focus do not snap (question 56).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval, holding a focusable leaf
    ///   (20 x 20) at y = 330. Drawn once.
    ///
    /// Steps:
    /// - <c>ScrollTo</c> 130; run a frame. Move the box to 170 as SetScrollOffset does; run a frame. Put the position at 0; focus
    ///   the leaf; run a frame.
    ///
    /// Expected:
    /// - 130, 170, then 250 (the leaf's bottom at the viewport's bottom).
    /// </remarks>
    [Fact]
    public void AppAndReveal_DoNotSnap() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            NodeHandle leaf = Box(scene.Tree, scene.Content, Scene.At(0, 330, 20, 20));
            scene.Tree.SetFocusable(leaf, true);
            scene.Draw();

            scene.ScrollTo(new Vector2(0, 130));
            scene.Frames(1);
            float app = scene.Offset.Y;
            _ = scene.Input.ScrollTo(scene.Container, new Vector2(0, 170));
            scene.Frames(1);
            float assistive = scene.Offset.Y;
            scene.ScrollTo(Vector2.Zero);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(leaf));
            scene.Frames(1);

            Assert.Equal(130f, app);
            Assert.Equal(170f, assistive);
            Assert.Equal(250f, scene.Offset.Y);
        });

    /// <summary>
    /// With no interval, a change of the viewport keeps the page: the position becomes the page times the new viewport; a viewport of
    /// 0 keeps the page to go back to; a given interval keeps the position (question 57, Flutter's PageView).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, its column 1,000 high, with a snap of no interval, at 300 with a height of 100. Drawn once.
    ///
    /// Steps:
    /// - Make the box 50 high and run a frame; 0 high, run a frame; 100 high, run a frame. Give it an interval of 100, make it 50 high,
    ///   run a frame.
    ///
    /// Expected:
    /// - 150; 150 (kept, the range is 1,000); 300; 300.
    /// </remarks>
    [Fact]
    public void Viewport_ThatChanges_KeepsThePage() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            scene.ScrollTo(new Vector2(0, 300));
            scene.Frames(1);

            var positions = new List<float>();
            foreach (float height in Heights)
            {
                scene.Height(height);
                positions.Add(scene.Offset.Y);
            }

            scene.Tree.SetScrollSnap(scene.Container, 100);
            scene.Height(50);
            positions.Add(scene.Offset.Y);

            Assert.Equal([150f, 150f, 300f, 300f], positions);
        });

    /// <summary>
    /// Assistive technology's item and page scroll go to the next border in their direction, as the keys' line and page do (PR
    /// #1420's answer (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once; the accessibility
    ///   tree started and up to date.
    ///
    /// Steps:
    /// - On the box's node: an item down, a page down, an item up, a page up; put the position at 250 and run a frame; an item down.
    ///
    /// Expected:
    /// - 100, 200, 100, 0; then 300.
    /// </remarks>
    [Fact]
    public void Assistive_ItemAndPage_GoToTheNextBorder() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            AccessibilityTree accessibility = scene.Tree.MainWindow.Accessibility;
            accessibility.Start();
            accessibility.Update();
            AccessibilityNode node = accessibility.Find(scene.Container)!;
            var positions = new List<float>();
            void Scroll(ScrollStep line, SemanticsScrollUnit unit)
            {
                accessibility.Scroll(node, line, unit, scene.Input);
                positions.Add(scene.Offset.Y);
            }

            Scroll(ScrollStep.LineDown, SemanticsScrollUnit.Item);
            Scroll(ScrollStep.LineDown, SemanticsScrollUnit.Page);
            Scroll(ScrollStep.LineUp, SemanticsScrollUnit.Item);
            Scroll(ScrollStep.LineUp, SemanticsScrollUnit.Page);
            scene.ScrollTo(new Vector2(0, 250));
            scene.Frames(1);
            Scroll(ScrollStep.LineDown, SemanticsScrollUnit.Item);

            Assert.Equal([100f, 200f, 100f, 0f, 300f], positions);
        });

    /// <summary>
    /// A press on the container catches its spring where it is, and the drag goes on from there: a slow release then goes to the
    /// border nearer the dragged position, not to the spring's border (PR #1420's answer (b), Flutter's hold).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - A fast release at 30 as in the fling's test; run two frames. A touch of number 2 goes down at (50, 10); run three frames.
    ///   It moves to y = 40 (past the slop, which starts the drag), then 10 down five times, 400 ms apart (25 a second); it is
    ///   released 400 ms after the last move; run the frames until none is asked for.
    ///
    /// Expected:
    /// - The three frames after the press keep the position the spring had reached (between 30 and 100). The drag moves it 50
    ///   toward 0 from there, kept at 0 or above, and the release ends at 0.
    /// </remarks>
    [Fact]
    public void Press_CatchesTheSpring_AndTheDragGoesOn() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            _ = scene.Swipe(fromY: 90, steps: 5, step: -10, milliseconds: 10);
            scene.Frames(2);
            float caught = scene.Offset.Y;
            double now = scene.Milliseconds;
            scene.Touch(PointerInputKind.Down, 2, 50, 10, now);
            scene.Frames(3);
            float held = scene.Offset.Y;

            now = scene.Milliseconds;
            scene.Touch(PointerInputKind.Move, 2, 50, 40, now);
            for (int i = 1; i <= 5; i++)
            {
                scene.Touch(PointerInputKind.Move, 2, 50, 40 + (i * 10), now + (i * 400));
            }

            float dragged = scene.Offset.Y;
            scene.Time.Advance(TimeSpan.FromMilliseconds(now + 2_400) - scene.Time.Elapsed);
            scene.Touch(PointerInputKind.Up, 2, 50, 90, now + 2_400);
            scene.Settle();

            Assert.InRange(caught, 30.5f, 99.5f);
            Assert.Equal(caught, held);
            Assert.Equal(Math.Max(0, caught - 50), dragged, 0.01f);
            Assert.Equal(0f, scene.Offset.Y);
        });

    /// <summary>
    /// A spring whose border leaves the range, the content shrinking under it, stops at the end of the range: the axis is at its
    /// end while the spring still runs, and the spring ends there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 1,000 high, with a snap of no interval. Drawn once.
    ///
    /// Steps:
    /// - A fast release at 30 as in the fling's test (toward 100); run two frames; make the column 150 high (the range ends at 50);
    ///   run the frames until none is asked for.
    ///
    /// Expected:
    /// - The position is 50 and no frame is asked for.
    /// </remarks>
    [Fact]
    public void Spring_WhoseBorderLeavesTheRange_StopsAtTheEnd() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            _ = scene.Swipe(fromY: 90, steps: 5, step: -10, milliseconds: 10);
            scene.Frames(2);
            scene.Tree.SetStyle(scene.Content, scene.Tree.Nodes.GetRef(scene.Content).Layout.Style with { Height = Length.Px(150) });
            scene.Settle();

            Assert.Equal((50f, false), (scene.Offset.Y, scene.Scheduler.Pending));
        });

    /// <summary>
    /// A viewport that grows from 0 to another size goes back to the page it had before it became 0, at the new size; the page is
    /// then forgotten, and the next change keeps the page of the new position (PR #1420's answer (d), Flutter's _cachedPage).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, its column 1,000 high, with a snap of no interval, at 300 with a height of 100. Drawn once.
    ///
    /// Steps:
    /// - Make the box 0 high, run a frame; 80 high, run a frame; 100 high, run a frame.
    ///
    /// Expected:
    /// - 300 (kept); 240 (page 3 at 80); 300 (page 3 at 100).
    /// </remarks>
    [Fact]
    public void Viewport_GrowingFromZero_GoesBackToTheRememberedPage() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(interval: 0);
            scene.Draw();
            scene.ScrollTo(new Vector2(0, 300));
            scene.Frames(1);

            var positions = new List<float>();
            foreach (float height in FromZero)
            {
                scene.Height(height);
                positions.Add(scene.Offset.Y);
            }

            Assert.Equal([300f, 240f, 300f], positions);
        });

    /// <summary>
    /// A snapping container's wheel and its release's spring allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The box whose height scrolls, 100 high, its column 10,000 high, with a snap of no interval. Drawn and warmed up 20 times.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: put the position at 0; a wheel of 100 down
    ///   past the pause; put it at 0; a fast swipe; run the frames until none is asked for.
    ///
    /// Expected:
    /// - 0 bytes in every window, and every iteration's wheel goes to 100 and its spring ends at 100.
    /// </remarks>
    [Fact]
    public void SteadyState_WheelAndSpring_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(contentHeight: 10_000, interval: 0);
            scene.Draw();
            int good = 0;

            void Iteration(int index)
            {
                scene.ScrollTo(Vector2.Zero);
                double now = scene.Milliseconds + 1_000;
                scene.Wheel(100, now);
                bool wheel = scene.Offset.Y == 100;
                scene.ScrollTo(Vector2.Zero);
                _ = scene.Swipe(fromY: 90, steps: 5, step: -10, milliseconds: 10, start: now + 1_000);
                scene.Settle();
                if (wheel && scene.Offset.Y == 100)
                {
                    good++;
                }
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            good = 0;
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
            Assert.Equal(runs, good);
        });

    // A box 200 x 100 (at the window's scale) whose height scrolls, and its width too when asked, holding a column, in a window
    // 200 x 100; with a snap when an interval is given (0 for the viewport's size).
    private sealed class Scene
    {
        private readonly float _scale;

        public Scene(float scale = 1, float contentHeight = 1_000, float contentWidth = 200, bool horizontal = false, float? interval = null)
        {
            _scale = scale;
            Root = Tree.CreateNode(new LayoutStyle());
            Container = Box(
                Tree,
                Root,
                At(0, 0, 200, 100) with
                {
                    OverflowY = Overflow.Scroll,
                    OverflowX = horizontal ? Overflow.Scroll : Overflow.Visible,
                }
            );
            Content = Box(Tree, Container, new LayoutStyle { Width = Length.Px(contentWidth), Height = Length.Px(contentHeight) });
            FrameRunner = new WindowFrames(Tree, Root, Target, new GlyphAtlas(new NoGlyphs()), Scheduler, Gray, time: Time);
            Input = new WindowInput(Tree, FrameRunner, new NoPlatform());
            FrameRunner.Input = Input;
            if (interval is { } value)
            {
                Tree.SetScrollSnap(Container, value);
            }
        }

        public UiTree Tree { get; } = new();

        public NodeHandle Root { get; }

        public NodeHandle Container { get; }

        public NodeHandle Content { get; }

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public TestTime Time { get; } = new();

        public WindowFrames FrameRunner { get; }

        public WindowInput Input { get; }

        public Vector2 Offset => Tree.ScrollOffsetOf(Container);

        public double Milliseconds => Time.Elapsed.TotalMilliseconds;

        public static LayoutStyle At(float x, float y, float width, float height) =>
            new()
            {
                Position = Position.Absolute,
                Inset = new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(x),
                    LengthPercentageAuto.Px(y),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                Width = Length.Px(width),
                Height = Length.Px(height),
            };

        public void Draw() => FrameRunner.Resize(new Size(200, 100), _scale);

        public void ScrollTo(Vector2 offset) => Tree.ScrollStateFor(Container).ScrollTo(offset);

        // Makes the box that high and runs a frame.
        public void Height(float height)
        {
            Tree.SetStyle(Container, Tree.Nodes.GetRef(Container).Layout.Style with { Height = Length.Px(height) });
            Frames(1);
        }

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Time.Advance(TimeSpan.FromMilliseconds(16));
                Scheduler.Run();
            }
        }

        // Runs frames while one is asked for, at most 200.
        public void Settle()
        {
            for (int i = 0; i < 200 && Scheduler.Pending; i++)
            {
                Frames(1);
            }
        }

        // A touch of number 1 down at (50, fromY), moved `step` logical pixels on y `steps` times, one every `milliseconds`, and
        // released with the last move; with preDrag, three moves of 10 up 1 ms apart turn it into a drag first, and 100 ms pass.
        // Returns the position at the release.
        public float Swipe(float fromY, int steps, float step, double milliseconds, double start = 0, bool preDrag = false)
        {
            double now = start;
            float y = fromY;
            Touch(PointerInputKind.Down, 1, 50, (int)MathF.Round(y * _scale), now);
            if (preDrag)
            {
                for (int i = 0; i < 3; i++)
                {
                    now += 1;
                    y -= 10;
                    Touch(PointerInputKind.Move, 1, 50, (int)MathF.Round(y * _scale), now);
                }

                now += 100;
            }

            for (int i = 0; i < steps; i++)
            {
                now += milliseconds;
                y += step;
                Touch(PointerInputKind.Move, 1, 50, (int)MathF.Round(y * _scale), now);
            }

            Time.Advance(TimeSpan.FromMilliseconds(now) - Time.Elapsed);
            float released = Offset.Y;
            Touch(PointerInputKind.Up, 1, 50, (int)MathF.Round(y * _scale), now);
            return released;
        }

        public void Touch(PointerInputKind kind, int id, int x, int y, double milliseconds)
        {
            bool down = kind is PointerInputKind.Down or PointerInputKind.Move;
            Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    down ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touch,
                    PointerId: id,
                    IsPrimary: id == 1,
                    Pressure: down ? 0.5f : 0
                )
            );
        }

        // A touchpad's pan input at (50, 50), its change in logical pixels.
        public void Pan(PointerInputKind kind, Vector2 delta, double milliseconds) =>
            Input.Handle(
                new PointerInput(
                    kind,
                    50 * (int)_scale,
                    50 * (int)_scale,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touchpad,
                    delta,
                    PointerId: 7,
                    IsPrimary: true
                )
            );

        // A mouse's wheel at (50, 50) of the vertical amount given, at the time given.
        public void Wheel(float amount, double milliseconds) => Wheel(new Vector2(0, amount), milliseconds);

        public void Wheel(Vector2 amount, double milliseconds) =>
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    50 * (int)_scale,
                    50 * (int)_scale,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Mouse,
                    amount
                )
            );
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
