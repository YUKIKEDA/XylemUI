using System.Numerics;
using static XylemUI.Elements;

namespace XylemUI.Tests;

// Issue #1165: the frame clock moves each running thing once a frame, also when one of them takes another out or puts a new one in;
// a transition along a curve that overshoots keeps each value in its range, as does a Show's part on its way in; and a transition
// that runs when the OS starts asking for less motion ends.
public sealed partial class AnimationTests
{
    /// <summary>
    /// A thing that, in its tick, takes out a thing not yet moved and puts in a new one moves each running thing once in that frame,
    /// and the new one from the next frame (design §2.14, "The frame clock").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window's clock with four things A, B, C, and D running, in that order; C, in its first tick, takes A out and puts E in.
    ///
    /// Steps:
    /// - Run a frame; read how often each ticked. Run another frame; read again.
    ///
    /// Expected:
    /// - After the first frame: A 0, B 1, C 1, D 1, E 0. After the second: A 0, B 2, C 2, D 2, E 1.
    /// </remarks>
    [Fact]
    public void AThingThatTakesOneOutAndPutsOneIn_LeavesEachMovedOnceAFrame() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            AnimationClock clock = tree.MainWindow.Animations;
            var e = new Counted();
            var a = new Counted();
            var c = new Counted();
            c.OnTick = () =>
            {
                if (c.Ticks == 1)
                {
                    clock.Remove(a);
                    clock.Add(e);
                }
            };
            Counted[] all = [a, new Counted(), c, new Counted(), e];
            foreach (Counted thing in all[..4])
            {
                clock.Add(thing);
            }

            clock.Tick(TimeSpan.FromMilliseconds(16));
            int[] first = [.. all.Select(t => t.Ticks)];
            clock.Tick(TimeSpan.FromMilliseconds(32));
            int[] second = [.. all.Select(t => t.Ticks)];

            Assert.Equal([0, 1, 1, 1, 0], first);
            Assert.Equal([0, 2, 2, 2, 1], second);
        });

    /// <summary>
    /// Along a curve that overshoots, a transition keeps each value in its range: a color's channels in 0 to 255, the opacity in 0 to
    /// 1, the corner radii and the shadow's blur at 0 or more (CSS clamps an interpolated value to the property's range, and Flutter's
    /// Color.lerp clamps each channel).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A node's transitions of 100 ms of the background, the text color, the opacity, the corner radii, and the shadow, along
    ///   CubicBezier(0.34, 1.56, 0.64, 1), whose value at 0.6 is above 1; first values black, white, 1, radii 8, and a shadow of blur 4.
    ///
    /// Steps:
    /// - At 0 ms give the targets white, black, 0, radii 0, and a shadow of blur 0; read the values at 60 ms.
    ///
    /// Expected:
    /// - The background white, the text black, the opacity 0, the radii 0, and the blur 0.
    /// </remarks>
    [Fact]
    public void ATransitionAlongACurveThatOvershoots_KeepsEachValueInItsRange() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle node = tree.CreateNode(new LayoutStyle());
            var transitions = new NodeTransitions(tree, node);
            Curve overshoot = Curve.CubicBezier(0.34f, 1.56f, 0.64f, 1);
            foreach (NodeTransitions.Kind kind in Enum.GetValues<NodeTransitions.Kind>())
            {
                transitions.Set(kind, TimeSpan.FromMilliseconds(100), overshoot);
            }

            Color black = Color.FromRgb(0x000000);
            Color white = Color.FromRgb(0xFFFFFF);
            _ = Read(0, black, white, 1, new CornerRadii(8), new BoxShadow(black, Vector2.Zero, 4));
            _ = Read(0, white, black, 0, default, new BoxShadow(black, Vector2.Zero, 0));
            (Paint? Background, Color? Text, float Opacity, CornerRadii Radii, BoxShadow? Shadow) mid = Read(
                60,
                white,
                black,
                0,
                default,
                new BoxShadow(black, Vector2.Zero, 0)
            );

            Assert.True(overshoot.Transform(0.6f) > 1);
            Assert.Equal((new Paint(white), (Color?)black, 0f), (mid.Background, mid.Text, mid.Opacity));
            Assert.Equal((default(CornerRadii), 0f), (mid.Radii, mid.Shadow!.Value.BlurRadius));

            (Paint?, Color?, float, CornerRadii, BoxShadow?) Read(
                int milliseconds,
                Color background,
                Color text,
                float opacity,
                CornerRadii radii,
                BoxShadow shadow
            )
            {
                Paint? fill = new Paint(background);
                Paint? border = null;
                Color? foreground = text;
                Matrix3x2? transform = null;
                BoxShadow? drawn = shadow;
                transitions.Apply(
                    TimeSpan.FromMilliseconds(milliseconds),
                    ref fill,
                    ref border,
                    ref foreground,
                    ref opacity,
                    ref transform,
                    ref radii,
                    ref drawn
                );
                return (fill, foreground, opacity, radii, drawn);
            }
        });

    /// <summary>
    /// A Show's part that enters along a curve that first goes below 0 is drawn as at an opacity of 0 there, not below it; its scale and
    /// offset may overshoot, as the curve asks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show with a fade of 100 ms along CubicBezier(0.6, −0.28, 0.735, 0.045), whose value at 0.2 is below 0, and a red box as
    ///   the part; the condition false.
    ///
    /// Steps:
    /// - Make the condition true; frames at +0 and +20; read the opacities and the fills drawn.
    ///
    /// Expected:
    /// - The frame draws: no group and no fill, as under any opacity of 0 (only the hit regions are written).
    /// </remarks>
    [Fact]
    public void AShowsPartEnteringAlongACurveBelow0_IsDrawnAsAtOpacity0() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var shown = Signal.Create(false);
            Curve under = Curve.CubicBezier(0.6f, -0.28f, 0.735f, 0.045f);
            scene.Mount(() =>
                Column(
                    Show(
                        shown,
                        () => Box().Width(10).Height(10).Background(new Paint(Red)),
                        motion: ShowMotion.Fade(TimeSpan.FromMilliseconds(100), under)
                    )
                )
            );

            shown.Set(true);
            scene.Frame(0);
            scene.Frame(20);

            Assert.True(under.Transform(0.2f) < 0);
            Assert.Empty(scene.Opacities());
            Assert.Empty(scene.Fills());
        });

    /// <summary>
    /// A transition that runs when the OS starts asking for less motion goes on to its end, and then asks for no frame (design §2.14,
    /// "Reduced motion": a move that runs when the setting changes goes to its end).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 10 x 10 whose background is a signal at red, with a transition of the background, 100 ms, linear; drawn once.
    ///
    /// Steps:
    /// - Set blue; frames at +0 and +50. Turn reduce motion on; frames at +50 and +16.
    ///
    /// Expected:
    /// - Halfway at +50; blue at +100; no frame asked for after it.
    /// </remarks>
    [Fact]
    public void ATransitionRunningWhenMotionIsReduced_GoesToItsEnd_AndStops() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var paint = Signal.Create<Paint>(Red);
            scene.Mount(() => Box().Width(10).Height(10).Background(paint).Transition(NodeProperties.Background, TimeSpan.FromMilliseconds(100)));
            paint.Set(Blue);
            scene.Frame(0);
            scene.Frame(50);
            List<Color> half = scene.Fills();
            scene.Tree.MainWindow.Animations.ReduceMotion = true;
            scene.Frame(50);
            List<Color> end = scene.Fills();
            scene.Frame(16);

            Assert.Equal([new Color(0x80, 0, 0x80)], half);
            Assert.Equal([Blue], end);
            Assert.False(scene.Scheduler.Pending);
            Assert.Equal(0, scene.Tree.MainWindow.Animations.Count);
        });

    // A thing on the clock that counts its ticks and runs until it is taken out.
    private sealed class Counted : Ticking
    {
        public int Ticks { get; private set; }

        public Action? OnTick { get; set; }

        internal override bool Tick(TimeSpan now)
        {
            Ticks++;
            OnTick?.Invoke();
            return true;
        }
    }
}
