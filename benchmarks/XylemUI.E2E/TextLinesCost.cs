using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The memory and the time of the lines of 10,000 text leaves that wrap (row T28, design §3.2, "the memory of a leaf"), with no
// window: a root column of 1,000 rows of 10 leaves that share their row's width, in Noto Sans JP, of a text without punctuation of
// about 11 characters for each line the leaf breaks into at a window 1,600 wide. "least" puts 100 leaves in a row, which shrink to
// their least width: one character a line.
//
// - first_layout_ms, first_bytes, first_gcs: the first layout pass (each leaf shaped and broken), its bytes and its collections.
// - lines_per_leaf: the lines of a leaf after the first layout, on average.
// - resize_hit_ms and resize_miss_ms: layouts again at two alternating sizes (cache hits) and at a new width each time (misses),
//   as resize-text times them; resize_bytes: their bytes after the warm-up, the first that allocates as "sample:width:bytes".
// - reshape_ms and reshape_bytes: the text of every leaf replaced by another of as many characters (one changed), then a layout
//   pass: each leaf shaped and broken again.
//
// "text-lines <1|4|9|least>" runs one case in a process of its own.
internal static class TextLinesCost
{
    private const string Unit = "日本語のテキストを書く";
    private const string Other = "日本語のテクストを書く";
    private const int Samples = 21;
    private const int Warmup = 3;

    public static int Run(string? lines)
    {
        bool least = lines == "least";
        int count = least ? 1 : int.Parse(lines ?? "4", System.Globalization.CultureInfo.InvariantCulture);
        int perRow = least ? 100 : 10;
        string word = string.Concat(Enumerable.Repeat(Unit, count));
        string other = Other + string.Concat(Enumerable.Repeat(Unit, count - 1));
        UiThread.Initialize();
        using var report = new Report("text-lines");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        var style = new TextStyle(FontRequest.Default with { Family = "Noto Sans JP" }, 14, TextLanguage.FromTag("ja"), float.NaN);

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        var tree = new UiTree(context);
        var leaves = new List<NodeHandle>(10_000);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        for (int r = 0; r < 10_000 / perRow; r++)
        {
            NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            tree.AppendChild(root, row);
            for (int c = 0; c < perRow; c++)
            {
                LayoutStyle leafStyle = least
                    ? new LayoutStyle { FlexShrink = 1 }
                    : new LayoutStyle
                    {
                        FlexGrow = 1,
                        FlexShrink = 1,
                        FlexBasis = Length.Px(0),
                    };
                NodeHandle leaf = tree.CreateTextNode(leafStyle, style);
                tree.SetText(leaf, word);
                tree.AppendChild(row, leaf);
                leaves.Add(leaf);
            }
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread();
        int gcs = GC.CollectionCount(0);
        long start = Stopwatch.GetTimestamp();
        Invalidation.NotifyWindowResized(tree, root, new Size(1_600, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        report.Number("first_layout_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        report.Number("first_bytes", GC.GetAllocatedBytesForCurrentThread() - bytes);
        report.Number("first_gcs", GC.CollectionCount(0) - gcs);
        long lineCount = 0;
        foreach (NodeHandle leaf in leaves)
        {
            lineCount += TextCaret.CommittedLayout(tree.Nodes.GetRef(leaf).Text!)!.Lines.Length;
        }

        report.Number("lines_per_leaf", (double)lineCount / leaves.Count);

        long hitBytes = 0;
        long missBytes = 0;
        string hitFirst = "none";
        string missFirst = "none";
        report.Series("resize_hit_ms", Resize(tree, root, i => i % 2 == 0 ? 1_600 : 1_200, ref hitBytes, ref hitFirst));
        report.Series("resize_miss_ms", Resize(tree, root, i => 1_700 - i, ref missBytes, ref missFirst));
        report.Number("resize_bytes", hitBytes + missBytes);
        report.Text("resize_hit_first_alloc", hitFirst);
        report.Text("resize_miss_first_alloc", missFirst);

        long reshapeBytes = 0;
        report.Series("reshape_ms", Reshape(tree, leaves, word, other, ref reshapeBytes));
        report.Number("reshape_bytes", reshapeBytes);
        report.Text("lines", lines ?? "4");
        GC.KeepAlive(tree);
        return 0;
    }

    private static List<double> Reshape(UiTree tree, List<NodeHandle> leaves, string word, string other, ref long bytes)
    {
        var times = new List<double>(Samples);
        for (int i = 0; i < Samples + Warmup; i++)
        {
            string text = i % 2 == 0 ? other : word;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            foreach (NodeHandle leaf in leaves)
            {
                tree.SetText(leaf, text);
            }

            LayoutEngine.RunLayoutPass(tree);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i >= Warmup)
            {
                times.Add(ms);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }

        return times;
    }

    // The first sample that allocates is written as "sample:width:bytes".
    private static List<double> Resize(UiTree tree, NodeHandle root, Func<int, float> width, ref long bytes, ref string first)
    {
        var times = new List<double>(Samples);
        for (int i = 0; i < Samples + Warmup; i++)
        {
            var size = new Size(width(i), i % 2 == 0 ? 2_000 : 1_800);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            Invalidation.NotifyWindowResized(tree, root, size);
            LayoutEngine.RunLayoutPass(tree);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i >= Warmup)
            {
                times.Add(ms);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated > 0 && first == "none")
                {
                    first = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{i}:{size.Width}:{allocated}");
                }

                bytes += allocated;
            }
        }

        return times;
    }
}
