using System.Diagnostics;
using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a snapping box of pages (row B4's third implementation PR, design §13.1, "The list and data group", "What the
// implementation PRs measure", 9, and §3.4.1, "スナップ"), with no window and no GPU: a horizontal VirtualFor of 1,000 pages, each as
// wide as the box (FixedExtent 400), in a box of 400 x 300 that snaps with no interval, in a window of 420 x 320. A page is a box with
// a background. The clock is the scene's own and moves 16 ms a frame. Row B4's FlipView (its tenth implementation PR) builds on this
// box and measures the scene again.
//
//   1. A touch's fast swipe of 60 logical pixels in 60 ms, to the left from page 500 and to the right from page 501, by turns
//      (release_next, release_back_next): each release flings, and its spring moves to the next page. The release's input is timed
//      with its bytes, and so is every frame from the release's to the spring's last, with the pages it made.
//   2. A slow drag of 60 to the left from page 500, 10 every 200 ms, and its release, which goes back to the page (release_back).
//   3. A wheel's notch down and up by turns with Shift held, which turns it across, 300 ms apart, between pages 500 and 501
//      (wheel_next, wheel_back): the input and the frame it asks for.
//   4. For comparison, the app's ScrollTo, which does not snap, to page 501 and back to 500 by turns (app_next, app_back): the
//      write and the frames it asks for. Its pages cost what the moves above make, so that what a page costs is the list's.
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

    // The app's ScrollTo to page 501 and back by turns, which does not snap.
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

    // The window with the box of pages, its input, and its clock.
    private sealed class PageScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll = new();
        private int _made;

        public PageScene()
        {
            int[] pages = [.. Enumerable.Range(0, Pages)];
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _frames.Input = _input;
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = Box()
                        .Width(Width)
                        .Height(300)
                        .Overflow(Overflow.Scroll, Overflow.Visible)
                        .ScrollState(_scroll)
                        .VirtualFor(
                            Signal.Create<IReadOnlyList<int>>(pages),
                            static k => k,
                            MakePage,
                            options: new VirtualOptions { FixedExtent = Width }
                        )
                        .ScrollSnap();
                    _tree.AppendChild(root, Column(box).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 320), 1);
            Settle();
        }

        // Puts the box on a page.
        public void Go(int page)
        {
            _scroll.ScrollTo(new Vector2(page * Width, 0));
            Settle();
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

        // A wheel's notch at (200, 150) with Shift held, which turns it across, with the frames it asks for.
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
                    KeyModifiers.Shift,
                    0,
                    _time.GetElapsedTime(0),
                    PointerType.Mouse,
                    new Vector2(0, amount)
                )
            );
            figures?.Input(Stopwatch.GetElapsedTime(start).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
            Run(figures);
        }

        // The app's ScrollTo to a page, with the frames it asks for.
        public void App(int page, Figures? figures)
        {
            _time.Advance(TimeSpan.FromMilliseconds(300));
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _scroll.ScrollTo(new Vector2(page * Width, 0));
            figures?.Input(Stopwatch.GetElapsedTime(start).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
            Run(figures);
        }

        // The box is at the position.
        public void Check(float position)
        {
            if (_scroll.OffsetValue.X != position)
            {
                throw new InvalidOperationException($"The box is at {_scroll.OffsetValue.X}, not {position}.");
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
            return Box().Width(Width).Height(300).Background(new Paint(Color.FromRgb(0x2B3245)));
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

        public void Present() { }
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
