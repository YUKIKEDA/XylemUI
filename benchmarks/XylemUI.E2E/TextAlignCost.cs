using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the alignment of text leaves' lines (row T18, design §4.12), with no window: the tree of resize-text (a root column,
// 100 rows of 100 text leaves of a short Japanese text that shrink with their row and wrap) at one alignment, which the root column
// gives every leaf, in the Windows fonts, and the glyphs drawn by DirectWrite into the atlas.
//
// - first_layout_ms: the first layout pass.
// - resize_hit_ms and resize_miss_ms: layouts again at two alternating sizes (cache hits) and at a new width each time (misses),
//   as resize-text times them.
// - draw_us: a frame whose layout is clean and whose root is marked to be drawn: the draw stage of every leaf.
// - realign_ms: the root column's alignment set to another value and back, each followed by its frame (the setter's walk, the
//   leaves laid out again alone, and the draw).
// - realign_set_ms, realign_layout_ms, realign_draw_ms: the first of those two changes, cut into the setter (the walk and the
//   marks), the layout pass, and the frame that draws.
//
// "text-align start", "center", "end", or "justify" runs one alignment in a process of its own.
//
// "text-align-body start" or "text-align-body justify" is one screen of Japanese body text (row T19): 40 paragraphs, 640 px wide.
// A widened character stands at a fraction of a pixel, so the atlas keeps up to four images of it. In the default font, whose
// kana have widths of their own, the characters do so at Start too; a third argument names another font, such as "Yu Gothic", whose
// characters are all 14 px wide and stand on whole pixels at Start.
//
// - body_layout_ms: the first layout pass.
// - body_first_draw_ms: the first frame, which rasterizes every glyph of the text.
// - body_draw_us: a frame whose glyphs are all in the atlas.
// - glyph_images, atlas_gray_pages, atlas_rgb_pages, atlas_evictions: what the first frame put in the atlas.
internal static class TextAlignCost
{
    private const string Word = "日本語のテキスト";
    private const int Samples = 51;

    private static readonly string[] Sentences =
    [
        "朝の駅前では、店の人が看板を出し、通りを掃いていた。",
        "雨が上がったので、傘を畳んで川沿いの道を歩くことにした。",
        "「この橋は、昔もっと低かったんですよ」と、隣の人が教えてくれた。",
        "予定の時刻まで 30 分ほどあったから、小さな喫茶店でコーヒーを頼んだ。",
        "窓の外を、赤い自転車と白いバスがゆっくり通り過ぎていく。",
        "友人からのメールには、写真が 3 枚と短い手紙が付いていた。",
    ];

    public static int Run(string? which)
    {
        TextAlignment alignment = which switch
        {
            "center" => TextAlignment.Center,
            "end" => TextAlignment.End,
            "justify" => TextAlignment.Justify,
            _ => TextAlignment.Start,
        };
        UiThread.Initialize();
        using var report = new Report("text-align");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var atlas = new GlyphAtlas(rasterizer);
        var style = new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("ja"), float.NaN);

        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        for (int r = 0; r < 100; r++)
        {
            NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            tree.AppendChild(root, row);
            for (int c = 0; c < 100; c++)
            {
                // Every field but the alignment is the leaf's own, as resize-text's leaves have them; the alignment is the root's.
                NodeHandle leaf = tree.CreateTextNode(new LayoutStyle { FlexShrink = 1 }, style, TextStyleFields.All & ~TextStyleFields.Alignment);
                tree.SetText(leaf, Word);
                tree.AppendChild(row, leaf);
            }
        }

        tree.SetTextStyleField(root, new InheritedTextStyle { Fields = TextStyleFields.Alignment, Alignment = alignment });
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
        var realign = new List<double>(Samples);
        var realignSet = new List<double>(Samples);
        var realignLayout = new List<double>(Samples);
        var realignDraw = new List<double>(Samples);
        TextAlignment other = alignment == TextAlignment.Center ? TextAlignment.End : TextAlignment.Center;
        for (int i = 0; i < Samples + 5; i++)
        {
            Invalidation.Invalidate(tree, root, ChangeKind.Color);
            long drawStart = Stopwatch.GetTimestamp();
            frames.RunFrame();
            double drawn = Stopwatch.GetElapsedTime(drawStart).TotalMicroseconds;

            long realignStart = Stopwatch.GetTimestamp();
            tree.SetTextStyleField(root, new InheritedTextStyle { Fields = TextStyleFields.Alignment, Alignment = other });
            long setEnd = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(tree);
            long layoutEnd = Stopwatch.GetTimestamp();
            frames.RunFrame();
            long frameEnd = Stopwatch.GetTimestamp();
            tree.SetTextStyleField(root, new InheritedTextStyle { Fields = TextStyleFields.Alignment, Alignment = alignment });
            frames.RunFrame();
            double realigned = Stopwatch.GetElapsedTime(realignStart).TotalMilliseconds;
            if (i >= 5)
            {
                draw.Add(drawn);
                realign.Add(realigned);
                realignSet.Add(Stopwatch.GetElapsedTime(realignStart, setEnd).TotalMilliseconds);
                realignLayout.Add(Stopwatch.GetElapsedTime(setEnd, layoutEnd).TotalMilliseconds);
                realignDraw.Add(Stopwatch.GetElapsedTime(layoutEnd, frameEnd).TotalMilliseconds);
            }
        }

        report.Series("draw_us", draw);
        report.Series("realign_ms", realign);
        report.Series("realign_set_ms", realignSet);
        report.Series("realign_layout_ms", realignLayout);
        report.Series("realign_draw_ms", realignDraw);
        report.Number("alignment", (int)alignment);
        report.Number("nodes", 10_101);
        GC.KeepAlive(tree);
        return 0;
    }

    /// <summary>One screen of Japanese body text at Start or justified: the layout, the first frame, and the atlas.</summary>
    public static int Body(string? which, string? family)
    {
        TextAlignment alignment = which == "justify" ? TextAlignment.Justify : TextAlignment.Start;
        UiThread.Initialize();
        using var report = new Report("text-align-body");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var atlas = new GlyphAtlas(rasterizer);
        var style = new TextStyle(FontRequest.Default with { Family = family }, 14, TextLanguage.FromTag("ja"), float.NaN);
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        int characters = 0;
        for (int p = 0; p < 40; p++)
        {
            NodeHandle leaf = tree.CreateTextNode(new LayoutStyle(), style, TextStyleFields.All & ~TextStyleFields.Alignment);

            // Each paragraph starts at another sentence, so that the lines do not all break at the same characters.
            string text = string.Concat(Enumerable.Range(0, Sentences.Length).Select(i => Sentences[(i + p) % Sentences.Length]));
            characters += text.Length;
            tree.SetText(leaf, text);
            tree.AppendChild(root, leaf);
        }

        tree.SetTextStyleField(root, new InheritedTextStyle { Fields = TextStyleFields.Alignment, Alignment = alignment });
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new HeldFrames(), Color.FromRgb(0xFFFFFF));
        long start = Stopwatch.GetTimestamp();
        Invalidation.NotifyWindowResized(tree, root, new Size(640, 4_000));
        LayoutEngine.RunLayoutPass(tree);
        report.Number("body_layout_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);

        frames.Resize(new Size(640, 4_000), 1);
        Invalidation.Invalidate(tree, root, ChangeKind.Color);
        start = Stopwatch.GetTimestamp();
        frames.RunFrame();
        report.Number("body_first_draw_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        report.Number("glyph_images", atlas.RasterizeCount);
        report.Number("atlas_gray_pages", atlas.GetPageCount(GlyphCoverage.Gray));
        report.Number("atlas_rgb_pages", atlas.GetPageCount(GlyphCoverage.Rgb));
        report.Number("atlas_evictions", atlas.EvictionCount);

        var draw = new List<double>(Samples);
        for (int i = 0; i < Samples + 5; i++)
        {
            Invalidation.Invalidate(tree, root, ChangeKind.Color);
            start = Stopwatch.GetTimestamp();
            frames.RunFrame();
            if (i >= 5)
            {
                draw.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            }
        }

        report.Series("body_draw_us", draw);
        report.Number("alignment", (int)alignment);
        report.Text("font", family ?? "default");
        report.Number("characters", characters);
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
