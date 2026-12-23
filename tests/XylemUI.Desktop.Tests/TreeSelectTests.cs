using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The tree selects (row B2b, design §13.1, "選ぶ組の残り", "ツリーから選ぶ Select") in a headless window of the "en" locale: opening
// and closing, choosing one node, checking many and the tags, the search, and the roles. The roots are a and b; a has a1 and a2, a1
// has a1x and a1y, and b has b1. Each row is a 200 × 20 box; a focusable box comes after the select.
public sealed class TreeSelectTests
{
    /// <summary>
    /// A select of one shows nothing for a value no node has and leaves it; a press opens the tree, a press on a row chooses its node,
    /// closes the tree, and gives the focus back to the box, which shows the node's text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one whose value is "zz".
    ///
    /// Steps:
    /// - Read the box's text; press the box; read the trees; press b's row.
    ///
    /// Expected:
    /// - An empty text and "zz" kept; one tree open, a combo box that says it opens a tree before it; then "b", no tree, the focus on
    ///   the box, and the text "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task One_PressOnARowChoosesIt()
    {
        var value = Signal.Create("zz");
        await using Scene scene = await Scene.StartAsync(s => TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row));

        string before = scene.BoxText();
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        int trees = scene.App.FindByRole(SemanticsRole.Tree).Count;
        scene.App.Pointer.Click(scene.Item("b"));
        _ = scene.App.PumpAndSettle();

        AccessibilityNodeInfo box = scene.App.AccessibilityOf(scene.Box);
        Assert.Equal((string.Empty, 1, SemanticsRole.ComboBox, SemanticsPopup.Tree), (before, trees, box.Role, box.Popup));
        Assert.Equal(
            ("b", 0, true, "b"),
            (value.Peek(), scene.App.FindByRole(SemanticsRole.Tree).Count, scene.App.Tree.Focus.Focused == scene.Box.Node, scene.BoxText())
        );
    }

    /// <summary>
    /// The closed box's Down opens the tree with the focus on the value's row, the tree's keys move and open, Enter chooses, and Esc
    /// closes with the value kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused select of one whose value is "b".
    ///
    /// Steps:
    /// - Press Down; read the focused row; press Right, Down, Enter; read the value; press Down, Esc.
    ///
    /// Expected:
    /// - The row b; then b1 the value and no tree; then the value b1 still and no tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task One_Keys()
    {
        var value = Signal.Create("b");
        await using Scene scene = await Scene.StartAsync(s => TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row));
        _ = scene.App.Focus(scene.Box);

        scene.Press(Key.Down);
        string? first = scene.FocusedName();
        scene.Press(Key.Right);
        scene.Press(Key.Down);
        scene.Press(Key.Enter);
        (string chosen, int open) = (value.Peek(), scene.App.FindByRole(SemanticsRole.Tree).Count);
        scene.Press(Key.Down);
        scene.Press(Key.Escape);

        Assert.Equal(("b", "b1", 0), (first, chosen, open));
        Assert.Equal(("b1", 0), (value.Peek(), scene.App.FindByRole(SemanticsRole.Tree).Count));
    }

    /// <summary>
    /// A tree that opens for a value under closed nodes opens the value's ancestors and puts the focus on its row; a select of one
    /// with no value focuses the first row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused select of one whose value is "a1y", every node closed.
    ///
    /// Steps:
    /// - Press Down; read the rows and the focused row; press Esc; write the value "zz"; press Down; read the focused row.
    ///
    /// Expected:
    /// - a a1 a1x a1y a2 b, the focus on a1y; then the focus on a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task One_OpensAtTheValuesRow_WithItsAncestorsOpen()
    {
        var value = Signal.Create("a1y");
        await using Scene scene = await Scene.StartAsync(s => TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row));
        _ = scene.App.Focus(scene.Box);

        scene.Press(Key.Down);
        (string[] rows, string? focused) = (scene.Rows(), scene.FocusedName());
        scene.Press(Key.Escape);
        value.Set("zz");
        scene.Press(Key.Down);

        Assert.Equal(["a", "a1", "a1x", "a1y", "a2", "b"], rows);
        Assert.Equal(("a1y", "a"), (focused, scene.FocusedName()));
    }

    /// <summary>
    /// The box of a select of one shows what the app's label makes of the value's node in place of its text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one whose value is "a1", with a label that makes a button named "[" + the key + "]".
    ///
    /// Steps:
    /// - Read the buttons; write the value "b"; read them.
    ///
    /// Expected:
    /// - "[a1]"; then "[b]".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task One_Label_ReplacesTheText()
    {
        var value = Signal.Create("a1");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(
                s.Roots,
                k => k,
                s.ChildrenOf,
                s.HasChildren,
                value,
                k => k,
                s.Row,
                new TreeSelectOptions<string, string>
                {
                    Label = k => Box().Width(40).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "[" + k + "]" }),
                }
            )
        );

        string[] first = scene.Tags();
        value.Set("b");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["[a1]"], first);
        Assert.Equal(["[b]"], scene.Tags());
    }

    /// <summary>
    /// A select of many toggles a node's check at a press on its row and at Space, keeps the tree open, and shows a tag for each
    /// checked node of the default way, in a row, up to the most tags, and then the count of the rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of many with no search and at most 2 tags, each 30 wide, with a1x and b1 checked.
    ///
    /// Steps:
    /// - Read the tags and their places; open the tree; press a's disclosure by Right; press a2's row; press Space on a2 again, and
    ///   again.
    ///
    /// Expected:
    /// - The tags a1x and b1, side by side; then after a2's press a1x, a2, and "+1" (b1), the tree still open; then a2 off and on.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Many_TogglesChecks_AndShowsTags()
    {
        var checkedKeys = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1x", "b1" });
        await using Scene scene = await Scene.StartAsync(s =>
            TreeMultiSelect(
                s.Roots,
                k => k,
                s.ChildrenOf,
                s.HasChildren,
                checkedKeys,
                k => k,
                s.Row,
                k => Box().Width(30).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = k }),
                new TreeSelectOptions<string, string> { MaxTags = 2, Search = false }
            )
        );

        string[] before = scene.Tags();
        Rect[] places = [.. scene.App.FindByRole(SemanticsRole.Button).Select(e => scene.App.AccessibilityOf(e).Bounds)];
        _ = scene.App.Focus(scene.Box);
        scene.Press(Key.Down);
        scene.Press(Key.Right);
        scene.App.Pointer.Click(scene.Item("a2"));
        _ = scene.App.PumpAndSettle();
        (string[] after, string rest, int open) = (scene.Tags(), scene.RestText(), scene.App.FindByRole(SemanticsRole.Tree).Count);
        _ = scene.App.Focus(scene.Item("a2"));
        scene.Press(Key.Space);
        bool off = !checkedKeys.Peek().Contains("a2");
        scene.Press(Key.Space);

        Assert.Equal(["a1x", "b1"], before);
        Assert.Equal((places[0].Y, places[0].X + 30), (places[1].Y, places[1].X));
        Assert.Equal(["a1x", "a2"], after);
        Assert.Equal(("+1", 1), (rest, open));
        Assert.Equal((true, true), (off, checkedKeys.Peek().Contains("a2")));
    }

    /// <summary>
    /// A box that takes the search keeps the focus in its field while the tree is open: the field is a combo box the user types in
    /// that opens a tree, and its active descendant is the tree's active row, which the row's look shows selected. The search keeps the
    /// nodes whose text holds it with their ancestors and descendants, opens them all, and makes its first match the active row; the
    /// arrows move the active row and Enter chooses it, which empties the search.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one with a search, whose value is "a".
    ///
    /// Steps:
    /// - Press the box; read the focus, the field's information, and the selected rows; press Right; read the rows; type "A1"; read the
    ///   rows and the active row; press Down and Enter.
    ///
    /// Expected:
    /// - The focus in the field, an editable combo box that opens a tree, whose active descendant is a's row, a alone selected; then
    ///   a a1 a2 b; then a a1 a1x a1y, a1 active; then the value a1x, no tree, and an empty search.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_InTheBox_KeepsTheFocusAndMovesTheActiveRow()
    {
        var value = Signal.Create("a");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row, new TreeSelectOptions<string, string> { Search = true })
        );

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        Element field = scene.App.FindByRole(SemanticsRole.ComboBox)[0];
        AccessibilityNodeInfo info = scene.App.AccessibilityOf(field);
        bool focused = scene.App.Tree.Focus.Focused == field.Node;
        string[] selected = scene.SelectedRows();
        scene.Press(Key.Right);
        string[] opened = scene.Rows();
        _ = scene.App.Keyboard.Type("A1");
        _ = scene.App.PumpAndSettle();
        (string[] found, string? active) = (scene.Rows(), scene.NameOf(scene.App.AccessibilityOf(field).ActiveDescendant));
        scene.Press(Key.Down);
        scene.Press(Key.Enter);

        Assert.Equal((true, SemanticsPopup.Tree, "a"), (focused, info.Popup, scene.NameOf(info.ActiveDescendant)));
        Assert.Equal(["a"], selected);
        Assert.Equal(["a", "a1", "a2", "b"], opened);
        Assert.Equal(["a", "a1", "a1x", "a1y"], found);
        Assert.Equal("a1", active);
        Assert.Equal(
            ("a1x", 0, string.Empty),
            (value.Peek(), scene.App.FindByRole(SemanticsRole.Tree).Count, scene.App.AccessibilityOf(field).Value ?? string.Empty)
        );
    }

    /// <summary>
    /// The search keeps the nodes whose text holds it and opens them all; emptying it shows every node again with the nodes open that
    /// were open before; a search that keeps nothing shows the text of no result.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open select of one with a search, whose value is "b", a opened by Right on a.
    ///
    /// Steps:
    /// - Type "A1"; read the rows; empty the search; read the rows; type "zz"; read the rows and the window's texts.
    ///
    /// Expected:
    /// - a a1 a1x a1y; then a a1 a2 b (a open, a1 closed again); then no row, and "No results found".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_KeepsMatchesAndRestoresTheOpenNodes()
    {
        var value = Signal.Create("b");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row, new TreeSelectOptions<string, string> { Search = true })
        );
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Up);
        scene.Press(Key.Right);

        _ = scene.App.Keyboard.Type("A1");
        _ = scene.App.PumpAndSettle();
        string[] found = scene.Rows();
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();
        string[] all = scene.Rows();
        _ = scene.App.Keyboard.Type("zz");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["a", "a1", "a1x", "a1y"], found);
        Assert.Equal(["a", "a1", "a2", "b"], all);
        Assert.Empty(scene.Rows());
        Assert.Contains(scene.App.FindByRole(SemanticsRole.Text), e => scene.App.AccessibilityOf(e).Name == "No results found");
    }

    /// <summary>
    /// A check while the search hides some nodes checks the whole subtree of the node, the hidden nodes included, and an ancestor
    /// takes its check from all its children, not from those the search shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of many, which takes the search by default, with nothing checked.
    ///
    /// Steps:
    /// - Press the box; type "a1"; press Enter on the active row (a1); read the set and a's check; empty the search; read the set.
    ///
    /// Expected:
    /// - a1, a1x, and a1y checked, a mixed and not in the set (a2 is not checked); the same set after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Many_CheckWhileSearching_LinksOverTheWholeTree()
    {
        var checkedKeys = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        await using Scene scene = await Scene.StartAsync(s =>
            TreeMultiSelect(
                s.Roots,
                k => k,
                s.ChildrenOf,
                s.HasChildren,
                checkedKeys,
                k => k,
                s.Row,
                k => Box().Width(30).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = k })
            )
        );

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Type("a1");
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Enter);
        string[] set = [.. checkedKeys.Peek().Order(StringComparer.Ordinal)];
        CheckState a = scene.Check("a");
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["a1", "a1x", "a1y"], set);
        Assert.Equal(CheckState.Mixed, a);
        Assert.Equal(["a1", "a1x", "a1y"], checkedKeys.Peek().Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Moving in the open tree allocates nothing in the steady state, while no assistive technology reads the window: the focus among
    /// the rows of a select with no search, and the active row of one that takes the search in its box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one with no search and one with a search, each open, a opened, after warming up the moves.
    ///
    /// Steps:
    /// - Measure the allocations of Down and Up in turn, in each.
    ///
    /// Expected:
    /// - Each key moves the focus or the active row, and none allocates.
    /// </remarks>
    /// <param name="search">Whether the box takes the search.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SteadyState_MovesInTheOpenTree_AllocateNothing(bool search)
    {
        var value = Signal.Create("a");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row, new TreeSelectOptions<string, string> { Search = search })
        );
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Right);
        int moved = 0;
        Element field = search ? scene.App.FindByRole(SemanticsRole.ComboBox)[0] : default;

        string? Where() => search ? scene.NameOf(scene.App.AccessibilityOf(field).ActiveDescendant) : scene.FocusedName();

        void Move(int i)
        {
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? Key.Down : Key.Up);
            _ = scene.App.PumpAndSettle();
            moved++;
        }

        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        string? before = Where();
        moved = 0;
        int runs = PerformanceAssert.DoesNotAllocate(100, Move);
        scene.Press(Key.Down);

        Assert.Equal(runs, moved);
        Assert.Equal(("a", "a1"), (before, Where()));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<XylemUI.Handle<UiNode>, string> _names = [];
        private readonly Dictionary<string, IReadOnlySignal<bool>> _selected = [];
        private readonly Dictionary<string, IReadOnlySignal<CheckState>> _checks = [];

        private Scene(HeadlessApp app, Element box) => (App, Box) = (app, box);

        public HeadlessApp App { get; private set; }

        public Element Box { get; private set; }

        public Signal<IReadOnlyList<string>> Roots { get; } = Signal.Create<IReadOnlyList<string>>(["a", "b"]);

        public Dictionary<string, Signal<IReadOnlyList<string>>> Children { get; } =
            new()
            {
                ["a"] = Signal.Create<IReadOnlyList<string>>(["a1", "a2"]),
                ["a1"] = Signal.Create<IReadOnlyList<string>>(["a1x", "a1y"]),
                ["b"] = Signal.Create<IReadOnlyList<string>>(["b1"]),
            };

        public static async Task<Scene> StartAsync(Func<Scene, Element> select)
        {
            var holder = new Scene(null!, default);
            Element box = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    box = select(holder).Width(200).Height(24);
                    return Column(box, Elements.Box().Width(20).Height(20).Focusable());
                },
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 600,
                    Height = 600,
                }
            );
            _ = app.PumpAndSettle();
            holder.App = app;
            holder.Box = box;
            return holder;
        }

        public Signal<IReadOnlyList<string>> ChildrenOf(string item) => Children[item];

        public bool HasChildren(string item) => Children.ContainsKey(item);

        public Element Row(TreeRowLook<string> look)
        {
            string name = look.Item.Get();
            Element row = Elements.Box().Width(200).Height(20);
            _rows[name] = row;
            _names[row.Node] = name;
            _selected[name] = look.IsSelected;
            if (look.Check is { } check)
            {
                _checks[name] = check;
            }

            return row;
        }

        public string[] SelectedRows() => [.. Rows().Where(name => _selected[name].Get())];

        public CheckState Check(string name) => _checks[name].Get();

        public string? NameOf(Element row) => row.Node.IsNone ? null : _names.GetValueOrDefault(row.Node);

        public Element Item(string name) => _rows[name];

        public string[] Rows() => [.. App.FindByRole(SemanticsRole.TreeItem).Select(e => _names[e.Node])];

        public string[] Tags() => [.. App.FindByRole(SemanticsRole.Button).Select(e => App.AccessibilityOf(e).Name ?? string.Empty)];

        public string BoxText() => App.AccessibilityOf(Box).Name ?? string.Empty;

        public string RestText() => BoxText();

        public string? FocusedName() => _names.GetValueOrDefault(App.Tree.Focus.Focused);

        public void Press(Key key)
        {
            _ = App.Keyboard.Press(key);
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
