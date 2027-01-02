using System.Diagnostics;
using System.Runtime.CompilerServices;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The memory of a node and of 10,000 Japanese text leaves (row M1b, Issue #1769), with no window and no drawing: the tree of
// resize-text (a root column, 100 rows of 100 text leaves, each with a text of its own: "日本語のテキスト" and its number), in the
// Windows fonts.
//
// - *_bytes (struct sizes): the size of UiNode and of the parts it holds in place (LayoutState, LayoutStyle, LayoutInput,
//   LayoutCacheKey, DirtyState, NodeVersions), and of MeasureCache, which the tree keeps in an array beside the nodes (the box of a
//   node, LayoutState.Box before, is there: the review of PR #103 asked whether a node that uses no % pays for it).
// - heap_*_bytes: the managed heap after a full collection, before the tree, after its nodes and texts are made, and after its
//   first layout (the shaping and line caches of the leaves).
// - set_all_ms and layout_after_set_ms: every leaf's text set to another text of the same length at once, then the layout pass
//   (the review of PR #112: the check for a repeated layout root grows with the requests already queued); roots is the layout
//   roots the setters left. Each sample sets the other text, so that every set changes the leaf.
internal static class NodeSizeCost
{
    private const int Rows = 100;
    private const int Columns = 100;
    private const int Samples = 21;
    private const int Warm = 3;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("node-size");
        report.Number("ui_node_bytes", Unsafe.SizeOf<UiNode>());
        report.Number("layout_state_bytes", Unsafe.SizeOf<LayoutState>());
        report.Number("layout_style_bytes", Unsafe.SizeOf<LayoutStyle>());
        report.Number("layout_input_bytes", Unsafe.SizeOf<LayoutInput>());
        report.Number("layout_cache_key_bytes", Unsafe.SizeOf<LayoutCacheKey>());
        report.Number("dirty_state_bytes", Unsafe.SizeOf<DirtyState>());
        report.Number("node_versions_bytes", Unsafe.SizeOf<NodeVersions>());
        report.Number("measure_cache_bytes", Unsafe.SizeOf<MeasureCache>());

        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        var style = new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("ja"), float.NaN);

        // The two texts of each leaf, made before the heap is first read, so that the strings are not counted as the tree's.
        string[] first = new string[Rows * Columns];
        string[] second = new string[Rows * Columns];
        for (int i = 0; i < first.Length; i++)
        {
            first[i] = $"日本語のテキスト{i:D5}";
            second[i] = $"日本語の文字列で{i:D5}";
        }

        long before = GC.GetTotalMemory(forceFullCollection: true);
        var tree = new UiTree(context);
        var leaves = new NodeHandle[Rows * Columns];
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        for (int r = 0; r < Rows; r++)
        {
            NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            tree.AppendChild(root, row);
            for (int c = 0; c < Columns; c++)
            {
                int index = (r * Columns) + c;
                NodeHandle leaf = tree.CreateTextNode(new LayoutStyle { FlexShrink = 1 }, style);
                tree.SetText(leaf, first[index]);
                tree.AppendChild(row, leaf);
                leaves[index] = leaf;
            }
        }

        long made = GC.GetTotalMemory(forceFullCollection: true);
        Invalidation.NotifyWindowResized(tree, root, new Size(1_600, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        long laid = GC.GetTotalMemory(forceFullCollection: true);
        report.Number("nodes", tree.Nodes.Count);
        report.Number("heap_before_bytes", before);
        report.Number("heap_made_bytes", made - before);
        report.Number("heap_laid_bytes", laid - before);
        report.Number("heap_made_bytes_per_leaf", (double)(made - before) / leaves.Length);
        report.Number("heap_laid_bytes_per_leaf", (double)(laid - before) / leaves.Length);

        var set = new List<double>(Samples);
        var layout = new List<double>(Samples);
        int roots = 0;
        for (int i = 0; i < Samples + Warm; i++)
        {
            string[] texts = i % 2 == 0 ? second : first;
            long start = Stopwatch.GetTimestamp();
            for (int k = 0; k < leaves.Length; k++)
            {
                tree.SetText(leaves[k], texts[k]);
            }

            long setEnd = Stopwatch.GetTimestamp();
            roots = tree.MainWindow.LayoutRoots.Count;
            LayoutEngine.RunLayoutPass(tree);
            long layoutEnd = Stopwatch.GetTimestamp();
            if (i >= Warm)
            {
                set.Add(Stopwatch.GetElapsedTime(start, setEnd).TotalMilliseconds);
                layout.Add(Stopwatch.GetElapsedTime(setEnd, layoutEnd).TotalMilliseconds);
            }
        }

        report.Series("set_all_ms", set);
        report.Series("layout_after_set_ms", layout);
        report.Number("roots", roots);
        GC.KeepAlive(tree);
        return 0;
    }
}
