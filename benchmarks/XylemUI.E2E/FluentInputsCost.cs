using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The draw stage of a form of Fluent fields (row B9's Fluent looks, design §13.1, "文字の入力の組", "テーマ"; PR #1488's review, O2):
// the look draws the outline's bottom edge and the line of the focus in a draw function on each field's frame row, which runs each
// time the window's display list is built. No window opens: a tree on a target that draws nothing and a clock that moves 16 ms a
// frame, 1,000 x 2,000 at scale 1, with text by DirectWrite and the caret's blink off, in the light Fluent theme.
//
// The form is a column of 30 fields, each a label over a control 300 wide: 20 text fields, 5 password fields, and 5 number boxes
// (rows 4 and 5 of every 6), all of the outline appearance; above it a box of 8 x 8.
// - fluent: Fluent.Field over Fluent.TextField, Fluent.PasswordField, and Fluent.NumberBox.
// - primitive: Primitive.Field over the Primitive parts, with no look; the same scene builds on the base before PR #1488.
//
// Each workload is timed in three stages over 31 samples after 200 unmeasured: the input, the layout pass, and the rest of the
// frame, where the display list is built and each draw function runs (the target draws nothing). Then the bytes of 1,000 more, each
// counted around its input and frame.
// - paint_: the box's background changes, which builds the window's list again and nothing else: the rest of the frame is the
//   list of the whole form. Checked on the window's list builds, one a sample.
// - focus_: the focus moves to the next text field, in turn over the 20; checked on the focused node.
// - line_ (fluent only): the frames after a focus_ move while the lines of the focus grow and shrink (durationNormal and
//   durationUltraFast, 13 frames of 16 ms), each the clock moved and the frame; checked to have an animation running.
// nodes, commands, and glyphs are the tree's nodes and the window's list after a paint_ frame.
internal static class FluentInputsCost
{
    private const int Rows = 30;
    private const int Samples = 31;
    private const int Warm = 200;
    private const int Frames = 1_000;
    private const int Width = 1_000;
    private const int Height = 2_000;
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(16);

    public static int Run(bool primitive)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report(primitive ? "fluent-inputs-primitive" : "fluent-inputs");
        using var scene = new InputsScene(primitive);
        scene.Write(report, "paint_", scene.Paint);
        report.Number("nodes", scene.Nodes);
        report.Number("commands", scene.Commands);
        report.Number("glyphs", scene.Glyphs);
        scene.Write(report, "focus_", scene.FocusNext, scene.RunAnimations);
        if (!primitive)
        {
            scene.WriteLine(report);
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class InputsScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly bool _primitive;
        private readonly List<NodeHandle> _texts = [];
        private Element _swatch;
        private bool _flip;
        private int _next;
        private int _builds;

        public InputsScene(bool primitive)
        {
            _primitive = primitive;
            _tree = new UiTree(new TextContext(_fonts));
            _tree.SetTextEditing(TextEditingSettings.Default with { CaretBlink = null });
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            var boxes = new Element[Rows];
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element Form()
                    {
                        _swatch = Box().Width(8).Height(8).Background(Color.FromRgb(0x000000));
                        var rows = new Element[Rows];
                        for (int i = 0; i < Rows; i++)
                        {
                            int at = i;
                            Element label = Elements.Text("Field " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            rows[i] = primitive
                                ? Primitive.Field(label, () => boxes[at] = PrimitiveControl(at).Width(300))
                                : FluentRow(label, () => boxes[at] = FluentControl(at).Width(300));
                        }

                        return Column(_swatch, Column(rows).Gap(8)).Padding(20);
                    }

                    Element made = Localization.Provide(Signal.Create(CldrLocales.En), () => FluentTheme.Current.Provide(theme, Form));
                    _tree.AppendChild(_root, made.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The fields take the focus once they are laid out.
            _input.SetActive(true);
            _frames.Resize(new Size(Width, Height), 1);
            _frames.RunFrame();

            for (int i = 0; i < Rows; i++)
            {
                if (i % 6 < 4)
                {
                    NodeHandle field = FirstFocusable(boxes[i].Node);
                    if (field.IsNone)
                    {
                        throw new InvalidOperationException($"Field {i} takes no focus.");
                    }

                    _texts.Add(field);
                }
            }
        }

        public int Nodes => Count(_root);

        public int Commands => _frames.List.CommandCount;

        public int Glyphs => _frames.List.GlyphCount;

        // The box's background changed: the window's list is built again, and nothing is laid out. Checked on the builds of the frame
        // before it.
        public void Paint()
        {
            CheckBuilds();
            _flip = !_flip;
            _ = _swatch.Background(_flip ? Color.FromRgb(0xFFFFFF) : Color.FromRgb(0x000000));
        }

        // The focus moved to the next text field.
        public void FocusNext()
        {
            NodeHandle field = _texts[_next];
            _next = (_next + 1) % _texts.Count;
            if (!_tree.MainWindow.Focus.Focus(field) || _tree.MainWindow.Focus.Focused != field)
            {
                throw new InvalidOperationException("The text field does not take the focus.");
            }
        }

        // The frames of the running animations, unmeasured, until none runs.
        public void RunAnimations()
        {
            while (_tree.MainWindow.Animations.Count > 0)
            {
                _time.Now += Step;
                _frames.RunFrame();
            }
        }

        // Times the input, the layout pass, and the frame after it over the samples; then the bytes of 1,000 frames, each counted
        // around its input and frame. What settles runs before each input, untimed and uncounted: the frames of the lines of the
        // focus after a move, so that every move starts from the same state.
        public void Write(Report report, string prefix, Action input, Action? settle = null)
        {
            for (int i = 0; i < Warm; i++)
            {
                settle?.Invoke();
                Frame(input);
            }

            var change = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                settle?.Invoke();
                long start = Stopwatch.GetTimestamp();
                input();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                change[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
            }

            report.Number(prefix + "input_us_p50", Median(change));
            report.Number(prefix + "input_us_max", change.Max());
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            int builds = 0;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                settle?.Invoke();
                int built = _frames.MainBuilds;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame(input);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                builds += _frames.MainBuilds - built;
            }

            report.Number(prefix + "bytes", bytes);
            report.Number(prefix + "builds", builds);
            _builds = _frames.MainBuilds;
        }

        // The frames of the lines of the focus after a move, each the clock moved by 16 ms and the frame, in the same three stages.
        public void WriteLine(Report report)
        {
            var change = new List<double>();
            var layout = new List<double>();
            var draw = new List<double>();
            for (int i = 0; i < Warm / 10; i++)
            {
                FocusNext();
                _frames.RunFrame();
                RunAnimations();
            }

            for (int i = 0; i < Samples; i++)
            {
                FocusNext();
                _frames.RunFrame();
                while (_tree.MainWindow.Animations.Count > 0)
                {
                    long start = Stopwatch.GetTimestamp();
                    _time.Now += Step;
                    long changed = Stopwatch.GetTimestamp();
                    LayoutEngine.RunLayoutPass(_tree);
                    long laidOut = Stopwatch.GetTimestamp();
                    _frames.RunFrame();
                    long drawn = Stopwatch.GetTimestamp();
                    change.Add(Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds);
                    layout.Add(Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds);
                    draw.Add(Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds);
                }
            }

            if (draw.Count == 0)
            {
                throw new InvalidOperationException("No line of the focus ran.");
            }

            report.Number("line_frames_per_move", draw.Count / (double)Samples);
            report.Number("line_layout_us_p50", Median([.. layout]));
            report.Number("line_layout_us_max", layout.Max());
            report.Number("line_frame_us_p50", Median([.. draw]));
            report.Number("line_frame_us_max", draw.Max());
            int builds = _frames.MainBuilds;
            int frames = 0;
            long bytes = 0;
            for (int i = 0; i < Frames / 10; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                FocusNext();
                _frames.RunFrame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                while (_tree.MainWindow.Animations.Count > 0)
                {
                    before = GC.GetAllocatedBytesForCurrentThread();
                    _time.Now += Step;
                    _frames.RunFrame();
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    frames++;
                }
            }

            report.Number("line_bytes", bytes);
            report.Number("line_frames", frames);
            report.Number("line_builds", _frames.MainBuilds - builds);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A row of the Fluent form. The base before PR #1488 has no Fluent field: its copy of this scene replaces the body of this
        // method and of FluentControl with a throw, and runs the primitive form alone.
        private static Element FluentRow(Element label, Func<Element> control) => Fluent.Field(label, control);

        private static Element FluentControl(int row) =>
            (row % 6) switch
            {
                4 => Fluent.PasswordField(Signal.Create("secret")),
                5 => Fluent.NumberBox(Signal.Create<double?>(row)),
                _ => Fluent.TextField(Signal.Create("Text " + row.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            };

        private static Element PrimitiveControl(int row) =>
            (row % 6) switch
            {
                4 => Primitive.PasswordField(Signal.Create("secret")),
                5 => Primitive.NumberBox(Signal.Create<double?>(row)),
                _ => Primitive.TextField(Signal.Create("Text " + row.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            };

        // The frame before built the window's list once, if it ran one (the first call has none before it).
        private void CheckBuilds()
        {
            if (_builds != 0 && _frames.MainBuilds != _builds + 1)
            {
                throw new InvalidOperationException($"The paint frame built the window's list {_frames.MainBuilds - _builds} times.");
            }

            _builds = _frames.MainBuilds;
        }

        private void Frame(Action input)
        {
            input();
            _frames.RunFrame();
        }

        private int Count(NodeHandle node)
        {
            int count = 1;
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                count += Count(child);
            }

            return count;
        }

        // The first node under a node, depth first, that takes the focus.
        private NodeHandle FirstFocusable(NodeHandle node)
        {
            if (_tree.MainWindow.Focus.CanFocus(node))
            {
                return node;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (FirstFocusable(child) is { IsNone: false } found)
                {
                    return found;
                }
            }

            return default;
        }
    }

    // A clock that moves only when the scene moves it.
    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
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
