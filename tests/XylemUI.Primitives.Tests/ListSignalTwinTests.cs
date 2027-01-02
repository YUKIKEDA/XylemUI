using System.Numerics;
using System.Text;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The parts over list signals against the same parts given whole lists again (row P02e3, design §3.4, "確かめ方", the line of
// Primitives): after each change the selection, the focus, the stop of Tab, the places and counts assistive technology reads, and the
// ancestors that stay are the same.
public sealed class ListSignalTwinTests
{
    private static readonly (Key Key, KeyModifiers Modifiers)[] ListKeys =
    [
        (Key.Down, KeyModifiers.None),
        (Key.Up, KeyModifiers.None),
        (Key.Down, KeyModifiers.Shift),
        (Key.Down, KeyModifiers.Control),
        (Key.Space, KeyModifiers.Control),
        (Key.Space, KeyModifiers.None),
        (Key.Home, KeyModifiers.None),
        (Key.End, KeyModifiers.None),
        (Key.PageDown, KeyModifiers.None),
    ];

    private static readonly (Key Key, KeyModifiers Modifiers)[] TreeKeys =
    [
        .. ListKeys,
        (Key.Right, KeyModifiers.None),
        (Key.Left, KeyModifiers.None),
    ];

    /// <summary>
    /// A list box over a list signal and a list box given the whole list again after each change agree after random splices, moves
    /// in one batch, and keys: in the selection, its anchor, the focus, the stop of Tab, the scroll position, the rows made, and the
    /// places and counts assistive technology reads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two extended list boxes 200 high with rows 20 high, one over a list signal of 60 items, one over a signal of a list of the
    ///   same items; the first row focused in each. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 60 steps: a random splice (0 to 5 items removed, 0 to 5 new ones inserted) or a move of 1 to 3 items in one batch, written
    ///   to the list signal by Splice and to the signal as the whole list in the same batch; then 1 to 3 random keys among Down, Up,
    ///   Shift+Down, Ctrl+Down, Ctrl+Space, Space, Home, End, and PageDown, pressed in both. Settle after each.
    ///
    /// Expected:
    /// - After each step the two agree in all those.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ListBox_RandomSplicesAndKeys_MatchTheWholeList(int seed)
    {
        var random = new Random(seed);
        int next = 0;
        var model = Enumerable.Range(0, 60).Select(_ => $"i{next++}").ToList();
        ListSignal<string, string> spliced = Signal.CreateList<string, string>([.. model], static s => s);
        Signal<IReadOnlyList<string>> whole = Signal.Create<IReadOnlyList<string>>([.. model]);
        var a = new Side();
        var b = new Side();
        await using HeadlessApp appA = await a.StartAsync(() => ListBox(spliced, a.Selection, look => a.Look(look.Item.Get())));
        await using HeadlessApp appB = await b.StartAsync(() =>
            ListBox<string, string>(whole, static s => s, b.Selection, look => b.Look(look.Item.Get()))
        );
        a.FocusFirst(model[0]);
        b.FocusFirst(model[0]);

        for (int step = 0; step < 60; step++)
        {
            ReactiveRuntime.Batch(() =>
            {
                if (random.Next(3) == 0 && model.Count > 3)
                {
                    int count = 1 + random.Next(3);
                    int from = random.Next(model.Count - count + 1);
                    string[] moved = [.. model.GetRange(from, count)];
                    model.RemoveRange(from, count);
                    spliced.Splice(from, count, []);
                    int to = random.Next(model.Count + 1);
                    model.InsertRange(to, moved);
                    spliced.Splice(to, 0, moved);
                }
                else
                {
                    int start = random.Next(model.Count + 1);
                    int remove = random.Next(Math.Min(5, model.Count - start) + 1);
                    string[] insert = [.. Enumerable.Range(0, random.Next(6)).Select(_ => $"i{next++}")];
                    model.RemoveRange(start, remove);
                    model.InsertRange(start, insert);
                    spliced.Splice(start, remove, insert);
                }

                whole.Set([.. model]);
            });
            Press(random, ListKeys, a, b);

            Same(step, b.State(model, outline: false), a.State(model, outline: false));
        }
    }

    /// <summary>
    /// A list box with groups over a list signal and one given the whole list again after each change agree after random splices
    /// and keys, as the list box without groups does, and in the groups' places and counts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two extended list boxes with groups, as in the test without groups, over 60 items "gG-N" in runs of groups g0 to g3; an
    ///   item's group is the part before the dash. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 60 steps: a random splice (0 to 5 items removed, 0 to 5 new ones inserted, each of its neighbor's group and now and then of
    ///   a random one), written to both as in the test without groups; then 1 to 3 random keys pressed in both. Settle after each.
    ///
    /// Expected:
    /// - After each step the two agree in the selection, its anchor, the focus, the stop of Tab, the scroll position, the rows made,
    ///   the places and counts of the items, and the groups' nodes with their names and counts.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task GroupedListBox_RandomSplicesAndKeys_MatchTheWholeList(int seed)
    {
        var random = new Random(seed);
        int next = 0;
        static string GroupOf(string s) => s[..s.IndexOf('-', StringComparison.Ordinal)];
        var model = Enumerable.Range(0, 60).Select(i => $"g{i / 15}-{next++}").ToList();
        ListSignal<string, string> spliced = Signal.CreateList<string, string>([.. model], static s => s);
        Signal<IReadOnlyList<string>> whole = Signal.Create<IReadOnlyList<string>>([.. model]);
        var a = new Side();
        var b = new Side();
        await using HeadlessApp appA = await a.StartAsync(() =>
            ListBox(spliced, a.Selection, look => a.Look(look.Item.Get()), GroupOf, group => a.Header(group))
        );
        await using HeadlessApp appB = await b.StartAsync(() =>
            ListBox<string, string, string>(whole, static s => s, b.Selection, look => b.Look(look.Item.Get()), GroupOf, group => b.Header(group))
        );
        a.FocusFirst(model[0]);
        b.FocusFirst(model[0]);

        for (int step = 0; step < 60; step++)
        {
            ReactiveRuntime.Batch(() =>
            {
                int start = random.Next(model.Count + 1);
                int remove = random.Next(Math.Min(5, model.Count - start) + 1);
                string group = start > 0 ? GroupOf(model[start - 1]) : "g0";
                string[] insert = new string[random.Next(6)];
                for (int i = 0; i < insert.Length; i++)
                {
                    if (random.Next(6) == 0)
                    {
                        group = $"g{random.Next(4)}";
                    }

                    insert[i] = $"{group}-{next++}";
                }

                model.RemoveRange(start, remove);
                model.InsertRange(start, insert);
                spliced.Splice(start, remove, insert);
                whole.Set([.. model]);
            });
            Press(random, ListKeys, a, b);
            _ = a.App.TakeExceptions();
            _ = b.App.TakeExceptions();

            Same(step, b.State(model, outline: true), a.State(model, outline: true));
        }
    }

    /// <summary>
    /// A tree whose lists of nodes are list signals and one whose lists are given whole again after each change agree after random
    /// opening, closing, changes of the lists, moves between lists, keys, and scrolls: in the selection, the focus, the stop of Tab,
    /// the scroll position, the rows made, the levels, places, and counts assistive technology reads, and the ancestors that stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two extended trees 200 high with rows 20 high and StickyAncestors, of 5 roots with up to 4 children to the third level; the
    ///   lists of one are list signals and of the other signals of lists; each with its own open nodes' set, which the steps write
    ///   to both. The first row focused in each. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 60 steps, each one of: open or close a random node; remove up to 2 and insert up to 3 new nodes in a random list; move a node
    ///   to another list that is not below it, in one batch. Each list is written to the list signal by Splice and to the signal as
    ///   the whole list, in the same batch. Then 1 to 3 random keys (those of the list box, Right, and Left), pressed in both, and a
    ///   scroll of both to a random position. Settle after each.
    ///
    /// Expected:
    /// - After each step the two agree in all those.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Tree_RandomChangesAndKeys_MatchTheWholeLists(int seed)
    {
        var random = new Random(seed);
        int next = 0;
        var kids = new Dictionary<string, List<string>>();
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

                if (kids[key].Count > 0 && random.Next(2) == 0)
                {
                    _ = openKeys.Add(key);
                }
            }

            return key;
        }

        kids["root"] = [.. Enumerable.Range(0, 5).Select(_ => NewNode(0))];
        var lists = new Dictionary<string, ListSignal<string, string>>();
        var signals = new Dictionary<string, Signal<IReadOnlyList<string>>>();
        ListSignal<string, string> ListOf(string key) =>
            lists.TryGetValue(key, out ListSignal<string, string>? list)
                ? list
                : lists[key] = Signal.CreateList<string, string>([.. kids[key]], static s => s);
        Signal<IReadOnlyList<string>> SignalOf(string key) =>
            signals.TryGetValue(key, out Signal<IReadOnlyList<string>>? signal)
                ? signal
                : signals[key] = Signal.Create<IReadOnlyList<string>>([.. kids[key]]);
        void Replace(string parent, int start, int remove, string[] insert)
        {
            _ = ListOf(parent);
            _ = SignalOf(parent);
            kids[parent].RemoveRange(start, remove);
            kids[parent].InsertRange(start, insert);
            lists[parent].Splice(start, remove, insert);
            signals[parent].Set([.. kids[parent]]);
        }

        // Each tree writes its own open nodes' set with Right and Left; the steps write both.
        Signal<IReadOnlySet<string>> expandedA = Signal.Create<IReadOnlySet<string>>(new HashSet<string>(openKeys));
        Signal<IReadOnlySet<string>> expandedB = Signal.Create<IReadOnlySet<string>>(new HashSet<string>(openKeys));
        void SetOpen()
        {
            expandedA.Set(new HashSet<string>(openKeys));
            expandedB.Set(new HashSet<string>(openKeys));
        }

        var options = new TreeOptions<string, string> { StickyAncestors = true };
        var a = new Side();
        var b = new Side();
        await using HeadlessApp appA = await a.StartAsync(() =>
            Tree<string, string>(
                ListOf("root"),
                static s => s,
                ListOf,
                s => kids[s].Count > 0,
                expandedA,
                a.Selection,
                static s => s,
                look => a.Look(look.Item.Get()),
                options
            )
        );
        await using HeadlessApp appB = await b.StartAsync(() =>
            Tree<string, string>(
                SignalOf("root"),
                static s => s,
                SignalOf,
                s => kids[s].Count > 0,
                expandedB,
                b.Selection,
                static s => s,
                look => b.Look(look.Item.Get()),
                options
            )
        );
        a.FocusFirst(kids["root"][0]);
        b.FocusFirst(kids["root"][0]);

        // The shown nodes in the tree's order.
        List<string> Shown()
        {
            var shown = new List<string>();
            void Walk(string parent)
            {
                foreach (string child in kids[parent])
                {
                    shown.Add(child);
                    if (openKeys.Contains(child))
                    {
                        Walk(child);
                    }
                }
            }

            Walk("root");
            return shown;
        }

        for (int step = 0; step < 60; step++)
        {
            int kind = random.Next(3);
            if (kind == 0)
            {
                string[] candidates = [.. kids.Keys.Where(k => k != "root" && kids[k].Count > 0)];
                string node = candidates[random.Next(candidates.Length)];
                _ = openKeys.Add(node) || openKeys.Remove(node);
                SetOpen();
            }
            else if (kind == 1)
            {
                string[] parents = [.. kids.Keys.Where(k => k == "root" || Shown().Contains(k))];
                string parent = parents[random.Next(parents.Length)];
                int start = random.Next(kids[parent].Count + 1);
                int remove = random.Next(Math.Min(2, kids[parent].Count - start) + 1);
                string[] insert = [.. Enumerable.Range(0, random.Next(4)).Select(_ => NewNode(2))];
                ReactiveRuntime.Batch(() =>
                {
                    Replace(parent, start, remove, insert);
                    SetOpen();
                });
            }
            else
            {
                string[] movable = [.. kids.Where(p => p.Value.Count > 0).Select(p => p.Key)];
                string from = movable[random.Next(movable.Length)];
                string node = kids[from][random.Next(kids[from].Count)];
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

            Press(random, TreeKeys, a, b);
            float offset = random.Next(0, Math.Max(1, (Shown().Count * 20) - 200));
            a.ScrollTo(offset);
            b.ScrollTo(offset);

            List<string> all = [.. kids.Keys.Where(k => k != "root").Order(StringComparer.Ordinal)];
            Same(step, b.State(all, outline: false), a.State(all, outline: false));
        }
    }

    // The two states are equal; the message names the step.
    private static void Same(int step, string expected, string actual) => Assert.True(expected == actual, $"Step {step}:\n{expected}\nbut\n{actual}");

    // Presses the same 1 to 3 random keys in both, settling after each.
    private static void Press(Random random, (Key Key, KeyModifiers Modifiers)[] keys, Side a, Side b)
    {
        _ = a.App.PumpAndSettle();
        _ = b.App.PumpAndSettle();
        for (int i = random.Next(1, 4); i > 0; i--)
        {
            (Key key, KeyModifiers modifiers) = keys[random.Next(keys.Length)];
            _ = a.App.Keyboard.Press(key, modifiers);
            _ = b.App.Keyboard.Press(key, modifiers);
            _ = a.App.PumpAndSettle();
            _ = b.App.PumpAndSettle();
        }
    }

    // One of the two parts: its app, its box, its selection, and the rows its looks made, by name.
    private sealed class Side
    {
        private readonly Dictionary<NodeHandle, string> _names = [];
        private readonly Dictionary<string, NodeHandle> _rows = [];

        public HeadlessApp App { get; private set; } = null!;

        public Element Box { get; private set; }

        public SelectionModel<string> Selection { get; } = new(SelectionMode.Extended);

        public async Task<HeadlessApp> StartAsync(Func<Element> part)
        {
            App = await HeadlessApp.StartAsync(() =>
            {
                Box = part().Width(200).Height(200);
                return Box;
            });
            _ = App.PumpAndSettle();
            return App;
        }

        public Element Look(string item)
        {
            Element row = Box().Width(200).Height(20);
            _names[row.Node] = item;
            _rows[item] = row.Node;
            return row;
        }

        public Element Header(string group)
        {
            Element header = Box().Width(200).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Name = group });
            _names[header.Node] = "h:" + group;
            return header;
        }

        public void FocusFirst(string item)
        {
            Assert.True(App.Tree.MainWindow.Focus.Focus(_rows[item]));
            _ = App.PumpAndSettle();
        }

        public void ScrollTo(float offset)
        {
            App.Tree.ScrollStateOf(Box.Node)!.ScrollTo(new Vector2(0, offset));
            _ = App.PumpAndSettle();
        }

        // What the two must agree in, as text: the selection in the items' order, its count and anchor, the focus, the stop of Tab,
        // the scroll position, and each row made by index with its level, place, and count, and the rows that stay.
        public string State(List<string> items, bool outline)
        {
            var text = new StringBuilder();
            _ = text.Append("selected ")
                .AppendJoin(' ', Selection.SelectedKeys(items, static s => s))
                .Append(" (")
                .Append(Selection.Count)
                .Append(')');
            _ = text.Append(" anchor ").Append(Selection.TryGetAnchor(out string? anchor) ? anchor : "-");
            _ = text.Append(" focus ").Append(NameOf(App.Tree.MainWindow.Focus.Focused));
            _ = text.Append(" scroll ").Append(App.Tree.ScrollStateOf(Box.Node)!.Offset.Get().Y);
            _ = text.AppendLine();
            IVirtualHost host = App.Tree.VirtualHostOf(Box.Node)!;
            AccessibilityTree tree = App.AccessibilityTree();
            string stop = App.Tree.Nodes.GetRef(Box.Node).Input is { TabStop: true } ? "box" : "-";
            var made = new SortedDictionary<int, string>();
            for (NodeHandle row = App.Tree.Nodes.GetRef(Box.Node).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
            {
                if (!host.LaysOut(row, out int index))
                {
                    continue;
                }

                string name = NameOf(row);
                if (App.Tree.Nodes.GetRef(row).Input is { TabStop: true })
                {
                    stop = name;
                }

                AccessibilityNode? node = tree.Find(row);
                made[index] = node is null ? name : $"{name} level {node.Level} place {node.PositionInSet} of {node.Parent?.SizeOfSet}";
            }

            _ = text.Append("tab ").AppendLine(stop);
            foreach ((int index, string row) in made)
            {
                _ = text.Append(index).Append(' ').AppendLine(row);
            }

            for (int slot = 0; slot < host.StickyCount; slot++)
            {
                _ = text.Append("stays ").AppendLine(NameOf(host.StickyRow(slot, out _)));
            }

            if (outline)
            {
                foreach (AccessibilityNode group in tree.Find(Box.Node)!.Outline)
                {
                    _ = text.Append("group ").Append(group.Name).Append(' ').Append(group.OutlineCount).AppendLine();
                }
            }

            return text.ToString();
        }

        // The name of a row, of the node its look made, or of the nearest such node above; "-" for none.
        private string NameOf(NodeHandle node)
        {
            for (NodeHandle at = node; !at.IsNone && App.Tree.Nodes.IsAlive(at); at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (_names.TryGetValue(at, out string? name))
                {
                    return name;
                }

                NodeHandle first = App.Tree.Nodes.GetRef(at).FirstChild;
                if (!first.IsNone && _names.TryGetValue(first, out name))
                {
                    return name;
                }
            }

            return "-";
        }
    }
}
