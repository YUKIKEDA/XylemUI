using System.Numerics;
using static XylemUI.Elements;

namespace XylemUI.Tests;

// The extended motions of a Show's part and a popup (design §2.14, "Extending ShowMotion"): the scale it grows from, an exit of its
// own, no exit, an offset by its own size, a turn halfway that keeps the curve it ran, reduced motion, the side a popup's placement
// flipped it to, a popup with no exit, and no allocation while one runs.
public sealed partial class AnimationTests
{
    /// <summary>
    /// The methods of a motion return a new one that changes one part and keeps the rest, leave the motion they were called on as it
    /// was, and refuse values out of range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A fade of 100 ms, linear.
    ///
    /// Steps:
    /// - Scale it from 0.85; give that an exit of 50 ms along ease-in; take the exit away from that; make a slide by size of (-1, 0);
    ///   call the methods with a scale of 0 and NaN, an exit of 0 ms and of no curve, and a slide by size of NaN.
    ///
    /// Expected:
    /// - The fade has a scale of 1, an exit of 100 ms along no curve of its own, and an exit; the scaled one a scale of 0.85 and the
    ///   rest of the fade; the one with the exit 50 ms along ease-in and the scale of 0.85; the one without an exit has no exit and
    ///   keeps the scale and the exit's curve; the slide by size has its offset in parts of the size. The bad values throw.
    /// </remarks>
    [Fact]
    public void ShowMotion_Methods_ChangeOnePartAndKeepTheRest()
    {
        ShowMotion fade = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear);
        ShowMotion scaled = fade.Scale(0.85f);
        ShowMotion exiting = scaled.Exit(TimeSpan.FromMilliseconds(50), Curve.EaseIn);
        ShowMotion still = exiting.WithoutExit();
        ShowMotion sliding = ShowMotion.FadeSlideBySize(-1, 0, TimeSpan.FromMilliseconds(100));

        Assert.Equal((1f, TimeSpan.FromMilliseconds(100), (Curve?)null, true), (fade.OutScale, fade.ExitDuration, fade.ExitCurve, fade.HasExit));
        Assert.Equal(
            (0.85f, TimeSpan.FromMilliseconds(100), Curve.Linear, false),
            (scaled.OutScale, scaled.ExitDuration, scaled.Curve, scaled.OffsetBySize)
        );
        Assert.Equal(
            (0.85f, TimeSpan.FromMilliseconds(50), Curve.EaseIn, true),
            (exiting.OutScale, exiting.ExitDuration, exiting.ExitCurve, exiting.HasExit)
        );
        Assert.Equal((0.85f, Curve.EaseIn, false), (still.OutScale, still.ExitCurve, still.HasExit));
        Assert.Equal((new Vector2(-1, 0), true), (sliding.Offset, sliding.OffsetBySize));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => fade.Scale(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => fade.Scale(float.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => fade.Exit(TimeSpan.Zero, Curve.Linear));
        _ = Assert.Throws<ArgumentNullException>(() => fade.Exit(TimeSpan.FromMilliseconds(10), null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ShowMotion.FadeSlideBySize(float.NaN, 0, TimeSpan.FromMilliseconds(10)));
    }

    /// <summary>
    /// An exit of its own takes its duration, and its curve runs on the exit's progress: the presence goes down by the curve's value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show of a red box with a fade of 100 ms (linear) whose exit takes 200 ms along ease-in; no fallback.
    ///
    /// Steps:
    /// - Make the condition false; frames at +0 and +100.
    ///
    /// Expected:
    /// - At +100, half the exit, the box is drawn at an opacity of 1 − ease-in(0.5).
    /// </remarks>
    [Fact]
    public void ShowMotion_AnExitOfItsOwn_TakesItsDurationAndCurve() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(true);
            ShowMotion motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear).Exit(TimeSpan.FromMilliseconds(200), Curve.EaseIn);
            scene.Mount(() => Column(Show(shown, () => Box().Width(10).Height(10).Background(new Paint(Red)), motion: motion)));

            shown.Set(false);
            scene.Frame(0);
            scene.Frame(100);
            Assert.Equal(1 - Curve.EaseIn.Transform(0.5f), scene.Opacities()[0], 0.001f);
        });

    /// <summary>
    /// A part that comes back halfway through an exit of its own goes back along the exit's curve, run backward, from where it is,
    /// until it is in (design §2.14, "Extending ShowMotion"; Flutter's CurvedAnimation): its presence does not jump, and it is not
    /// the entry's linear curve.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show of a red box with a fade of 200 ms (linear) whose exit takes 100 ms along ease-in; no fallback.
    ///
    /// Steps:
    /// - Make the condition false; frames at +0 and +50. Make it true; frames at +0 and +20.
    ///
    /// Expected:
    /// - At +50 of the exit the opacity is v = 1 − ease-in(0.5). At +0 of the way back it is still v. At +20 it is
    ///   v + (1 − v)(1 − ease-in(1 − p)) with p = 20 / (200 (1 − v)), the entry taking its 200 ms (not the exit's 100) times the
    ///   distance left, which differs from the linear v + (1 − v) p.
    /// </remarks>
    [Fact]
    public void ShowMotion_ATurnHalfwayThroughAnExit_KeepsTheExitsCurve() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(true);
            ShowMotion motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(200), Curve.Linear).Exit(TimeSpan.FromMilliseconds(100), Curve.EaseIn);
            scene.Mount(() => Column(Show(shown, () => Box().Width(10).Height(10).Background(new Paint(Red)), motion: motion)));

            shown.Set(false);
            scene.Frame(0);
            scene.Frame(50);
            float turned = 1 - Curve.EaseIn.Transform(0.5f);
            Assert.Equal(turned, scene.Opacities()[0], 0.001f);

            shown.Set(true);
            scene.Frame(0);
            Assert.Equal(turned, scene.Opacities()[0], 0.001f);
            scene.Frame(20);
            float p = 20 / (200 * (1 - turned));
            float expected = turned + ((1 - turned) * (1 - Curve.EaseIn.Transform(1 - p)));
            Assert.Equal(expected, scene.Opacities()[0], 0.001f);
            Assert.NotEqual(turned + ((1 - turned) * p), scene.Opacities()[0], 0.01f);
        });

    /// <summary>
    /// A part that leaves halfway through its entry goes back along the entry's curve, run backward, from where it is: an exit of
    /// its own curve is not taken until the next run that starts at an end (design §2.14, "Extending ShowMotion").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show of a red box, its condition false, with a fade of 200 ms along ease-out whose exit takes 100 ms, linear.
    ///
    /// Steps:
    /// - Make the condition true; frames at +0 and +100. Make it false; frames at +0 and +20.
    ///
    /// Expected:
    /// - At +100 of the entry the opacity is v = ease-out(0.5). At +20 of the way out it is v · ease-out(1 − p) with
    ///   p = 20 / (100 v), the exit taking its 100 ms times the distance left, which differs from the exit's linear v − v · p.
    /// </remarks>
    [Fact]
    public void ShowMotion_ATurnHalfwayThroughAnEntry_KeepsTheEntrysCurve() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(false);
            ShowMotion motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(200), Curve.EaseOut).Exit(TimeSpan.FromMilliseconds(100), Curve.Linear);
            scene.Mount(() => Column(Show(shown, () => Box().Width(10).Height(10).Background(new Paint(Red)), motion: motion)));

            shown.Set(true);
            scene.Frame(0);
            scene.Frame(100);
            float turned = Curve.EaseOut.Transform(0.5f);
            Assert.Equal(turned, scene.Opacities()[0], 0.001f);

            shown.Set(false);
            scene.Frame(0);
            scene.Frame(20);
            float p = 20 / (100 * turned);
            Assert.Equal(turned * Curve.EaseOut.Transform(1 - p), scene.Opacities()[0], 0.001f);
            Assert.NotEqual(turned - (turned * p), scene.Opacities()[0], 0.01f);
        });

    /// <summary>
    /// A run keeps the curve chosen when it started, though the motion changes before it ends (design §2.14, "Extending
    /// ShowMotion"): a stack can change its motion between two changes of the items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A course wholly in; a fade of 100 ms whose exit takes 100 ms along ease-in, and a fade of 100 ms, linear, with no exit of its
    ///   own.
    ///
    /// Steps:
    /// - Begin a run out with the first; move it to a progress of 0.5 with the second.
    ///
    /// Expected:
    /// - The presence is 1 − ease-in(0.5), the first's exit curve, not the second's linear 0.5.
    /// </remarks>
    [Fact]
    public void PresenceCourse_MotionChangedDuringARun_KeepsTheCurveItBeganWith()
    {
        var course = new PresenceCourse();
        ShowMotion exiting = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear).Exit(TimeSpan.FromMilliseconds(100), Curve.EaseIn);
        ShowMotion plain = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear);

        Assert.True(course.Begin(0, exiting, reduceMotion: false));
        course.At(plain, 0.5f);

        Assert.Equal(1 - Curve.EaseIn.Transform(0.5f), course.Value, 0.001f);
    }

    /// <summary>
    /// A motion without an exit takes the part out at once, and still moves it in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show of a red box with a fade of 100 ms (linear) without an exit; no fallback.
    ///
    /// Steps:
    /// - Make the condition false; run the frame asked for. Make it true; frames at +0 and +50.
    ///
    /// Expected:
    /// - After the first frame nothing is drawn and no frame is asked for; at +50 of the way in the box is drawn at opacity 0.5.
    /// </remarks>
    [Fact]
    public void ShowMotion_WithoutAnExit_LeavesAtOnceAndEntersMoving() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(true);
            ShowMotion motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear).WithoutExit();
            scene.Mount(() => Column(Show(shown, () => Box().Width(10).Height(10).Background(new Paint(Red)), motion: motion)));

            shown.Set(false);
            scene.Frame(16);
            Assert.Empty(scene.Fills());
            Assert.False(scene.Scheduler.Pending);

            shown.Set(true);
            scene.Frame(0);
            scene.Frame(50);
            Assert.Equal([0.5f], scene.Opacities());
        });

    /// <summary>
    /// The part is scaled about its center from its scale when out, and slid by its own size for an offset in parts of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two Shows of a 10 × 10 red box at the window's top left: one with a fade of 100 ms (linear) scaled from 0.5, the other with a
    ///   slide by size of (-1, 0) over 100 ms (linear).
    ///
    /// Steps:
    /// - For each, make the condition false; frames at +0 and +50.
    ///
    /// Expected:
    /// - The scaled box is drawn under a transform of scale 0.75 (halfway from 0.5 to 1) about its center (5, 5): a translation of
    ///   1.25. The slid box is drawn 5 to the left (half of its width of 10), moved as it is written, with no transform pushed.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowMotion_ScaleAndSlideBySize_AreDrawnAboutTheCenterAndByTheSize(bool bySize) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(true);
            ShowMotion motion = bySize
                ? ShowMotion.FadeSlideBySize(-1, 0, TimeSpan.FromMilliseconds(100), Curve.Linear)
                : ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear).Scale(0.5f);
            scene.Mount(() => Column(Show(shown, () => Box().Width(10).Height(10).Background(new Paint(Red)), motion: motion)));

            shown.Set(false);
            scene.Frame(0);
            scene.Frame(50);
            if (bySize)
            {
                Assert.Empty(scene.Transforms());
                Assert.Equal((-5f, 0f), (Assert.Single(scene.FillRects()).X, scene.FillRects()[0].Y));
            }
            else
            {
                Matrix3x2 transform = Assert.Single(scene.Transforms());
                Assert.Equal((0.75f, 1.25f, 1.25f), (transform.M11, transform.M31, transform.M32));
            }
        });

    /// <summary>
    /// With less motion, a motion with a scale and an exit of its own changes the part at once, with no scale and no opacity.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Reduce motion on; a Show with a fade of 100 ms scaled from 0.5 with an exit of 100 ms along ease-in, a red part, and a blue
    ///   fallback.
    ///
    /// Steps:
    /// - Make the condition false; run the frame asked for.
    ///
    /// Expected:
    /// - The blue box is drawn with no opacity and no transform, and no frame is asked for after it.
    /// </remarks>
    [Fact]
    public void ShowMotion_ExtendedWithReducedMotion_ChangesAtOnce() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            scene.Tree.MainWindow.Animations.ReduceMotion = true;
            var shown = Signal.Create(true);
            ShowMotion motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100)).Scale(0.5f).Exit(TimeSpan.FromMilliseconds(100), Curve.EaseIn);
            scene.Mount(() =>
                Column(
                    Show(
                        shown,
                        () => Box().Width(10).Height(10).Background(new Paint(Red)),
                        () => Box().Width(10).Height(10).Background(new Paint(Blue)),
                        motion
                    )
                )
            );

            shown.Set(false);
            scene.Frame(16);
            Assert.Equal([Blue], scene.Fills());
            Assert.Empty(scene.Opacities());
            Assert.Empty(scene.Transforms());
            Assert.False(scene.Scheduler.Pending);
        });

    /// <summary>
    /// A popup's motion slides in from the side the placement put it on: an axis flipped to the other side of the anchor flips the
    /// offset (design §2.14, "Extending ShowMotion"; Fluent's popover, <c>PopoverSurfaceMotion.ts</c> lines 28 to 34).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 × 100. A 10 × 10 anchor at the top, or below a spacer of 80 so that it is at 80 to 90; its popup below it
    ///   (with the flips allowed), 40 × 40, with a fade and slide of (0, -8) over 100 ms.
    ///
    /// Steps:
    /// - Open the popup; run frames at +0 and +16.
    ///
    /// Expected:
    /// - At the top the popup is below the anchor and its frame's offset when out is (0, -8). At 80 the popup does not fit below and
    ///   is flipped above (at 40); the offset is (0, 8), so that it slides in from below, from the anchor's side.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PopupMotion_FlippedAbove_SlidesInFromTheOtherSide(bool low) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var options = new PopupOptions { Motion = ShowMotion.FadeSlide(0, -8, TimeSpan.FromMilliseconds(100), Curve.Linear) };
            scene.Mount(() =>
                Column(Box().Width(10).Height(low ? 80 : 0), Box().Width(10).Height(10).Popup(open, () => Box().Width(40).Height(40), options))
            );

            open.Set(true);
            scene.Frame(0);
            scene.Frame(16);
            PopupHandle popup = Assert.Single(scene.Tree.MainWindow.Popups.Opened);
            Rect frame = scene.Tree.GetRect(popup.Frame);
            NodeVisual visual = scene.Tree.Nodes.GetRef(popup.Frame).Visual!;
            Assert.Equal(low ? 40f : 10f, frame.Y);
            Assert.Equal(new Vector2(0, low ? 8 : -8), visual.PresenceOffset);
        });

    /// <summary>
    /// A popup whose motion has no exit is gone at the frame that closes it (design §2.14, "Extending ShowMotion"; Fluent's popover
    /// surface, <c>PopoverSurfaceMotion.ts</c> line 40): its presence arrives at 0 at once and the popup leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 10 × 10 anchor with a popup below it, 40 × 40, with a fade of 100 ms (linear) without an exit; opened, and frames at +0
    ///   and +200 run so that it is in.
    ///
    /// Steps:
    /// - Close it; run the frame asked for.
    ///
    /// Expected:
    /// - No popup is open after that frame, and no frame is asked for.
    /// </remarks>
    [Fact]
    public void PopupMotion_WithoutAnExit_IsGoneAtTheFrameThatClosesIt() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var options = new PopupOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear).WithoutExit() };
            scene.Mount(() => Column(Box().Width(10).Height(10).Popup(open, () => Box().Width(40).Height(40), options)));
            open.Set(true);
            scene.Frame(0);
            scene.Frame(200);
            _ = Assert.Single(scene.Tree.MainWindow.Popups.Opened);

            open.Set(false);
            scene.Frame(16);

            Assert.Empty(scene.Tree.MainWindow.Popups.Opened);
            Assert.False(scene.Scheduler.Pending);
        });

    /// <summary>
    /// A popup flipped to the left of its anchor slides in from the right, for an offset in logical pixels and one in parts of its
    /// size alike (design §2.14, "Extending ShowMotion").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 × 100. A 10 × 10 anchor after a spacer of 160, so that it is at 160 to 170; its popup to its right (with
    ///   the flips allowed), 40 × 40, with a fade and slide of (-8, 0), or a slide by size of (-1, 0), over 100 ms.
    ///
    /// Steps:
    /// - Open the popup; run frames at +0 and +16.
    ///
    /// Expected:
    /// - The popup does not fit to the right and is flipped to the left (at 120). The offset when out is (8, 0), or (1, 0) in parts
    ///   of its size, so that it slides in from the anchor's side.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PopupMotion_FlippedToTheLeft_SlidesInFromTheRight(bool bySize) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var open = Signal.Create(false);
            var options = new PopupOptions
            {
                Placement = PopupPlacement.Right,
                Motion = bySize
                    ? ShowMotion.FadeSlideBySize(-1, 0, TimeSpan.FromMilliseconds(100), Curve.Linear)
                    : ShowMotion.FadeSlide(-8, 0, TimeSpan.FromMilliseconds(100), Curve.Linear),
            };
            scene.Mount(() => Row(Box().Width(160).Height(10), Box().Width(10).Height(10).Popup(open, () => Box().Width(40).Height(40), options)));

            open.Set(true);
            scene.Frame(0);
            scene.Frame(16);
            PopupHandle popup = Assert.Single(scene.Tree.MainWindow.Popups.Opened);
            Rect frame = scene.Tree.GetRect(popup.Frame);
            NodeVisual visual = scene.Tree.Nodes.GetRef(popup.Frame).Visual!;
            Assert.Equal(120f, frame.X);
            Assert.Equal((new Vector2(bySize ? 1 : 8, 0), bySize), (visual.PresenceOffset, visual.PresenceBySize));
        });

    /// <summary>
    /// A part on its way out with a scale, an exit of its own, and an offset by its size allocates nothing in its frames (design
    /// §2.14, "Extending ShowMotion"; §11.3's scenario 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show of a red box and a blue fallback with a slide by size of (0, 1) over an hour, scaled from 0.5, with an exit of an hour
    ///   along ease-in; the condition made false and 20 frames run.
    ///
    /// Steps:
    /// - Run frames of 16 ms, measured.
    ///
    /// Expected:
    /// - The frames allocate nothing, and the exit still runs.
    /// </remarks>
    [Fact]
    public void ShowMotion_ExtendedExitRunning_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(true);
            ShowMotion motion = ShowMotion.FadeSlideBySize(0, 1, TimeSpan.FromHours(1)).Scale(0.5f).Exit(TimeSpan.FromHours(1), Curve.EaseIn);
            scene.Mount(() =>
                Column(
                    Show(
                        shown,
                        () => Box().Width(10).Height(10).Background(new Paint(Red)),
                        () => Box().Width(10).Height(10).Background(new Paint(Blue)),
                        motion
                    )
                )
            );

            shown.Set(false);
            for (int i = 0; i < 20; i++)
            {
                scene.Frame(16);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => scene.Frame(16));
            Assert.True(scene.Scheduler.Pending);
            Assert.Equal([Red], scene.Fills());
        });
}
