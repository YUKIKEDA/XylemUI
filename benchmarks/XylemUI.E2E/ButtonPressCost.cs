using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames of a held button (row B1, design §13.1, "The button group", "What to measure" 3) and of a segmented button's arrow
// ("What to measure" 9): a repeat button and a hold button of 100 x 30, and two segmented buttons of four texts, over the todo
// sample with 200 items, in a window of 420 x 360 with text and no GPU, on a clock whose timers tick when
// told to. The repeat button, held by the left button, shows how many times it ran; a sample is one tick of its timer (one repeat)
// and the frame after it. The hold button, held with a delay of a minute, shows its progress in hundred-thousandths, which change on
// each frame; a sample is the clock moved by 16 ms and the frame that writes the progress and lays the text out again. For each,
// the median microseconds of a sample, and the bytes 1,000 samples allocate on the thread, the timer's tick and the input included,
// which is the window's whole. A segmented button's sample is the down and the up of the right arrow on its focused segment and the
// frame after them: where one segment is chosen at a time the arrow chooses the next one, and where several can be it only moves the
// focus. The clock runs a timer's tick on the UI thread, so the path of a real timer, whose tick comes on
// another thread and posts to the UI thread, is not in the figures.
internal static class ButtonPressCost
{
    private const int Samples = 31;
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

        // The buttons' timers post to the UI thread's context and do not run with none.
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

            scene.FocusSegments(multi: false);
            (double singleUs, long singleBytes) = ButtonScene.Measure(scene.Arrow);
            scene.CheckSegments(multi: false);
            report.Number("segmented_single_arrow_us_p50", singleUs);
            report.Number("segmented_single_arrow_bytes_per_frame", (double)singleBytes / Frames);

            scene.FocusSegments(multi: true);
            (double multiUs, long multiBytes) = ButtonScene.Measure(scene.Arrow);
            scene.CheckSegments(multi: true);
            report.Number("segmented_multi_arrow_us_p50", multiUs);
            report.Number("segmented_multi_arrow_bytes_per_frame", (double)multiBytes / Frames);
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
        private static readonly string[] Segments = ["Day", "Week", "Month", "Year"];

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly ManualTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<int> _count = Signal.Create(Start);
        private readonly Signal<double> _progress = Signal.Create(0.0);
        private readonly Signal<IReadOnlySet<string>> _single = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Day" });
        private readonly Signal<IReadOnlySet<string>> _multi = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Day" });
        private readonly NodeHandle[] _singleTexts = new NodeHandle[Segments.Length];
        private readonly NodeHandle[] _multiTexts = new NodeHandle[Segments.Length];
        private int _ran;
        private int _arrows;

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

                    Element repeat = RepeatButton(Elements.Text((ref NodeTextWriter t) => t.Write(_count.Get())), () => _count.Set(_count.Peek() + 1))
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
                    Element single = SegmentedButton(_single, Segments, v => Segment(v, _singleTexts));
                    Element multi = SegmentedButton(
                        _multi,
                        Segments,
                        v => Segment(v, _multiTexts),
                        new SegmentedButtonOptions<string> { MultiSelect = true }
                    );
                    _tree.AppendChild(root, Column(Row(repeat, hold), Row(single, multi), TodoApp.Todo(model)).Node);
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

        // One repeat of the held repeat button and the frame that shows its count.
        public void Repeat()
        {
            _time.Fire();
            _ran++;
            _scheduler.Run();
        }

        // The clock moved by 16 ms and the frame that writes the hold button's progress.
        public void Hold()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Run();
        }

        // Focuses the first segment of one of the segmented buttons, whose arrows the next samples press.
        public void FocusSegments(bool multi)
        {
            _arrows = 0;
            _ = _tree.Focus.Focus(SegmentOf(multi ? _multiTexts : _singleTexts, 0));
            _scheduler.Run();
        }

        // The down and the up of the right arrow, and the frame after them.
        public void Arrow()
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, Key.Right, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, Key.Right, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _arrows++;
            _scheduler.Run();
        }

        // The focus, and where one is chosen at a time the choice, on the segment the arrows reached round the four.
        public void CheckSegments(bool multi)
        {
            int at = _arrows % Segments.Length;
            NodeHandle[] texts = multi ? _multiTexts : _singleTexts;
            if (_tree.Focus.Focused != SegmentOf(texts, at))
            {
                throw new InvalidOperationException($"After {_arrows} arrows the focus is not on the segment {Segments[at]}.");
            }

            IReadOnlySet<string> chosen = multi ? _multi.Peek() : _single.Peek();
            string expected = multi ? "Day" : Segments[at];
            if (chosen.Count != 1 || !chosen.Contains(expected))
            {
                throw new InvalidOperationException($"After {_arrows} arrows the chosen segments are not {expected} alone.");
            }
        }

        public void CheckRepeats()
        {
            if (_count.Peek() - Start != _ran)
            {
                throw new InvalidOperationException($"The repeat button ran {_count.Peek() - Start} times for {_ran} ticks.");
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

        private static Element Segment(string value, NodeHandle[] texts)
        {
            Element text = Elements.Text(value);
            texts[Array.IndexOf(Segments, value)] = text.Node;
            return text;
        }

        private NodeHandle SegmentOf(NodeHandle[] texts, int index) => _tree.Nodes.GetRef(texts[index]).Parent;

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

    // A clock whose time moves and whose timers tick only when told to.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> _timers = [];
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, callback, state);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by) => _now += by.Ticks;

        // Ticks every timer that is set once.
        public void Fire()
        {
            for (int i = 0; i < _timers.Count; i++)
            {
                if (_timers[i].Set)
                {
                    _timers[i].Tick();
                }
            }
        }

        private sealed class Timer(ManualTime time, TimerCallback callback, object? state) : ITimer
        {
            public bool Set { get; private set; } = true;

            public void Tick() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Set = dueTime != Timeout.InfiniteTimeSpan;
                return true;
            }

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
