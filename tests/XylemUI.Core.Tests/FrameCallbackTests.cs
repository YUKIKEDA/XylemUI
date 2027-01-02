using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// FrameCallback (design §5.0.5, "公開の形"): the function an app has called at the start of the window's frames. A frame here is run by
// hand at a time the test sets, as the window's frame clock runs it.
[Collection(UiThreadGroup.Name)]
public sealed class FrameCallbackTests(UiThreadFixture ui)
{
    /// <summary>
    /// From Start to Stop the function is called once on every frame, with the frame's time, and frames are asked for; made alone, it
    /// asks for none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root makes a callback that records its times; the first frame drawn.
    ///
    /// Steps:
    /// - Look at the scheduler. Start twice; run frames at +16, +16, and +20 ms. Stop; run whatever frame is asked for, twice.
    ///
    /// Expected:
    /// - No frame is asked for before Start. Three calls, 16 and 20 ms apart; none after Stop, and no frame is asked for in the end.
    /// </remarks>
    [Fact]
    public void Start_CallsOnEveryFrame_UntilStop() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var times = new List<TimeSpan>();
            FrameCallback callback = scene.Mount(times.Add);

            Assert.False(scene.Scheduler.Pending);
            callback.Start();
            callback.Start();
            scene.Frame(16);
            scene.Frame(16);
            scene.Frame(20);
            callback.Stop();
            scene.Frame(16);
            scene.Frame(16);

            Assert.Equal(3, times.Count);
            Assert.Equal(TimeSpan.FromMilliseconds(16), times[1] - times[0]);
            Assert.Equal(TimeSpan.FromMilliseconds(20), times[2] - times[1]);
            Assert.False(scene.Scheduler.Pending);
        });

    /// <summary>
    /// RequestNext has the function called once on the next frame, however often it is asked for; asked for inside the function, it is
    /// the frame after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root makes a callback that counts its calls and asks for the next frame in its first call only.
    ///
    /// Steps:
    /// - Ask for the next frame three times; run a frame, a second, and whatever frame is asked for after it.
    ///
    /// Expected:
    /// - One call after the first frame, two after the second, two in the end, and no frame is asked for.
    /// </remarks>
    [Fact]
    public void RequestNext_CallsOnce_OnTheNextFrame() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int calls = 0;
            FrameCallback callback = null!;
            callback = scene.Mount(_ =>
            {
                if (++calls == 1)
                {
                    callback.RequestNext();
                }
            });

            callback.RequestNext();
            callback.RequestNext();
            callback.RequestNext();
            scene.Frame(16);
            int afterFirst = calls;
            scene.Frame(16);
            int afterSecond = calls;
            scene.Frame(16);

            Assert.Equal((1, 2, 2), (afterFirst, afterSecond, calls));
            Assert.False(scene.Scheduler.Pending);
        });

    /// <summary>
    /// While it runs, RequestNext adds no call; Stop inside the function ends it there, and takes back a call asked for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root makes a callback that asks for the next frame in every call, and in its third call stops after that.
    ///
    /// Steps:
    /// - Start and ask for the next frame; run five frames.
    ///
    /// Expected:
    /// - Three calls, and no frame is asked for in the end.
    /// </remarks>
    [Fact]
    public void Stop_InsideTheFunction_EndsBothForms() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int calls = 0;
            FrameCallback callback = null!;
            callback = scene.Mount(_ =>
            {
                callback.RequestNext();
                if (++calls == 3)
                {
                    callback.Stop();
                }
            });

            callback.Start();
            callback.RequestNext();
            for (int i = 0; i < 5; i++)
            {
                scene.Frame(16);
            }

            Assert.Equal(3, calls);
            Assert.False(scene.Scheduler.Pending);
        });

    /// <summary>
    /// Less motion does not stop it, a hidden window does not call it, and it is called again once the window shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose OS asks for less motion, with a started callback that counts its calls.
    ///
    /// Steps:
    /// - Run a frame; hide the window and run a frame; show it and run the frame asked for.
    ///
    /// Expected:
    /// - The counts are 1, 1, and 2.
    /// </remarks>
    [Fact]
    public void ReducedMotion_DoesNotStopIt_AndAHiddenWindowDoes() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int calls = 0;
            FrameCallback callback = scene.Mount(_ => calls++);
            scene.Tree.MainWindow.Animations.ReduceMotion = true;
            callback.Start();
            scene.Frame(16);
            int shown = calls;
            scene.Frames.SetVisible(false);
            scene.Frame(16);
            int hidden = calls;
            scene.Frames.SetVisible(true);
            scene.Frame(16);

            Assert.Equal((1, 1, 2), (shown, hidden, calls));
        });

    /// <summary>
    /// The end of its scope stops it for good; asking for frames after it does nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a started callback that counts its calls, called once.
    ///
    /// Steps:
    /// - Dispose the root scope; run a frame; start it and ask for the next frame again; run a frame.
    ///
    /// Expected:
    /// - The count stays 1, nothing throws, and nothing is left in the window's list.
    /// </remarks>
    [Fact]
    public void ScopeEnd_StopsItForGood() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int calls = 0;
            FrameCallback callback = scene.Mount(_ => calls++);
            callback.Start();
            scene.Frame(16);
            scene.DisposeRoot();
            scene.Frame(16);
            callback.Start();
            callback.RequestNext();
            scene.Frame(16);

            Assert.Equal(1, calls);
            Assert.Equal(0, scene.Tree.MainWindow.Animations.Count);
        });

    /// <summary>
    /// What the function throws is reported and does not keep the frame, the other callbacks, or its own next calls from running.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with two started callbacks: one that always throws, one that counts its calls. The handler of ErrorReporting records.
    ///
    /// Steps:
    /// - Run two frames.
    ///
    /// Expected:
    /// - The counting one was called twice and the throwing one twice; one report, of the source Dispatch, as a repeat of the same
    ///   exception is reported once.
    /// </remarks>
    [Fact]
    public void AThrowingFunction_IsReported_AndTheFrameGoesOn() =>
        ui.Invoke(() =>
        {
            Action<ErrorReport> before = ErrorReporting.Handler;
            var reports = new List<ErrorReport>();
            ErrorReporting.Handler = reports.Add;
            try
            {
                using var scene = new Scene();
                int thrown = 0;
                int counted = 0;
                FrameCallback counting = null!;
                FrameCallback throwing = null!;
                scene.Mount(() =>
                {
                    counting = new FrameCallback(_ => counted++);
                    throwing = new FrameCallback(_ =>
                    {
                        thrown++;
                        throw new InvalidOperationException("The app's.");
                    });
                    return Column();
                });
                counting.Start();
                throwing.Start();
                scene.Frame(16);
                scene.Frame(16);

                Assert.Equal((2, 2), (counted, thrown));
                ErrorReport report = Assert.Single(reports);
                Assert.Equal(ExceptionSource.Dispatch, report.Source);
            }
            finally
            {
                ErrorReporting.Handler = before;
            }
        });

    /// <summary>
    /// A running callback allocates nothing in a frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a started callback that adds to a field and one that asks for each next frame; 20 frames run.
    ///
    /// Steps:
    /// - Measure the UI thread's allocated bytes over 100 frames.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void AFrame_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int calls = 0;
            FrameCallback every = null!;
            FrameCallback next = null!;
            scene.Mount(() =>
            {
                every = new FrameCallback(_ => calls++);
                next = new FrameCallback(_ => next.RequestNext());
                return Column();
            });
            every.Start();
            next.RequestNext();
            for (int i = 0; i < 20; i++)
            {
                scene.Frame(16);
            }

            PerformanceAssert.EndBackgroundGc();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                scene.Frame(16);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
            Assert.Equal(120, calls);
        });

    // A window's frames with no GPU, on a clock the test moves.
    private sealed class Scene : IDisposable
    {
        private readonly NodeHandle _root;
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly TestTime _time = new();
        private ScopeHandle _scope;

        public Scene()
        {
            Tree = new UiTree();
            _root = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, _root, new CountingTarget(), _atlas, Scheduler, default, time: _time);
        }

        public UiTree Tree { get; }

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public FrameCallback Mount(Action<TimeSpan> onFrame)
        {
            FrameCallback callback = null!;
            Mount(() =>
            {
                callback = new FrameCallback(onFrame);
                return Column();
            });
            return callback;
        }

        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Scheduler.CancelFrame();
            Frames.Resize(new Size(200, 100), 1);
        }

        // Moves the clock and runs the frame asked for, if one is.
        public void Frame(int milliseconds)
        {
            _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            if (Scheduler.Pending)
            {
                Scheduler.Run();
            }
        }

        public void DisposeRoot()
        {
            if (!_scope.IsNone && Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }
        }

        public void Dispose()
        {
            DisposeRoot();
            _atlas.Dispose();
        }
    }
}
