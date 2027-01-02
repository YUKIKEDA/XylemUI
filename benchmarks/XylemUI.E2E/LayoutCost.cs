using System.Diagnostics;
using System.Runtime.CompilerServices;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The layout costs of design §3.2's acceptance (roadmap rows L1a and L1b): a column of 100 rows of 100 leaves (10,101 nodes),
// with the four times S6b measured: the first layout, a relayout after one leaf changes, a change inside a row of fixed size,
// and a window width change; and since row L5 a relayout after one leaf's content changes at the same size. Three scenes of that tree: S6b's meaning (no automatic minimum: every flex item has a minimum of
// 0), CSS's defaults (the automatic minimum measures every item's min-content size), and one that also uses percentages and
// padding. The scene bordered is S6b's with a border of 1 around each leaf (row W3). Another, wrap, is one row that wraps 10,000
// leaves (row L1b). Another, contained, is auto_min whose fixed rows have size and layout containment (row L11): its
// fixed_row_change is auto_min's with the rows as layout boundaries. Another, block, has blocks for rows, whose leaves stack (row
// P03b1).
internal static class LayoutCost
{
    private const int Rows = 100;
    private const int Columns = 100;

    public static int Run(int samples)
    {
        UiThread.Initialize();
        using var report = new Report("layout");
        report.Number("nodes", 1 + (Rows * (Columns + 1)));
        report.Number("ui_node_bytes", Unsafe.SizeOf<UiNode>());
        report.Number("measure_cache_entries", MeasureCache.Capacity);
        report.Number("try_get_ns", TryGetNanoseconds());
        report.Number("measure_cache_bytes_per_node", Unsafe.SizeOf<MeasureCache>());
        (UiTree sized, _, _) = Build("s6b", fixedRows: false);
        report.Number("measure_cache_bytes", sized.MeasureCacheBytes);
        foreach (string scene in new[] { "s6b", "bordered", "auto_min", "percent", "wrap", "contained", "block" })
        {
            Measure(report, scene, samples);
        }

        MeasureAbsolute(report, samples);
        MeasureScroll(report, samples);
        MeasureGrid(report, "grid", samples);
        MeasureGrid(report, "subgrid", samples);
        MeasureGrid(report, "subgrid_flat", samples);
        MeasureGrid(report, "subgrid_2500", samples);
        MeasureGrid(report, "subgrid_flat_2500", samples);
        MeasureGrid(report, "grid_rtl", samples);
        MeasureGrid(report, "subgrid_rtl", samples);
        MeasureGrid(report, "subgrid_opposite", samples);
        return 0;
    }

    // One case repeated on one tree, so that a profile of the process shows that case (the cpu-profile skill): `change` a
    // relayout after one leaf changes, `content` one after its content changes at the same size, `width` a window width change.
    public static int Loop(string scene, string kind, int count)
    {
        UiThread.Initialize();
        if (scene == "absolute")
        {
            return LoopAbsolute(count);
        }

        if (scene.StartsWith("grid", StringComparison.Ordinal) || scene.StartsWith("subgrid", StringComparison.Ordinal))
        {
            return LoopGrid(scene, kind, count);
        }

        (UiTree tree, NodeHandle root, NodeHandle target) = Build(scene, fixedRows: kind == "fixed_row");
        Invalidation.NotifyWindowResized(tree, root, new Size(2_000, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        LayoutStyle style = tree.Nodes.GetRef(target).Layout.Style;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
        {
            if (kind == "width")
            {
                Invalidation.NotifyWindowResized(tree, root, new Size(i % 2 == 0 ? 1_600 : 2_000, 2_000));
            }
            else if (kind == "content")
            {
                Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
            }
            else
            {
                tree.SetStyle(target, style with { Width = Length.Px(i % 2 == 0 ? 20 : 10) });
            }

            LayoutEngine.RunLayoutPass(tree);
        }

        Console.WriteLine($"{scene} {kind}: {Stopwatch.GetElapsedTime(start).TotalMicroseconds / count:F2} us a pass");
        return 0;
    }

    // The change of the absolute scene repeated: one leaf's content, 10 or 20 wide in turn.
    private static int LoopAbsolute(int count)
    {
        float width = 10;
        (UiTree tree, NodeHandle root, NodeHandle target) = BuildAbsolute(() => width);
        Invalidation.NotifyWindowResized(tree, root, new Size(2_000, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
        {
            width = i % 2 == 0 ? 20 : 10;
            Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
            LayoutEngine.RunLayoutPass(tree);
        }

        Console.WriteLine($"absolute change: {Stopwatch.GetElapsedTime(start).TotalMicroseconds / count:F2} us a pass");
        return 0;
    }

    private static void Measure(Report report, string scene, int samples)
    {
        var first = new List<double>(samples);
        var change = new List<double>(samples);
        var content = new List<double>(samples);
        var fixedRow = new List<double>(samples);
        var width = new List<double>(samples);
        for (int s = 0; s < samples + 3; s++)
        {
            bool record = s >= 3;
            (UiTree tree, NodeHandle root, NodeHandle target) = Build(scene, fixedRows: false);
            long start = Stopwatch.GetTimestamp();
            Invalidation.NotifyWindowResized(tree, root, new Size(2_000, 2_000));
            LayoutEngine.RunLayoutPass(tree);
            Add(first, start, record);

            LayoutStyle style = tree.Nodes.GetRef(target).Layout.Style;
            for (int i = 0; i < 2; i++)
            {
                tree.SetStyle(target, style with { Width = Length.Px(i % 2 == 0 ? 20 : 10) });
                start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                Add(change, start, record && i == 1);
            }

            // The leaves' content is fixed, so a change of it keeps every size (row L5).
            for (int i = 0; i < 2; i++)
            {
                Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
                start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                Add(content, start, record && i == 1);
            }

            for (int i = 0; i < 2; i++)
            {
                start = Stopwatch.GetTimestamp();
                Invalidation.NotifyWindowResized(tree, root, new Size(i % 2 == 0 ? 1_600 : 2_000, 2_000));
                LayoutEngine.RunLayoutPass(tree);
                Add(width, start, record && i == 1);
            }

            // The wrap scene has one container: no row of fixed size to change inside.
            if (scene == "wrap")
            {
                continue;
            }

            (UiTree fixedTree, NodeHandle fixedRoot, NodeHandle fixedTarget) = Build(scene, fixedRows: true);
            Invalidation.NotifyWindowResized(fixedTree, fixedRoot, new Size(2_000, 2_000));
            LayoutEngine.RunLayoutPass(fixedTree);
            LayoutStyle fixedStyle = fixedTree.Nodes.GetRef(fixedTarget).Layout.Style;
            for (int i = 0; i < 2; i++)
            {
                fixedTree.SetStyle(fixedTarget, fixedStyle with { Width = Length.Px(i % 2 == 0 ? 20 : 10) });
                start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(fixedTree);
                Add(fixedRow, start, record && i == 1);
            }
        }

        // How many times a node's algorithm or measure function ran, in one first layout and in one relayout after a change: the
        // figures that explain the times.
        (UiTree countTree, NodeHandle countRoot, NodeHandle countTarget) = Build(scene, fixedRows: false);
        int runs = 0;
        countTree.LayoutRunHook = _ => runs++;
        Invalidation.NotifyWindowResized(countTree, countRoot, new Size(2_000, 2_000));
        LayoutEngine.RunLayoutPass(countTree);
        report.Number($"{scene}_first_runs", runs);
        runs = 0;
        countTree.SetStyle(countTarget, countTree.Nodes.GetRef(countTarget).Layout.Style with { Width = Length.Px(20) });
        LayoutEngine.RunLayoutPass(countTree);
        report.Number($"{scene}_change_runs", runs);
        runs = 0;
        Invalidation.Invalidate(countTree, countTarget, ChangeKind.TextContent);
        LayoutEngine.RunLayoutPass(countTree);
        report.Number($"{scene}_content_runs", runs);
        if (scene != "wrap")
        {
            (UiTree fixedCount, NodeHandle fixedCountRoot, NodeHandle fixedCountTarget) = Build(scene, fixedRows: true);
            Invalidation.NotifyWindowResized(fixedCount, fixedCountRoot, new Size(2_000, 2_000));
            LayoutEngine.RunLayoutPass(fixedCount);
            runs = 0;
            fixedCount.LayoutRunHook = _ => runs++;
            fixedCount.SetStyle(fixedCountTarget, fixedCount.Nodes.GetRef(fixedCountTarget).Layout.Style with { Width = Length.Px(20) });
            LayoutEngine.RunLayoutPass(fixedCount);
            report.Number($"{scene}_fixed_row_change_runs", runs);
        }

        report.Series($"{scene}_first_us", first);
        report.Series($"{scene}_change_us", change);
        report.Series($"{scene}_content_us", content);
        if (fixedRow.Count > 0)
        {
            report.Series($"{scene}_fixed_row_change_us", fixedRow);
        }

        report.Series($"{scene}_width_us", width);
    }

    // The absolute scene (row L2): a column of 100 boxes of 2,000 x 20, each holding 100 absolutely positioned leaves of 10 x 10
    // at a left inset of 20 each (Flutter's Stack of Positioned boxes, Avalonia's Canvas). The change is one leaf's content,
    // 10 or 20 wide in turn: its box places it again, and the boxes, of fixed size, stop the change. The boxes have a minimum
    // height of 0, as in S6b's meaning: Flutter's Column and Avalonia's StackPanel read no automatic minimum, and with CSS's
    // the column would measure each box's content and be laid out again too.
    private static void MeasureAbsolute(Report report, int samples)
    {
        var first = new List<double>(samples);
        var change = new List<double>(samples);
        for (int s = 0; s < samples + 3; s++)
        {
            bool record = s >= 3;
            float width = 10;
            (UiTree tree, NodeHandle root, NodeHandle target) = BuildAbsolute(() => width);
            long start = Stopwatch.GetTimestamp();
            Invalidation.NotifyWindowResized(tree, root, new Size(2_000, 2_000));
            LayoutEngine.RunLayoutPass(tree);
            Add(first, start, record);
            for (int i = 0; i < 2; i++)
            {
                width = i % 2 == 0 ? 20 : 10;
                Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
                start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                Add(change, start, record && i == 1);
            }

            if (tree.GetRect(target).Width != 10)
            {
                throw new InvalidOperationException("The absolute scene did not follow the change.");
            }
        }

        float countWidth = 10;
        (UiTree countTree, NodeHandle countRoot, NodeHandle countTarget) = BuildAbsolute(() => countWidth);
        Invalidation.NotifyWindowResized(countTree, countRoot, new Size(2_000, 2_000));
        LayoutEngine.RunLayoutPass(countTree);
        int runs = 0;
        countTree.LayoutRunHook = _ => runs++;
        countWidth = 20;
        Invalidation.Invalidate(countTree, countTarget, ChangeKind.TextContent);
        LayoutEngine.RunLayoutPass(countTree);
        report.Number("absolute_change_runs", runs);
        report.Series("absolute_first_us", first);
        report.Series("absolute_change_us", change);
    }

    // The grid scene (row P02f, design §3.3, "The shape of P02f"): a grid of four columns (120 px, auto, 1fr, and
    // minmax(80px, 2fr)) and 250 auto rows, a leaf of 10 x 10 in each cell, laid out at 2,000 x 2,000. The change is the content
    // of one leaf in the auto column of the middle row, 10 or 20 wide in turn, which sizes the auto column again; the width
    // change is the window's, 1,600 or 2,000 in turn. The subgrid scene (row P02f2, design §3.3, "P02f2 で入れる形") is a grid
    // of an auto and a 1fr column holding 250 subgrids of both columns, each a key and a value of 10 x 10, as a list of keys and
    // values lays them out; the change is the key of the middle row. subgrid_flat puts the same 500 leaves in the grid itself.
    // The suffix _2500 makes 2,500 rows; subgrid_depthN (layout-loop only) nests N subgrids of both columns in each row.
    // The suffix _rtl lays the scene out from right to left (row P03b2). In subgrid_opposite only the subgrids are right to left, so
    // the grid's auto column holds their second leaf, and the change is that leaf of the middle row.
    private static void MeasureGrid(Report report, string scene, int samples)
    {
        var first = new List<double>(samples);
        var change = new List<double>(samples);
        var width = new List<double>(samples);
        for (int s = 0; s < samples + 3; s++)
        {
            bool record = s >= 3;
            float leafWidth = 10;
            (UiTree tree, NodeHandle root, NodeHandle target) = BuildGridScene(scene, () => leafWidth);
            long start = Stopwatch.GetTimestamp();
            Invalidation.NotifyWindowResized(tree, root, new Size(2_000, 2_000));
            LayoutEngine.RunLayoutPass(tree);
            Add(first, start, record);
            for (int i = 0; i < 2; i++)
            {
                leafWidth = i % 2 == 0 ? 20 : 10;
                Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
                start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                Add(change, start, record && i == 1);
            }

            for (int i = 0; i < 2; i++)
            {
                Invalidation.NotifyWindowResized(tree, root, new Size(i % 2 == 0 ? 1_600 : 2_000, 2_000));
                start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                Add(width, start, record && i == 1);
            }

            if (tree.GetRect(target).Width != 10)
            {
                throw new InvalidOperationException($"The {scene} scene did not follow the change.");
            }
        }

        report.Series($"{scene}_first_us", first);
        report.Series($"{scene}_change_us", change);
        report.Series($"{scene}_width_us", width);
    }

    // The grid scene's change (`change`: the leaf's content) or width change (`width`) repeated, for a profile.
    private static int LoopGrid(string scene, string kind, int count)
    {
        float leafWidth = 10;
        (UiTree tree, NodeHandle root, NodeHandle target) = BuildGridScene(scene, () => leafWidth);
        Invalidation.NotifyWindowResized(tree, root, new Size(2_000, 2_000));
        LayoutEngine.RunLayoutPass(tree);
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
        {
            if (kind == "width")
            {
                Invalidation.NotifyWindowResized(tree, root, new Size(i % 2 == 0 ? 1_600 : 2_000, 2_000));
            }
            else
            {
                leafWidth = i % 2 == 0 ? 20 : 10;
                Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
            }

            LayoutEngine.RunLayoutPass(tree);
        }

        Console.WriteLine($"{scene} {kind}: {Stopwatch.GetElapsedTime(start).TotalMicroseconds / count:F2} us a pass");

        // The layout runs of one more pass (the nodes computed, not taken from a cache).
        int runs = 0;
        tree.LayoutRunHook = _ => runs++;
        if (kind == "width")
        {
            Invalidation.NotifyWindowResized(tree, root, new Size(count % 2 == 0 ? 1_600 : 2_000, 2_000));
        }
        else
        {
            leafWidth = count % 2 == 0 ? 20 : 10;
            Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
        }

        LayoutEngine.RunLayoutPass(tree);
        Console.WriteLine($"{scene} {kind}: {runs} layout runs in a pass");
        return 0;
    }

    private const int GridRows = 250;

    private static (UiTree Tree, NodeHandle Root, NodeHandle Target) BuildGridScene(string scene, Func<float> targetWidth)
    {
        if (scene.EndsWith("_rtl", StringComparison.Ordinal))
        {
            (UiTree Tree, NodeHandle Root, NodeHandle Target) turned = BuildGridScene(scene[..^"_rtl".Length], targetWidth);
            turned.Tree.SetDirection(turned.Root, Direction.Rtl);
            return turned;
        }

        if (scene == "subgrid_opposite")
        {
            (UiTree Tree, NodeHandle Root, NodeHandle Target) turned = BuildKeysAndValues(targetWidth, depth: 1, GridRows, targetColumn: 1);
            UiTree tree = turned.Tree;
            for (NodeHandle child = tree.Nodes.GetRef(turned.Root).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                tree.SetDirection(child, Direction.Rtl);
            }

            return turned;
        }

        if (scene == "grid")
        {
            return BuildGrid(targetWidth);
        }

        int rows = scene.EndsWith("_2500", StringComparison.Ordinal) ? 2_500 : GridRows;
        string name = rows == GridRows ? scene : scene[..^"_2500".Length];
        int depth = name switch
        {
            "subgrid_flat" => 0,
            "subgrid" => 1,
            _ when name.StartsWith("subgrid_depth", StringComparison.Ordinal) => int.Parse(
                name["subgrid_depth".Length..],
                System.Globalization.CultureInfo.InvariantCulture
            ),
            _ => throw new ArgumentException($"No grid scene {scene}.", nameof(scene)),
        };
        return BuildKeysAndValues(targetWidth, depth, rows);
    }

    private static (UiTree Tree, NodeHandle Root, NodeHandle Target) BuildKeysAndValues(
        Func<float> targetWidth,
        int depth,
        int rows,
        int targetColumn = 0
    )
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(
            new LayoutStyle { Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Auto, Track.Fr(1)] }) }
        );
        var pair = new LayoutStyle
        {
            Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Subgrid()] }),
            GridColumn = new GridPlacement(GridLine.At(1), GridLine.Span(2)),
        };
        NodeHandle target = default;
        for (int r = 0; r < rows; r++)
        {
            NodeHandle parent = root;
            for (int d = 0; d < depth; d++)
            {
                NodeHandle inner = tree.CreateNode(pair);
                tree.AppendChild(parent, inner);
                parent = inner;
            }

            for (int c = 0; c < 2; c++)
            {
                bool isTarget = r == rows / 2 && c == targetColumn;
                NodeHandle leaf = isTarget
                    ? tree.CreateNode(
                        new LayoutStyle(),
                        (_, _) => MeasureResult.Of(targetWidth(), 10),
                        _ => new IntrinsicWidths(targetWidth(), targetWidth(), DependsOnHeight: false)
                    )
                    : tree.CreateNode(new LayoutStyle(), static (_, _) => MeasureResult.Of(10, 10), TenWide);
                tree.AppendChild(parent, leaf);
                if (isTarget)
                {
                    target = leaf;
                }
            }
        }

        return (tree, root, target);
    }

    private static (UiTree Tree, NodeHandle Root, NodeHandle Target) BuildGrid(Func<float> targetWidth)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(
            new LayoutStyle
            {
                Algorithm = new LayoutAlgorithm.Grid(
                    new GridProps { Columns = [Track.Px(120), Track.Auto, Track.Fr(1), Track.MinMax(Track.Px(80), Track.Fr(2))] }
                ),
            }
        );
        NodeHandle target = default;
        for (int r = 0; r < GridRows; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                bool isTarget = r == GridRows / 2 && c == 1;
                NodeHandle leaf = isTarget
                    ? tree.CreateNode(
                        new LayoutStyle(),
                        (_, _) => MeasureResult.Of(targetWidth(), 10),
                        _ => new IntrinsicWidths(targetWidth(), targetWidth(), DependsOnHeight: false)
                    )
                    : tree.CreateNode(new LayoutStyle(), static (_, _) => MeasureResult.Of(10, 10), TenWide);
                tree.AppendChild(root, leaf);
                if (isTarget)
                {
                    target = leaf;
                }
            }
        }

        return (tree, root, target);
    }

    // The S6b scene's tree in one scroll container, its root with a scroll state (row V2): a relayout after one leaf changes, and
    // then the range written to the state, which finds the overflow of the containers the layout changed (design §3.4.1, row
    // V3b). The change is the relayout and the range together, the range also on its own. Then the same after a resize of the
    // window, which lays the whole tree out again, so that every container's overflow is found again.
    private static void MeasureScroll(Report report, int samples)
    {
        var change = new List<double>(samples);
        var publish = new List<double>(samples);
        var resize = new List<double>(samples);
        var resizePublish = new List<double>(samples);
        for (int s = 0; s < samples + 3; s++)
        {
            bool record = s >= 3;
            (UiTree tree, NodeHandle root, NodeHandle target) = Build("s6b", fixedRows: false);
            tree.SetStyle(root, tree.Nodes.GetRef(root).Layout.Style with { OverflowY = Overflow.Scroll });
            _ = tree.ScrollStateFor(root);
            Invalidation.NotifyWindowResized(tree, root, new Size(2_000, 2_000));
            LayoutEngine.RunLayoutPass(tree);
            tree.PublishLayoutValues();
            LayoutStyle style = tree.Nodes.GetRef(target).Layout.Style;
            for (int i = 0; i < 2; i++)
            {
                tree.SetStyle(target, style with { Width = Length.Px(i % 2 == 0 ? 20 : 10) });
                long start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                long walk = Stopwatch.GetTimestamp();
                tree.PublishLayoutValues();
                Add(change, start, record && i == 1);
                Add(publish, walk, record && i == 1);
            }

            for (int i = 0; i < 2; i++)
            {
                Invalidation.NotifyWindowResized(tree, root, new Size(i % 2 == 0 ? 1_999 : 2_000, 2_000));
                long start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(tree);
                long walk = Stopwatch.GetTimestamp();
                tree.PublishLayoutValues();
                Add(resize, start, record && i == 1);
                Add(resizePublish, walk, record && i == 1);
            }
        }

        report.Series("scroll_change_us", change);
        report.Series("scroll_publish_us", publish);
        report.Series("scroll_resize_us", resize);
        report.Series("scroll_resize_publish_us", resizePublish);
    }

    private static (UiTree Tree, NodeHandle Root, NodeHandle Target) BuildAbsolute(Func<float> targetWidth)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        NodeHandle target = default;
        for (int r = 0; r < Rows; r++)
        {
            NodeHandle box = tree.CreateNode(
                new LayoutStyle
                {
                    Width = Length.Px(2_000),
                    Height = Length.Px(20),
                    MinHeight = Length.Px(0),
                }
            );
            tree.AppendChild(root, box);
            for (int c = 0; c < Columns; c++)
            {
                var style = new LayoutStyle
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Px(c * 20),
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Auto
                    ),
                };
                bool isTarget = r == Rows / 2 && c == Columns / 2;
                NodeHandle leaf = isTarget
                    ? tree.CreateNode(
                        style,
                        (_, _) => MeasureResult.Of(targetWidth(), 10),
                        _ => new IntrinsicWidths(targetWidth(), targetWidth(), DependsOnHeight: false)
                    )
                    : tree.CreateNode(style, static (_, _) => MeasureResult.Of(10, 10), TenWide);
                tree.AppendChild(box, leaf);
                if (isTarget)
                {
                    target = leaf;
                }
            }
        }

        return (tree, root, target);
    }

    // The wrap scene (row L1b): one row that wraps 10,000 leaves of 10 x 10 into the window's width, its lines packed at the top
    // (`align-content: flex-start`, as Flutter's Wrap and Avalonia's WrapPanel pack them).
    // The content widths of a leaf 10 wide, which answer its min-content and max-content width queries (row L4).
    private static readonly IntrinsicWidthsFunc TenWide = static _ => new IntrinsicWidths(10, 10, DependsOnHeight: false);

    private static (UiTree Tree, NodeHandle Root, NodeHandle Target) BuildWrap()
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(
            new LayoutStyle
            {
                Algorithm = new LayoutAlgorithm.Flex(
                    new FlexProps { Wrap = FlexWrap.Wrap, AlignContent = new ContentAlignment(AlignContentKeyword.FlexStart) }
                ),
            }
        );
        NodeHandle target = default;
        for (int i = 0; i < Rows * Columns; i++)
        {
            NodeHandle leaf = tree.CreateNode(new LayoutStyle(), static (_, _) => MeasureResult.Of(10, 10), TenWide);
            tree.AppendChild(root, leaf);
            if (i == (Rows * Columns / 2) + (Columns / 2))
            {
                target = leaf;
            }
        }

        return (tree, root, target);
    }

    // The cost of copying a node out of the arena (Arena.TryGet returns the value): it grows with the measurement cache.
    private static double TryGetNanoseconds()
    {
        (UiTree tree, NodeHandle root, _) = Build("s6b", fixedRows: false);
        const int Calls = 1_000_000;
        float sink = 0;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < Calls; i++)
        {
            if (tree.Nodes.TryGet(root, out UiNode node))
            {
                sink += node.Layout.Rect.Width;
            }
        }

        double nanoseconds = Stopwatch.GetElapsedTime(start).TotalNanoseconds / Calls;
        return sink >= 0 ? nanoseconds : -1;
    }

    private static void Add(List<double> times, long start, bool record)
    {
        if (record)
        {
            times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        }
    }

    // The leaves measure 10 x 10 (a fixed content, so the time is the layout's, not a measure function's).
    private static (UiTree Tree, NodeHandle Root, NodeHandle Target) Build(string scene, bool fixedRows)
    {
        if (scene == "wrap")
        {
            return BuildWrap();
        }

        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        NodeHandle target = default;
        var noMinimum = Length.Px(0);
        LayoutStyle rowStyle = new LayoutStyle { Algorithm = scene == "block" ? LayoutAlgorithm.Block.Instance : LayoutAlgorithm.Flex.Row } with
        {
            MinHeight = scene is "s6b" or "bordered" ? noMinimum : Length.Auto,
        };
        if (fixedRows)
        {
            rowStyle = rowStyle with { Width = Length.Px(2_000), Height = Length.Px(10) };
            if (scene == "contained")
            {
                rowStyle = rowStyle with { Contain = Containment.Size | Containment.Layout };
            }
        }

        LayoutStyle leafStyle = scene switch
        {
            "s6b" => new LayoutStyle { MinWidth = noMinimum },
            "bordered" => new LayoutStyle { MinWidth = noMinimum, Border = EdgeInsets<LengthPercentage>.All(LengthPercentage.Px(1)) },
            "percent" => new LayoutStyle
            {
                Width = Length.Percent(0.01f),
                Padding = EdgeInsets<LengthPercentage>.All(LengthPercentage.Percent(0.001f)),
            },
            _ => new LayoutStyle(),
        };
        for (int r = 0; r < Rows; r++)
        {
            NodeHandle row = tree.CreateNode(rowStyle);
            tree.AppendChild(root, row);
            for (int c = 0; c < Columns; c++)
            {
                NodeHandle leaf = tree.CreateNode(leafStyle, static (_, _) => MeasureResult.Of(10, 10), TenWide);
                tree.AppendChild(row, leaf);
                if (r == Rows / 2 && c == Columns / 2)
                {
                    target = leaf;
                }
            }
        }

        return (tree, root, target);
    }
}
