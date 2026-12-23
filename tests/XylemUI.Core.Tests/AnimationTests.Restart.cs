using static XylemUI.Elements;

namespace XylemUI.Tests;

// Issue #1162: an animation that a watcher of its value starts again on the frame it ends keeps running, as does any thing on the
// frame clock put in again in the tick that ends it; a spring that cannot settle is refused; and a spring follows its exact motion,
// so that a frame long after the last one costs no more than another.
public sealed partial class AnimationTests
{
    /// <summary>
    /// An effect that reverses the animation when its value reaches 1 starts the move back on the frame that ended the move there:
    /// the frame clock keeps the animation, and it reaches 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An animation of 100 ms, linear, at 0, and an effect that reverses it the first time its value is 1.
    ///
    /// Steps:
    /// - Animate to 1; run frames at +0 and +100 ms; then frames at +16 and +100 ms.
    ///
    /// Expected:
    /// - After the first two frames the value is 1 and the animation is animating; after the next two the value is 0 and it is not.
    /// </remarks>
    [Fact]
    public void AnEffectThatRestartsTheAnimation_OnItsLastFrame_KeepsItRunning() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Animation animation = null!;
            bool reversed = false;
            scene.Mount(() =>
            {
                animation = Animation.Create(TimeSpan.FromMilliseconds(100), Curve.Linear);
                _ = Effect.Create(() =>
                {
                    if (animation.Value.Get() == 1 && !reversed)
                    {
                        reversed = true;
                        animation.Reverse();
                    }
                });
                return Box();
            });

            animation.AnimateTo(1);
            scene.Frame(0);
            scene.Frame(100);
            (float Value, bool Animating) top = (animation.Value.Get(), animation.IsAnimating);
            scene.Frame(16);
            scene.Frame(100);

            Assert.Equal((1f, true), top);
            Assert.Equal((0f, false), (animation.Value.Get(), animation.IsAnimating));
        });

    /// <summary>
    /// A thing on the frame clock that ends in its tick but is put in the list again during it (as an expander that an app opens
    /// again when it has closed, or a popup that opens again when it has left) stays and runs on the next frame; one that ends and
    /// is not put in again leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window's clock with two things that end in each tick: the first is put in again in its first tick, the second is not.
    ///
    /// Steps:
    /// - Run a frame; read the count; run another frame; read the ticks and the count.
    ///
    /// Expected:
    /// - After the first frame one thing runs; after the second, the first ticked twice, the second once, and none runs.
    /// </remarks>
    [Fact]
    public void AThingPutInAgainDuringTheTickThatEndsIt_Stays() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            AnimationClock clock = tree.Animations;
            var again = new Ending(clock, putInAgain: true);
            var once = new Ending(clock, putInAgain: false);
            clock.Add(again);
            clock.Add(once);

            clock.Tick(TimeSpan.FromMilliseconds(16));
            int first = clock.Count;
            clock.Tick(TimeSpan.FromMilliseconds(32));

            Assert.Equal(1, first);
            Assert.Equal((2, 1, 0), (again.Ticks, once.Ticks, clock.Count));
        });

    /// <summary>
    /// A spring that cannot settle (a stiffness or a mass of 0 or less, a negative damping, or a value that is not finite, such as
    /// the default spring's mass of 0), a speed that is not finite, and a target that is not finite are refused, and nothing starts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An animation of 100 ms at 0.
    ///
    /// Steps:
    /// - Spring to 1 with each spring that cannot settle; fling at NaN and at +∞; spring to NaN.
    ///
    /// Expected:
    /// - Each throws ArgumentOutOfRangeException; the value is still 0 and the animation is not animating.
    /// </remarks>
    [Fact]
    public void ASpringThatCannotSettle_IsRefused() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Animation animation = null!;
            scene.Mount(() =>
            {
                animation = Animation.Create(TimeSpan.FromMilliseconds(100));
                return Box();
            });
            Spring[] springs =
            [
                default,
                new(0, 10),
                new(-1, 10),
                new(300, -1),
                new(300, 10, 0),
                new(float.NaN, 10),
                new(300, float.PositiveInfinity),
                new(300, 10, float.NaN),
            ];

            foreach (Spring spring in springs)
            {
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => animation.SpringTo(1, spring));
            }

            _ = Assert.Throws<ArgumentOutOfRangeException>(() => animation.Fling(float.NaN));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => animation.Fling(float.PositiveInfinity));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => animation.SpringTo(float.NaN));
            Assert.Equal((0f, false), (animation.Value.Get(), animation.IsAnimating));
        });

    /// <summary>
    /// A spring moves along its exact motion, whatever the length of the frames: the critically damped default spring flung at 5 a
    /// second from 0 is, 50 ms on, where x(t) = 1 + (−1 + (5 − ω) t) e^(−ω t) with ω = √300 puts it; and a frame a week after the
    /// last one ends the spring at its target in that frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An animation of 100 ms at 0, flung at 5 a second with the default spring.
    ///
    /// Steps:
    /// - Run frames at +0 and +50 ms; read the value. Fling again from 0 (set first); run a frame at +0, then one a week later.
    ///
    /// Expected:
    /// - The first value within 1e-5 of x(0.05); after the week the value is 1 and the animation is not animating.
    /// </remarks>
    [Fact]
    public void ASpring_FollowsItsExactMotion_AndAFrameAWeekLaterEndsIt() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Animation animation = null!;
            scene.Mount(() =>
            {
                animation = Animation.Create(TimeSpan.FromMilliseconds(100));
                return Box();
            });
            double omega = Math.Sqrt(300);
            double t = 0.05;
            double exact = 1 + ((-1 + ((5 - omega) * t)) * Math.Exp(-omega * t));

            animation.Fling(5);
            scene.Frame(0);
            scene.Frame(50);
            float moved = animation.Value.Get();
            animation.Set(0);
            animation.Fling(5);
            scene.Frame(0);
            scene.Frame((int)TimeSpan.FromDays(7).TotalMilliseconds);

            Assert.Equal(exact, moved, 1e-5);
            Assert.Equal((1f, false), (animation.Value.Get(), animation.IsAnimating));
        });

    // A thing on the clock that ends in each tick, and is put in again in its first one when asked.
    private sealed class Ending(AnimationClock clock, bool putInAgain) : Ticking
    {
        public int Ticks { get; private set; }

        internal override bool Tick(TimeSpan now)
        {
            Ticks++;
            if (putInAgain && Ticks == 1)
            {
                clock.Add(this);
            }

            return false;
        }
    }
}
