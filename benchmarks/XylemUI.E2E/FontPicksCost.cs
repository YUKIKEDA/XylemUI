using System.Diagnostics;
using System.Globalization;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// What remembering DirectWrite's picks saves a layout pass over new texts (Issue #1968, design §4.5, "選んだフォントの記憶"), without a
// window, with the fonts of Windows.
//   font-picks [rows] [passes] [--ask]: N rows of one text leaf each, whose texts mix Latin, digits, Japanese, Korean, symbols, a
//                combining accent, and Thai. Each pass gives every row a text not laid out before, made of the same characters. The
//                time of the layout pass, the calls to DirectWrite and the bytes allocated in it, by pass; first_ms is the pass that
//                meets the characters; pages and sequences are what the provider remembers at the end. --ask asks DirectWrite each
//                time, as before.
internal static class FontPicksCost
{
    private const int Warmup = 5;

    private static readonly string[] Words = ["Design review", "予定の確認", "회의", "→ 3F", "Cafe\u0301", "ประชุมทีม", "★ 済"];

    public static int Run(int rows, int passes, bool ask)
    {
        UiThread.Initialize();
        using var report = new Report(ask ? "font-picks-ask" : "font-picks");
        using var provider = new DirectWriteFontProvider { RemembersPicks = !ask };
        using var context = new TextContext(provider);
        _ = Stopwatch.GetTimestamp();

        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        var leaves = new NodeHandle[rows];
        for (int i = 0; i < rows; i++)
        {
            leaves[i] = tree.CreateTextNode(new LayoutStyle(), Elements.DefaultTextStyle(TextLanguage.FromTag("ja")), TextStyleFields.None);
            tree.SetText(leaves[i], TextOf(i, -1 - Warmup));
            tree.AppendChild(root, leaves[i]);
        }

        Invalidation.NotifyWindowResized(tree, root, new Size(400, 1_000_000));
        long start = Stopwatch.GetTimestamp();
        LayoutEngine.RunLayoutPass(tree);
        report.Number("first_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);

        var times = new List<double>(passes);
        long calls = 0;
        long bytes = 0;
        for (int pass = -Warmup; pass < passes; pass++)
        {
            for (int i = 0; i < rows; i++)
            {
                tree.SetText(leaves[i], TextOf(i, pass));
            }

            if (pass == 0)
            {
                calls = provider.FallbackCalls;
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(tree);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (pass >= 0)
            {
                times.Add(ms);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }

        report.Number("rows", rows);
        report.Series("layout_ms", times);
        report.Number("calls_per_pass", (provider.FallbackCalls - calls) / (double)passes);
        report.Number("bytes_per_pass", bytes / (double)passes);
        report.Number("pages", provider.Picks.Pages);
        report.Number("sequences", provider.Picks.Sequences);
        report.Number("open_fonts", provider.OpenFonts);
        GC.KeepAlive(tree);
        return 0;
    }

    // Two words and a time, a text no other row or pass has.
    private static string TextOf(int row, int pass) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{Words[row % Words.Length]} {(row * 7) + pass:D5}-{pass + 10:D3} {Words[(row + pass + (Warmup * Words.Length)) % Words.Length]}"
        );
}
