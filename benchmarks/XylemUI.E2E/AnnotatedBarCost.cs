using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the annotated scroll bar (row B10, design §13.1, "The shape of the annotated scroll bar", "Measures" 1 to 4), with no
// window: in a window of 400 x 600, a scroll view of 340 x 600 over a column of 1,000 boxes 16 high, and beside it, in one cell 60
// wide, an annotated bar with 50 labels, 10,000 marks of two kinds, a ghost, and a detail label, and a plain bar with the same track
// and thumb, both always shown and placed over each other; one of them is hidden from the layout at a time. The pieces are boxes
// with backgrounds, as the Primitives bar has no look of its own. Measured:
// The marks are in runs of 100 of a kind (160 px of content, 6 px of track), so that the runs join and the node draws one rectangle
// a run; their count is reported (marks_drawn).
// 1. 1,000 frames of a wheel of 50 px over the content, down and back up, with the annotated bar shown: the layout runs of a node
//    and the bytes of the input and of the frame.
// 2. 1,000 frames of the mouse moved 3 px along the annotated track, the detail label open: the bytes, the labels made, the popups.
// 3. The time to join 10,000 marks again: a new list of marks written to their signal, which runs the effect that asks the looks
//    and joins them, 201 times.
// 4. The frame stage (the draw stage: the display lists built) of frames that scroll the content 7 px each, with four sides shown
//    by turns every 60 frames, so that they alternate in one process: the annotated bar, the plain bar, the annotated bar with no
//    marks, and with no labels (which tell what the difference is made of). The two frames after a change, which lay out, are left
//    out.
// `annotated-bar fluent` (the seventh PR, design §13.1, "Theme.Fluent's look of the annotated scroll bar") makes both bars with the
// Fluent options, dark, under the theme: the annotated bar with Fluent.AnnotatedScrollBarOptions (the marks Danger in column 0 and
// Success in column 1, a label a letter of body1 text, and the detail a box in Fluent's tooltip), and the plain bar with
// Fluent.ScrollBarOptions, both with arrows; the same measures, so that 4 shows what the Fluent annotated bar adds to the Fluent bar.
internal static class AnnotatedBarCost
{
    private const int Frames = 1_000;
    private const int Marks = 10_000;
    private const int Labels = 50;
    private const float Width = 400;
    private const float Height = 600;

    public static int Run(bool fluent)
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report(fluent ? "annotated-bar-fluent" : "annotated-bar");
        using var scene = new AnnotatedBarScene(fluent);
        scene.Write(report);
        return 0;
    }

    private static double Median(List<double> values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class AnnotatedBarScene : IDisposable
    {
        private static readonly Color Track = Color.FromRgb(0x2C2C2C);
        private static readonly Color Thumb = Color.FromRgb(0x8B8B8B);
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll = new();
        private readonly Signal<IReadOnlyList<ScrollMark>> _marks;
        private readonly ScrollMark[][] _markLists = new ScrollMark[2][];
        private readonly ScrollLabel[] _labelList;
        private readonly Signal<IReadOnlyList<ScrollLabel>> _labels;
        private readonly NodeHandle _annotated;
        private readonly NodeHandle _plain;
        private readonly bool _fluent;
        private int _layouts;
        private int _made;

        public AnnotatedBarScene(bool fluent)
        {
            _fluent = fluent;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _input.SetActive(true);
            _frames.Resize(new Size(Width, Height), 1);

            // Two lists of marks of two kinds, the second 2 px of content later, so that each write joins them again.
            for (int list = 0; list < 2; list++)
            {
                _markLists[list] =
                [
                    .. Enumerable.Range(0, Marks).Select(i => new ScrollMark((i * 1.6) + (list * 2), (i * 1.6) + (list * 2) + 0.8, (i / 100) % 2)),
                ];
            }

            _marks = Signal.Create<IReadOnlyList<ScrollMark>>(_markLists[0]);
            _labelList =
            [
                .. Enumerable.Range(0, Labels).Select(i => new ScrollLabel(i * 320.0, fluent ? ((char)('A' + (i % 26))).ToString() : string.Empty)),
            ];
            _labels = Signal.Create<IReadOnlyList<ScrollLabel>>(_labelList);
            var bar = new ScrollBarOptions
            {
                Visibility = ScrollBarVisibility.Always,
                Track = static _ => Box().Background(new Paint(Track)),
                Thumb = static _ => Box().Background(new Paint(Thumb)),
            };
            Element Detail(IReadOnlySignal<double> at)
            {
                _made++;
                return Box().Width(60).Height(20).Background(new Paint(Thumb));
            }

            AnnotatedScrollBarOptions options = fluent
                ? Fluent.AnnotatedScrollBarOptions(
                    marks: [new FluentScrollMark(ScrollMarkColor.Danger, 0), new FluentScrollMark(ScrollMarkColor.Success, 1)],
                    detail: Detail
                ) with
                {
                    Marks = _marks,
                    Labels = _labels,
                }
                : new AnnotatedScrollBarOptions
                {
                    Bar = bar,
                    Marks = _marks,
                    Mark = static kind => new ScrollMarkLook(kind == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66), kind * 6, 6, 2),
                    Labels = _labels,
                    Label = static _ => Box().Width(30).Height(12).Background(new Paint(Thumb)),
                    Ghost = static _ => Box().Background(new Paint(Track)),
                    Detail = Detail,
                };
            ScrollBarOptions plainBar = fluent ? Fluent.ScrollBarOptions(ScrollBarVisibility.Always) : bar;
            Element annotated = default;
            Element plain = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element Body()
                    {
                        var boxes = new Element[1_000];
                        for (int i = 0; i < boxes.Length; i++)
                        {
                            boxes[i] = Box().Height(16).Background(new Paint((i & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
                        }

                        Element content = Column(boxes).Width(340);

                        Element view = ScrollView(content, _scroll).Width(340).Height(Height);
                        annotated = AnnotatedScrollBar(_scroll, SemanticsOrientation.Vertical, options);
                        plain = ScrollBar(_scroll, SemanticsOrientation.Vertical, plainBar);
                        Element cell = Box().Width(60).Height(Height);
                        _tree.AppendChild(cell.Node, Over(annotated).Node);
                        _tree.AppendChild(cell.Node, Over(plain).Node);
                        return Row(view, cell);
                    }

                    // The English strings, which the bars read for their names; the Fluent theme, dark, for the Fluent bars.
                    Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null));
                    Element Themed() => fluent ? FluentTheme.Current.Provide(theme, Body) : Body();
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Themed).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            (_annotated, _plain) = (annotated.Node, plain.Node);
            Show(annotated: true);
            Frame();
            Frame();
            _tree.LayoutRunHook = _ => _layouts++;
        }

        public void Write(Report report)
        {
            report.Number("marks", Marks);
            report.Number("labels", Labels);
            report.Number("marks_drawn", MarksDrawn());
            Show(annotated: false);
            Frame();
            Wheels(report, "plain_wheel");
            Show(annotated: true);
            Frame();
            Wheels(report, "wheel");
            DetailMoves(report);
            Rejoins(report);
            DrawStage(report);
        }

        public void Dispose()
        {
            _tree.LayoutRunHook = null;
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A bar over the cell's whole height, at its right.
        private static Element Over(Element bar)
        {
            LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
            LayoutStyle style = bar.Tree!.Nodes.GetRef(bar.Node).Layout.Style;
            bar.Tree.SetStyle(
                bar.Node,
                style with
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(LengthPercentageAuto.Auto, zero, zero, zero),
                }
            );
            return bar;
        }

        // The rectangles the marks' node draws: the track's next sibling in the annotated bar's area, in the bar's middle (after the
        // upper arrow's cell, with the Fluent arrows).
        private int MarksDrawn()
        {
            NodeHandle middle = _tree.Nodes.GetRef(_annotated).FirstChild;
            if (_fluent)
            {
                middle = _tree.Nodes.GetRef(middle).NextSibling;
            }

            NodeHandle area = _tree.Nodes.GetRef(_tree.Nodes.GetRef(middle).FirstChild).NextSibling;
            NodeHandle marks = _tree.Nodes.GetRef(_tree.Nodes.GetRef(area).FirstChild).NextSibling;
            var list = new DisplayList();
            Rect box = _tree.Nodes.GetRef(marks).Layout.Rect;
            _tree.Nodes.GetRef(marks).Visual!.Draw!(new DrawingContext(list, marks), new Rect(0, 0, box.Width, box.Height));
            int count = 0;
            DisplayListReader reader = list.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                if (tag == CommandTag.FillRect)
                {
                    _ = reader.ReadFillRect();
                    count++;
                }
            }

            return count;
        }

        // Measures 1: wheels over the content, warmed up first.
        private void Wheels(Report report, string name)
        {
            for (int i = 0; i < 200; i++)
            {
                _ = Wheel(i, out _);
            }

            EndBackgroundCollection();
            _layouts = 0;
            long bytes = 0;
            long input = 0;
            int allocating = 0;
            int first = -1;
            for (int i = 0; i < Frames; i++)
            {
                long frame = Wheel(i, out long inputBytes);
                bytes += frame;
                input += inputBytes;
                if (frame > 0)
                {
                    allocating++;
                    first = first < 0 ? i : first;
                }
            }

            report.Number(name + "_layout_runs", _layouts);
            report.Number(name + "_bytes_per_frame", (double)bytes / Frames);
            report.Number(name + "_input_bytes", input);
            report.Number(name + "_frames_allocating", allocating);
            report.Number(name + "_first_allocating_frame", first);
        }

        // Ends a background collection the setup's garbage started, untimed, before a window that counts bytes: the end of its mark
        // empties the thread's allocation context and counts the unused rest as allocated, up to about 8 KB in one frame that
        // allocated nothing (Issue #332, `.cursor/rules/bench.mdc`). Without it, the first window counted 3,120 to 7,424 bytes in one
        // frame in up to 6 runs of 8, at a different node each time; with concurrent GC off, in none of 8.
        private static void EndBackgroundCollection()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        // A wheel over the content and its frame: the bytes of both, and of the input alone.
        private long Wheel(int i, out long input)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            Pointer(PointerInputKind.Wheel, 100, 300, new Vector2(0, (i & 1) == 0 ? 50 : -50));
            input = GC.GetAllocatedBytesForCurrentThread() - b0;
            _frames.RunFrame();
            return GC.GetAllocatedBytesForCurrentThread() - b0;
        }

        // Measures 2: the mouse along the annotated track (x 394), 3 px a frame down and back up, warmed up first.
        private void DetailMoves(Report report)
        {
            for (int i = 0; i < 200; i++)
            {
                _ = Move(i);
            }

            EndBackgroundCollection();
            int made = _made;
            _layouts = 0;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                bytes += Move(i);
            }

            report.Number("detail_bytes_per_frame", (double)bytes / Frames);
            report.Number("detail_labels_made", _made - made);
            report.Number("detail_popups", _tree.MainWindow.Popups.Count);
            report.Number("detail_layout_runs", _layouts);
            Pointer(PointerInputKind.Move, 100, 300, default);
            Frame();
        }

        private long Move(int i)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int t = i % 360;
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            Pointer(PointerInputKind.Move, 394, 30 + ((t < 180 ? t : 360 - t) * 3), default);
            _frames.RunFrame();
            return GC.GetAllocatedBytesForCurrentThread() - b0;
        }

        // Measures 3: each write of a list of marks joins them again in the effect; the first 20 warm up.
        private void Rejoins(Report report)
        {
            var times = new List<double>();
            for (int i = 0; i < 221; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                _marks.Set(_markLists[(i + 1) & 1]);
                long t1 = Stopwatch.GetTimestamp();
                if (i >= 20)
                {
                    times.Add(Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds);
                }
            }

            Frame();
            report.Number("rejoin_us_p50", Median(times));
            report.Number("rejoin_us_max", times.Max());
        }

        // Measures 4: the frame stage with each bar, in blocks of 60 frames, after a layout stage of its own.
        private void DrawStage(Report report)
        {
            // Four sides in turn: the annotated bar, the plain bar, the annotated bar with no marks, and with no labels.
            string[] names = ["annotated", "plain", "annotated_no_marks", "annotated_no_labels"];
            var times = names.Select(static _ => new List<double>()).ToArray();
            for (int i = 0; i < 4_800; i++)
            {
                int side = (i / 60) % 4;
                if (i % 60 == 0)
                {
                    Show(annotated: side != 1);
                    _marks.Set(side == 2 ? [] : _markLists[0]);
                    _labels.Set(side == 3 ? [] : _labelList);
                }

                _time.Advance(TimeSpan.FromMilliseconds(16));
                int t = i % 160;
                _ = _scroll.SetOffset(new Vector2(0, (t < 80 ? t : 160 - t) * 7));
                _ = _tree.Materialize(0);
                LayoutEngine.RunLayoutPass(_tree);
                _tree.TellWatchersAfterLayout();
                _tree.PublishLayoutValues();
                long t0 = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                double us = Stopwatch.GetElapsedTime(t0).TotalMicroseconds;
                if (i >= 480 && i % 60 >= 2)
                {
                    times[side].Add(us);
                }
            }

            for (int side = 0; side < names.Length; side++)
            {
                report.Series("draw_us_" + names[side], times[side]);
            }
        }

        private void Show(bool annotated)
        {
            foreach ((NodeHandle node, bool shown) in new[] { (_annotated, annotated), (_plain, !annotated) })
            {
                LayoutStyle style = _tree.Nodes.GetRef(node).Layout.Style;
                _tree.SetStyle(node, style with { Hidden = !shown });
            }
        }

        private void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }

        private void Pointer(PointerInputKind kind, int x, int y, Vector2 delta) =>
            _input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    Delta: delta
                )
            );
    }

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
