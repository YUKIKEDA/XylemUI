using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Text.LineBreak;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of trimming the punctuation of text leaves (row T22, design §4.14, "払う時間と割り当て"), with no window: the tree of
// resize-text (a root column, 100 rows of 100 text leaves that shrink with their row and wrap), in one Windows font, of a text with
// or without full-width punctuation. The leaves take the default spacing (they trim; before row T22, nothing trims), so the file
// builds and runs unchanged on a commit before the row: its figures are the "before" of the same scene.
//
// - first_layout_ms: the first layout pass (each leaf shaped and broken).
// - resize_hit_ms and resize_miss_ms: layouts again at two alternating sizes (cache hits) and at a new width each time (misses),
//   as resize-text times them.
// - resize_bytes: the bytes allocated by the hit and the miss passes, after their warm-up.
// - reshape_ms: the text of every leaf replaced by another of the same kind (one character changed), then a layout pass: each
//   leaf shaped and broken again, as the first layout does, but sampled many times in one process. The first layout is one
//   sample a process, and its spread between processes (10 ms and more) hides a cost of that size.
// - lines_per_leaf: the lines of a leaf after the first layout, on average; line_ends: where the lines of the first leaf end. The
//   leaves shrink to their least width, which halving a close mark at a line end (design §4.14, "行の終わり") narrows, so a change
//   of the reshape time comes with these two when the breaks change.
//
// "text-spacing <noto|meiryo> <plain|punct|sentence> [width]" runs one case in a process of its own. With a width, each leaf has
// that width and does not shrink, so that two commits break at the same width, and line_ends shows whether into the same lines. Noto Sans JP has the halt feature;
// Meiryo does not. "punct" is the worst case, a trimmed pair (」、) in every leaf; "sentence" has a comma and a full stop between
// words, as most Japanese sentences, and no two marks next to each other, so it trims nothing. "mixed" has Latin words between
// Japanese ones, two places where the space between Japanese and Latin text goes (design §4.14, "和文と欧文の間").
//
// "text-spacing <font> <text> <width|least> auto" gives every leaf TrimPunctuation | AutoSpace, as its own spacing, through the
// leaf (a build before the space keeps the bit and shapes as it did): the same scene with the space on.
internal static class TextSpacingCost
{
    private const string Plain = "日本語のテキスト";
    private const string Punctuated = "「日本語」、テキスト。";
    private const string PlainOther = "日本語のテクスト";
    private const string PunctuatedOther = "「日本語」、テクスト。";
    private const string Sentence = "日本語の文、テキスト。";
    private const string SentenceOther = "日本語の文、テクスト。";
    private const string Mixed = "日本語のText設定";
    private const string MixedOther = "日本語のTest設定";
    private const int Samples = 51;
    private const int Warmup = 5;

    public static int Run(string? font, string? text, string? width, string? spacing)
    {
        float fixedWidth = width is null or "least" ? float.NaN : float.Parse(width, System.Globalization.CultureInfo.InvariantCulture);
        bool auto = spacing == "auto";
        string family = font == "meiryo" ? "Meiryo" : "Noto Sans JP";
        (string word, string other) = text switch
        {
            "punct" => (Punctuated, PunctuatedOther),
            "sentence" => (Sentence, SentenceOther),
            "mixed" => (Mixed, MixedOther),
            _ => (Plain, PlainOther),
        };
        UiThread.Initialize();
        using var report = new Report("text-spacing");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        var style = new TextStyle(FontRequest.Default with { Family = family }, 14, TextLanguage.FromTag("ja"), float.NaN);

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        var tree = new UiTree(context);
        var leaves = new List<NodeHandle>(100 * 100);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        for (int r = 0; r < 100; r++)
        {
            NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            tree.AppendChild(root, row);
            for (int c = 0; c < 100; c++)
            {
                LayoutStyle leafStyle = float.IsNaN(fixedWidth)
                    ? new LayoutStyle { FlexShrink = 1 }
                    : new LayoutStyle { Width = Length.Px(fixedWidth), FlexShrink = 0 };
                NodeHandle leaf = tree.CreateTextNode(leafStyle, style);
                tree.SetText(leaf, word);
                if (auto)
                {
                    TextLeaf text = tree.Nodes.GetRef(leaf).Text!;
                    text.OwnSpacing = true;
                    _ = text.SetSpacing((TextSpacing)3);
                }

                tree.AppendChild(row, leaf);
                leaves.Add(leaf);
            }
        }

        long start = Stopwatch.GetTimestamp();
        Invalidation.NotifyWindowResized(tree, root, new Size(1_600, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        report.Number("first_layout_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        ReportLines(report, tree, leaves);

        long hitBytes = 0;
        long missBytes = 0;
        long againBytes = 0;
        string hitFirst = "none";
        string missFirst = "none";
        string againFirst = "none";
        report.Series("resize_hit_ms", Resize(tree, root, i => i % 2 == 0 ? 1_600 : 1_200, ref hitBytes, ref hitFirst));
        report.Series("resize_miss_ms", Resize(tree, root, i => 1_700 - i, ref missBytes, ref missFirst));
        report.Number("resize_bytes", hitBytes + missBytes);
        report.Number("resize_hit_bytes", hitBytes);
        report.Number("resize_miss_bytes", missBytes);
        report.Text("resize_hit_first_alloc", hitFirst);
        report.Text("resize_miss_first_alloc", missFirst);

        // The miss pass again, at the same widths: what a width laid out before allocates (a buffer grown once allocates nothing).
        _ = Resize(tree, root, i => 1_700 - i, ref againBytes, ref againFirst);
        report.Number("resize_miss_again_bytes", againBytes);
        report.Text("resize_miss_again_first_alloc", againFirst);
        report.Series("reshape_ms", Reshape(tree, leaves, word, other));
        report.Text("family", family);
        report.Text("text", word);
        report.Text("width", width ?? "least");
        report.Text("spacing", auto ? "auto" : "default");
        GC.KeepAlive(tree);
        return 0;
    }

    private static void ReportLines(Report report, UiTree tree, List<NodeHandle> leaves)
    {
        long lines = 0;
        foreach (NodeHandle leaf in leaves)
        {
            lines += TextCaret.CommittedLayout(tree.Nodes.GetRef(leaf).Text!)!.Lines.Length;
        }

        report.Number("lines_per_leaf", (double)lines / leaves.Count);
        var ends = new System.Text.StringBuilder();
        foreach (LaidLine line in TextCaret.CommittedLayout(tree.Nodes.GetRef(leaves[0]).Text!)!.Lines)
        {
            ends.Append(ends.Length > 0 ? " " : string.Empty).Append(line.Span.End);
        }

        report.Text("line_ends", ends.ToString());
    }

    private static List<double> Reshape(UiTree tree, List<NodeHandle> leaves, string word, string other)
    {
        var times = new List<double>(Samples);
        for (int i = 0; i < Samples + Warmup; i++)
        {
            string text = i % 2 == 0 ? other : word;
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
