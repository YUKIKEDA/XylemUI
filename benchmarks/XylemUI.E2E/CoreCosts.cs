using System.Diagnostics;
using System.Reflection;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// Costs of Core paths the roadmap row M1a names, without a window:
//   resize-text: a window resize of a tree of 10,101 nodes (root column, 100 rows of 100 text leaves of a short Japanese text,
//                row V1a), with the fonts of Windows: the first layout, the managed heap the tree holds, and layouts again at
//                two alternating sizes (cache hits) and at a new width each time (misses, design §11.3). Once with leaves that
//                shrink with their row and wrap, once with leaves that keep their one line.
//   glyph-refused: a glyph refused at the atlas's page limit is rasterized again at each request (GlyphAtlas.RefusedCount).
//   dependency-order: each set changes the source of two computed chains that an effect reads; once in the same order every
//                time, once in alternating order ([C, D] then [D, C]), which relinks the effect's edges and makes the chain it
//                stops reading leave its sources and register again. Chains of 1, 10, and 100.
internal static class CoreCosts
{
    private const string Word = "日本語のテキスト";

    public static int ResizeText(int passes)
    {
        UiThread.Initialize();
        using var report = new Report("resize-text");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        var style = new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("ja"), float.NaN);
        report.Number("heap_plain_bytes", PlainTreeHeap());

        // Wrapped: the leaves shrink with the row (CSS's default), so a resize gives each a new width and new lines. One line: the
        // leaves keep their max-content width, as the measure functions of row M1a did, and a resize gives them the same width.
        foreach ((string name, float shrink) in new[] { ("wrapped", 1f), ("one_line", 0f) })
        {
            long heapBefore = GC.GetTotalMemory(forceFullCollection: true);
            var tree = new UiTree(context);
            NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
            for (int r = 0; r < 100; r++)
            {
                NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
                tree.AppendChild(root, row);
                for (int c = 0; c < 100; c++)
                {
                    NodeHandle leaf = tree.CreateTextNode(new LayoutStyle { FlexShrink = shrink }, style);
                    tree.SetText(leaf, Word);
                    tree.AppendChild(row, leaf);
                }
            }

            long start = Stopwatch.GetTimestamp();
            Invalidation.NotifyWindowResized(tree, root, new Size(1_600, 2_000));
            LayoutEngine.RunLayoutPass(tree);
            report.Number($"first_layout_{name}_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            report.Number($"heap_{name}_bytes", GC.GetTotalMemory(forceFullCollection: true) - heapBefore);

            // A hit: two sizes in turn, whose widths the leaves keep. A miss: a new width at each pass, which breaks every leaf's
            // text again into an entry it reuses.
            report.Series($"resize_{name}_hit_ms", Resize(tree, root, passes, i => i % 2 == 0 ? 1_600 : 1_200));
            if (shrink > 0)
            {
                report.Series($"resize_{name}_miss_ms", Resize(tree, root, passes, i => 1_700 - i));
            }

            GC.KeepAlive(tree);
        }

        report.Number("nodes", 10_101);
        return 0;
    }

    // One text leaf of many short lines, each ended by a hard line break, whose text is broken again at a new width at each pass: its
    // shaping stays (Issue #1688). A line of 40 characters takes two at every width: at one as wide as the widest line, the text would keep
    // the lines of its max-content width.
    public static int ResizeLongText(int lines, int passes)
    {
        UiThread.Initialize();
        using var report = new Report("resize-long-text");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        NodeHandle leaf = tree.CreateTextNode(new LayoutStyle(), new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("en"), float.NaN));
        tree.SetText(leaf, string.Join('\n', Enumerable.Range(0, lines).Select(i => $"line {i:D5}: the quick brown fox jumps ok")));
        tree.AppendChild(root, leaf);
        report.Number("lines", lines);
        report.Series("resize_ms", Resize(tree, root, passes, i => 200 - (i * 0.1f)));
        report.Number("lines_laid", tree.Nodes.GetRef(leaf).Text!.LineBreaks![0].Lines.Lines.Length);
        report.Number("font_runs", tree.Nodes.GetRef(leaf).Text!.Shaped!.Result!.Runs.Length);
        GC.KeepAlive(tree);
        return 0;
    }

    // The managed heap of the same tree with leaves that are not text leaves (one measure function for all), laid out once: the
    // part of the text leaves' heap that is the tree's own (the arena of nodes and their measurement caches).
    private static long PlainTreeHeap()
    {
        MeasureFunc measure = (_, _) => MeasureResult.Of(112, 20);
        long heapBefore = GC.GetTotalMemory(forceFullCollection: true);
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        for (int r = 0; r < 100; r++)
        {
            NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            tree.AppendChild(root, row);
            for (int c = 0; c < 100; c++)
            {
                tree.AppendChild(row, tree.CreateNode(new LayoutStyle(), measure));
            }
        }

        Invalidation.NotifyWindowResized(tree, root, new Size(1_600, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        long heap = GC.GetTotalMemory(forceFullCollection: true) - heapBefore;
        GC.KeepAlive(tree);
        return heap;
    }

    private static List<double> Resize(UiTree tree, NodeHandle root, int passes, Func<int, float> width)
    {
        var times = new List<double>(passes);
        for (int i = 0; i < passes + 5; i++)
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

    public static int GlyphRefused(int requests)
    {
        using var report = new Report("glyph-refused");
        using Font font = OpenFont();

        // 64 px pages of 32 px plots, at most 1 page (a limit of 2): the glyphs of the test font at 24 px, from glyph 1 on, fill
        // both pages, and the glyphs that do not fit are refused at every request. The glyphs are tried until one is refused, so
        // that the scene does not depend on the rasterizer's boxes (FreeType filled the pages with the 8 Japanese glyphs; with
        // DirectWrite, two of them share a plot, row T4).
        using var rasterizer = new DirectWriteGlyphRasterizer();
        var atlas = new GlyphAtlas(rasterizer, pageSize: 64, plotSize: 32, maxPages: 1);
        GlyphKey refused = default;
        GlyphKey second = default;
        for (uint glyph = 1; second.Font is null; glyph++)
        {
            if (glyph > 10_000)
            {
                throw new InvalidOperationException("The atlas took every glyph of the test font; nothing was refused.");
            }

            var key = new GlyphKey(font, glyph, 24, 0);
            if (!atlas.TryGet(key, out _))
            {
                (refused, second) = refused.Font is null ? (key, second) : (refused, key);
            }
        }

        var cachedAtlas = new GlyphAtlas(rasterizer);
        _ = cachedAtlas.TryGet(refused, out _);
        int before = atlas.RefusedCount;
        report.Number("refused_us", Time(requests, () => atlas.TryGet(refused, out _)));

        // Two refused glyphs in turn: the atlas remembers each refusal until the next frame, so neither is rasterized again (row
        // T5; before, the rasterizer kept only the analysis of the last glyph it measured, and two in turn made it again).
        bool flip = false;
        report.Number("refused_alternating_us", Time(requests, () => atlas.TryGet((flip = !flip) ? refused : second, out _)));
        report.Number("cached_us", Time(requests, () => cachedAtlas.TryGet(refused, out _)));
        report.Number("refused_count", atlas.RefusedCount - before);
        return 0;
    }

    // The font fallback (design §4.5, row F1): the first split of a line of Greek, Chinese, Korean, an unassigned character, and
    // an emoji (opening the fonts of Windows), a split again, one match alone, texts with no emoji (plain_ and paragraph_: a
    // label of 12 letters, one of 5 Japanese characters, one with ■ and ①, a paragraph of both, and symbol_paragraph_ with both marks), and the bytes a split allocates once the fonts are
    // open.
    public static int FontFallbackCost(int splits)
    {
        using var report = new Report("font-fallback");
        const string Line = "Ελληνικά 中文 한국어 ͸ 😀";
        TextLanguage japanese = TextLanguage.FromTag("ja");
        var runs = new List<FontRun>(8);
        long privateBefore = Process.GetCurrentProcess().PrivateMemorySize64;
        long start = Stopwatch.GetTimestamp();
        using var provider = new DirectWriteFontProvider();
        report.Number("create_us", Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        start = Stopwatch.GetTimestamp();
        FontFallback.Split(provider, Line, japanese, FontRequest.Default, runs);
        report.Number("first_split_us", Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        report.Number("first_split_private_mb", (Process.GetCurrentProcess().PrivateMemorySize64 - privateBefore) / 1048576.0);
        report.Number("runs", runs.Count);
        report.Number("split_us", Time(splits, () => FontFallback.Split(provider, Line, japanese, FontRequest.Default, runs)));
        FontRequest segoe = FontRequest.Default with { Family = "Segoe UI" };
        report.Number("han_match_us", Time(splits, () => provider.ResolveFont("中文", 0, japanese, segoe)));
        report.Number("latin_match_us", Time(splits, () => provider.ResolveFont("Abc", 0, japanese, segoe)));
        report.Number("emoji_match_us", Time(splits, () => provider.ResolveFont("\U0001F603", 0, japanese, segoe)));
        string paragraph = string.Concat(Enumerable.Repeat("XylemUI は C# で書いた GUI の部品です。The text wraps where a line is full. ", 8));
        FontFallback.Split(provider, paragraph, japanese, FontRequest.Default, runs);
        report.Number("paragraph_runs", runs.Count);
        foreach ((string name, string label) in new[] { ("latin", "Save changes"), ("japanese", "変更を保存"), ("symbol", "■ 設定 ①") })
        {
            FontFallback.Split(provider, label, japanese, FontRequest.Default, runs);
            report.Number($"plain_{name}_runs", runs.Count);
            report.Number(
                $"plain_{name}_split_us",
                Time(splits * 10, () => FontFallback.Split(provider, label, japanese, FontRequest.Default, runs))
            );
        }

        FontFallback.Split(provider, paragraph, japanese, FontRequest.Default, runs);
        report.Number("paragraph_characters", paragraph.Length);
        report.Number("paragraph_split_us", Time(splits, () => FontFallback.Split(provider, paragraph, japanese, FontRequest.Default, runs)));
        string marked = paragraph.Replace("XylemUI は", "■ ① XylemUI は", StringComparison.Ordinal);
        FontFallback.Split(provider, marked, japanese, FontRequest.Default, runs);
        report.Number("symbol_paragraph_characters", marked.Length);
        report.Number("symbol_paragraph_runs", runs.Count);
        report.Number("symbol_paragraph_split_us", Time(splits, () => FontFallback.Split(provider, marked, japanese, FontRequest.Default, runs)));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < splits; i++)
        {
            FontFallback.Split(provider, paragraph, japanese, FontRequest.Default, runs);
        }

        report.Number("paragraph_bytes", (GC.GetAllocatedBytesForCurrentThread() - before) / splits);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < splits; i++)
        {
            FontFallback.Split(provider, Line, japanese, FontRequest.Default, runs);
        }

        report.Number("split_bytes", (GC.GetAllocatedBytesForCurrentThread() - before) / splits);
        return 0;
    }

    public static int DependencyOrder(int sets)
    {
        UiThread.Initialize();
        using var report = new Report("dependency-order");
        foreach (int length in new[] { 1, 10, 100 })
        {
            Signal<int> source = Signal.Create(0);
            Computed<int> c = Chain(source, length);
            Computed<int> d = Chain(source, length);
            Signal<bool> order = Signal.Create(false);
            using Effect effect = Effect.Create(() =>
            {
                _ = order.Get() ? d.Get() + c.Get() : c.Get() + d.Get();
            });
            int i = 0;
            report.Number($"same_order_chain{length}_us", Time(sets, () => source.Set(++i)));
            report.Number(
                $"alternating_order_chain{length}_us",
                Time(sets, () =>
                    ReactiveRuntime.Batch(() =>
                    {
                        source.Set(++i);
                        order.Set(!order.Get());
                    })
                )
            );
        }

        return 0;
    }

    private static Computed<int> Chain(Signal<int> source, int length)
    {
        Computed<int> last = Computed.Create(() => source.Get() + 1);
        for (int i = 1; i < length; i++)
        {
            Computed<int> previous = last;
            last = Computed.Create(() => previous.Get() + 1);
        }

        return last;
    }

    // Microseconds per call: a warm-up of a tenth, then the median of 9 samples of `count` calls each.
    private static double Time(int count, Action call)
    {
        for (int i = 0; i < count / 10; i++)
        {
            call();
        }

        var samples = new List<double>();
        for (int s = 0; s < 9; s++)
        {
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < count; i++)
            {
                call();
            }

            samples.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds / count);
        }

        samples.Sort();
        return samples[samples.Count / 2];
    }

    private static Font OpenFont()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("XylemUITestSans.ttf")!;
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new Font(bytes);
    }
}
