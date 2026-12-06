using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames of a held button (row B1, design §13.1, "The button group", "What to measure" 3): a repeat button and a hold button of
// 100 x 30 over the todo sample with 200 items, in a window of 420 x 360 with text and no GPU, on a clock that moves and whose
// timers tick only when told to. The repeat button, held by the left button with a delay and an interval of 16 ms, shows how many
// times it ran; a sample is the clock moved by 16 ms and the frame, which repeats once and writes the count. The hold button, held with a delay of a minute, shows its progress in hundred-thousandths, which change on
// each frame; a sample is the clock moved by 16 ms and the frame that writes the progress and lays the text out again. For each,
// the median microseconds of a sample, and the bytes 1,000 samples allocate on the thread, the input included, which is the
// window's whole. The repeat button repeats on the window's frames and has no timer; the hold button's timer, which waits for its
// minute, never ticks.
internal static class ButtonPressCost
{
    private const int Samples = 31;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);
    private const int Frames = 1_000;

    // The samples Measure runs: the warm-up, the timed ones, and the counted ones.
    private const int Runs = 100 + Samples + Frames;

    // The count starts at 5 digits, and the progress is shown in hundred-thousandths past 100,000: the texts keep their length, so
    // that no text grows its buffer in the window.
    private const int Start = 10_000;

    public static int Run()
    {
        UiThread.Initialize();
        SynchronizationContext? previous = SynchronizationContext.Current;

        // The hold button holds only with a UI thread's context, to which its timer posts.
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        try
        {
            using var report = new Report("button-press");
            using var scene = new ButtonScene();
            scene.Press(50);
            (double repeatUs, long repeatBytes) = ButtonScene.Measure(scene.Repeat);
            scene.Release(50);
            scene.CheckRepeats();
            report.Number("repeat_frame_us_p50", repeatUs);
            report.Number("repeat_bytes_per_frame", (double)repeatBytes / Frames);

            scene.Press(150);
            (double holdUs, long holdBytes) = ButtonScene.Measure(scene.Hold);
            scene.CheckProgress();
            scene.Release(150);
            report.Number("hold_frame_us_p50", holdUs);
            report.Number("hold_bytes_per_frame", (double)holdBytes / Frames);
            return 0;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private sealed class ButtonScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly ManualTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<int> _count = Signal.Create(Start);
        private readonly Signal<double> _progress = Signal.Create(0.0);
        private int _ran;

        public ButtonScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            var frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, frames, new NoPlatform());
            var model = new TodoModel();
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < 200; i++)
                    {
                        _ = model.Add($"Item {i + 1}");
                    }

                    Element repeat = RepeatButton(
                            Elements.Text((ref NodeTextWriter t) => t.Write(_count.Get())),
                            () => _count.Set(_count.Peek() + 1),
                            new RepeatButtonOptions { Delay = Frame, Interval = Frame }
                        )
                        .Width(100)
                        .Height(30);
                    Element hold = HoldButton(
                            Elements.Text((ref NodeTextWriter t) => t.Write(100_000 + (int)(_progress.Get() * 100_000))),
                            () => { },
                            _progress,
                            new HoldButtonOptions { Delay = TimeSpan.FromMinutes(1) }
                        )
                        .Width(100)
                        .Height(30);
                    _tree.AppendChild(root, Column(Row(repeat, hold), TodoApp.Todo(model)).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _input.SetActive(true);
            frames.Resize(new Size(420, 360), 1);
            frames.RunFrame();
        }

        // The median microseconds of a sample after a warm-up, and the bytes of 1,000 more.
        public static (double Us, long Bytes) Measure(Action sample)
        {
            for (int i = 0; i < 100; i++)
            {
                sample();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                sample();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            // The median first: its sort allocates the first time, and is not a frame's.
            double median = Median(times);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                sample();
            }

            return (median, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // The clock moved by 16 ms and the frame, which repeats the held repeat button once and shows its count.
        public void Repeat()
        {
            _time.Advance(Frame);
            _ran++;
            _scheduler.Run();
        }

        // The clock moved by 16 ms and the frame that writes the hold button's progress.
        public void Hold()
        {
            _time.Advance(Frame);
            _scheduler.Run();
        }

        public void CheckRepeats()
        {
            if (_count.Peek() - Start != _ran)
            {
                throw new InvalidOperationException($"The repeat button ran {_count.Peek() - Start} times in {_ran} frames.");
            }
        }

        // The progress after every sample moved the clock by 16 ms, against a delay of a minute.
        public void CheckProgress()
        {
            double expected = Runs * 16 / 60_000.0;
            if (Math.Abs(_progress.Peek() - expected) > 1e-9)
            {
                throw new InvalidOperationException($"The hold button wrote {_progress.Peek()} after {Runs} frames of 16 ms, not {expected}.");
            }
        }

        public void Press(int x) => _input.Handle(Pointer(PointerInputKind.Down, x, PointerButton.Left, PointerButtons.Left));

        public void Release(int x)
        {
            _input.Handle(Pointer(PointerInputKind.Up, x, PointerButton.Left, PointerButtons.None));
            _scheduler.Run();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private PointerInput Pointer(PointerInputKind kind, int x, PointerButton button, PointerButtons buttons) =>
            new(kind, x, 15, button, buttons, KeyModifiers.None, 1, _time.GetElapsedTime(0), PointerType.Mouse);
    }

    // A clock whose time moves when told to and whose timers never tick.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> _timers = [];
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by) => _now += by.Ticks;

        private sealed class Timer(ManualTime time) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => _ = time._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void Present() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
