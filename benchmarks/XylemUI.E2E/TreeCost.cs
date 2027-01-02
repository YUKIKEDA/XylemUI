using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a tree (row B4's sixth implementation PR, design §13.1, "The list and data group", "What the implementation PRs
// measure" 5 and 6, and round 3's question 5), with no window and no GPU: an extended tree in a box of 320 x 400, each row a box 20
// high indented by its level, whose background follows its selection, its focus, and in a tree with checks its check, in a window of
// 400 x 420. A node's key is an int, and its children's lists are signals the app made before. The clock is the scene's own and
// moves 16 ms a frame.
//
// Each measured step is timed in three stages, as in the list box's scene (ListBoxCost.cs): the input (the key's down and up, or the
// scroll position set, with the effects they run: the flattening of the tree, the rows' keys given again, and the rows' effects),
// the materialization and layout (the rows made for the range and the layout passes, as RunFrame runs them), and the rest of the
// frame. The bytes are those of the whole step on the thread. A step that makes rows is counted apart, with its bytes less the bytes
// its rows take to make (make_row_bytes, from scroll steps that make rows and press no key).
//
//   1. The keys (1,000 roots of 10 children each, all open: 11,000 rows): Down in runs of 40 from Home (down); Right on an open
//      root, which moves to its first child, and Left on the child, which moves back to the root, by turns (right_child,
//      left_parent).
//   2. The open nodes' set (round 3's question 5): in the tree of 1, Left on root 0, which closes it, and Right, which opens it, by
//      turns (close_small, open_small): each writes a set of 1,000 keys and flattens the 11,000 nodes read again. In a tree of 1,000
//      closed roots whose first has 10,000 children, Right on it, which opens it, and Left, which closes it (open_10k, close_10k);
//      the same with 1,000, 10,000, and 100,000 children (series_N_open, series_N_close).
//      In a tree of 100 closed roots whose first has 100 children of 99 children each (10,000 nodes below it), tree::ExpandSubtree
//      on it (bound to Control+E in the scene), which opens it and its 100 children, and tree::CollapseAll (Control+W), by turns
//      (expand_subtree, collapse_all).
//      The tree of 1,000 closed roots whose first has 10,000 children with linked checks and a function of the nodes that can be
//      chosen, which the tree follows: Right on the first, and Left, by turns (open_10k_enabled, close_10k_enabled; #1646), and the
//      first Right in 20 trees of their own, which reads the 10,000 children (first_open_10k_enabled).
//   3. The checks (measure 5; 100 roots whose first, open, has 10,000 children, with linked checks): Space on the parent, which
//      checks or clears it and its 10,000 children by turns (check_parent); Space on its first child while nothing else is checked
//      (check_child), and while the parent and all its children are (check_child_full: the press clears the child and the parent,
//      and the next checks both again), which works out the parent's state from its 10,000 children. The same tree with checks that are not linked, where Space checks the child alone (check_child_unlinked): the
//      difference from check_child is what the linked checks add, the parent's state worked out from its children.
//   4. The ancestors that stay (measure 6; a chain of 9 open nodes whose last has two open children with 1,000 children each, so that
//      the deepest rows are at level 11 under 10 ancestors, which all stay): the tree scrolled back and forth by 10 across the start
//      of the second of the two, which changes the deepest row that stays (sticky_change), and back and forth by 10 inside its
//      children, which changes none (sticky_same).
//   5. The bytes a node holds (row P02e3, design §13.1, "子の並びと根の並びの変化（問い 7）"): the managed heap kept by each child
//      after the first open of a root with 10,000 or 100,000 children below the viewport (an open set given with the root in it) and
//      its close (the set before given back), less the heap before the open (nodes_*). The children are closed (made), or open with
//      empty lists, so that each is read and has the effect that reads its list (read), or open with empty list signals, whose
//      splices the node also listens to (spliced). Beside them, the parts on their own: an effect like a node's on a signal of its
//      own (effect_*), an entry of the tree's key table (hash_N_entry_bytes), what the rows' length tree keeps after the rows are
//      taken out (lengths_N_kept_bytes), and the size of a scope's slot in the arena (scope_slot_bytes).
internal static class TreeCost
{
    private const int Warm = 200;
    private const int HeavyWarm = 20;
    private const float RowHeight = 20;

    // For a profile: the one part to run (keys, scale, big, enabled, series, subtree, checks, unlinked, chain, or nodes), and how many times the steps.
    private static string? _part;
    private static int _repeat = 1;

    // The calls of the function of the nodes that can be chosen, which the enabled part counts per step (#1646).
    private static long _enabledCalls;

    private static int Steps => 1_000 * _repeat;

    private static int HeavySteps => 200 * _repeat;

    /// <summary>
    /// Runs the scene, or one part of it with more steps for a profile.
    /// </summary>
    /// <param name="part">The part to run, or <see langword="null"/> for all.</param>
    /// <param name="repeat">How many times the steps of each kind.</param>
    /// <returns>The exit code.</returns>
    public static int Run(string? part = null, int repeat = 1)
    {
        (_part, _repeat) = (part, repeat);
        UiThread.Initialize();
        using var report = new Report("tree");
        int[] wideRoots = [.. Enumerable.Range(0, 1_000)];
        var big = new Dictionary<int, int[]> { [0] = [.. Enumerable.Range(100_000, 10_000)] };
        if (Part("keys"))
        {
            KeysPart(report, wideRoots);
        }

        if (Part("scale"))
        {
            ScalePart(report);
        }

        if (Part("big"))
        {
            // 1,000 closed roots, the first with 10,000 children.
            using var scene = new TreeScene(wideRoots, big, open: []);
            double rowBytes = MakeRowBytes(report, scene, "big_");
            Turns(report, scene, "open_10k", Key.Right, "close_10k", Key.Left, HeavySteps, HeavyWarm, rowBytes, expectFocus: 0);
            scene.CheckOpen(0);
        }

        if (Part("enabled"))
        {
            // The tree of "big" with linked checks and a function of the nodes that can be chosen (#1646).
            using var scene = new TreeScene(wideRoots, big, open: [], checks: true, enabled: CountedEnabled);
            double rowBytes = MakeRowBytes(report, scene, "enabled_");
            Turns(
                report,
                scene,
                "open_10k_enabled",
                Key.Right,
                "close_10k_enabled",
                Key.Left,
                HeavySteps,
                HeavyWarm,
                rowBytes,
                expectFocus: 0,
                countsEnabled: true
            );
            scene.CheckOpen(0);
            FirstOpens(report, wideRoots, big, rowBytes);
        }

        if (Part("series"))
        {
            SeriesPart(report, wideRoots);
        }

        if (Part("subtree"))
        {
            SubtreePart(report);
        }

        // 100 roots, the first open with 10,000 children, with checks.
        int[] checkRoots = [.. Enumerable.Range(0, 100)];
        if (Part("checks"))
        {
            using var scene = new TreeScene(checkRoots, big, open: [0], checks: true);
            scene.Settle();
            Checks(report, scene, "check_parent", downs: 0, HeavySteps, HeavyWarm, 10_001);
            Checks(report, scene, "check_child", downs: 1, Steps, Warm, 1);
            scene.Key(Key.Home, KeyModifiers.None);
            scene.Key(Key.Space, KeyModifiers.None);
            scene.Settle();
            Checks(report, scene, "check_child_full", downs: 1, HeavySteps, HeavyWarm, 9_999);
        }

        if (Part("unlinked"))
        {
            using var scene = new TreeScene(checkRoots, big, open: [0], checks: true, linked: false);
            Checks(report, scene, "check_child_unlinked", downs: 1, Steps, Warm, 1);
        }

        if (Part("chain"))
        {
            ChainPart(report);
        }

        if (Part("nodes"))
        {
            NodesPart(report);
        }

        return 0;
    }

    private static bool Part(string name) => _part is null || _part == name;

    // 1,000 roots of 10 children each, all open.
    private static void KeysPart(Report report, int[] wideRoots)
    {
        var wide = new Dictionary<int, int[]>();
        foreach (int root in wideRoots)
        {
            wide[root] = [.. Enumerable.Range(1_000 + (root * 10), 10)];
        }

        using var scene = new TreeScene(wideRoots, wide, open: wideRoots);
        report.Number("keys_rows", 11_000);
        double rowBytes = MakeRowBytes(report, scene);
        Down(report, scene, rowBytes);
        Turns(report, scene, "right_child", Key.Right, "left_parent", Key.Left, Steps, Warm, rowBytes, expectFocus: 0);
        scene.CheckOpen(1_000);
        Turns(report, scene, "close_small", Key.Left, "open_small", Key.Right, Steps, Warm, rowBytes, expectFocus: 0);
        scene.CheckOpen(1_000);
    }

    // The same toggle of a root with 10 children in trees of 11,000, 100,000, and 1,000,000 shown rows (row P02e3, design §3.4,
    // question 8): roots of 10 open children each, so that only the number of rows differs.
    private static void ScalePart(Report report)
    {
        foreach (int rows in (int[])[11_000, 100_000, 1_000_000])
        {
            int[] scaleRoots = [.. Enumerable.Range(0, rows / 11)];
            var scale = new Dictionary<int, int[]>();
            foreach (int root in scaleRoots)
            {
                scale[root] = [.. Enumerable.Range(10_000_000 + (root * 10), 10)];
            }

            using var scene = new TreeScene(scaleRoots, scale, open: scaleRoots);
            string name = "scale_" + rows.ToString(System.Globalization.CultureInfo.InvariantCulture);
            double rowBytes = MakeRowBytes(report, scene, name + "_");
            int collections = GC.CollectionCount(2);
            Turns(report, scene, name + "_close", Key.Left, name + "_open", Key.Right, HeavySteps, HeavyWarm, rowBytes, expectFocus: 0);
            report.Number(name + "_gen2_collections", GC.CollectionCount(2) - collections);
            scene.CheckOpen(scaleRoots.Length);
        }
    }

    // The open and the close of a root among 1,000 closed roots, with 1,000, 10,000, and 100,000 children (row P02e3, design §3.4,
    // "確かめ方"): the cost goes with the rows the step changes.
    private static void SeriesPart(Report report, int[] wideRoots)
    {
        foreach (int children in (int[])[1_000, 10_000, 100_000])
        {
            var tree = new Dictionary<int, int[]> { [0] = [.. Enumerable.Range(1_000_000, children)] };
            using var scene = new TreeScene(wideRoots, tree, open: []);
            string name = "series_" + children.ToString(System.Globalization.CultureInfo.InvariantCulture);
            double rowBytes = MakeRowBytes(report, scene, name + "_");
            Turns(report, scene, name + "_open", Key.Right, name + "_close", Key.Left, HeavySteps, HeavyWarm, rowBytes, expectFocus: 0);
            scene.CheckOpen(0);
        }
    }

    // 100 closed roots, the first with 100 children of 99 children each.
    private static void SubtreePart(Report report)
    {
        var deep = new Dictionary<int, int[]> { [0] = [.. Enumerable.Range(1_000, 100)] };
        for (int child = 0; child < 100; child++)
        {
            deep[1_000 + child] = [.. Enumerable.Range(100_000 + (child * 99), 99)];
        }

        using var scene = new TreeScene([.. Enumerable.Range(0, 100)], deep, open: []);
        scene.Bind();
        double rowBytes = MakeRowBytes(report, scene, "subtree_");
        Turns(report, scene, "expand_subtree", Key.E, "collapse_all", Key.W, HeavySteps, HeavyWarm, rowBytes, expectFocus: 0, KeyModifiers.Control);
        scene.CheckOpen(0);
        scene.Key(Key.E, KeyModifiers.Control);
        scene.Settle();
        scene.CheckOpen(101);
    }

    // A chain of 9 open nodes (0 to 8), whose last has two open children (9 and 10) with 1,000 children each.
    private static void ChainPart(Report report)
    {
        var chain = new Dictionary<int, int[]>();
        for (int k = 0; k < 8; k++)
        {
            chain[k] = [k + 1];
        }

        chain[8] = [9, 10];
        chain[9] = [.. Enumerable.Range(100_000, 1_000)];
        chain[10] = [.. Enumerable.Range(200_000, 1_000)];
        using var scene = new TreeScene([0], chain, open: [.. Enumerable.Range(0, 11)], sticky: true);
        Sticky(report, scene, MakeRowBytes(report, scene, "chain_"));
    }

    // The heap a node keeps, by kind and number of children. The first run of a kind grows the scopes' arena, which keeps its slots
    // (Arena<ScopeData> never shrinks): it runs once, not counted, before the counted runs, so that the counted ones reuse its slots, and
    // the slot's size is reported apart.
    private static void NodesPart(Report report)
    {
        _ = NodeBytes(100_000, "spliced");
        foreach (int children in (int[])[10_000, 100_000])
        {
            foreach (string kind in (string[])["made", "read", "spliced"])
            {
                string name = "nodes_" + kind + "_" + children.ToString(System.Globalization.CultureInfo.InvariantCulture);
                report.Number(name + "_bytes_per_node", NodeBytes(children, kind));
            }
        }

        EffectBytes(report, 100_000);
        foreach (int count in (int[])[10_000, 100_000])
        {
            HashEntryBytes(report, count);
            LengthsKeptBytes(report, count);
        }

        report.Number("scope_data_bytes", System.Runtime.CompilerServices.Unsafe.SizeOf<ScopeData>());
        long before = GC.GetAllocatedBytesForCurrentThread();
        var small = new Arena<ScopeData>(1);
        long middle = GC.GetAllocatedBytesForCurrentThread();
        var large = new Arena<ScopeData>(1_025);
        long after = GC.GetAllocatedBytesForCurrentThread();
        report.Number("scope_slot_bytes", ((after - middle) - (middle - before)) / 1_024.0);
        GC.KeepAlive(small);
        GC.KeepAlive(large);
    }

    // 40 roots with no children, then root 0 with the given children, below the viewport, so that its children's rows are made
    // only when scrolled to. The open set holds as many keys as root 0 has children: its children's keys when they are read, others
    // when not. The heap is read before the open set with root 0 in it is given, and after the set before is given back, which
    // closes root 0 and leaves its children's nodes without rows; both sets were made before the count.
    private static double NodeBytes(int children, string kind)
    {
        int[] keys = [.. Enumerable.Range(1_000_000, children)];
        var lists = new Dictionary<int, int[]> { [0] = keys };
        var spliced = new Dictionary<int, ListSignal<int, int>>();
        foreach (int k in keys)
        {
            lists[k] = [];
            if (kind == "spliced")
            {
                spliced[k] = Signal.CreateList<int, int>([], static item => item);
            }
        }

        int[] openKeys = kind == "made" ? [.. Enumerable.Range(5_000_000, children)] : keys;
        int[] roots = [.. Enumerable.Range(10, 40), 0];
        using var scene = new TreeScene(roots, lists, openKeys, listOf: k => spliced.GetValueOrDefault(k));
        IReadOnlySet<int> shut = scene.OpenSet;
        var open = new HashSet<int>(shut) { 0 };
        scene.CheckRows(41);
        int made = scene.Made;
        long before = GC.GetTotalMemory(forceFullCollection: true);
        scene.SetOpen(open);
        scene.Settle();
        scene.CheckRows(41 + children);
        scene.SetOpen(shut);
        scene.Settle();
        long closed = GC.GetTotalMemory(forceFullCollection: true);
        scene.CheckRows(41);
        if (scene.Made != made)
        {
            throw new InvalidOperationException($"The open and the close made {scene.Made - made} rows, not none.");
        }

        // Each read child has the effect that reads its list: a child added to the first child's list is a row once root 0 is open
        // again, and not one when the children were not read.
        scene.SetOpen(open);
        scene.Settle();
        if (kind == "spliced")
        {
            spliced[keys[0]].Splice(0, 0, [3_000_000]);
        }
        else
        {
            scene.SetChildren(keys[0], [3_000_000]);
        }

        scene.Settle();
        scene.CheckRows(41 + children + (kind == "made" ? 0 : 1));
        return (closed - before) / (double)children;
    }

    // An effect like a node's: made in a scope, its closure holding two references, it reads a signal of its own once. The scopes'
    // arena is grown by a first round of the same effects, disposed, so that the count holds the effects' objects alone.
    private static void EffectBytes(Report report, int count)
    {
        var signals = new Signal<int>[count];
        for (int i = 0; i < count; i++)
        {
            signals[i] = Signal.Create(i);
        }

        var holder = new EffectHolder();
        Scope.Dispose(Scope.Create(() => MakeEffects(holder, signals)));
        long before = GC.GetTotalMemory(forceFullCollection: true);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        ScopeHandle scope = Scope.Create(() => MakeEffects(holder, signals));
        long made = GC.GetAllocatedBytesForCurrentThread() - allocated;
        long after = GC.GetTotalMemory(forceFullCollection: true);
        report.Number("effect_bytes_per_effect", (after - before) / (double)count);
        report.Number("effect_allocated_bytes_per_effect", made / (double)count);
        if (holder.Sum != 2L * count * (count - 1) / 2)
        {
            throw new InvalidOperationException($"The effects read {holder.Sum}, not each signal once a round.");
        }

        Scope.Dispose(scope);
        GC.KeepAlive(signals);
    }

    private static void MakeEffects(EffectHolder holder, Signal<int>[] signals)
    {
        foreach (Signal<int> signal in signals)
        {
            Watch(holder, signal);
        }
    }

    private static void Watch(EffectHolder holder, Signal<int> signal) => _ = Effect.Create(() => holder.Sum += signal.Get());

    // An entry of the tree's key table (SegmentedHashMap<TKey, TreeNode>, here with an object for the node): the heap of a map of
    // the 41 roots' keys and that many more, less the map of the roots' keys alone.
    private static void HashEntryBytes(Report report, int count)
    {
        var node = new object();
        var map = new SegmentedHashMap<int, object>();
        foreach (int root in (int[])[.. Enumerable.Range(10, 40), 0])
        {
            _ = map.TryAdd(root, node);
        }

        long before = GC.GetTotalMemory(forceFullCollection: true);
        for (int i = 0; i < count; i++)
        {
            _ = map.TryAdd(1_000_000 + i, node);
        }

        long after = GC.GetTotalMemory(forceFullCollection: true);
        report.Number("hash_" + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_entry_bytes", (after - before) / (double)count);
        GC.KeepAlive(map);
    }

    // What the rows' length tree (LengthTree, which the list part keeps for the measured lengths) keeps after that many rows were
    // put in after 41 and taken out again: the lists it builds its new leaves in keep their room.
    private static void LengthsKeptBytes(Report report, int count)
    {
        var lengths = new LengthTree();
        lengths.Reset(41);
        long before = GC.GetTotalMemory(forceFullCollection: true);
        lengths.Insert(41, count);
        lengths.Remove(41, count);
        long after = GC.GetTotalMemory(forceFullCollection: true);
        report.Number("lengths_" + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_kept_bytes", after - before);
        GC.KeepAlive(lengths);
    }

    private sealed class EffectHolder
    {
        public long Sum;
    }

    // Down 40 times from Home, run after run.
    private static void Down(Report report, TreeScene scene, double rowBytes)
    {
        var steps = new Tally(Steps);
        int run = 0;
        for (int i = -Warm; steps.Inside.Count < Steps || steps.Made.Count < Steps; i++)
        {
            if (run == 0)
            {
                scene.Key(Key.Home, KeyModifiers.None);
                scene.Settle();
            }

            Stage stage = scene.Step(() => scene.Key(Key.Down, KeyModifiers.None));
            run = (run + 1) % 40;
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        // A run of 40 from Home ends on the 41st row: root 3's 7th child, under the three roots before it with 11 rows each.
        scene.CheckFocus(run == 0 ? 1_000 + 36 : -1, selected: 1);
        steps.Inside.Write(report, "down");
        steps.Made.Write(report, "down_making", rowBytes);
    }

    // Two keys by turns on the first row (with the first key's step on it and the second's on where it went), each step measured.
    private static void Turns(
        Report report,
        TreeScene scene,
        string first,
        Key firstKey,
        string second,
        Key secondKey,
        int count,
        int warm,
        double rowBytes,
        int expectFocus,
        KeyModifiers modifiers = KeyModifiers.None,
        bool countsEnabled = false
    )
    {
        long[] calls = new long[2];
        scene.Key(Key.Home, KeyModifiers.None);
        scene.ScrollTo(0);
        scene.Settle();
        var one = new Tally(count);
        var two = new Tally(count);
        for (int i = -warm; two.Inside.Count + two.Made.Count < count; i++)
        {
            bool forward = (i & 1) == 0;
            long before = _enabledCalls;
            Stage stage = scene.Step(() => scene.Key(forward ? firstKey : secondKey, modifiers));
            if (i >= 0)
            {
                (forward ? one : two).Add(stage);
                calls[forward ? 0 : 1] += _enabledCalls - before;
            }
        }

        scene.CheckFocus(expectFocus, selected: 1);
        foreach ((string name, Tally tally, long called) in new[] { (first, one, calls[0]), (second, two, calls[1]) })
        {
            tally.Inside.Write(report, name);
            tally.Made.Write(report, name + "_making", rowBytes);
            if (countsEnabled)
            {
                report.Number(name + "_is_enabled_calls", (double)called / (tally.Inside.Count + tally.Made.Count));
            }
        }
    }

    // All nodes can be chosen but one, which is never read; each call is counted.
    private static bool CountedEnabled(int k)
    {
        _enabledCalls++;
        return k != 100_005;
    }

    // The first open of the root with 10,000 children, each in a scene of its own with linked checks and a function of the nodes that
    // can be chosen: the step that reads the children (first_open_10k_enabled).
    private static void FirstOpens(Report report, int[] roots, Dictionary<int, int[]> children, double rowBytes)
    {
        int count = 20 * _repeat;
        var tally = new Tally(count);
        long calls = 0;
        for (int i = -3; i < count; i++)
        {
            using var scene = new TreeScene(roots, children, open: [], checks: true, enabled: CountedEnabled);
            scene.Key(Key.Home, KeyModifiers.None);
            scene.Settle();
            long before = _enabledCalls;
            Stage stage = scene.Step(() => scene.Key(Key.Right, KeyModifiers.None));
            if (i >= 0)
            {
                tally.Add(stage);
                calls += _enabledCalls - before;
            }
        }

        tally.Inside.Write(report, "first_open_10k_enabled");
        report.Number("first_open_10k_enabled_is_enabled_calls", (double)calls / count);
        tally.Made.Write(report, "first_open_10k_enabled_making", rowBytes);
    }

    // Space on a row by turns: the row is the downs-th below the first; after an odd number the set holds the keys given.
    private static void Checks(Report report, TreeScene scene, string name, int downs, int count, int warm, int keysAfterOdd)
    {
        scene.Key(Key.Home, KeyModifiers.None);
        for (int i = 0; i < downs; i++)
        {
            scene.Key(Key.Down, KeyModifiers.None);
        }

        scene.Settle();
        int before = scene.CheckedCount;
        var steps = new Tally(count);
        int presses = 0;
        for (int i = -warm; steps.Inside.Count + steps.Made.Count < count || (presses & 1) == 0; i++)
        {
            presses++;
            Stage stage = scene.Step(() => scene.Key(Key.Space, KeyModifiers.None));
            if (i >= 0)
            {
                steps.Add(stage);
            }

            int expected = (presses & 1) == 1 ? keysAfterOdd : before;
            if (scene.CheckedCount != expected)
            {
                throw new InvalidOperationException($"After {presses} presses {scene.CheckedCount} keys are checked, not {expected}.");
            }
        }

        // The last press checked; the next puts the set back.
        scene.Key(Key.Space, KeyModifiers.None);
        scene.Settle();
        steps.Inside.Write(report, name);
        steps.Made.Write(report, name + "_making");
        report.Number(name + "_checked_after", keysAfterOdd);
    }

    private static void Sticky(Report report, TreeScene scene, double rowBytes)
    {
        // Node 10's row is the 1,011th (rows 0 to 8 are the chain, 9 is node 9, 10 to 1,009 its children); it has pushed node 9's row
        // out of the stack's last place, 9 rows down, at this offset. The change is at a row's edge, so a step across it makes a row at
        // an end of the range; the steps inside node 10's children stay between two rows' edges and make none.
        float push = (1_010 - 9) * RowHeight;
        (string Name, float Low, float High, int LowRow, int HighRow)[] kinds =
        [
            ("sticky_change", push - 5, push + 5, 9, 10),
            ("sticky_same", push + 405, push + 415, 10, 10),
        ];
        foreach ((string name, float low, float high, int lowRow, int highRow) in kinds)
        {
            scene.ScrollTo(low);
            scene.Settle();
            var steps = new Tally(Steps);
            for (int i = -Warm; steps.Inside.Count + steps.Made.Count < Steps; i++)
            {
                float offset = (i & 1) == 0 ? high : low;
                Stage stage = scene.Step(() => scene.ScrollTo(offset));
                if (i >= 0)
                {
                    steps.Add(stage);
                }
            }

            scene.ScrollTo(low);
            scene.Settle();
            scene.CheckStuck(lowRow);
            scene.ScrollTo(high);
            scene.Settle();
            scene.CheckStuck(highRow);
            steps.Inside.Write(report, name);
            steps.Made.Write(report, name + "_making", rowBytes);
            report.Number(name + "_stuck", scene.StickyCount);
        }
    }

    // The bytes of making a row: scroll steps of one row from the top, each making a row past the range's end and dropping one before
    // its start; the median of the steps that made rows.
    private static double MakeRowBytes(Report report, TreeScene scene, string prefix = "")
    {
        var steps = new Tally(Steps);
        int at = 0;
        for (int i = -Warm; steps.Made.Count < Steps; i++)
        {
            if (at == 0 || at > 200)
            {
                scene.ScrollTo(0);
                scene.Settle();
                at = 1;
            }

            Stage stage = scene.Step(() => scene.ScrollTo(at * RowHeight));
            at++;
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        double bytes = steps.Made.RowBytes();
        report.Number(prefix + "make_row_bytes", bytes);
        steps.Made.Write(report, prefix + "scroll_making", bytes);
        scene.ScrollTo(0);
        scene.Settle();
        return bytes;
    }

    // The times of a step's stages, its bytes, and the rows it made.
    private readonly record struct Stage(double Input, double Layout, double Rest, long Bytes, int Made);

    // The steps of one kind, split by whether they made rows.
    private sealed class Tally(int steps)
    {
        public Figures Inside { get; } = new(steps);

        public Figures Made { get; } = new(steps);

        public void Add(Stage stage) => (stage.Made > 0 ? Made : Inside).Add(stage);
    }

    // At most a number of steps: the medians of their stages and of their whole, and their bytes and rows made.
    private sealed class Figures(int steps)
    {
        private readonly double[] _input = new double[steps];
        private readonly double[] _layout = new double[steps];
        private readonly double[] _rest = new double[steps];
        private readonly double[] _total = new double[steps];
        private readonly long[] _stepBytes = new long[steps];
        private readonly int[] _stepRows = new int[steps];
        private long _bytes;
        private long _made;

        public int Count { get; private set; }

        // The median of a step's bytes for each row it made.
        public double RowBytes()
        {
            double[] each = [.. Enumerable.Range(0, Count).Where(i => _stepRows[i] > 0).Select(i => (double)_stepBytes[i] / _stepRows[i])];
            Array.Sort(each);
            return each.Length == 0 ? 0 : each[each.Length / 2];
        }

        public void Add(Stage stage)
        {
            if (Count == _input.Length)
            {
                return;
            }

            _input[Count] = stage.Input;
            _layout[Count] = stage.Layout;
            _rest[Count] = stage.Rest;
            _total[Count] = stage.Input + stage.Layout + stage.Rest;
            _stepBytes[Count] = stage.Bytes;
            _stepRows[Count] = stage.Made;
            _bytes += stage.Bytes;
            _made += stage.Made;
            Count++;
        }

        // The medians in microseconds and the bytes a step; given the bytes of making a row, what is left of a step's bytes less its
        // rows': the median, the steps where something is left, and the most. With no bytes of a row, the most bytes of one step.
        public void Write(Report report, string name, double rowBytes = double.NaN)
        {
            report.Number(name + "_steps", Count);
            report.Number(name + "_input_us_p50", Median(_input));
            report.Number(name + "_layout_us_p50", Median(_layout));
            report.Number(name + "_rest_us_p50", Median(_rest));
            report.Number(name + "_us_p50", Median(_total));
            report.Number(name + "_bytes_per_step", Count == 0 ? 0 : (double)_bytes / Count);
            if (double.IsNaN(rowBytes))
            {
                report.Number(name + "_bytes_max", Count == 0 ? 0 : _stepBytes.Take(Count).Max());
                return;
            }

            report.Number(name + "_rows_per_step", Count == 0 ? 0 : (double)_made / Count);
            double[] left = [.. Enumerable.Range(0, Count).Select(i => _stepBytes[i] - (_stepRows[i] * rowBytes))];
            Array.Sort(left);
            report.Number(name + "_bytes_less_rows_p50", Count == 0 ? 0 : left[Count / 2]);
            report.Number(name + "_steps_with_bytes_left", left.Count(b => b > 0));
            report.Number(name + "_bytes_left_max", Count == 0 ? 0 : left[^1]);
        }

        private double Median(double[] values)
        {
            if (Count == 0)
            {
                return 0;
            }

            Array.Sort(values, 0, Count);
            return values[Count / 2];
        }
    }

    // The window with the tree, its input, and its clock.
    private sealed class TreeScene : IDisposable
    {
        private static readonly IReadOnlySignal<IReadOnlyList<int>> NoChildren = Signal.Create<IReadOnlyList<int>>(Array.Empty<int>());

        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly SelectionModel<int> _selection = new(SelectionMode.Extended);
        private readonly Signal<IReadOnlySet<int>> _expanded;
        private readonly Signal<IReadOnlySet<int>>? _checked;
        private readonly Dictionary<int, IReadOnlySignal<IReadOnlyList<int>>> _children = [];

        // The key of each row, by its node's slot (as in ListBoxCost.cs).
        private readonly Dictionary<int, int> _rowKeys = [];
        private Element _box;
        private ScrollState? _scroll;
        private int _made;

        public TreeScene(
            int[] roots,
            Dictionary<int, int[]> children,
            int[] open,
            bool checks = false,
            bool linked = true,
            bool sticky = false,
            Func<int, IReadOnlySignal<IReadOnlyList<int>>?>? listOf = null,
            Func<int, bool>? enabled = null
        )
        {
            foreach ((int k, int[] list) in children)
            {
                _children[k] = listOf?.Invoke(k) ?? Signal.Create<IReadOnlyList<int>>(list);
            }

            _expanded = Signal.Create<IReadOnlySet<int>>(new HashSet<int>(open));
            _checked = checks ? Signal.Create<IReadOnlySet<int>>(new HashSet<int>()) : null;
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English strings, which the primitives' scroll bars read for their names (PR #1377): without them a part that
                    // puts a bar on its box throws while it is made.
                    Func<Element> view = () =>
                    {
                        var options = new TreeOptions<int, int>
                        {
                            Checked = _checked,
                            LinkChecks = linked,
                            StickyAncestors = sticky,
                            IsEnabled = enabled,
                        };
                        _box = Tree(
                                Signal.Create<IReadOnlyList<int>>(roots),
                                static k => k,
                                k => _children.TryGetValue(k, out IReadOnlySignal<IReadOnlyList<int>>? list) ? list : NoChildren,
                                children.ContainsKey,
                                _expanded,
                                _selection,
                                static _ => "node",
                                MakeRow,
                                options
                            )
                            .Width(320)
                            .Height(400);
                        return Column(_box);
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), view).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(400, 420), 1);
            Frame();
            _scroll = _tree.ScrollStateOf(_box.Node) ?? throw new InvalidOperationException("The tree has no scroll state.");
            _ = _tree.MainWindow.Focus.Focus(_box.Node);
            Settle();
        }

        public int StickyCount => _tree.VirtualHostOf(_box.Node)?.StickyCount ?? 0;

        public int CheckedCount => _checked?.Peek().Count ?? 0;

        // Binds tree::ExpandSubtree to Control+E and tree::CollapseAll to Control+W in the tree's context.
        public void Bind()
        {
            const string Context = PrimitiveKeyBindings.ListBoxContext + " && " + PrimitiveKeyBindings.TreeContext;
            _ = _tree.MainWindow.Keymap.Bind("ctrl-e", new TreeActions.ExpandSubtree(), Context);
            _ = _tree.MainWindow.Keymap.Bind("ctrl-w", new TreeActions.CollapseAll(), Context);
        }

        // One step: the input, the materialization and layout, and the rest of the frame with any frame it asked for after it.
        public Stage Step(Action input)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int made = _made;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            input();
            long t1 = Stopwatch.GetTimestamp();
            _ = _tree.Materialize(0);
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            _tree.TellWatchersAfterLayout();
            _tree.PublishLayoutValues();
            long t2 = Stopwatch.GetTimestamp();
            _scheduler.Drop();
            _frames.RunFrame();
            for (int extra = 0; extra < 4 && _scheduler.Run(); extra++) { }

            long t3 = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return new Stage(
                Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds,
                bytes,
                _made - made
            );
        }

        public void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Drop();
            _frames.RunFrame();
        }

        // Runs the frames asked for until none is, at most 8.
        public void Settle()
        {
            Frame();
            for (int i = 0; i < 8 && _scheduler.Run(); i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }
        }

        public void Key(Key key, KeyModifiers modifiers)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
        }

        public void ScrollTo(float offset) => _scroll!.ScrollTo(new Vector2(0, offset));

        // The focused row is the key's (any row for -1), and that many keys are selected.
        public void CheckFocus(int key, int selected)
        {
            int focused = FocusedKey();
            if ((key >= 0 && focused != key) || focused < 0 || _selection.Count != selected)
            {
                throw new InvalidOperationException(
                    $"The focus is on {focused} with {_selection.Count} keys selected, not on {key} with {selected}."
                );
            }
        }

        // The tree shows that many rows.
        public void CheckRows(int count)
        {
            int rows = _tree.VirtualHostOf(_box.Node)!.Count;
            if (rows != count)
            {
                throw new InvalidOperationException($"The tree shows {rows} rows, not {count}.");
            }
        }

        public IReadOnlySet<int> OpenSet => _expanded.Peek();

        public int Made => _made;

        // Gives the tree another open set, as an app that writes its own does.
        public void SetOpen(IReadOnlySet<int> set) => _expanded.Set(set);

        // Sets a node's children, which the scene made as a signal of its own.
        public void SetChildren(int key, int[] list) => ((Signal<IReadOnlyList<int>>)_children[key]).Set(list);

        // That many nodes are open.
        public void CheckOpen(int count)
        {
            if (_expanded.Peek().Count != count)
            {
                throw new InvalidOperationException($"{_expanded.Peek().Count} nodes are open, not {count}.");
            }
        }

        // The deepest row that stays is the key's, under 9 ancestors that stay.
        public void CheckStuck(int key)
        {
            IVirtualHost host = _tree.VirtualHostOf(_box.Node)!;
            NodeHandle last = host.StickyCount == 10 ? host.StickyRow(9, out _) : default;
            if (last.IsNone || !_rowKeys.TryGetValue(last.Index, out int found) || found != key)
            {
                throw new InvalidOperationException($"{host.StickyCount} rows stay, the deepest not node {key}'s.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private int FocusedKey()
        {
            for (NodeHandle at = _tree.MainWindow.Focus.Focused; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
            {
                if (_rowKeys.TryGetValue(at.Index, out int k) && _tree.Nodes.GetRef(at).Parent == _box.Node)
                {
                    return k;
                }
            }

            return -1;
        }

        private Element MakeRow(TreeRowLook<int> look)
        {
            _made++;
            IReadOnlySignal<bool> selected = look.IsSelected;
            IReadOnlySignal<CheckState>? check = look.Check;
            Element row = Box()
                .Height(RowHeight)
                .Padding(look.Level * 12, 0, 0, 0)
                .Background(
                    Computed.Create(() =>
                        new Paint(
                            check?.Get() switch
                            {
                                CheckState.Checked => Color.FromRgb(0x2F5A3F),
                                CheckState.Mixed => Color.FromRgb(0x3F5A4F),
                                _ => selected.Get() ? Color.FromRgb(0x3F4A66) : Color.FromRgb(0x2B3245),
                            }
                        )
                    )
                )
                .Focused(new PaintStyle { Background = Color.FromRgb(0x4F5A76) });
            _rowKeys[row.Node.Index] = look.Item.Get();
            return row;
        }
    }

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Drop() => _callback = null;

        // Runs the frame asked for, if any; whether there was one.
        public bool Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
            return callback is not null;
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
