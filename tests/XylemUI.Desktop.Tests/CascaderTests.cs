using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The cascader (row B2b, design §13.1, "選ぶ組の残り", "多段の Select（Cascader）") in a headless window of the "en" locale: the box's
// text and role, choosing by a click and by the keys, a node with children when any level can be chosen, opening by the pointer,
// the nodes that cannot be chosen, and the search. The roots are a and b; a has a1 and a2, a1 has a1x and a1y, and b has b1. Each
// row of the columns is a 200 × 20 box; a focusable box comes after the cascader.
public sealed class CascaderTests
{
    /// <summary>
    /// The box shows the texts of the value's path joined by the separator, and nothing for a value whose keys no path has; assistive
    /// technology reads a combo box, and a click opens the columns of the nodes, a tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The value a, a1, a1x.
    ///
    /// Steps:
    /// - Read the box; write the value a, zz and read it; read the role; click the box and count the trees.
    ///
    /// Expected:
    /// - "a / a1 / a1x", then nothing; a combo box; one tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Box_ShowsTheJoinedPath_AndOpensATree()
    {
        var value = Signal.Create<IReadOnlyList<string>>(["a", "a1", "a1x"]);
        await using Scene scene = await Scene.StartAsync(value);

        string joined = scene.BoxText();
        value.Set(["a", "zz"]);
        _ = scene.App.PumpAndSettle();
        string unknown = scene.BoxText();
        SemanticsRole role = scene.App.AccessibilityOf(scene.Box).Role;
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a / a1 / a1x", string.Empty, SemanticsRole.ComboBox), (joined, unknown, role));
        Assert.Single(scene.App.FindByRole(SemanticsRole.Tree));
    }

    /// <summary>
    /// The separator of the options joins the texts of the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The value a, a1, a1y; the separator " > ".
    ///
    /// Steps:
    /// - Read the box.
    ///
    /// Expected:
    /// - "a > a1 > a1y".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Separator_JoinsTheBoxText()
    {
        var value = Signal.Create<IReadOnlyList<string>>(["a", "a1", "a1y"]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { Separator = " > " });

        Assert.Equal("a > a1 > a1y", scene.BoxText());
    }

    /// <summary>
    /// A click on a node with children shows its children's column and chooses nothing; a click on a node with no children chooses its
    /// path, closes the list, and gives the focus back to the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value.
    ///
    /// Steps:
    /// - Click the box; click a; read the value, the popups, and the rows; click a2.
    ///
    /// Expected:
    /// - Empty, one popup, a a1 a2 b; then the value a, a2, no popup, the focus on the box, and the box "a / a2".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_ALeafChoosesAndCloses_AMiddleNodeOpensItsColumn()
    {
        var value = Signal.Create<IReadOnlyList<string>>([]);
        await using Scene scene = await Scene.StartAsync(value);

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("a"));
        _ = scene.App.PumpAndSettle();
        (string before, int open, string rows) = (Scene.Text(value), scene.App.Popups.Count, string.Join(' ', scene.Rows()));
        scene.App.Pointer.Click(scene.Item("a2"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((string.Empty, 1, "a a1 a2 b"), (before, open, rows));
        Assert.Equal(
            ("a a2", 0, true, "a / a2"),
            (Scene.Text(value), scene.App.Popups.Count, scene.App.Tree.MainWindow.Focus.Focused == scene.Box.Node, scene.BoxText())
        );
    }

    /// <summary>
    /// When any level can be chosen, a click on a node with children chooses its path and keeps the list open on its children's
    /// column, and Enter on one chooses its path and closes the list (Issue #1595's decision 15).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value; ChooseAnyLevel.
    ///
    /// Steps:
    /// - Click the box; click a; read the value, the popups, and the rows; click a1 and read them; press Left, which moves to a, and
    ///   Enter.
    ///
    /// Expected:
    /// - a, one popup, a a1 a2 b; a a1, one popup; then the value a, no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ChooseAnyLevel_AClickChoosesAndStaysOpen_EnterCloses()
    {
        var value = Signal.Create<IReadOnlyList<string>>([]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { ChooseAnyLevel = true });

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("a"));
        _ = scene.App.PumpAndSettle();
        (string first, int firstOpen, string rows) = (Scene.Text(value), scene.App.Popups.Count, string.Join(' ', scene.Rows()));
        scene.App.Pointer.Click(scene.Item("a1"));
        _ = scene.App.PumpAndSettle();
        (string second, int secondOpen) = (Scene.Text(value), scene.App.Popups.Count);
        scene.Press(Key.Left);
        scene.Press(Key.Enter);

        Assert.Equal(("a", 1, "a a1 a2 b"), (first, firstOpen, rows));
        Assert.Equal(("a a1", 1), (second, secondOpen));
        Assert.Equal(("a", 0), (Scene.Text(value), scene.App.Popups.Count));
    }

    /// <summary>
    /// The keys alone choose: Tab focuses the box; Down opens the list on the value's path, with the focus on the path's last node;
    /// moving in the columns shows a node's children without choosing it; Esc closes the list with the value kept and gives the focus
    /// back to the box; Enter on a node with children chooses nothing; Enter on a node with no children chooses its path, closes the
    /// list, and gives the focus back to the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The value b, b1; nothing focused.
    ///
    /// Steps:
    /// - Tab, Down, Left, Up, Right, Esc, Down, Left, Up, Enter, Right, Down, Enter; read the focused row, the value, and the popups
    ///   after each.
    ///
    /// Expected:
    /// - box [b b1] 0; b1 [b b1] 1; b [b b1] 1; a [b b1] 1; a1 [b b1] 1; box [b b1] 0; b1 [b b1] 1; b [b b1] 1; a [b b1] 1; a [b b1] 1;
    ///   a1 [b b1] 1; a2 [b b1] 1; box [a a2] 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OpenOnThePath_BrowseWithoutChoosing_EnterChoosesALeaf()
    {
        var value = Signal.Create<IReadOnlyList<string>>(["b", "b1"]);
        await using Scene scene = await Scene.StartAsync(value);

        Key[] keys =
        [
            Key.Tab,
            Key.Down,
            Key.Left,
            Key.Up,
            Key.Right,
            Key.Escape,
            Key.Down,
            Key.Left,
            Key.Up,
            Key.Enter,
            Key.Right,
            Key.Down,
            Key.Enter,
        ];
        string[] seen = new string[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            scene.Press(keys[i]);
            seen[i] = $"{scene.FocusedName()} [{Scene.Text(value)}] {scene.App.Popups.Count}";
        }

        Assert.Equal(
            [
                "box [b b1] 0",
                "b1 [b b1] 1",
                "b [b b1] 1",
                "a [b b1] 1",
                "a1 [b b1] 1",
                "box [b b1] 0",
                "b1 [b b1] 1",
                "b [b b1] 1",
                "a [b b1] 1",
                "a [b b1] 1",
                "a1 [b b1] 1",
                "a2 [b b1] 1",
                "box [a a2] 0",
            ],
            seen
        );
    }

    /// <summary>
    /// The keys alone choose a result of the search: Tab focuses the box, Down opens the list with the focus in the search field,
    /// typing finds the results, Tab moves to them, and Enter chooses the focused one, closes the list, and gives the focus back to
    /// the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value; Search; nothing focused.
    ///
    /// Steps:
    /// - Tab, Down; type "a1"; Tab, Down, Enter; read the focused node after Down and after the second Tab, and then the value, the
    ///   popups, and the focused node.
    ///
    /// Expected:
    /// - The search field; the result "a / a1 / a1x"; then the value a a1 a1y, no popup, the box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_ChooseAResultOfTheSearch()
    {
        var value = Signal.Create<IReadOnlyList<string>>([]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { Search = true });

        scene.Press(Key.Tab);
        scene.Press(Key.Down);
        SemanticsRole? field = scene.App.AccessibilityTree().Find(scene.App.Tree.MainWindow.Focus.Focused)?.Role;
        _ = scene.App.Keyboard.Type("a1");
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Tab);
        string? result = scene.App.AccessibilityTree().Find(scene.App.Tree.MainWindow.Focus.Focused)?.Name;
        scene.Press(Key.Down);
        scene.Press(Key.Enter);

        Assert.Equal(((SemanticsRole?)SemanticsRole.SearchBox, "a / a1 / a1x"), (field, result));
        Assert.Equal(("a a1 a1y", 0, true), (Scene.Text(value), scene.App.Popups.Count, scene.App.Tree.MainWindow.Focus.Focused == scene.Box.Node));
    }

    /// <summary>
    /// A key is unique only among its siblings: two parents with children of the same key show their own children, in the columns,
    /// in the box, and in the search.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The roots p and q; p has x, whose children are px1 and px2; q has x, whose child is qx1; the rows are named by the keys of
    ///   their paths joined by dots. The value p, x, px2; Search.
    ///
    /// Steps:
    /// - Read the box; click the box, click q, click q's x, and read the rows; click qx1 and read the box; click the box, click p and
    ///   p's x, and read the rows; Esc; click the box, which focuses the search field; type "x1" and read the results.
    ///
    /// Expected:
    /// - "p / x / px2"; p q q.x q.x.qx1; "q / x / qx1"; p p.x p.x.px1 p.x.px2 q; the results p / x / px1 and q / x / qx1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SameKeyUnderTwoParents_EachShowsItsOwnChildren()
    {
        var value = Signal.Create<IReadOnlyList<string>>(["p", "x", "px2"]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { Search = true }, twoParents: true);

        string before = scene.BoxText();
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("q"));
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("q.x"));
        _ = scene.App.PumpAndSettle();
        string underQ = string.Join(' ', scene.Rows());
        scene.App.Pointer.Click(scene.Item("q.x.qx1"));
        _ = scene.App.PumpAndSettle();
        string chosen = scene.BoxText();
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("p"));
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("p.x"));
        _ = scene.App.PumpAndSettle();
        string underP = string.Join(' ', scene.Rows());
        scene.Press(Key.Escape);
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Type("x1");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("p / x / px2", "p q q.x q.x.qx1", "q / x / qx1", "p p.x p.x.px1 p.x.px2 q"), (before, underQ, chosen, underP));
        Assert.Equal(["p / x / px1", "q / x / qx1"], scene.Results());
    }

    /// <summary>
    /// With OpenOnHover, the pointer over a node shows its children's column without choosing it; without the option it shows none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value; a cascader with OpenOnHover and one without.
    ///
    /// Steps:
    /// - In each, click the box, move the pointer over b, and read the rows and the value.
    ///
    /// Expected:
    /// - a b b1 and empty; a b and empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenOnHover_ThePointerOpensTheNextColumn()
    {
        string[] seen = new string[2];
        for (int i = 0; i < 2; i++)
        {
            var value = Signal.Create<IReadOnlyList<string>>([]);
            await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { OpenOnHover = i == 0 });
            scene.App.Pointer.Click(scene.Box);
            _ = scene.App.PumpAndSettle();
            Rect b = scene.App.Frames.WindowBox(scene.Item("b").Node);
            scene.App.Pointer.Move((int)b.X + 10, (int)b.Y + 10);
            _ = scene.App.PumpAndSettle();
            seen[i] = $"{string.Join(' ', scene.Rows())} [{Scene.Text(value)}]";
        }

        Assert.Equal(["a b b1 []", "a b []"], seen);
    }

    /// <summary>
    /// A node that cannot be chosen is disabled: a click on it chooses nothing and leaves the list open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value; IsEnabled false for a2.
    ///
    /// Steps:
    /// - Click the box, click a, click a2; read the value and the popups.
    ///
    /// Expected:
    /// - Empty, one popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IsEnabled_ANodeThatCannotBeChosenIsNot()
    {
        var value = Signal.Create<IReadOnlyList<string>>([]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { IsEnabled = s => s != "a2" });

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("a"));
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Item("a2"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((string.Empty, 1), (Scene.Text(value), scene.App.Popups.Count));
    }

    /// <summary>
    /// The search shows, in place of the columns, the paths to a node with no children a node of which holds the text, ignoring case,
    /// each as its texts joined; with no match it shows "No results"; a click on a result chooses its path and closes the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value; Search.
    ///
    /// Steps:
    /// - Click the box, which focuses the search field, type "A1", and read the results and the trees; type "z" and read the results and the
    ///   text "No results"; take the two letters out, type "b", and click the result "b / b1".
    ///
    /// Expected:
    /// - a / a1 / a1x, a / a1 / a1y, and no tree; none and one "No results"; then the value b b1 and no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_ShowsTheJoinedPaths_AndAClickChoosesOne()
    {
        var value = Signal.Create<IReadOnlyList<string>>([]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { Search = true });

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Type("A1");
        _ = scene.App.PumpAndSettle();
        (string[] found, int trees) = (scene.Results(), scene.App.FindByRole(SemanticsRole.Tree).Count);
        _ = scene.App.Keyboard.Type("z");
        _ = scene.App.PumpAndSettle();
        (string[] none, int label) = (scene.Results(), scene.App.FindByRole(SemanticsRole.Text, "No results").Count);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Type("b");
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.ListItem)));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["a / a1 / a1x", "a / a1 / a1y"], found);
        Assert.Equal((0, 0, 1), (trees, none.Length, label));
        Assert.Equal(("b b1", 0), (Scene.Text(value), scene.App.Popups.Count));
    }

    /// <summary>
    /// The text of a search that finds nothing is a polite live text, which assistive technology reads as it appears: it stays the
    /// same node with the same words while another search finds nothing either, so it is not read again, and it leaves with a
    /// search that finds something, so the next one is read anew (Issue #1742).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value; Search.
    ///
    /// Steps:
    /// - Click the box, which focuses the search field; type "a", "z", and "q", then take the two last letters out, reading the texts "No results" and their live
    ///   settings after each search.
    ///
    /// Expected:
    /// - None; one, polite; the same one, polite; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_NothingMatches_ReadsTheTextOnce_Politely()
    {
        var value = Signal.Create<IReadOnlyList<string>>([]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { Search = true });

        (Element Text, SemanticsLive Live)[] Read() =>
            [.. scene.App.FindByRole(SemanticsRole.Text, "No results").Select(e => (e, scene.App.AccessibilityOf(e).Live))];
        (Element Text, SemanticsLive Live)[] Type(string text)
        {
            _ = scene.App.Keyboard.Type(text);
            _ = scene.App.PumpAndSettle();
            return Read();
        }

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        (Element Text, SemanticsLive Live)[] some = Type("a");
        (Element Text, SemanticsLive Live)[] none = Type("z");
        (Element Text, SemanticsLive Live)[] still = Type("q");
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.PumpAndSettle();

        Assert.Empty(some);
        Assert.Equal(SemanticsLive.Polite, Assert.Single(none).Live);
        Assert.Equal(none, still);
        Assert.Empty(Read());
    }

    /// <summary>
    /// With ChooseAnyLevel, the search shows the paths that end at a node with children too; ResultRow makes the look of each result
    /// from the nodes of its path and its joined text (Issue #1595's decision 15).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty value; Search, ChooseAnyLevel, and a ResultRow that names its box by the nodes of the path joined by "+" and keeps
    ///   the texts it is given.
    ///
    /// Steps:
    /// - Click the box, which focuses the search field, type "a1"; read the results and the texts.
    ///
    /// Expected:
    /// - a+a1, a+a1+a1x, a+a1+a1y; a / a1, a / a1 / a1x, a / a1 / a1y.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ResultRow_MakesTheLookFromThePath()
    {
        var value = Signal.Create<IReadOnlyList<string>>([]);
        var texts = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            value,
            new CascaderOptions<string>
            {
                Search = true,
                ChooseAnyLevel = true,
                ResultRow = look =>
                {
                    texts.Add(look.Text);
                    return Box()
                        .Width(200)
                        .Height(20)
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Name = string.Join('+', look.Path) });
                },
            }
        );

        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Type("a1");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            ["a+a1", "a+a1+a1x", "a+a1+a1y"],
            scene.App.FindByRole(SemanticsRole.Text).Select(e => scene.App.AccessibilityOf(e).Name).Where(n => n?.Contains('+') == true)
        );
        Assert.Equal(["a / a1", "a / a1 / a1x", "a / a1 / a1y"], texts.Distinct());
    }

    /// <summary>
    /// A frame in which nothing changes allocates nothing: with the list open on a path, the pointer moving inside the row it is
    /// over, and the frames that follow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The value a, a1, a1x; OpenOnHover; the list opened by a click, the pointer over a1x.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, after 100 to warm up: move the pointer by one
    ///   pixel right or back inside a1x by the iteration's number, and pump 16 ms.
    ///
    /// Expected:
    /// - No window allocates; the value and the open list stay as they were.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyFrame_AllocatesNothing()
    {
        var value = Signal.Create<IReadOnlyList<string>>(["a", "a1", "a1x"]);
        await using Scene scene = await Scene.StartAsync(value, new CascaderOptions<string> { OpenOnHover = true });
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        Rect row = scene.App.Frames.WindowBox(scene.Item("a1x").Node);
        int x = (int)row.X + 10;
        int y = (int)row.Y + 10;
        _ = scene.App.AccessibilityTree();

        void Step(int i)
        {
            scene.App.Pointer.Move(x + (i & 1), y);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

        Assert.Equal(("a a1 a1x", 1), (Scene.Text(value), scene.App.Popups.Count));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<XylemUI.Handle<UiNode>, string> _names = [];

        private Scene(HeadlessApp app, Element box) => (App, Box) = (app, box);

        public HeadlessApp App { get; private set; }

        public Element Box { get; private set; }

        public Signal<IReadOnlyList<string>> Roots { get; private set; } = Signal.Create<IReadOnlyList<string>>(["a", "b"]);

        public Dictionary<string, Signal<IReadOnlyList<string>>> Children { get; private set; } =
            new()
            {
                ["a"] = Signal.Create<IReadOnlyList<string>>(["a1", "a2"]),
                ["a1"] = Signal.Create<IReadOnlyList<string>>(["a1x", "a1y"]),
                ["b"] = Signal.Create<IReadOnlyList<string>>(["b1"]),
            };

        // An item of the tree of two parents is the keys of its path joined by dots; its key and its text are its last key.
        public static string Last(string item) => item[(item.LastIndexOf('.') + 1)..];

        public static async Task<Scene> StartAsync(
            Signal<IReadOnlyList<string>> value,
            CascaderOptions<string>? options = null,
            bool twoParents = false
        )
        {
            var holder = new Scene(null!, default);
            if (twoParents)
            {
                holder.Roots = Signal.Create<IReadOnlyList<string>>(["p", "q"]);
                holder.Children = new()
                {
                    ["p"] = Signal.Create<IReadOnlyList<string>>(["p.x"]),
                    ["q"] = Signal.Create<IReadOnlyList<string>>(["q.x"]),
                    ["p.x"] = Signal.Create<IReadOnlyList<string>>(["p.x.px1", "p.x.px2"]),
                    ["q.x"] = Signal.Create<IReadOnlyList<string>>(["q.x.qx1"]),
                };
            }

            Element box = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    box = Cascader(holder.Roots, Last, holder.ChildrenOf, holder.HasChildren, value, Last, holder.Row, options).Width(200).Height(24);
                    return Column(box, Elements.Box().Width(20).Height(20).Focusable());
                },
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 800,
                    Height = 600,
                    CaretBlink = false,
                }
            );
            _ = app.PumpAndSettle();
            holder.App = app;
            holder.Box = box;
            return holder;
        }

        public static string Text(Signal<IReadOnlyList<string>> value) => string.Join(' ', value.Get());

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

        // The rows of the open columns, in the order of the tree: a node, then its children shown.
        public string[] Rows() => [.. App.FindByRole(SemanticsRole.TreeItem).Select(e => _names[e.Node])];

        // The results of the search, by their names.
        public string[] Results() => [.. App.FindByRole(SemanticsRole.ListItem).Select(e => App.AccessibilityOf(e).Name ?? string.Empty)];

        public string BoxText() => App.AccessibilityOf(Box).Name ?? string.Empty;

        public void Press(Key key)
        {
            _ = App.Keyboard.Press(key);
            _ = App.PumpAndSettle();
        }

        // The focused row's item, "box" for the box, "other" for any other node.
        public string FocusedName()
        {
            XylemUI.Handle<UiNode> focused = App.Tree.MainWindow.Focus.Focused;
            return focused == Box.Node ? "box" : _names.GetValueOrDefault(focused, "other");
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
