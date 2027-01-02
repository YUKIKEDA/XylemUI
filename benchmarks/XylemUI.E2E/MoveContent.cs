using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.E2E;

// A panel goes from one part of a Show to the other and back (row RP1, design §2.7, "移せる中身"): as a MovableContent that moves, and
// made again as an app without one does it. No window and no GPU: the change, then the frame up to its display list. Each row of the
// panel is 10 nodes, one of them a text and one with a computed value and an effect. The other part is as wide as the first, or
// narrower, which lays out the whole panel again. The redraw rows are the same tree drawn again with nothing laid out.
internal static class MoveContent
{
    private const int Warmup = 40;
    private const int Pairs = 100;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("move-content");
        foreach (int rows in new[] { 100, 1_000 })
        {
            foreach (float width in new[] { 400f, 300f })
            {
                foreach (bool moves in new[] { false, true })
                {
                    using var scene = new Scene(rows, width, moves);
                    for (int i = 0; i < Warmup; i++)
                    {
                        _ = scene.Step();
                    }

                    var change = new double[Pairs * 2];
                    var frame = new double[Pairs * 2];
                    var changeBytes = new double[Pairs * 2];
                    var frameBytes = new double[Pairs * 2];
                    for (int i = 0; i < Pairs * 2; i++)
                    {
                        (change[i], frame[i], changeBytes[i], frameBytes[i]) = scene.Step();
                    }

                    string name = $"n{rows * 10}_w{width}_{(moves ? "move" : "remake")}";
                    var redraw = new double[Pairs];
                    for (int i = 0; i < Pairs; i++)
                    {
                        redraw[i] = scene.Redraw();
                    }

                    Write(report, $"{name}_redraw_us", redraw);
                    Write(report, $"{name}_change_us", change);
                    Write(report, $"{name}_frame_us", frame);
                    Write(report, $"{name}_change_bytes", changeBytes);
                    Write(report, $"{name}_frame_bytes", frameBytes);
                }
            }
        }

        return 0;
    }

    private static void Write(Report report, string name, double[] values)
    {
        Array.Sort(values);
        report.Number($"{name}_p50", values[values.Length / 2]);
        report.Number($"{name}_max", values[^1]);
    }

    private sealed class Scene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Signal<bool> _first = Signal.Create(true);
        private readonly Signal<int> _tick = Signal.Create(0);
        private readonly int _rows;
        private bool _at = true;
        private Element _root;
        private uint _color;

        public Scene(int rows, float width, bool moves)
        {
            _rows = rows;
            _tree = new UiTree(new TextContext(_fonts));
            Handle<UiNode> root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new HeldFrames(), default);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    MovableContent? content = moves ? MovableContent.Create(Panel) : null;
                    Element Part(float of) => Column(content?.Place() ?? Panel()).Width(of).Height(600);
                    _root = Row(Show(_first, () => Part(400), () => Part(width)));
                    _tree.AppendChild(root, _root.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
        }

        // Switches the part and runs the frame: the times in microseconds, and the bytes.
        public (double Change, double Frame, double ChangeBytes, double FrameBytes) Step()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _first.Set(_at = !_at);
            long changed = Stopwatch.GetTimestamp();
            long changedBytes = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long drawnBytes = GC.GetAllocatedBytesForCurrentThread();
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, drawn).TotalMicroseconds,
                changedBytes - before,
                drawnBytes - changedBytes
            );
        }

        // Changes the color of the root and runs the frame: what drawing the tree takes with nothing laid out.
        public double Redraw()
        {
            _ = _root.Background(Color.FromRgb(++_color));
            long start = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A row: the row, a box whose color follows a signal, a text, and seven boxes.
        private Element Panel()
        {
            var rows = new Element[_rows];
            for (int r = 0; r < _rows; r++)
            {
                int row = r;
                var parts = new Element[9];
                parts[0] = Box()
                    .Width(16)
                    .Height(16)
                    .Focusable()
                    .Background(Computed.Create<Paint>(() => Color.FromRgb(_tick.Get() + row >= 0 ? 0u : 0xFF0000u)));
                parts[1] = Elements.Text($"Item {r}: the quick brown fox jumps over the lazy dog").Flex(1);
                for (int b = 2; b < parts.Length; b++)
                {
                    parts[b] = Box().Width(8).Height(8).Background(Color.FromRgb(0x0078D4));
                }

                rows[r] = Row(parts);
            }

            return Column(rows);
        }
    }

    // The scene runs each frame itself.
    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }
}
