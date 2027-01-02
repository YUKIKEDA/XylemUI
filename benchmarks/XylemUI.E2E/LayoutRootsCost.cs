using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of making many text leaves layout roots at once (Issue #1558), with no window and no drawing: a root column of rows of
// 100 text leaves of a short Japanese text, in the Windows fonts, each leaf taking its size from the root column. The root's size
// is set to another value and back: the setter marks every leaf, and each leaf becomes a layout root of its own.
//
// - set_ms: the setter (the walk, the marks, and the layout roots' requests), the first of the two changes of a sample.
// - layout_ms: the layout pass after it.
// - roots: the layout roots the setter left, which are the leaves.
//
// "layout-roots 2500" or "layout-roots 10000" runs one count of leaves in a process of its own.
internal static class LayoutRootsCost
{
    private const string Word = "日本語のテキスト";
    private const int Samples = 31;
    private const int Warm = 5;

    public static int Run(int leaves)
    {
        UiThread.Initialize();
        using var report = new Report("layout-roots");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        var style = new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("ja"), float.NaN);

        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        for (int r = 0; r < leaves / 100; r++)
        {
            NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            tree.AppendChild(root, row);
            for (int c = 0; c < 100; c++)
            {
                NodeHandle leaf = tree.CreateTextNode(new LayoutStyle { FlexShrink = 1 }, style, TextStyleFields.All & ~TextStyleFields.Size);
                tree.SetText(leaf, Word);
                tree.AppendChild(row, leaf);
            }
        }

        tree.SetTextStyleField(root, Size(14));
        Invalidation.NotifyWindowResized(tree, root, new Size(1_600, 2_000));
        LayoutEngine.RunLayoutPass(tree);

        var set = new List<double>(Samples);
        var layout = new List<double>(Samples);
        int roots = 0;
        for (int i = 0; i < Samples + Warm; i++)
        {
            long start = Stopwatch.GetTimestamp();
            tree.SetTextStyleField(root, Size(15));
            long setEnd = Stopwatch.GetTimestamp();
            roots = tree.MainWindow.LayoutRoots.Count;
            LayoutEngine.RunLayoutPass(tree);
            long layoutEnd = Stopwatch.GetTimestamp();
            tree.SetTextStyleField(root, Size(14));
            LayoutEngine.RunLayoutPass(tree);
            if (i >= Warm)
            {
                set.Add(Stopwatch.GetElapsedTime(start, setEnd).TotalMilliseconds);
                layout.Add(Stopwatch.GetElapsedTime(setEnd, layoutEnd).TotalMilliseconds);
            }
        }

        report.Series("set_ms", set);
        report.Series("layout_ms", layout);
        report.Number("roots", roots);
        report.Number("leaves", leaves);
        GC.KeepAlive(tree);
        return 0;
    }

    private static InheritedTextStyle Size(float size) => new() { Fields = TextStyleFields.Size, Size = size };
}
