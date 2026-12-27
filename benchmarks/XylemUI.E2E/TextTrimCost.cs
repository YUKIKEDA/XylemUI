using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of text cut with an ellipsis (row T17, design §4.13), with no window: the tree of resize-text (a root column, 100 rows
// of 100 text leaves of a short Japanese text that shrink with their row) at one trimming, which the root column gives every leaf,
// in the Windows fonts, and the glyphs drawn by DirectWrite into the atlas. At None the leaves wrap as in resize-text; trimmed, a
// leaf shows one line and its automatic minimum width is 0. "end2" trims at End on 2 lines: a leaf wraps onto 2 lines and cuts the
// second, and its content widths lay its lines out once more each (design §4.13, "The content widths").
//
// - first_layout_ms: the first layout pass.
// - resize_hit_ms and resize_miss_ms: layouts again at two alternating sizes (cache hits) and at a new width each time (misses),
//   as resize-text times them.
// - draw_us: a frame whose layout is clean and whose root is marked to be drawn: the draw stage of every leaf.
// - move_ms: with a trimmed state on each of the 100 rows (a list whose rows read whether their text was cut), the first row
//   moved after the last and the frame (the layout pass and the batch that writes the states): what a virtualized list's scroll
//   pays when it moves its rows while a leaf is trimmed.
// - move_walked: the nodes the states' walks visit in one of those frames.
// - trimmed_rows: the rows whose state is true at the end.
//
// "text-trim none", "text-trim end", "text-trim end2", "text-trim start", or "text-trim middle" runs one trimming in a process of its
// own.
internal static class TextTrimCost
{
    private const string Word = "日本語のテキスト";
    private const int Samples = 51;

    public static int Run(string? which)
    {
        TextTrimming trimming = which switch
        {
            "end" or "end2" => TextTrimming.End,
            "start" => TextTrimming.Start,
            "middle" => TextTrimming.Middle,
            _ => TextTrimming.None,
        };
        UiThread.Initialize();
        using var report = new Report("text-trim");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var atlas = new GlyphAtlas(rasterizer);
        var style = new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("ja"), float.NaN);

        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        var rows = new NodeHandle[100];
        for (int r = 0; r < rows.Length; r++)
        {
            NodeHandle row = rows[r] = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            tree.AppendChild(root, row);
            for (int c = 0; c < 100; c++)
            {
                // Every field but the trimming is the leaf's own, as resize-text's leaves have them; the trimming is the root's.
                NodeHandle leaf = tree.CreateTextNode(new LayoutStyle { FlexShrink = 1 }, style, TextStyleFields.All & ~TextStyleFields.Trimming);
                tree.SetText(leaf, Word);
                tree.AppendChild(row, leaf);
            }
        }

        tree.SetTextStyleField(
            root,
            new InheritedTextStyle
            {
                Fields = TextStyleFields.Trimming,
                Trimming = trimming,
                TrimLines = which == "end2" ? 2 : 1,
            }
        );
        var scheduler = new HeldFrames();
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, scheduler, Color.FromRgb(0xFFFFFF));
        long start = Stopwatch.GetTimestamp();
        Invalidation.NotifyWindowResized(tree, root, new Size(1_600, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        report.Number("first_layout_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        report.Series("resize_hit_ms", Resize(tree, root, i => i % 2 == 0 ? 1_600 : 1_200));
        report.Series("resize_miss_ms", Resize(tree, root, i => 1_700 - i));

        frames.Resize(new Size(1_600, 2_000), 1);
        var draw = new List<double>(Samples);
        for (int i = 0; i < Samples + 5; i++)
        {
            Invalidation.Invalidate(tree, root, ChangeKind.Color);
            long drawStart = Stopwatch.GetTimestamp();
            frames.RunFrame();
            if (i >= 5)
            {
                draw.Add(Stopwatch.GetElapsedTime(drawStart).TotalMicroseconds);
            }
        }

        report.Series("draw_us", draw);

        var states = new TextTrimmedState[rows.Length];
        for (int r = 0; r < rows.Length; r++)
        {
            tree.SetTextTrimmedState(rows[r], states[r] = new TextTrimmedState());
        }

        var move = new List<double>(Samples);
        long walked = 0;
        for (int i = 0; i < Samples + 5; i++)
        {
            NodeHandle first = tree.Nodes.GetRef(root).FirstChild;
            long before = tree.TrimmedNodesWalked;
            long moveStart = Stopwatch.GetTimestamp();
            tree.DetachAfter(root, default, first);
            tree.AppendChild(root, first);
            frames.RunFrame();
            if (i >= 5)
            {
                move.Add(Stopwatch.GetElapsedTime(moveStart).TotalMilliseconds);
                walked = tree.TrimmedNodesWalked - before;
            }
        }

        report.Series("move_ms", move);
        report.Number("move_walked", walked);
        report.Number("trimmed_rows", states.Count(s => s.IsTrimmed.Get()));
        report.Number("trimming", (int)trimming);
        report.Number("trim_lines", which == "end2" ? 2 : 1);
        report.Number("nodes", 10_101);
        GC.KeepAlive(tree);
        return 0;
    }

    private static List<double> Resize(UiTree tree, NodeHandle root, Func<int, float> width)
    {
        var times = new List<double>(Samples);
        for (int i = 0; i < Samples + 5; i++)
        {
            var size = new Size(width(i), i % 2 == 0 ? 2_000 : 1_800);
            long start = Stopwatch.GetTimestamp();
            Invalidation.NotifyWindowResized(tree, root, size);
            LayoutEngine.RunLayoutPass(tree);
            if (i >= 5)
            {
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
        }

        return times;
    }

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
