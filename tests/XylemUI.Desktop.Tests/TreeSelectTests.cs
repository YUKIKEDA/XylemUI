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
    /// - An empty text and "zz" kept; one tree open, a combo box before it; then "b", no tree, the focus on the box, and the text "b".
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

        Assert.Equal((string.Empty, 1, SemanticsRole.ComboBox), (before, trees, scene.App.AccessibilityOf(scene.Box).Role));
        Assert.Equal(
            ("b", 0, true, "b"),
            (value.Peek(), scene.App.FindByRole(SemanticsRole.Tree).Count, scene.App.Tree.Focus.Focused == scene.Box.Node, scene.BoxText())
        );
    }

    /// <summary>
    /// The closed box's Down opens the tree with the focus on its first row, the tree's keys move and open, Enter chooses, and Esc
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
    /// - The row a; then a1 the value and no tree; then the value a1 still and no tree.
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

        Assert.Equal(("a", "a1", 0), (first, chosen, open));
        Assert.Equal(("a1", 0), (value.Peek(), scene.App.FindByRole(SemanticsRole.Tree).Count));
    }

    /// <summary>
    /// A select of many toggles a node's check at a press on its row and at Space, keeps the tree open, and shows a tag for each
    /// checked node of the default way, up to the most tags, and then the count of the rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of many with at most 2 tags, with a1x and b1 checked.
    ///
    /// Steps:
    /// - Read the tags; open the tree; press a's disclosure by Right; press a2's row; press Space on a2 again, and again.
    ///
    /// Expected:
    /// - The tags a1x and b1; then after a2's press a1x, a2, and "+1" (b1), the tree still open; then a2 off and on.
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
                new TreeSelectOptions<string, string> { MaxTags = 2 }
            )
        );

        string[] before = scene.Tags();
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
        Assert.Equal(["a1x", "a2"], after);
        Assert.Equal(("+1", 1), (rest, open));
        Assert.Equal((true, true), (off, checkedKeys.Peek().Contains("a2")));
    }

    /// <summary>
    /// The search keeps the nodes whose text holds it with their ancestors and descendants and opens them all; emptying it shows every
    /// node again with the nodes open that were open before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open select of one with a search field, a opened by Right.
    ///
    /// Steps:
    /// - Type "A1" in the search field; read the rows; empty it; read the rows.
    ///
    /// Expected:
    /// - a a1 a1x a1y; then a a1 a2 b (a open, a1 closed again).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_KeepsMatchesAndRestoresTheOpenNodes()
    {
        var value = Signal.Create("b");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row, new TreeSelectOptions<string, string> { Search = true })
        );
        _ = scene.App.Focus(scene.Box);
        scene.Press(Key.Down);
        scene.Press(Key.Right);

        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = scene.App.Keyboard.Type("A1");
        _ = scene.App.PumpAndSettle();
        string[] found = scene.Rows();
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["a", "a1", "a1x", "a1y"], found);
        Assert.Equal(["a", "a1", "a2", "b"], scene.Rows());
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<XylemUI.Handle<UiNode>, string> _names = [];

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
            return row;
        }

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
