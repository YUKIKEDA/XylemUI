using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of dragging a scroll bar's thumb over a virtualized list (row B10, design §13.1, "The scroll group", "Measures" 4): a
// box of 400 x 600 that scrolls over 10,000 rows 20 high made with VirtualFor, with the Fluent bar that always shows (expanded, with
// the track and the arrows), dark, in a window of 400 x 600 with text and no GPU. The mouse presses the thumb once and moves 3 px a
// frame down the track and back up over and over, so that the list makes rows and drops them as it scrolls. A frame is timed in
// three stages: the input (the move, which writes the position and the thumb's transform), the materialization with its layout
// passes (the rows of the new range), and the rest of the frame (the draw stage); with the median and the largest of each over the
// samples. Then over 1,000 such frames: the bytes each stage allocates (the bar's work is the input and the draw stage, whose
// threshold is 0; the materialization makes the rows of the new range, as without a bar), the frames that laid out a node of the
// bar, the frames where the thumb's length changed, the frames that laid out a node of the bar while the thumb's length stayed (the
// threshold is 0), and the frames whose position changed. Last, as a control, the same 1,000 positions set by the app with no
// pointer: the bytes of their materialization.
internal static class ScrollBarCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Rows = 10_000;
    private const float Width = 400;
    private const float Height = 600;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("scrollbar");
        using var scene = new ScrollBarScene();
        scene.Write(report);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class ScrollBarScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly HashSet<NodeHandle> _bar = [];
        private readonly ScrollState _scroll;
        private readonly NodeHandle _thumb;
        private readonly float[] _offsets = new float[Frames];
        private int _step;
        private int _made;
        private int _replayed = -1;
        private bool _barLaidOut;

        public ScrollBarScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _input.SetActive(true);

            // The window's size first, as a window lays its root out before the app's function mounts.
            _frames.Resize(new Size(Width, Height), 1);
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Rows)]);
            var state = new VirtualListState();
            Element box = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null));

                    // A row's key is its item, so the item of a row never changes and one read is the row's color (XYLEM110).
#pragma warning disable XYLEM110
                    Element Row(IReadOnlySignal<int> item)
                    {
                        _made++;
                        return Box().Height(20).Background(new Paint((item.Get() & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
                    }
#pragma warning restore XYLEM110

                    Element Body() =>
                        box = Box()
                            .Width(Width)
                            .Height(Height)
                            .Overflow(Overflow.Visible, Overflow.Scroll)
                            .VirtualFor(items, static i => i, Row, state)
                            .ScrollBars(Fluent.ScrollBarOptions(ScrollBarVisibility.Always));
                    Element Themed() => FluentTheme.Current.Provide(theme, Body);
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Themed).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _scroll = state.Scroll;

            // The bar is the container's last child: its root, the arrows and the area between them, and in the area the track and
            // the thumb.
            NodeHandle bar = _tree.Nodes.GetRef(box.Node).LastChild;
            Collect(bar);
            NodeHandle area = _tree.Nodes.GetRef(_tree.Nodes.GetRef(bar).FirstChild).NextSibling;
            _thumb = _tree.Nodes.GetRef(area).LastChild;
            Frame();
            _tree.LayoutRunHook = node => _barLaidOut |= _bar.Contains(node);
        }

        // Times the stages over the samples, then counts the bytes and the layouts of 1,000 frames.
        public void Write(Report report)
        {
            Pointer(PointerInputKind.Down, PointerButton.Left, PointerButtons.Left);
            Frame();
            for (int i = 0; i < 400; i++)
            {
                _ = Step(out _, out _, out _);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                _ = Step(out input[i], out layout[i], out draw[i]);
            }

            report.Number("rows", Rows);
            report.Number("drag_input_us_p50", Median(input));
            report.Number("drag_input_us_max", input.Max());
            report.Number("drag_layout_us_p50", Median(layout));
            report.Number("drag_layout_us_max", layout.Max());
            report.Number("drag_frame_us_p50", Median(draw));
            report.Number("drag_frame_us_max", draw.Max());

            int barLayouts = 0;
            int lengthChanges = 0;
            int barLayoutsAtSameLength = 0;
            int moves = 0;
            int made = _made;
            var bytes = default(StageBytes);
            for (int i = 0; i < Frames; i++)
            {
                float length = ThumbLength();
                float offset = _scroll.OffsetValue.Y;
                _barLaidOut = false;
                StageBytes step = Step(out _, out _, out _);
                bytes = new StageBytes(bytes.Input + step.Input, bytes.Layout + step.Layout, bytes.Frame + step.Frame);
                bool changed = ThumbLength() != length;
                barLayouts += _barLaidOut ? 1 : 0;
                lengthChanges += changed ? 1 : 0;
                barLayoutsAtSameLength += _barLaidOut && !changed ? 1 : 0;
                moves += _scroll.OffsetValue.Y != offset ? 1 : 0;
                _offsets[i] = _scroll.OffsetValue.Y;
            }

            report.Number("drag_input_bytes_per_frame", (double)bytes.Input / Frames);
            report.Number("drag_layout_bytes_per_frame", (double)bytes.Layout / Frames);
            report.Number("drag_frame_bytes_per_frame", (double)bytes.Frame / Frames);
            report.Number("drag_frames_bar_laid_out", barLayouts);
            report.Number("drag_frames_thumb_length_changed", lengthChanges);
            report.Number("drag_frames_bar_laid_out_same_length", barLayoutsAtSameLength);
            report.Number("drag_frames_moved", moves);
            report.Number("drag_rows_made", _made - made);
            Pointer(PointerInputKind.Up, PointerButton.Left, PointerButtons.None);

            // The control: the same positions set by the app, with no pointer, so that the materialization's bytes are the list's.
            var replayed = default(StageBytes);
            made = _made;
            for (_replayed = 0; _replayed < Frames; _replayed++)
            {
                StageBytes step = Step(out _, out _, out _);
                replayed = new StageBytes(replayed.Input + step.Input, replayed.Layout + step.Layout, replayed.Frame + step.Frame);
            }

            report.Number("set_layout_bytes_per_frame", (double)replayed.Layout / Frames);
            report.Number("set_rows_made", _made - made);
        }

        public void Dispose()
        {
            _tree.LayoutRunHook = null;
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Collect(NodeHandle node)
        {
            _ = _bar.Add(node);
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                Collect(child);
            }
        }

        // The thumb's length is its drawn size, not its layout box (design §5.0, "描く大きさ").
        private float ThumbLength() => _tree.DrawnRectOf(_thumb).Height;

        // One frame of the drag: a move of 3 px down the track and back up, over 540 px from 15 px into the thumb at the top (the
        // arrow is 12 long); the materialization with its layout passes, as RunFrame runs them; and the frame.
        private StageBytes Step(out double input, out double layout, out double draw)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int t = _step++ % 360;
            int y = 27 + ((t < 180 ? t : 360 - t) * 3);
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            if (_replayed >= 0)
            {
                _ = _scroll.SetOffset(new System.Numerics.Vector2(0, _offsets[_replayed]));
            }
            else
            {
                Pointer(PointerInputKind.Move, PointerButton.None, PointerButtons.Left, y);
            }

            long t1 = Stopwatch.GetTimestamp();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            _ = _tree.Materialize(0);
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            _tree.TellWatchersAfterLayout();
            _tree.PublishLayoutValues();
            long t2 = Stopwatch.GetTimestamp();
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long t3 = Stopwatch.GetTimestamp();
            long b3 = GC.GetAllocatedBytesForCurrentThread();
            input = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
            layout = Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds;
            draw = Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds;
            return new StageBytes(b1 - b0, b2 - b1, b3 - b2);
        }

        private void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }

        // The mouse at the bar's middle (x 394), at y, 27 by default: 15 px into the thumb at the top.
        private void Pointer(PointerInputKind kind, PointerButton button, PointerButtons buttons, int y = 27) =>
            _input.Handle(
                new PointerInput(
                    kind,
                    394,
                    y,
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Down ? 1 : 0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
    }

    // The bytes each stage of a frame allocated: the input, the materialization with its layout passes, and the rest of the frame.
    private readonly record struct StageBytes(long Input, long Layout, long Frame);

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
