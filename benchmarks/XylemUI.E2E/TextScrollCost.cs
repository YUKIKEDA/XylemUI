using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frame that draws a scrolled box of text that is not virtualized (row T27, design §5.0, "Lines beside the clip"), with no window
// and no GPU, in the Windows fonts at 14 px: a box of 400 x 600 that shows about 30 lines of 20 px.
//
// - leaves: 1,000 texts of one line, each a leaf of its own.
// - lines: one text of 1,000 lines.
// - inside: 30 texts of one line, all in the box, with nothing outside: what the check itself costs.
//
// draw_us_* is the median of 2,001 frames, each after the position moved by 3 px over the first 1,000 px (inside, where nothing
// scrolls, after the root is marked to be drawn). first_ms_* is the first frame, which lays the texts out and finds their glyphs.
internal static class TextScrollCost
{
    private const int Samples = 2_001;
    private const int Warm = 400;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("text-scroll");
        using var fonts = new DirectWriteFontProvider();
        foreach ((string name, int leaves, int lines) in ((string, int, int)[])[("leaves", 1_000, 1), ("lines", 1, 1_000), ("inside", 30, 1)])
        {
            using var context = new TextContext(fonts);
            using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            var tree = new UiTree(context);
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new NoScheduler(), default);
            NodeHandle box = default;
            UiWindow.Current = tree.MainWindow;
            ScopeHandle scope;
            try
            {
                scope = Scope.Create(() =>
                {
                    Element scrolled = Box(Column([.. Enumerable.Range(0, leaves).Select(leaf => Line(leaf, lines))]))
                        .Width(400)
                        .Height(600)
                        .Overflow(Overflow.Visible, Overflow.Scroll);
                    box = scrolled.Node;
                    tree.AppendChild(root, box);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            ScrollState state = tree.ScrollStateFor(box);
            long first = Stopwatch.GetTimestamp();
            frames.Resize(new Size(400, 600), 1);
            report.Number($"first_ms_{name}", Stopwatch.GetElapsedTime(first).TotalMilliseconds);
            var times = new double[Samples];
            for (int i = -Warm; i < Samples; i++)
            {
                if (leaves * lines == 1_000)
                {
                    _ = state.SetOffset(new Vector2(0, ((i + Warm) * 3) % 1_000));
                }

                tree.MainWindow.MarkRootsToBuild();
                long start = Stopwatch.GetTimestamp();
                frames.RunFrame();
                if (i >= 0)
                {
                    times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                }
            }

            Array.Sort(times);
            report.Number($"draw_us_{name}", times[Samples / 2]);
            report.Number($"glyphs_{name}", frames.List.Glyphs.Length);
            Scope.Dispose(scope);
        }

        return 0;
    }

    private static Element Line(int leaf, int lines) =>
        Elements
            .Text(string.Join('\n', Enumerable.Range(leaf, lines).Select(i => $"line {i:D4}: the quick brown fox jumps over it")))
            .FontSize(14)
            .LineHeight(20);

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
}
