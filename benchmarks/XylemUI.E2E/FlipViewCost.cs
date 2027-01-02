using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a flip view (row B4's tenth implementation PR, design §13.1, "The list and data group", "FlipView", and "What the
// implementation PRs measure", 9; §3.4.1, "スナップ"), with no window and no GPU: Primitive.FlipView of 1,000 pages in a box of
// 400 x 300, with its buttons, in a window of 420 x 320. A page is a box with a background. The clock is the scene's own and moves
// 16 ms a frame. Row B4's third implementation PR measured the same steps on a bare VirtualFor that snaps (FixedExtent 400); this
// scene measures them again on the flip view, whose box is that list with rows that fill the viewport, and adds its keys.
//
//   1. A touch's fast swipe of 60 logical pixels in 60 ms, to the left from page 500 and to the right from page 501, by turns
//      (release_next, release_back_next): each release flings, and its spring moves to the next page, which becomes the current
//      one. The release's input is timed with its bytes, and so is every frame from the release's to the spring's last, with the
//      pages it made.
//   2. A slow drag of 60 to the left from page 500, 10 every 200 ms, and its release, which goes back to the page (release_back).
//   3. A vertical wheel's notch down and up by turns, which the horizontal flip view takes across (design §13.1, question 66), 300 ms
//      apart, between pages 500 and 501 (wheel_next, wheel_back): the input and the frame it asks for. The scene before the flip
//      view held Shift, which turns a wheel across on any container; both go along the same path of the container's wheel.
//   4. The app's write of the current key, to page 501 and back to 500 by turns (app_next, app_back): the write and the frames it
//      asks for. Its pages cost what the moves above make, so that what a page costs is the list's.
//   5. The right and the left arrows by turns, with the focus on the current page, between pages 500 and 501 (key_next, key_back):
//      the key, which moves the focus to the page it shows, and the frames it asks for.
internal static class FlipViewCost
{
    private const int Pages = 1_000;
    private const float Width = 400;
    private const int Swipes = 300;
    private const int Warm = 40;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("flipview");
        using var scene = new PageScene();
        report.Number("pages", Pages);

        scene.Go(500);
        Releases(report, scene);
        scene.Go(500);
        Back(report, scene);
        scene.Go(500);
        Wheels(report, scene);
        scene.Go(500);
        Apps(report, scene);
        scene.Go(500);
        Keys(report, scene);
        return 0;
    }

    // Fast swipes, left from 500 and right from 501 by turns; each settles on the next page.
    private static void Releases(Report report, PageScene scene)
    {
        var next = new Figures();
        var back = new Figures();
        for (int i = -Warm; i < Swipes; i++)
        {
            bool forward = (i & 1) == 0;
            float from = forward ? 500 * Width : 501 * Width;
            Figures? figures = i >= 0 ? (forward ? next : back) : null;
            scene.Swipe(forward ? -60 : 60, milliseconds: 10, steps: 6, figures);
            scene.Check(forward ? from + Width : from - Width);
        }

        next.Write(report, "release_next");
        back.Write(report, "release_back_next");
    }

    // Slow drags of 60 to the left from page 500, each going back to it.
    private static void Back(Report report, PageScene scene)
    {
        var back = new Figures();
        for (int i = -Warm; i < Swipes; i++)
        {
            scene.Swipe(-60, milliseconds: 200, steps: 6, i >= 0 ? back : null);
            scene.Check(500 * Width);
        }

        back.Write(report, "release_back");
    }

    // A notch down and up by turns, past the wheel's pause.
    private static void Wheels(Report report, PageScene scene)
    {
        var next = new Figures();
        var back = new Figures();
        for (int i = -Warm; i < Swipes; i++)
        {
            bool forward = (i & 1) == 0;
            scene.Wheel(forward ? 100 : -100, i >= 0 ? (forward ? next : back) : null);
            scene.Check(forward ? 501 * Width : 500 * Width);
        }

        next.Write(report, "wheel_next");
        back.Write(report, "wheel_back");
    }

    // The app's write of the current key, to page 501 and back by turns.
    private static void Apps(Report report, PageScene scene)
    {
        var next = new Figures();
        var back = new Figures();
        for (int i = -Warm; i < Swipes; i++)
        {
            bool forward = (i & 1) == 0;
            scene.App(forward ? 501 : 500, i >= 0 ? (forward ? next : back) : null);
            scene.Check(forward ? 501 * Width : 500 * Width);
        }

        next.Write(report, "app_next");
        back.Write(report, "app_back");
    }

    // The right and the left arrows by turns, with the focus on the current page.
    private static void Keys(Report report, PageScene scene)
    {
        scene.FocusCurrent();
        var next = new Figures();
        var back = new Figures();
        for (int i = -Warm; i < Swipes; i++)
        {
            bool forward = (i & 1) == 0;
            scene.Key(forward ? XylemUI.Key.Right : XylemUI.Key.Left, i >= 0 ? (forward ? next : back) : null);
            scene.Check(forward ? 501 * Width : 500 * Width);
        }

        next.Write(report, "key_next");
        back.Write(report, "key_back");
    }

    // The frames of a move: each frame's time and bytes, and the pages made; the frames a move took.
    private sealed class Figures
    {
        private readonly List<double> _frames = [];
        private readonly List<double> _quietFrames = [];
        private readonly List<double> _moves = [];
        private readonly List<double> _inputs = [];
        private long _inputBytes;
        private long _quietBytes;
        private long _quietMax;
        private long _madeBytes;
        private int _quiet;
        private int _withPages;
        private int _made;
        private int _count;

        // One frame: its time, its bytes, and the pages it made.
        public void Frame(double microseconds, long bytes, int made)
        {
            _frames.Add(microseconds);
            if (made == 0)
            {
                _quietFrames.Add(microseconds);
                _quiet++;
                _quietBytes += bytes;
                _quietMax = Math.Max(_quietMax, bytes);
            }
            else
            {
                _withPages++;
                _madeBytes += bytes;
                _made += made;
            }
        }

        // The input that starts a move (the release, or the wheel): its time and bytes.
        public void Input(double microseconds, long bytes)
        {
            _inputs.Add(microseconds);
            _inputBytes = Math.Max(_inputBytes, bytes);
        }

        // One move ends: the frames it took.
        public void End(int frames)
        {
            _moves.Add(frames);
            _count++;
        }

        public void Write(Report report, string name)
        {
            report.Number(name + "_moves", _count);
            report.Number(name + "_frames_per_move_p50", Median(_moves));
            report.Number(name + "_input_us_p50", Median(_inputs));
            report.Number(name + "_input_bytes_max", _inputBytes);
            report.Number(name + "_frame_us_p50", Median(_frames));
            report.Number(name + "_frame_us_max", _frames.Count == 0 ? 0 : _frames.Max());
            report.Number(name + "_quiet_frames", _quiet);
            report.Number(name + "_quiet_frame_us_p50", Median(_quietFrames));
            report.Number(name + "_quiet_bytes_per_frame", _quiet == 0 ? 0 : (double)_quietBytes / _quiet);
            report.Number(name + "_quiet_bytes_max", _quietMax);
            report.Number(name + "_page_frames", _withPages);
            report.Number(name + "_pages_per_page_frame", _withPages == 0 ? 0 : (double)_made / _withPages);
            report.Number(name + "_bytes_per_page_frame", _withPages == 0 ? 0 : (double)_madeBytes / _withPages);
        }

        private static double Median(List<double> values)
        {
            if (values.Count == 0)
            {
                return 0;
            }

            values.Sort();
            return values[values.Count / 2];
        }
    }

    // The window with the flip view, its input, and its clock.
    private sealed class PageScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<int> _current = Signal.Create(0);
        private readonly Dictionary<int, NodeHandle> _pages = [];
        private readonly ScrollState _scroll;
        private int _made;

        public PageScene()
        {
            int[] pages = [.. Enumerable.Range(0, Pages)];
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _frames.Input = _input;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English strings, which the flip view's buttons read for their names.
                    Element View() =>
                        FlipView(
                                Signal.Create<IReadOnlyList<int>>(pages),
                                static k => k,
                                _current,
                                MakePage,
                                new FlipViewOptions<int> { Button = static _ => Box().Width(24).Height(24) }
                            )
                            .Width(Width)
                            .Height(300);
                    _tree.AppendChild(root, Column(Localization.Provide(Signal.Create(CldrLocales.En), View)).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 320), 1);
            Settle();
            _scroll = _tree.ScrollStateOf(_tree.Nodes.GetRef(_pages[0]).Parent)
                ?? throw new InvalidOperationException("The flip view has no scroll state.");
        }

        // Shows a page.
        public void Go(int page)
        {
            _current.Set(page);
            Settle();
        }

        // Focuses the current page.
        public void FocusCurrent()
        {
            _ = _tree.MainWindow.Focus.Focus(_pages[_current.Peek()]);
            Settle();
        }

        // A key's down and up, with the frames it asks for.
        public void Key(Key key, Figures? figures)
        {
            _time.Advance(TimeSpan.FromMilliseconds(300));
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, _time.GetElapsedTime(0)));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, _time.GetElapsedTime(0)));
            figures?.Input(Stopwatch.GetElapsedTime(start).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
            Run(figures);
        }

        // A touch down at (200, 150), moved `steps` times by an even share of `distance` across, one every `milliseconds`, and released
        // with the last move; then every frame until none is asked for, each measured into the figures when they are given.
        public void Swipe(float distance, double milliseconds, int steps, Figures? figures)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            double now = _time.GetElapsedTime(0).TotalMilliseconds;
            float x = 200;
            Touch(PointerInputKind.Down, x, now);
            for (int i = 0; i < steps; i++)
            {
                now += milliseconds;
                x += distance / steps;
                Touch(PointerInputKind.Move, x, now);
            }

            _time.Advance(TimeSpan.FromMilliseconds(now) - _time.GetElapsedTime(0));
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            Touch(PointerInputKind.Up, x, now);
            figures?.Input(Stopwatch.GetElapsedTime(start).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
            Run(figures);
        }

        // A vertical wheel's notch at (200, 150), which the flip view takes across, with the frames it asks for.
        public void Wheel(float amount, Figures? figures)
        {
            _time.Advance(TimeSpan.FromMilliseconds(300));
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    200,
                    150,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    _time.GetElapsedTime(0),
                    PointerType.Mouse,
                    new Vector2(0, amount)
                )
            );
            figures?.Input(Stopwatch.GetElapsedTime(start).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
            Run(figures);
        }

        // The app's write of the current key, with the frames it asks for.
        public void App(int page, Figures? figures)
        {
            _time.Advance(TimeSpan.FromMilliseconds(300));
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _current.Set(page);
            figures?.Input(Stopwatch.GetElapsedTime(start).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
            Run(figures);
        }

        // The box is at the position, and its page is the current one.
        public void Check(float position)
        {
            if (_scroll.OffsetValue.X != position || _current.Peek() != (int)(position / Width))
            {
                throw new InvalidOperationException($"The box is at {_scroll.OffsetValue.X} on page {_current.Peek()}, not at {position}.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        // Runs the frames asked for, at most 200, each measured into the figures when they are given.
        private void Run(Figures? figures)
        {
            int frames = 0;
            for (; frames < 200 && _scheduler.Pending; frames++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
                int made = _made;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                _ = _scheduler.Run();
                double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                figures?.Frame(microseconds, bytes, _made - made);
            }

            figures?.End(frames);
        }

        private void Settle()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Drop();
            _frames.RunFrame();
            for (int i = 0; i < 200 && _scheduler.Run(); i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }
        }

        private void Touch(PointerInputKind kind, float x, double milliseconds)
        {
            bool down = kind is PointerInputKind.Down or PointerInputKind.Move;
            _input.Handle(
                new PointerInput(
                    kind,
                    (int)MathF.Round(x),
                    150,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    down ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true,
                    Pressure: down ? 0.5f : 0
                )
            );
        }

        private Element MakePage(IReadOnlySignal<int> page)
        {
            _made++;
            Element made = Box().Background(new Paint(Color.FromRgb(0x2B3245)));
            _pages[page.Get()] = made.Node;
            return made;
        }
    }

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public bool Pending => _callback is not null;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Drop() => _callback = null;

        // Runs the frame asked for, if any; whether there was one.
        public bool Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
            return callback is not null;
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
