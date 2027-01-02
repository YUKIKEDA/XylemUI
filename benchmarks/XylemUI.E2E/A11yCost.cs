using System.Diagnostics;
using System.Numerics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The accessibility tree's costs (row P02g, design §4.4.1): a column of buttons (1,000 unless given), each with its text, in a tree
// with no GPU.
// The tree is made once (the first WM_GETOBJECT), then a frame changes one button's text, which marks its leaf, and the stage after
// the layout pass makes that button's node again: the change, the layout pass, and the accessibility stage are timed apart. A frame
// with no change times the stage that finds nothing to do, and a frame that changes the first button's color alone (a hover's look)
// times the stage after it, which has no mark. The leaves are measured with DirectWrite's fonts, as the todo scene's.
//
// With --accesskit, the tree is a hidden window's, whose UIA provider is AccessKit's adapter (Win32Accessibility): the window is
// sent the WM_GETOBJECT that UIA sends first (UiaRootObjectId), which makes the tree and hands AccessKit all of it, and the stage
// then hands AccessKit the nodes that changed. No UIA client listens, so AccessKit raises no event.
//
// With --relations N, the first N buttons are each labelled by a text of their own in a column after the buttons (row AX1, design
// §4.4.1, "Relations"), and a frame that changes the window's width, which moves every node's box and so marks every node, times the
// stage after it ("resize_stage_us"). Without the option, the scene and its output are as before.
//
// With --scroll (alone, or with --relations N), a virtualized list of 10,000 rows 20 high in a box 200 high comes after the buttons,
// and a frame scrolls it by one row, so that the list takes one row out and makes one: it times the stage after it
// ("scroll_stage_us"), counts the frames in which the list's last row is another node ("scroll_link_frames"), the nodes the last
// such stage made again ("scroll_refreshed"), and the times the measured frames made the map of the targets' ancestors again
// ("scroll_map_builds", row AX3: 0 when the rows hold no target). The rows' making and the new row's node allocate, as in an app;
// the loop itself does not.
//
// With --relations N --scroll --targets-in-rows (row AX3, PR #919's review), the targets are in the list's rows instead: row i's text
// labels button i for i < N, and there is no column of labels. Rows are keyed by their index and the scroll only goes down, so each
// measured frame makes a row that holds a new target (with N of 200 or more, every row the run makes holds one) and drops one whose
// target is freed, and Relink puts back every kept row, each holding a target: the map of the targets' ancestors is made again once
// a swap. The live targets are the rows the list keeps, about 30 ("scroll_targets_in_range"); "scroll_target_frames" counts the
// measured frames whose new last row holds a target. With --outside-targets M too, buttons N to N + M - 1 are labelled by texts in a
// column outside the list, so that each rebuild also walks M targets that no swap touches.
//
// With --scroll --tree (row B4, design §13.1, "The list and data group", measurement 10), the list is a flattened tree of its 10,000
// items, 10 deep: each item's depth is drawn from a seeded random walk (from one less to one more than the item before's, from 0 to
// 9), its parent is the item before it one level up, and the list nests the rows' nodes (VirtualOptions.AccessibleParent) with the
// parents whose rows are not made written from AccessibleItem. Each row is a TreeItem with its level; the information is made once,
// before the run, as an app that keeps it would. The report adds "tree_depth", the deepest level. With --scroll, with or without
// --tree, the report also has the series "scroll_stage_bytes", the bytes the accessibility stage allocates in each scroll frame.
// With --tree --counts (row B13, design §4.4.1, "The place and the count"), the places and the counts are not in the rows'
// information: the list's functions give them (VirtualOptions.AccessiblePlace, AccessibleCount) from arrays made before the run, and
// each count is on the node that holds the items (a parent's, or the list's for the roots), not on each item.
//
// With --access-text (row AX4, design §4.4.1, "The shape of AX4"), each button's text is an access text ("_b0", "_b1", ...), and a
// menu bar of 10 items, each with an access text, comes before the buttons: each node the stage writes looks up the access key that
// acts on it. With --table-rows (row AX4), the rows of the --scroll list are of the role Row, and each takes its index as its row
// number. With --focusable-box N (row AX4, PR #1301's review O1), a group that takes the focus and holds N boxes with no text comes
// after the buttons, and a frame renames it: the stage writes the group's node, whose access key is looked up in its N boxes
// ("box_stage_us"). With --access-text too, the window has access texts, so that the lookup runs.
// With --drawn N (row B5, PR #1284's review), a figure after the buttons has a draw function that adds N nodes of the role ListItem,
// none a current item, whose information is made once before the run; the function also reads a signal, and a frame that sets it
// runs the function again, which writes every drawn node again with the same values: it times the stage after it
// ("drawn_stage_us") and the bytes it allocates ("drawn_stage_bytes").
// With --owned N (Issue #1749), a group after the buttons owns the first N of them (AccessibleOwner), as a column of a column view is
// owned by the item chosen before it. The button whose text changes is owned by none and holds none, so that no owner is read again:
// "stage_us" holds what the owned ones add to such a change, which should be nothing. "owned_held" counts the nodes the group holds.
internal static class A11yCost
{
    private const int Samples = 101;

    // UIA's object id of the provider of a window's root (UiaRootObjectId, UIAutomationCoreApi.h).
    private const int UiaRootObjectId = -25;

    public static int Run(
        int buttonCount,
        bool accessKit,
        int relations = 0,
        bool scroll = false,
        bool targetsInRows = false,
        int outsideTargets = 0,
        bool outline = false,
        bool counts = false,
        bool accessText = false,
        bool tableRows = false,
        int focusableBox = 0,
        int drawn = 0,
        int owned = 0
    )
    {
        if (owned > buttonCount / 2)
        {
            Console.Error.WriteLine("a11y --owned N: N is at most half the buttons, so that the button whose text changes is owned by none.");
            return 1;
        }

        if (targetsInRows && (!scroll || relations == 0 || relations + outsideTargets > buttonCount))
        {
            Console.Error.WriteLine("a11y --targets-in-rows: needs --scroll and --relations N, with N plus --outside-targets at most the buttons.");
            return 1;
        }

        if ((outline && (!scroll || targetsInRows)) || (counts && !outline))
        {
            Console.Error.WriteLine("a11y --tree: needs --scroll, and not --targets-in-rows; --counts needs --tree.");
            return 1;
        }

        if (tableRows && (!scroll || outline || targetsInRows))
        {
            Console.Error.WriteLine("a11y --table-rows: needs --scroll, and not --tree or --targets-in-rows.");
            return 1;
        }

        UiThread.Initialize();
        using var report = new Report("a11y");
        report.Text("accesskit", accessKit ? "yes" : "no");
        report.Number("buttons", buttonCount);
        if (relations > 0)
        {
            report.Number("relations", relations);
        }

        if (drawn > 0)
        {
            report.Number("drawn", drawn);
        }

        var drawnInfos = new AccessibilityInfo[drawn];
        for (int i = 0; i < drawn; i++)
        {
            drawnInfos[i] = new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = $"d{i}" };
        }

        Signal<int> drawnTick = Signal.Create(0);

        if (accessText)
        {
            report.Text("access_text", "yes");
        }

        if (tableRows)
        {
            report.Text("rows", "table");
        }

        if (focusableBox > 0)
        {
            report.Number("focusable_box", focusableBox);
        }

        Signal<AccessibilityInfo> boxInfo = Signal.Create(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "even" });

        if (targetsInRows)
        {
            report.Text("targets", "rows");
            report.Number("outside_targets", outsideTargets);
        }

        (int[] parents, AccessibilityInfo[] infos, int[] places, int[] holds) = outline ? Outline(10_000, counts) : ([], [], [], []);
        if (outline)
        {
            report.Text("tree", "yes");
            report.Text("counts", counts ? "functions" : "information");
            report.Number("tree_depth", infos.Max(static info => info.Level));
        }

        using var fonts = new DirectWriteFontProvider();
        var tree = new UiTree(new TextContext(fonts));
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        Signal<string> label = Signal.Create("first");
        Signal<IReadOnlyList<int>>? rowItems = scroll ? Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10_000)]) : null;
        VirtualListState? listState = scroll ? new VirtualListState() : null;
        UiWindow.Current = tree.MainWindow;
        ScopeHandle scope;
        NodeHandle first = default;
        NodeHandle listBox = default;
        NodeHandle boxNode = default;
        NodeHandle holder = default;
        var rowTargets = new HashSet<NodeHandle>();
        try
        {
            scope = Scope.Create(() =>
            {
                var buttons = new Element[buttonCount];
                for (int i = 0; i < buttonCount; i++)
                {
                    buttons[i] =
                        i == buttonCount / 2
                            ? Primitive.Button(Elements.Text((ref text) => text.Write(label.Get())), () => { })
                            : Primitive.Button(accessText ? Primitive.AccessText($"_b{i}") : Elements.Text($"b{i}"), () => { });
                }

                first = buttons[0].Node;

                // The labels outside the list: those of the first N buttons, or with the targets in the rows, those of the buttons
                // after the first N.
                int labelled = targetsInRows ? relations : 0;
                var labels = new Element[targetsInRows ? outsideTargets : Math.Min(relations, buttonCount)];
                for (int i = 0; i < labels.Length; i++)
                {
                    labels[i] = Elements.Text($"label {i}");
                    _ = buttons[labelled + i].LabelledBy(labels[i]);
                }

                Func<IReadOnlySignal<int>, Element> row = static _ => Elements.Box().Height(20);
                if (tableRows)
                {
                    var rowInfo = new AccessibilityInfo { Role = SemanticsRole.Row };
                    row = _ => Elements.Box().Height(20).Accessible(rowInfo);
                }
                else if (outline)
                {
                    // A row's item is its index and never changes.
                    row = item =>
                    {
                        int index = item.Get();
                        return Elements.Box().Height(20).Accessible(infos[index]);
                    };
                }
                else if (targetsInRows)
                {
                    row = item =>
                    {
                        // A row's item is its index and never changes.
                        int index = item.Get();
                        Element text = Elements.Text(() => $"row {item.Get()}");
                        if (index < relations)
                        {
                            _ = buttons[index].LabelledBy(text);
                            _ = rowTargets.Add(text.Node);
                        }

                        return Elements.Box(text).Height(20);
                    };
                }

                Element column = Elements.Column(buttons);
                if (focusableBox > 0)
                {
                    var boxes = new Element[focusableBox];
                    for (int i = 0; i < boxes.Length; i++)
                    {
                        boxes[i] = Elements.Box().Width(10).Height(1);
                    }

                    Element group = Elements.Column(boxes).Focusable().Accessible(boxInfo);
                    boxNode = group.Node;
                    column = Elements.Column(column, group);
                }

                if (owned > 0)
                {
                    Element group = Elements.Box().Width(10).Height(10).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
                    Signal<Element> owner = Signal.Create(group);
                    for (int i = 0; i < owned; i++)
                    {
                        _ = buttons[i].AccessibleOwner(owner);
                    }

                    holder = group.Node;
                    column = Elements.Column(column, group);
                }

                if (accessText)
                {
                    var items = new Element[10];
                    for (int i = 0; i < items.Length; i++)
                    {
                        items[i] = Primitive.MenuBarItem(Primitive.AccessText($"_m{i}"), static () =>
                            Elements.Column(Primitive.MenuItem(Elements.Text("item"), static () => { }))
                        );
                    }

                    column = Elements.Column(Primitive.MenuBar(items), column);
                }

                Element content = labels.Length == 0 ? column : Elements.Column(column, Elements.Column(labels));
                if (drawn > 0)
                {
                    Element figure = Elements
                        .Box()
                        .Width(800)
                        .Height(100)
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.Figure })
                        .AccessibleChildren(
                            (children, bounds) =>
                            {
                                _ = drawnTick.Get();
                                for (int i = 0; i < drawnInfos.Length; i++)
                                {
                                    children.Add(i, new Rect((i % 80) * 10, (i / 80) * 8, 10, 8), drawnInfos[i]);
                                }
                            }
                        );
                    content = Elements.Column(content, figure);
                }

                if (rowItems is not null)
                {
                    VirtualOptions? options = outline
                        ? new VirtualOptions { AccessibleParent = i => parents[i], AccessibleItem = i => infos[i] }
                        : null;
                    if (counts)
                    {
                        options = options! with { AccessiblePlace = i => places[i], AccessibleCount = i => holds[i + 1] };
                    }

                    Element list = Elements
                        .Box()
                        .Width(200)
                        .Height(200)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(rowItems, static i => i, row, listState, options);
                    if (outline)
                    {
                        _ = list.Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree });
                    }

                    // The buttons overflow the root, and a box that scrolls has no least height of its content: without this, the
                    // column would shrink the list to nothing.
                    tree.SetStyle(list.Node, tree.Nodes.GetRef(list.Node).Layout.Style with { MinHeight = Length.Px(200) });
                    listBox = list.Node;
                    content = Elements.Column(content, list);
                }

                tree.AppendChild(root, content.Node);
            });
        }
        finally
        {
            UiWindow.Current = null;
        }

        Invalidation.NotifyWindowResized(tree, root, new Size(800, 20_000));
        if (listState is not null)
        {
            // The list makes its rows in the materialization stage of a frame, which the layout pass alone does not run.
            LayOutWithRows(tree);
        }
        else
        {
            LayoutEngine.RunLayoutPass(tree);
        }

        using Win32Window? window = accessKit ? new Win32Window("a11y", 800, 600) : null;
        using Win32Accessibility? provider = window is null ? null : new Win32Accessibility(window, tree.MainWindow);
        if (window is not null)
        {
            window.Accessibility = provider;
        }

        long started = Stopwatch.GetTimestamp();
        if (window is not null)
        {
            _ = TerraFX.Interop.Windows.Windows.SendMessageW(window.Hwnd, WM.WM_GETOBJECT, 0, UiaRootObjectId);
            if (!tree.MainWindow.AccessibilityActive)
            {
                throw new InvalidOperationException("The window's WM_GETOBJECT did not make the accessibility tree.");
            }
        }
        else
        {
            tree.MainWindow.Accessibility.Start();
        }

        report.Number("start_us", Stopwatch.GetElapsedTime(started).TotalMicroseconds);
        report.Number("nodes", CountNodes(tree.MainWindow.Accessibility.Root!));
        if (owned > 0)
        {
            int held = tree.MainWindow.Accessibility.Find(holder)?.Children.Count ?? 0;
            report.Number("owned_held", held);
            if (held != owned)
            {
                Console.Error.WriteLine($"a11y --owned: the group holds {held} of the {owned} buttons.");
                Scope.Dispose(scope);
                return 1;
            }
        }

        var change = new double[Samples];
        var layout = new double[Samples];
        var stage = new double[Samples];
        var idle = new double[Samples];
        var color = new double[Samples];
        for (int i = -10; i < Samples; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            label.Set((i & 1) == 0 ? "even" : "odd");
            long t1 = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(tree);
            long t2 = Stopwatch.GetTimestamp();
            tree.MainWindow.Accessibility.Update();
            long t3 = Stopwatch.GetTimestamp();
            tree.MainWindow.Accessibility.Update();
            long t4 = Stopwatch.GetTimestamp();
            Invalidation.Invalidate(tree, first, ChangeKind.Color);
            long t5 = Stopwatch.GetTimestamp();
            tree.MainWindow.Accessibility.Update();
            long t6 = Stopwatch.GetTimestamp();
            if (i >= 0)
            {
                change[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds;
                stage[i] = Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds;
                idle[i] = Stopwatch.GetElapsedTime(t3, t4).TotalMicroseconds;
                color[i] = Stopwatch.GetElapsedTime(t5, t6).TotalMicroseconds;
            }
        }

        report.Number("refreshed", tree.MainWindow.Accessibility.LastRefreshed);
        if (focusableBox > 0)
        {
            // Each frame renames the group: the stage writes its node again, and looks up its access key.
            var renamed = new double[Samples];
            int written = 0;
            for (int i = -10; i < Samples; i++)
            {
                boxInfo.Set(boxInfo.Peek() with { Name = (i & 1) == 0 ? "odd" : "even" });
                LayoutEngine.RunLayoutPass(tree);
                long t0 = Stopwatch.GetTimestamp();
                tree.MainWindow.Accessibility.Update();
                long t1 = Stopwatch.GetTimestamp();
                if (i >= 0)
                {
                    renamed[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
                    written += tree.MainWindow.Accessibility.Find(boxNode)?.Name == boxInfo.Peek().Name ? 1 : 0;
                }
            }

            if (written != Samples)
            {
                Console.Error.WriteLine($"a11y --focusable-box: the group's node took its name in {written} of {Samples} frames.");
                Scope.Dispose(scope);
                return 1;
            }

            report.Series("box_stage_us", [.. renamed]);
        }

        if (relations > 0)
        {
            // A change of the window's width moves every node's box, which marks every node.
            var resize = new double[Samples];
            for (int i = -10; i < Samples; i++)
            {
                Invalidation.NotifyWindowResized(tree, root, new Size((i & 1) == 0 ? 799 : 800, 20_000));
                LayoutEngine.RunLayoutPass(tree);
                long t0 = Stopwatch.GetTimestamp();
                tree.MainWindow.Accessibility.Update();
                long t1 = Stopwatch.GetTimestamp();
                if (i >= 0)
                {
                    resize[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
                }
            }

            report.Series("resize_stage_us", [.. resize]);
        }

        if (drawn > 0)
        {
            // Each frame runs the draw function again, which writes every drawn node with the values it had.
            var drawnStage = new double[Samples];
            var drawnBytes = new double[Samples];
            for (int i = -10; i < Samples; i++)
            {
                drawnTick.Set(i & 1);
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long t0 = Stopwatch.GetTimestamp();
                tree.MainWindow.Accessibility.Update();
                long t1 = Stopwatch.GetTimestamp();
                if (i >= 0)
                {
                    drawnStage[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
                    drawnBytes[i] = GC.GetAllocatedBytesForCurrentThread() - allocated;
                }
            }

            report.Series("drawn_stage_us", [.. drawnStage]);
            report.Series("drawn_stage_bytes", [.. drawnBytes]);
        }

        if (listState is not null)
        {
            // Each frame scrolls the list by one row: one row leaves the range, one comes in, and the list links its rows again.
            var scrolled = new double[Samples];
            var bytes = new double[Samples];
            int linkFrames = 0;
            int targetFrames = 0;
            int mapsBefore = 0;
            float y = 0;
            for (int i = -10; i < Samples; i++)
            {
                NodeHandle lastRow = tree.Nodes.GetRef(listBox).LastChild;
                if (i == 0)
                {
                    mapsBefore = tree.MainWindow.Accessibility.TargetMapsMade;
                }

                y += 20;
                listState.Scroll.ScrollTo(new Vector2(0, y));
                LayOutWithRows(tree);
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long t0 = Stopwatch.GetTimestamp();
                tree.MainWindow.Accessibility.Update();
                long t1 = Stopwatch.GetTimestamp();
                if (i >= 0)
                {
                    scrolled[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
                    bytes[i] = GC.GetAllocatedBytesForCurrentThread() - allocated;
                    NodeHandle newLast = tree.Nodes.GetRef(listBox).LastChild;
                    linkFrames += newLast != lastRow ? 1 : 0;
                    targetFrames += newLast != lastRow && rowTargets.Contains(tree.Nodes.GetRef(newLast).FirstChild) ? 1 : 0;
                }
            }

            report.Series("scroll_stage_us", [.. scrolled]);
            report.Series("scroll_stage_bytes", [.. bytes]);

            report.Number("scroll_link_frames", linkFrames);
            report.Number("scroll_refreshed", tree.MainWindow.Accessibility.LastRefreshed);
            report.Number("scroll_map_builds", tree.MainWindow.Accessibility.TargetMapsMade - mapsBefore);
            if (targetsInRows)
            {
                int inRange = 0;
                for (NodeHandle child = tree.Nodes.GetRef(listBox).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
                {
                    inRange += rowTargets.Contains(tree.Nodes.GetRef(child).FirstChild) ? 1 : 0;
                }

                report.Number("scroll_targets_in_range", inRange);
                report.Number("scroll_target_frames", targetFrames);
            }

            // A scroll that swapped no row measured nothing of what the scene is for: it is not reported as a result.
            if (linkFrames != Samples)
            {
                Console.Error.WriteLine($"a11y --scroll: only {linkFrames} of {Samples} frames swapped a row; the scene measured nothing.");
                Scope.Dispose(scope);
                return 1;
            }
        }

        report.Series("change_us", [.. change]);
        report.Series("layout_us", [.. layout]);
        report.Series("stage_us", [.. stage]);
        report.Series("idle_stage_us", [.. idle]);
        report.Series("color_stage_us", [.. color]);
        Scope.Dispose(scope);
        return 0;
    }

    // A frame's stages that lay out a virtualized list (WindowFrames.RunFrame): the materialization stage makes the rows the range
    // needs, the layout pass lays them out, and rounds after it make the rows a range left unfilled.
    private static void LayOutWithRows(UiTree tree)
    {
        _ = tree.Materialize(0);
        LayoutEngine.RunLayoutPass(tree);
        for (int round = 1; round <= 8 && tree.Materialize(round); round++)
        {
            LayoutEngine.RunLayoutPass(tree);
        }
    }

    private static int CountNodes(AccessibilityNode node)
    {
        int count = 1;
        foreach (AccessibilityNode child in node.Children)
        {
            count += CountNodes(child);
        }

        for (int i = 0; i < node.OutlineCount; i++)
        {
            count += CountNodes(node.Outline[i]);
        }

        return count;
    }

    // A flattened tree of a number of items, 10 deep: the parent of each item and its information, a TreeItem named by its index with
    // its level, and its place and count among its siblings; with counts, the information leaves the place and the count out, and the
    // places and the number of items each node holds (the list's first, then each item's) are returned apart.
    private static (int[] Parents, AccessibilityInfo[] Infos, int[] Places, int[] Holds) Outline(int count, bool counts)
    {
        var random = new Random(1095);
        var parents = new int[count];
        var depths = new int[count];
        var last = new int[10];
        for (int i = 0; i < count; i++)
        {
            depths[i] = i == 0 ? 0 : random.Next(Math.Max(depths[i - 1] - 1, 0), Math.Min(depths[i - 1] + 1, 9) + 1);
            parents[i] = depths[i] == 0 ? -1 : last[depths[i] - 1];
            last[depths[i]] = i;
        }

        var places = new int[count];
        var sizes = new Dictionary<int, int>();
        for (int i = 0; i < count; i++)
        {
            sizes[parents[i]] = sizes.GetValueOrDefault(parents[i]) + 1;
            places[i] = sizes[parents[i]];
        }

        var infos = new AccessibilityInfo[count];
        var holds = new int[count + 1];
        for (int i = 0; i < count; i++)
        {
            infos[i] = new AccessibilityInfo
            {
                Role = SemanticsRole.TreeItem,
                Name = $"node {i}",
                Level = depths[i] + 1,
                PositionInSet = counts ? 0 : places[i],
                SizeOfSet = counts ? 0 : sizes[parents[i]],
            };
            holds[i + 1] = sizes.GetValueOrDefault(i);
        }

        holds[0] = sizes[-1];
        return (parents, infos, places, holds);
    }
}
