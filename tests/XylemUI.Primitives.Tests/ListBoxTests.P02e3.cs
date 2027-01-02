using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The list box of a list signal (row P02e3, design §3.4, "並びの一部の差し替え", and §13.1, "大きいツリーの開け閉め"): the keys a
// batch removes leave the selection when it ends, a key put back keeps its row and the focus, and a move by keys reads the list's
// version.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// The selected keys a batch removes leave the selection when it ends, the anchor among them; a key the batch puts back stays
    /// selected, keeps its row, and keeps the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of the mode Multiple over a list signal of i0 to i99; i3, i5, and i7 selected, i7 last (the anchor); i5 focused.
    ///
    /// Steps:
    /// - In one batch, remove i3 to i7 and put i5 back first; settle.
    ///
    /// Expected:
    /// - Inside the batch the selection still holds all three. After it, the selection is i5 alone, there is no anchor, i5 is the first
    ///   item, its row's node is the one it had, and it has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_RemovedSelectedKeys_LeaveTheSelectionWhenTheBatchEnds()
    {
        ListSignal<string, string> items = Signal.CreateList<string, string>([.. Enumerable.Range(0, 100).Select(i => $"i{i}")], static s => s);
        var selection = new SelectionModel<string>(SelectionMode.Multiple);
        var rows = new Dictionary<string, NodeHandle>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ListBox(items, selection, look =>
                {
                    Element row = Box().Width(200).Height(20);
                    rows[look.Item.Get()] = row.Node;
                    return row;
                })
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        selection.Toggle("i3");
        selection.Toggle("i5");
        selection.Toggle("i7");
        Assert.True(app.Tree.MainWindow.Focus.Focus(rows["i5"]));
        _ = app.PumpAndSettle();
        NodeHandle five = rows["i5"];

        int insideCount = 0;
        ReactiveRuntime.Batch(() =>
        {
            items.Splice(3, 5, []);
            insideCount = selection.Count;
            items.Splice(0, 0, ["i5"]);
        });
        _ = app.PumpAndSettle();

        Assert.Equal(3, insideCount);
        Assert.Equal(["i5"], selection.SelectedKeys(items, static s => s));
        Assert.False(selection.TryGetAnchor(out _));
        Assert.Equal("i5", items[0]);
        Assert.Equal(five, rows["i5"]);
        Assert.Equal(five, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A row whose own press takes its item out of the list, before the list's press runs, is not selected: the press does nothing,
    /// whatever the mode, the modifier, and what holds the items, and throws nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of the mode over i0 to i9 in a list signal, in a signal of a list, or as the roots of a tree, in either signal; the
    ///   look of the row i3 removes i3 on a press; i1 is selected (the anchor).
    ///
    /// Steps:
    /// - Press and release the left button over i3 with the modifiers; settle; read the selection.
    ///
    /// Expected:
    /// - i1 alone; i3 is gone from the items.
    /// </remarks>
    /// <param name="mode">The mode.</param>
    /// <param name="modifiers">The keys held at the press.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Extended, KeyModifiers.Shift)]
    [InlineData(SelectionMode.Extended, KeyModifiers.Control)]
    [InlineData(SelectionMode.Extended, KeyModifiers.None)]
    [InlineData(SelectionMode.Multiple, KeyModifiers.Shift)]
    [InlineData(SelectionMode.Multiple, KeyModifiers.None)]
    [InlineData(SelectionMode.Single, KeyModifiers.None)]
    public async Task PressOnARowItsOwnPressRemoves_SelectsNothing(SelectionMode mode, KeyModifiers modifiers)
    {
        foreach (RemovedFrom from in Enum.GetValues<RemovedFrom>())
        {
            await using RemovingScene scene = await RemovingScene.StartAsync(from, mode, PointerEventKind.Down);
            (int x, int y) = scene.App.CenterOf(scene.Part);
            scene.App.Pointer.Move(x, y);
            scene.App.Pointer.Down(modifiers: modifiers);
            scene.App.Pointer.Up(modifiers: modifiers);
            _ = scene.App.PumpAndSettle();

            Assert.Equal((from, false, "i1"), (from, scene.Items.Contains("i3"), string.Join(' ', scene.Selected)));
        }
    }

    /// <summary>
    /// A row whose own click takes its item out of the list, before the list's click runs, is neither selected nor invoked: by a
    /// touch, by assistive technology, and by the mouse in a list that selects nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box over i0 to i9, as in the test above; the look of the row i3 removes i3 on a click; i1 is selected unless the list
    ///   selects nothing; the list notes what it invokes.
    ///
    /// Steps:
    /// - Tap i3, or click it with no count (assistive technology's), or click it with the mouse; settle; read the selection and what
    ///   was invoked.
    ///
    /// Expected:
    /// - i1 alone, or nothing in a list that selects nothing; nothing invoked; i3 is gone from the items.
    /// </remarks>
    /// <param name="mode">The mode.</param>
    /// <param name="by">What clicks.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Extended, "touch")]
    [InlineData(SelectionMode.Extended, "assistive")]
    [InlineData(SelectionMode.None, "touch")]
    [InlineData(SelectionMode.None, "assistive")]
    [InlineData(SelectionMode.None, "mouse")]
    public async Task ClickOnARowItsOwnClickRemoves_SelectsAndInvokesNothing(SelectionMode mode, string by)
    {
        foreach (RemovedFrom from in Enum.GetValues<RemovedFrom>())
        {
            await using RemovingScene scene = await RemovingScene.StartAsync(from, mode, PointerEventKind.Click);
            (int x, int y) = scene.App.CenterOf(scene.Part);
            if (by == "assistive")
            {
                scene.App.Input.ClickFromKey(scene.Part.Node, TimeSpan.Zero);
            }
            else if (by == "touch")
            {
                Send(PointerInputKind.Down);
                Send(PointerInputKind.Up);
            }
            else
            {
                scene.App.Pointer.Click(scene.Part);
            }

            _ = scene.App.PumpAndSettle();
            string selected = mode == SelectionMode.None ? string.Empty : "i1";

            Assert.Equal((from, false, selected), (from, scene.Items.Contains("i3"), string.Join(' ', scene.Selected)));
            Assert.Empty(scene.Invoked);

            void Send(PointerInputKind kind) =>
                scene.App.Input.Handle(
                    new PointerInput(
                        kind,
                        x,
                        y,
                        PointerButton.Left,
                        kind == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None,
                        KeyModifiers.None,
                        1,
                        TimeSpan.Zero,
                        PointerType.Touch
                    )
                );
        }
    }

    /// <summary>
    /// A list that becomes empty ends the selection of all: the items added later are not selected. An item added while the list has
    /// others is selected, as before (design §13.1, "Keys that are gone"; the owner's decision on Issue #1182).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box in Extended over i0 to i2, in a list signal or in a signal of a list, all selected with SelectAll.
    ///
    /// Steps:
    /// - Add i3; settle; read the keys selected. Remove every item; settle; read the count. Add i4 and i5; settle; read the keys
    ///   selected and the count.
    ///
    /// Expected:
    /// - i0 to i3; 0; none, and 0.
    /// </remarks>
    /// <param name="splices">Whether the items are in a list signal, which tells its splices.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SelectAll_AfterTheListBecameEmpty_DoesNotSelectTheItemsAdded(bool splices)
    {
        ListSignal<string, string> list = Signal.CreateList<string, string>(["i0", "i1", "i2"], static s => s);
        Signal<IReadOnlyList<string>> plain = Signal.Create<IReadOnlyList<string>>(["i0", "i1", "i2"]);
        var selection = new SelectionModel<string>(SelectionMode.Extended);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            (
                splices
                    ? ListBox(list, selection, _ => Box().Width(200).Height(20))
                    : ListBox(plain, static s => s, selection, _ => Box().Width(200).Height(20))
            )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        selection.SelectAll();
        IReadOnlyList<string> Now() => splices ? [.. list] : plain.Peek();
        void Write(int start, int removed, params string[] added)
        {
            if (splices)
            {
                list.Splice(start, removed, added);
            }
            else
            {
                plain.Set([.. plain.Peek().Take(start), .. added, .. plain.Peek().Skip(start + removed)]);
            }

            _ = app.PumpAndSettle();
        }

        Write(3, 0, "i3");
        string[] added = [.. selection.SelectedKeys(Now(), static s => s)];
        Write(0, 4);
        int empty = selection.Count;
        Write(0, 0, "i4", "i5");

        Assert.Equal(["i0", "i1", "i2", "i3"], added);
        Assert.Equal(0, empty);
        Assert.Empty(selection.SelectedKeys(Now(), static s => s));
        Assert.Equal(0, selection.Count);
    }

    /// <summary>
    /// Alt and an arrow in a list box of a list signal moves the focused row when the app splices the list in the move's call, and
    /// leaves the focus on it: the list reads the list's version, which a splice changes, not its reference, which stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box of the mode Single over a list signal of i0 to i99, whose move moves the keys with Splice; i0 focused.
    ///
    /// Steps:
    /// - Alt+Down three times; settle after each.
    ///
    /// Expected:
    /// - The items start i1 i2 i3 i0; i0's row has the focus, with the node it had.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_MoveByKeys_SplicesAndKeepsTheFocus()
    {
        ListSignal<string, string> items = Signal.CreateList<string, string>([.. Enumerable.Range(0, 100).Select(i => $"i{i}")], static s => s);
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var rows = new Dictionary<string, NodeHandle>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) =>
            {
                string[] moved = [.. Moved(items, keys, target)];
                items.Set(moved);
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ListBox(
                    items,
                    selection,
                    look =>
                    {
                        Element row = Box().Width(200).Height(20);
                        rows[look.Item.Get()] = row.Node;
                        return row;
                    },
                    options
                )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        NodeHandle zero = rows["i0"];
        Assert.True(app.Tree.MainWindow.Focus.Focus(zero));
        _ = app.PumpAndSettle();

        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = app.PumpAndSettle();
        }

        Assert.Equal("i1 i2 i3 i0", string.Join(' ', items.Take(4)));
        Assert.Equal(zero, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A list box with groups over a list signal maps random splices to its rows: the rows, headers included, are those the items
    /// give, each group named by its header with its count, an item that stays keeps its row, and only a splice that leaves a group
    /// apart is reported (design §13.1, question 21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list box with groups, tall enough to make every row, over a list signal of 120 items "gG-N" in runs of groups g0 to g5; an
    ///   item's group is the part before the dash. Seeds 1 to 3.
    ///
    /// Steps:
    /// - 60 steps: a splice at a random place of 0 to 30 removed and 0 to 30 new items, each new item mostly of its neighbor's group
    ///   and now and then of a random one; every fifth step two splices in one batch, and every twentieth a Set. Settle after each;
    ///   take the reports.
    ///
    /// Expected:
    /// - After each step the made rows, in the list's order, are the items with a header before each item whose group differs from
    ///   the item before it; the accessibility outline of the box is the runs of the groups, each named by its group with the number
    ///   of its items; each item that was there before the step and is there after has the row's node it had; a step with a report
    ///   leaves some group in two runs.
    /// </remarks>
    /// <param name="seed">The seed of the random steps.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ListSignal_Groups_RandomSplices_MatchTheItems(int seed)
    {
        var random = new Random(seed);
        int next = 0;
        string NewItem(string group) => $"{group}-{next++}";
        static string GroupOfItem(string s) => s[..s.IndexOf('-', StringComparison.Ordinal)];
        var model = new List<string>();
        for (int g = 0; g < 6; g++)
        {
            for (int i = 0; i < 20; i++)
            {
                model.Add(NewItem($"g{g}"));
            }
        }

        ListSignal<string, string> items = Signal.CreateList<string, string>([.. model], static s => s);
        var selection = new SelectionModel<string>(SelectionMode.Extended);
        var names = new Dictionary<NodeHandle, string>();
        var rows = new Dictionary<string, NodeHandle>();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = ListBox(
                    items,
                    selection,
                    look =>
                    {
                        Element row = Box().Width(200).Height(20);
                        names[row.Node] = look.Item.Get();
                        rows[look.Item.Get()] = row.Node;
                        return row;
                    },
                    GroupOfItem,
                    group =>
                    {
                        Element header = Box().Width(200).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Name = group });
                        names[header.Node] = "h:" + group;
                        return header;
                    }
                )
                .Width(200)
                .Height(20_000);
            return box;
        });
        _ = app.PumpAndSettle();

        for (int step = 0; step < 60; step++)
        {
            var before = new Dictionary<string, NodeHandle>();
            foreach (string item in model)
            {
                before[item] = rows[item];
            }

            void Splice()
            {
                int start = random.Next(model.Count + 1);
                int remove = random.Next(Math.Min(30, model.Count - start) + 1);
                string[] insert = new string[random.Next(31)];
                string group = start > 0 ? GroupOfItem(model[start - 1]) : "g0";
                for (int i = 0; i < insert.Length; i++)
                {
                    if (random.Next(8) == 0)
                    {
                        group = $"g{random.Next(6)}";
                    }

                    insert[i] = NewItem(group);
                }

                items.Splice(start, remove, insert);
                model.RemoveRange(start, remove);
                model.InsertRange(start, insert);
            }

            if (step % 20 == 19)
            {
                model = [.. model.Where((_, i) => i % 3 != 0)];
                items.Set([.. model]);
            }
            else if (step % 5 == 4)
            {
                ReactiveRuntime.Batch(() =>
                {
                    Splice();
                    Splice();
                });
            }
            else
            {
                Splice();
            }

            _ = app.PumpAndSettle();
            IReadOnlyList<ErrorReport> reports = app.TakeExceptions();

            var expected = new List<string>();
            var runs = new List<(string? Name, int Count)>();
            for (int i = 0; i < model.Count; i++)
            {
                string group = GroupOfItem(model[i]);
                if (i == 0 || GroupOfItem(model[i - 1]) != group)
                {
                    expected.Add("h:" + group);
                    runs.Add((group, 0));
                }

                expected.Add(model[i]);
                runs[^1] = (group, runs[^1].Count + 1);
            }

            IVirtualHost host = app.Tree.VirtualHostOf(box.Node)!;
            var made = new SortedDictionary<int, string>();
            for (NodeHandle row = app.Tree.Nodes.GetRef(box.Node).FirstChild; !row.IsNone; row = app.Tree.Nodes.GetRef(row).NextSibling)
            {
                if (host.LaysOut(row, out int index))
                {
                    NodeHandle inner = app.Tree.Nodes.GetRef(row).FirstChild;
                    made[index] = names.TryGetValue(row, out string? name) ? name : names[inner];
                }
            }

            AccessibilityNode list = app.AccessibilityTree().Find(box.Node)!;
            var outline = list.Outline.Select(n => (n.Name, n.OutlineCount)).ToList();
            bool apart = runs.GroupBy(r => r.Name).Any(g => g.Count() > 1);

            Assert.Equal(expected, made.Values);
            Assert.Equal(runs, outline);
            foreach (string item in model)
            {
                if (before.TryGetValue(item, out NodeHandle node))
                {
                    Assert.Equal(node, rows[item]);
                }
            }

            Assert.True(reports.Count == 0 || apart, $"step {step}: a report without a group apart");
        }
    }

    /// <summary>
    /// In list boxes over a list signal, with and without groups, moving with the arrows among the rows made and scrolling among
    /// them allocate nothing in the steady state (design §3.4, "確かめ方", the scene of the list box).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list box 200 high over a list signal of 120 items (two leaves), rows 20 high, whose cache extent holds all its
    ///   rows, so that no scroll makes or drops one; and one with groups of 10 items with headers; i0 focused in each; warmed up with
    ///   the iterations.
    ///
    /// Steps:
    /// - In each, 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down, Shift+Down, Ctrl+Up, Up by the
    ///   iteration's number, and settle. Then 1,000 of scrolling to 100, 210, 230, or 150 by the iteration's number, and settling.
    ///
    /// Expected:
    /// - No allocation; i0 has the focus in each.
    /// </remarks>
    /// <param name="groups">Whether the list box has groups.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListSignal_SteadyState_ArrowsAndScroll_AllocateNothing(bool groups)
    {
        ListSignal<string, string> items = Signal.CreateList<string, string>([.. Enumerable.Range(0, 120).Select(i => $"i{i}")], static s => s);
        var selection = new SelectionModel<string>(SelectionMode.Extended);
        var rows = new Dictionary<string, NodeHandle>();
        var options = new ListBoxOptions<string, string> { Virtual = new VirtualOptions { CacheExtent = 2_500 } };
        Element Look(ListRowLook<string> look)
        {
            Element row = Box().Width(200).Height(20);
            rows[look.Item.Get()] = row.Node;
            return row;
        }

        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = (
                groups
                    ? ListBox(
                        items,
                        selection,
                        Look,
                        static s => int.Parse(s.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture) / 10,
                        static g => Box().Width(200).Height(20),
                        options
                    )
                    : ListBox(items, selection, Look, options)
            )
                .Width(200)
                .Height(200);
            return box;
        });
        _ = app.PumpAndSettle();
        Assert.True(app.Tree.MainWindow.Focus.Focus(rows["i0"]));
        _ = app.PumpAndSettle();
        ScrollState scroll = app.Tree.ScrollStateOf(box.Node)!;

        void Keys(int i)
        {
            (Key key, KeyModifiers modifiers) = (i & 3) switch
            {
                0 => (Key.Down, KeyModifiers.None),
                1 => (Key.Down, KeyModifiers.Shift),
                2 => (Key.Up, KeyModifiers.Control),
                _ => (Key.Up, KeyModifiers.None),
            };
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
        }

        void Scroll(int i)
        {
            scroll.ScrollTo(
                new Vector2(
                    0,
                    (i & 3) switch
                    {
                        0 => 100,
                        1 => 210,
                        2 => 230,
                        _ => 150,
                    }
                )
            );
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Keys(i);
            Scroll(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Keys);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Scroll);
        Assert.Equal(rows["i0"], app.Tree.MainWindow.Focus.Focused);
    }

    // What holds the items of a RemovingScene.
    private enum RemovedFrom
    {
        ListSignal,
        Signal,
        TreeOfListSignal,
        TreeOfSignal,
    }

    // A list box, or a tree, of i0 to i9, whose row i3 takes its own item out at an event, and i1 selected unless it selects nothing.
    private sealed class RemovingScene : IAsyncDisposable
    {
        private readonly ListSignal<string, string> _list = Signal.CreateList<string, string>(
            [.. Enumerable.Range(0, 10).Select(i => $"i{i}")],
            static s => s
        );

        private readonly Signal<IReadOnlyList<string>> _plain = Signal.Create<IReadOnlyList<string>>([
            .. Enumerable.Range(0, 10).Select(i => $"i{i}"),
        ]);

        private RemovedFrom _from;
        private SelectionModel<string> _selection = null!;

        public HeadlessApp App { get; private set; } = null!;

        // The row i3.
        public Element Part { get; private set; }

        public List<string> Invoked { get; } = [];

        public IReadOnlyList<string> Items => _from is RemovedFrom.ListSignal or RemovedFrom.TreeOfListSignal ? [.. _list] : _plain.Peek();

        public IEnumerable<string> Selected => _selection.Mode == SelectionMode.None ? [] : _selection.SelectedKeys(Items, static s => s);

        public static async Task<RemovingScene> StartAsync(RemovedFrom from, SelectionMode mode, PointerEventKind at)
        {
            var scene = new RemovingScene { _from = from, _selection = new SelectionModel<string>(mode) };
            scene.App = await HeadlessApp.StartAsync(() => scene.Make(at).Width(200).Height(200));
            _ = scene.App.PumpAndSettle();
            if (mode != SelectionMode.None)
            {
                scene._selection.Select("i1");
                _ = scene.App.PumpAndSettle();
            }

            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Element Make(PointerEventKind at)
        {
            IReadOnlySignal<IReadOnlyList<string>> items = _from is RemovedFrom.ListSignal or RemovedFrom.TreeOfListSignal ? _list : _plain;
            var options = new ListBoxOptions<string, string> { OnInvoke = Invoked.Add };
            return _from switch
            {
                RemovedFrom.ListSignal => ListBox(_list, _selection, look => Row(look.Item.Get(), at), options),
                RemovedFrom.Signal => ListBox(_plain, static s => s, _selection, look => Row(look.Item.Get(), at), options),
                _ => Tree(
                    items,
                    static s => s,
                    static _ => throw new InvalidOperationException("No node opens."),
                    static _ => false,
                    Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                    _selection,
                    static s => s,
                    look => Row(look.Item.Get(), at),
                    new TreeOptions<string, string> { OnInvoke = Invoked.Add }
                ),
            };
        }

        private Element Row(string item, PointerEventKind at)
        {
            Element row = Box().Width(200).Height(20);
            if (item == "i3")
            {
                Part = row = row.On(at, EventPhase.Bubble, (in PointerEvent _) => Remove());
            }

            return row;
        }

        private void Remove()
        {
            if (_from is RemovedFrom.ListSignal or RemovedFrom.TreeOfListSignal)
            {
                _list.Splice(3, 1, []);
            }
            else
            {
                _plain.Set([.. _plain.Peek().Where(s => s != "i3")]);
            }
        }
    }
}
