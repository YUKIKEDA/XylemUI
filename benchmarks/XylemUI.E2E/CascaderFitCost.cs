using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of fitting a Fluent cascader's column to its texts (row B2b, design §13.1, "多段の Select（Cascader）", the owner's choice of
// 138 to 300 by the text on Issue #1595), with the system's fonts and no window: the texts of a column of 10, 1,000, and 10,000
// items, and one of 500 (UiTree.MeasuredWhole, the most measured whole) and of 501 (the fewest estimated), fitted with
// UiTree.WidestText under a node in Fluent's body1 (14 px on 20, 400), as the cascader fits a column when it opens and when its
// items change. The texts are "Item 1 市区町村" and so on, each narrower
// than 300, so that no measuring stops early; a column whose first text reaches 300 stops there (stop_first). Each size is measured
// 31 times after one warm run: the median and the largest time of the whole column, every time in its order, its bytes, and the
// first, cold, run.
internal static class CascaderFitCost
{
    private const int Samples = 31;
    private const float Most = 300;

    // What a Fluent row adds to its text (Fluent.Cascader.cs, Around): the paddings, the gaps, the check mark, the chevron, and the line.
    private const float Around = (2 * 8) + (2 * 4) + 16 + 20 + 1;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("cascader-fit");
        using var fonts = new DirectWriteFontProvider();
        using var context = new TextContext(fonts);
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        NodeHandle view = tree.CreateNode(new LayoutStyle());
        tree.AppendChild(root, view);
        tree.SetTextStyleField(
            view,
            new InheritedTextStyle
            {
                Fields = TextStyleFields.Size | TextStyleFields.LineHeight | TextStyleFields.Weight,
                Size = 14,
                LineHeight = 20,
                Weight = FontWeight.Normal,
            }
        );
        TextLanguage language = TextLanguage.FromTag("ja");
        foreach (int count in (int[])[10, UiTree.MeasuredWhole, UiTree.MeasuredWhole + 1, 1_000, 10_000])
        {
            string[] texts = new string[count];
            for (int i = 0; i < count; i++)
            {
                texts[i] = "Item " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " 市区町村";
            }

            Write(report, "items_" + count.ToString(System.Globalization.CultureInfo.InvariantCulture), tree, view, texts, language);
        }

        string[] stop = new string[10_000];
        stop[0] = new string('W', 80);
        for (int i = 1; i < stop.Length; i++)
        {
            stop[i] = "Item";
        }

        Write(report, "stop_first", tree, view, stop, language);
        return 0;
    }

    private static void Write(Report report, string name, UiTree tree, NodeHandle view, string[] texts, TextLanguage language)
    {
        long t0 = Stopwatch.GetTimestamp();
        float width = Fit(tree, view, texts, language);
        report.Number(name + "_cold_ms", Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        report.Number(name + "_width", width);
        double[] times = new double[Samples];
        long most = 0;
        for (int s = 0; s < Samples; s++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _ = Fit(tree, view, texts, language);
            times[s] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // Every sample in its order, so that a slow sample at the same place in each run can be told from one at a random place.
        report.Values(name + "_ms", times);
        Array.Sort(times);
        report.Number(name + "_ms_p50", times[Samples / 2]);
        report.Number(name + "_ms_max", times[^1]);
        report.Number(name + "_bytes_max", most);
    }

    // The cascader's measuring of a column (CascaderState.FitWidth in Cascader.cs): the widest text (UiTree.WidestText) with what a
    // row adds, between the least and the most.
    private static float Fit(UiTree tree, NodeHandle view, string[] texts, TextLanguage language)
    {
        float widest = tree.WidestText(view, texts, texts.Length, static (list, i) => list[i], language, Most - Around);
        return Math.Clamp(widest + Around, 138, Most);
    }
}
