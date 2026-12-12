using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The tree's rows as one list signal (row P02e3, design §13.1, "ツリーの行", questions 6, 7, 19, and 20): opening, closing, and changes
// of the lists of children replace only the rows they change, and the rows stay those the nodes give.
public sealed class TreeSpliceTests
{
    /// <summary>
    /// Random opening, closing, and changes of the lists of children, a list signal's splices and a signal's new lists, moves of nodes
    /// between lists in one batch included, leave the tree's rows those of the nodes, with their levels, places, and counts, and keep
    /// the row of a node that stays shown at its level.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree, tall enough to make every row, of 6 roots in a list signal, each node with 0 to 4 children; the lists of nodes with an
    ///   even number are list signals, the others signals of lists. A third of the nodes with children open. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 80 steps, each one of: open or close a random node (the app writes a new hash set); remove a random range of a random list of
    ///   children and insert new nodes; move a random node with the nodes below it to another list in one batch; replace a signal's
    ///   list with the same nodes in another order. Settle after each.
    ///
    /// Expected:
    /// - After each step the made rows, in the list's order, are the shown nodes in the order of the tree with their levels; each
    ///   shown node's place among its siblings and its parent's count are those of the nodes; and each node shown before and after
    ///   the step at the same level has the row's node it had.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task RandomChanges_RowsAreTheNodes(int seed)
    {
        var random = new Random(seed);
        int next = 0;
        var kids = new Dictionary<string, List<string>>();
        var lists = new Dictionary<string, ListSignal<string, string>>();
        var signals = new Dictionary<string, Signal<IReadOnlyList<string>>>();
        var openKeys = new HashSet<string>();
        string NewNode(int depth)
        {
            string key = $"n{next++}";
            kids[key] = [];
            if (depth < 3)
            {
                for (int i = random.Next(5); i > 0; i--)
                {
                    kids[key].Add(NewNode(depth + 1));
                }

                if (kids[key].Count > 0 && random.Next(3) == 0)
                {
                    _ = openKeys.Add(key);
                }
            }

            return key;
        }

        var roots = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            roots.Add(NewNode(0));
        }

        kids["root"] = roots;
        bool IsSpliced(string key) => key == "root" || int.Parse(key.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture) % 2 == 0;
        IReadOnlySignal<IReadOnlyList<string>> ListOf(string key)
        {
            if (IsSpliced(key))
            {
                if (!lists.TryGetValue(key, out ListSignal<string, string>? list))
                {
                    list = lists[key] = Signal.CreateList<string, string>([.. kids[key]], static s => s);
                }

                return list;
            }

            if (!signals.TryGetValue(key, out Signal<IReadOnlyList<string>>? signal))
            {
                signal = signals[key] = Signal.Create<IReadOnlyList<string>>([.. kids[key]]);
            }

            return signal;
        }

        // Writes a list of children to its list or signal, by a splice for a list signal.
        void Replace(string parent, int start, int remove, string[] insert)
        {
            IReadOnlySignal<IReadOnlyList<string>> target = ListOf(parent);
            kids[parent].RemoveRange(start, remove);
            kids[parent].InsertRange(start, insert);
            if (target is ListSignal<string, string> list)
            {
                list.Splice(start, remove, insert);
            }
            else
            {
                ((Signal<IReadOnlyList<string>>)target).Set([.. kids[parent]]);
            }
        }

        Signal<IReadOnlySet<string>> expanded = Signal.Create<IReadOnlySet<string>>(new HashSet<string>(openKeys));
        var selection = new SelectionModel<string>(SelectionMode.Extended);
        var names = new Dictionary<NodeHandle, string>();
        var rows = new Dictionary<string, Element>();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = Tree(
                    ListOf("root"),
                    static s => s,
                    ListOf,
                    s => kids[s].Count > 0,
                    expanded,
                    selection,
                    static s => s,
                    look =>
                    {
                        Element row = Box().Width(200).Height(20);
                        names[row.Node] = look.Item.Get();
                        rows[look.Item.Get()] = row;
                        return row;
                    }
                )
                .Width(200)
                .Height(20_000);
            return box;
        });
        _ = app.PumpAndSettle();

        // The shown nodes in the tree's order, with their levels, places, parents' counts, and parents.
        List<(string Key, int Level, int Place, int Count, string Parent)> Shown()
        {
            var shown = new List<(string, int, int, int, string)>();
            void Walk(string parent, int level)
            {
                List<string> children = kids[parent];
                for (int i = 0; i < children.Count; i++)
                {
                    shown.Add((children[i], level, i + 1, children.Count, parent));
                    if (openKeys.Contains(children[i]))
                    {
                        Walk(children[i], level + 1);
                    }
                }
            }

            Walk("root", 1);
            return shown;
        }

        Dictionary<string, (int Level, NodeHandle Row)> before = [];
        for (int step = 0; step < 80; step++)
        {
            int kind = random.Next(4);
            string[] parents = [.. kids.Keys.Where(k => k == "root" || Shown().Any(s => s.Key == k))];
            string parent = parents[random.Next(parents.Length)];
            if (kind == 0)
            {
                string[] candidates = [.. kids.Keys.Where(k => k != "root" && kids[k].Count > 0)];
                string node = candidates[random.Next(candidates.Length)];
                _ = openKeys.Add(node) || openKeys.Remove(node);
                expanded.Set(new HashSet<string>(openKeys));
            }
            else if (kind == 1)
            {
                int start = random.Next(kids[parent].Count + 1);
                int remove = random.Next(Math.Min(3, kids[parent].Count - start) + 1);
                string[] insert = [.. Enumerable.Range(0, random.Next(4)).Select(_ => NewNode(2))];

                // The new nodes that open come in the same batch as the set that opens them.
                ReactiveRuntime.Batch(() =>
                {
                    Replace(parent, start, remove, insert);
                    expanded.Set(new HashSet<string>(openKeys));
                });
            }
            else if (kind == 2)
            {
                // A node moves, with the nodes below it, to a list that is not below it.
                string[] movable = [.. kids.Where(p => p.Value.Count > 0).Select(p => p.Key)];
                string from = movable[random.Next(movable.Length)];
                int at = random.Next(kids[from].Count);
                string node = kids[from][at];
                var below = new HashSet<string>();
                void Below(string k)
                {
                    _ = below.Add(k);
                    kids[k].ForEach(Below);
                }

                Below(node);
                string[] targets = [.. kids.Keys.Where(k => !below.Contains(k) && k != from)];
                if (targets.Length > 0)
                {
                    string to = targets[random.Next(targets.Length)];
                    ReactiveRuntime.Batch(() =>
                    {
                        Replace(to, random.Next(kids[to].Count + 1), 0, [node]);
                        Replace(from, kids[from].IndexOf(node), 1, []);
                    });
                }
            }
            else if (!IsSpliced(parent) && kids[parent].Count > 1)
            {
                string[] shuffled = [.. kids[parent].OrderBy(_ => random.Next())];
                Replace(parent, 0, kids[parent].Count, shuffled);
            }

            _ = app.PumpAndSettle();

            List<(string Key, int Level, int Place, int Count, string Parent)> shown = Shown();
            IVirtualHost host = app.Tree.VirtualHostOf(box.Node)!;
            var made = new SortedDictionary<int, string>();
            for (NodeHandle row = app.Tree.Nodes.GetRef(box.Node).FirstChild; !row.IsNone; row = app.Tree.Nodes.GetRef(row).NextSibling)
            {
                if (host.LaysOut(row, out int index))
                {
                    made[index] = names[row];
                }
            }

            Assert.Equal(shown.Select(s => s.Key), made.Values);
            AccessibilityTree tree = app.AccessibilityTree();
            foreach ((string key, int level, int place, int count, string _) in shown.Where((_, i) => i % 7 == step % 7))
            {
                AccessibilityNodeInfo info = app.AccessibilityOf(rows[key]);
                Assert.Equal((key, level, place, count), (key, info.Level, info.PositionInSet, tree.Find(rows[key].Node)!.Parent!.SizeOfSet));
            }

            foreach ((string key, int level, _, _, _) in shown)
            {
                if (before.TryGetValue(key, out (int Level, NodeHandle Row) was) && was.Level == level)
                {
                    Assert.Equal(was.Row, rows[key].Node);
                }
            }

            before = shown.ToDictionary(s => s.Key, s => (s.Level, rows[s.Key].Node));
        }
    }
}
