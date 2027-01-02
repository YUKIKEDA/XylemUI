using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a segmented date and time field (row B12, design §13.1, "The date and time group", "区切られた欄"): a field of
// 2026-06-15 13:05 at the top left over the todo sample with 200 items, in the "en" locale (M/d/y, h:mm a), in a window of 800 x 600
// with text and no GPU, its month focused. Each step is timed in three stages, as the date picker's scene does: the key or the
// typed text (the part's handler), the layout pass, and the rest of the frame, with the bytes each stage allocates. The steps:
// Up and Down on the month (it steps and wraps), Right and Left (the focus moves between segments), a digit typed into the month
// (3 or 5 in turn, either of which fills it and moves on to the day; Left, not timed, goes back), and Enter after an Up (the field
// is read and the value written, April or June in turn, and the segments show it again).
internal static class DateTimeFieldCost
{
    private const int Samples = 101;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("datetimefield");
        report.Number("todo_items", 200);
        using var scene = new FieldScene();
        var up = new Stages(Samples);
        var down = new Stages(Samples);
        var right = new Stages(Samples);
        var left = new Stages(Samples);
        var digit = new Stages(Samples);
        var enter = new Stages(Samples);
        for (int i = -10; i < Samples; i++)
        {
            Stage u = scene.Key(XylemUI.Key.Up);
            Stage d = scene.Key(XylemUI.Key.Down);
            Stage r = scene.Key(XylemUI.Key.Right);
            Stage l = scene.Key(XylemUI.Key.Left);
            Stage t = scene.Type(i % 2 == 0 ? "3" : "5");
            _ = scene.Key(XylemUI.Key.Left);
            _ = scene.Key(XylemUI.Key.Up);
            Stage e = scene.Key(XylemUI.Key.Enter);
            if (i >= 0)
            {
                up.Add(i, u);
                down.Add(i, d);
                right.Add(i, r);
                left.Add(i, l);
                digit.Add(i, t);
                enter.Add(i, e);
            }
        }

        up.Write(report, "up_");
        down.Write(report, "down_");
        right.Write(report, "right_");
        left.Write(report, "left_");
        digit.Write(report, "digit_");
        enter.Write(report, "enter_");
        report.Number("field_nodes", scene.FieldNodes);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // One step: the microseconds and the bytes of the key, the layout pass, and the rest of the frame.
    private readonly record struct Stage(double KeyUs, double LayoutUs, double DrawUs, long KeyBytes, long LayoutBytes, long DrawBytes);

    // The samples of one step: the medians of the times, the greatest frame, and the bytes of the last sample.
    private sealed class Stages(int samples)
    {
        private readonly double[] _key = new double[samples];
        private readonly double[] _layout = new double[samples];
        private readonly double[] _draw = new double[samples];
        private readonly double[] _whole = new double[samples];
        private long _keyBytes;
        private long _layoutBytes;
        private long _drawBytes;

        public void Add(int i, Stage stage)
        {
            (_key[i], _layout[i], _draw[i]) = (stage.KeyUs, stage.LayoutUs, stage.DrawUs);
            _whole[i] = stage.KeyUs + stage.LayoutUs + stage.DrawUs;
            (_keyBytes, _layoutBytes, _drawBytes) = (
                Math.Max(_keyBytes, stage.KeyBytes),
                Math.Max(_layoutBytes, stage.LayoutBytes),
                Math.Max(_drawBytes, stage.DrawBytes)
            );
        }

        public void Write(Report report, string prefix)
        {
            report.Number(prefix + "key_us_p50", Median(_key));
            report.Number(prefix + "layout_us_p50", Median(_layout));
            report.Number(prefix + "draw_stage_us_p50", Median(_draw));
            report.Number(prefix + "frame_us_p50", Median(_whole));
            report.Number(prefix + "frame_us_max", _whole.Max());
            report.Number(prefix + "key_bytes_max", _keyBytes);
            report.Number(prefix + "layout_bytes_max", _layoutBytes);
            report.Number(prefix + "draw_stage_bytes_max", _drawBytes);
        }
    }

    // The field over the todo sample, its month focused.
    private sealed class FieldScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _field;

        public FieldScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var model = new TodoModel();
            Element field = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < 200; i++)
                    {
                        _ = model.Add($"Item {i + 1}");
                    }

                    Element Window()
                    {
                        field = DateTimeField(Signal.Create<DateTime?>(new DateTime(2026, 6, 15, 13, 5, 0)));
                        return Column(field, TodoApp.Todo(model));
                    }

                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _field = field.Node;
            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
            _frames.RunFrame();
            FieldNodes = Count(_field);
        }

        // The nodes of the field: its row, its segments and their texts, and the text between them.
        public int FieldNodes { get; }

        public Stage Key(Key key) =>
            Time(() => _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero)));

        public Stage Type(string text) => Time(() => _input.Handle(new TextInput(text, TimeSpan.Zero)));

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private Stage Time(Func<bool> send)
        {
            NodeHandle before = _tree.MainWindow.Focus.Focused;
            long bytes0 = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _ = send();
            long keyed = Stopwatch.GetTimestamp();
            long bytes1 = GC.GetAllocatedBytesForCurrentThread();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            long bytes2 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long bytes3 = GC.GetAllocatedBytesForCurrentThread();
            if (before.IsNone || !Within(_tree.MainWindow.Focus.Focused, _field))
            {
                throw new InvalidOperationException("The focus is not in the field.");
            }

            return new Stage(
                Stopwatch.GetElapsedTime(start, keyed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(keyed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds,
                bytes1 - bytes0,
                bytes2 - bytes1,
                bytes3 - bytes2
            );
        }

        private bool Within(NodeHandle node, NodeHandle ancestor)
        {
            for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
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
