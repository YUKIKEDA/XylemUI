using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of text leaves by the directions in their text (row P03a, design §4.2, "費用と確かめ方"), with no window: a column of 1,000
// leaves of one sentence at 14 px in the Windows fonts, wrapped, the glyphs drawn by DirectWrite into the atlas. It names nothing the
// row made, so the file builds and runs unchanged on a commit before it: there the right-to-left texts are drawn left to right.
//
// - reshape_ms: the text of every leaf replaced by another of the same kind, then a layout pass: each shaped, broken, and laid out.
// - rewrap_ms: a layout pass at a new width each time: each broken and laid out.
// - draw_ms: a frame whose layout is clean and whose root is marked to be drawn: the draw stage of every leaf.
// - reshape_bytes, rewrap_bytes, and draw_bytes: what each allocates in all after its warm-up.
//
// "bidi-text <english|japanese|arabic|hebrew|mixed>" runs one text in a process of its own.
internal static class BidiTextCost
{
    private const int Leaves = 1_000;
    private const int Samples = 51;
    private const int Warmup = 10;

    public static int Run(string? kind)
    {
        (string one, string other) = kind switch
        {
            "japanese" => (
                "吾輩は猫である。名前はまだ無い。どこで生れたか、とんと見当がつかぬ。",
                "吾輩は犬である。名前はまだ無い。どこで生れたか、とんと見当がつかぬ。"
            ),
            "arabic" => (
                "مرحبا بكم في التطبيق الجديد، وشكرا على استخدام هذا البرنامج كل يوم.",
                "مرحبا بكم في التطبيق القديم، وشكرا على استخدام هذا البرنامج كل يوم."
            ),
            "hebrew" => (
                "שלום לכולם וברוכים הבאים ליישום החדש שלנו, תודה על השימוש בו.",
                "שלום לכולם וברוכים הבאים ליישום הישן שלנו, תודה על השימוש בו."
            ),
            "mixed" => (
                "Open the file דוח שנתי (2026) from Tel Aviv, then מרחב העבודה.",
                "Close the file דוח שנתי (2025) from Tel Aviv, then מרחב העבודה."
            ),
            _ => (
                "The quick brown fox jumps over the lazy dog, and runs off at 9:45.",
                "The quick black fox jumps over the lazy dog, and runs off at 9:45."
            ),
        };
        UiThread.Initialize();
        using var report = new Report("bidi-text");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var atlas = new GlyphAtlas(rasterizer);
        _ = Stopwatch.GetTimestamp();
        var style = new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("ja"), float.NaN);
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        var leaves = new NodeHandle[Leaves];
        for (int i = 0; i < Leaves; i++)
        {
            leaves[i] = tree.CreateTextNode(new LayoutStyle(), style);
            tree.SetText(leaves[i], one);
            tree.AppendChild(root, leaves[i]);
        }

        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new HeldFrames(), Color.FromRgb(0xFFFFFF));
        frames.Resize(new Size(260, 60_000), 1);

        long bytes = 0;
        report.Series(
            "reshape_ms",
            Time(
                i =>
                {
                    foreach (NodeHandle leaf in leaves)
                    {
                        tree.SetText(leaf, i % 2 == 0 ? other : one);
                    }

                    LayoutEngine.RunLayoutPass(tree);
                },
                ref bytes
            )
        );
        report.Number("reshape_bytes", bytes);
        bytes = 0;
        report.Series(
            "rewrap_ms",
            Time(
                i =>
                {
                    // The warm-up is at the narrowest widths, where the leaves have the most lines and their arrays grow last.
                    Invalidation.NotifyWindowResized(tree, root, new Size(i < Warmup ? 190 + i : 270 - i, 60_000));
                    LayoutEngine.RunLayoutPass(tree);
                },
                ref bytes
            )
        );
        report.Number("rewrap_bytes", bytes);
        bytes = 0;
        frames.RunFrame();
        report.Series(
            "draw_ms",
            Time(
                _ =>
                {
                    Invalidation.Invalidate(tree, root, ChangeKind.Color);
                    frames.RunFrame();
                },
                ref bytes
            )
        );
        report.Number("draw_bytes", bytes);
        report.Number("height", tree.GetRect(leaves[0]).Height);
        report.Text("text", one);
        GC.KeepAlive(tree);
        return 0;
    }

    private static List<double> Time(Action<int> action, ref long bytes)
    {
        var times = new List<double>(Samples);
        for (int i = 0; i < Samples + Warmup; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            action(i);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i >= Warmup)
            {
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                times.Add(ms);
            }
        }

        return times;
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    // Takes no frame: the scene runs each itself.
    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
