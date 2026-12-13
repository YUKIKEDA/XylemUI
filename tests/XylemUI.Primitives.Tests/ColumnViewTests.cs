using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The column view (row B4, implementation PR 9, design §13.1, "The list and data group", "Column view") over a headless window of
// 800 × 600: the columns the path shows, the keys across the columns, the path a gone key cuts, Tab, typing, and the roles. The roots
// are a, b, and c; a has a1, a2, and a3, a1 has a1x and a1y, b has b0 to b29, and c has none. Each row is a 200 × 20 box with no text,
// and each column is 200 wide in a view of 400 × 200, between two focusable 50 × 20 boxes.
public sealed class ColumnViewTests
{
    /// <summary>
    /// The first column holds the roots, and each node of the path with children shows them in the next column; a shorter path shows
    /// fewer columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1.
    ///
    /// Steps:
    /// - Read the columns; write the path b; read them again; write the path c; read them again.
    ///
    /// Expected:
    /// - a b c | a1 a2 a3 | a1x a1y; then a b c | b0 ... (the rows made); then a b c alone, since c has no children.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_FollowThePath_AChildlessNodeShowsNone()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);

        string first = scene.ColumnsText();
        scene.Path.Set(["b"]);
        _ = scene.App.PumpAndSettle();
        string second = scene.ColumnsText();
        scene.Path.Set(["c"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a b c | a1 a2 a3 | a1x a1y", first);
        Assert.StartsWith("a b c | b0 b1 b2", second, StringComparison.Ordinal);
        Assert.Equal("a b c", scene.ColumnsText());
    }

    /// <summary>
    /// The arrows along a column select the node reached and show its children after it; the right arrow moves to the first child and
    /// adds it to the path; the left arrow moves to the parent and takes the child off the path; the right arrow on a node with no
    /// children does nothing (the answer to question 44 asked on Issue #1323, (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty path, a focused.
    ///
    /// Steps:
    /// - Down, Right, Down, Left, Left, End, Right; read the focused row and the path after each.
    ///
    /// Expected:
    /// - b [b]; b0 [b b0]; b1 [b b1]; b [b]; b [b]; c [c]; c [c].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_MoveAlongAndAcrossColumns_ThePathFollows()
    {
        await using Scene scene = await Scene.StartAsync([], focus: "a");

        string[] seen = scene.Keys(Key.Down, Key.Right, Key.Down, Key.Left, Key.Left, Key.End, Key.Right);

        Assert.Equal(["b [b]", "b0 [b b0]", "b1 [b b1]", "b [b]", "b [b]", "c [c]", "c [c]"], seen);
    }

    /// <summary>
    /// A path whose key is not a child of the node before it is cut there and written back; so is a path whose node goes from its
    /// parent's children (the answer to question 47 asked on Issue #1323, (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1, a1x.
    ///
    /// Steps:
    /// - Write the path a, zz, a1x; read it; write a, a1, a1x; take a1 out of a's children; read the path and the columns.
    ///
    /// Expected:
    /// - [a]; then [a] and the columns a b c | a2 a3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Path_KeyNotAChild_IsCutAndWrittenBack()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1", "a1x"]);

        scene.Path.Set(["a", "zz", "a1x"]);
        _ = scene.App.PumpAndSettle();
        string cut = scene.PathText();
        scene.Path.Set(["a", "a1", "a1x"]);
        _ = scene.App.PumpAndSettle();
        scene.Children["a"].Set(["a2", "a3"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[a]", cut);
        Assert.Equal("[a]", scene.PathText());
        Assert.Equal("a b c | a2 a3", scene.ColumnsText());
    }

    /// <summary>
    /// Tab stops once in the view: at the path's last node when no row was focused, and at the row focused last after; Shift+Tab comes
    /// back to it (the answer to question 49 asked on Issue #1323, (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1; the box before the view focused.
    ///
    /// Steps:
    /// - Tab, Tab; Shift+Tab; Left; Tab, Shift+Tab.
    ///
    /// Expected:
    /// - a1, the box after, a1; a; the box after, a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnceInTheView_AtTheRowFocusedLast()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        string[] seen = scene.Keys(
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.Shift),
            (Key.Left, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.Shift)
        );

        Assert.Equal(["a1 [a a1]", "after [a a1]", "a1 [a a1]", "a [a]", "after [a]", "a [a]"], seen);
    }

    /// <summary>
    /// Typing finds a node in the focused column only, and selects it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1; a1 focused.
    ///
    /// Steps:
    /// - Type "a3"; wait 2 s; type "b".
    ///
    /// Expected:
    /// - a3 [a a3]; then a3 [a a3]: b is in the first column, not the focused one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_FindsInTheFocusedColumn()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"], focus: "a1");

        scene.Type("a3");
        string first = scene.State();
        scene.App.Time.Advance(TimeSpan.FromSeconds(2));
        scene.Type("b");

        Assert.Equal("a3 [a a3]", first);
        Assert.Equal("a3 [a a3]", scene.State());
    }

    /// <summary>
    /// Assistive technology reads a tree whose rows are its items, with their level (the column's number), their place and count
    /// among their siblings, whether they are on the path, and whether they open and are open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1.
    ///
    /// Steps:
    /// - Read the view's role, and a's, a2's, a1's, and a1y's information.
    ///
    /// Expected:
    /// - Tree; a: level 1, 1 of 3, selected, open; a2: level 2, 2 of 3, not selected, closed (no children: not expandable); a1:
    ///   level 2, selected, open; a1y: level 3, 2 of 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TreeItems_LevelPlaceCountAndOpenState()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);

        AccessibilityTree tree = scene.App.AccessibilityTree();
        AccessibilityNode box = tree.Find(scene.Box.Node)!;
        AccessibilityNodeInfo a = scene.App.AccessibilityOf(scene.Row("a"));
        AccessibilityNodeInfo a2 = scene.App.AccessibilityOf(scene.Row("a2"));
        AccessibilityNodeInfo a1 = scene.App.AccessibilityOf(scene.Row("a1"));
        AccessibilityNodeInfo a1y = scene.App.AccessibilityOf(scene.Row("a1y"));

        Assert.Equal(SemanticsRole.Tree, box.Role);
        Assert.Equal(
            (SemanticsRole.TreeItem, 1, 1, SemanticsStates.Selected, (bool?)true),
            (a.Role, a.Level, a.PositionInSet, a.States & SemanticsStates.Selected, a.IsExpanded)
        );
        Assert.Equal((2, 2, SemanticsStates.None, (bool?)null), (a2.Level, a2.PositionInSet, a2.States & SemanticsStates.Selected, a2.IsExpanded));
        Assert.Equal((2, SemanticsStates.Selected, (bool?)true), (a1.Level, a1.States & SemanticsStates.Selected, a1.IsExpanded));
        Assert.Equal((3, 2), (a1y.Level, a1y.PositionInSet));
    }

    /// <summary>
    /// A column that comes after the last one the view shows is scrolled into view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a (two columns fill the view of 400).
    ///
    /// Steps:
    /// - Write the path a, a1; read the third column's box.
    ///
    /// Expected:
    /// - The view scrolled by 200: the third column's left edge is at the view's 200.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NewColumn_PastTheView_IsScrolledIntoView()
    {
        await using Scene scene = await Scene.StartAsync(["a"]);

        scene.Path.Set(["a", "a1"]);
        _ = scene.App.PumpAndSettle();

        Rect view = scene.App.Frames.WindowBox(scene.Box.Node);
        Rect third = scene.App.Frames.WindowBox(scene.Row("a1x").Node);
        Assert.Equal(view.X + 200, third.X, 0.5f);
    }

    /// <summary>
    /// The options' width must be a finite number above 0, and their text names the width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with 0, NaN, and infinity; read the text of the defaults.
    ///
    /// Expected:
    /// - Each throws ArgumentOutOfRangeException; the text holds 220.
    /// </remarks>
    [Fact]
    public void Options_WidthNotAboveZeroOrNotFinite_Throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ColumnViewOptions { ColumnWidth = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ColumnViewOptions { ColumnWidth = float.NaN });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ColumnViewOptions { ColumnWidth = float.PositiveInfinity });
        Assert.Equal(220, new ColumnViewOptions().ColumnWidth);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<NodeHandle, string> _names = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Roots { get; } = Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]);

        public Dictionary<string, Signal<IReadOnlyList<string>>> Children { get; } = [];

        public Signal<IReadOnlyList<string>> Path { get; } = Signal.Create<IReadOnlyList<string>>([]);

        public Element Box { get; private set; }

        public Element Before { get; private set; }

        public Element After { get; private set; }

        public static async Task<Scene> StartAsync(string[] path, string? focus = null)
        {
            var scene = new Scene();
            scene.Children["a"] = Signal.Create<IReadOnlyList<string>>(["a1", "a2", "a3"]);
            scene.Children["a1"] = Signal.Create<IReadOnlyList<string>>(["a1x", "a1y"]);
            scene.Children["b"] = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 30).Select(i => $"b{i}")]);
            scene.Path.Set(path);
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.Box = ColumnView(
                        scene.Roots,
                        s => s,
                        s => scene.Children.TryGetValue(s, out Signal<IReadOnlyList<string>>? kids) ? kids : Signal.Create<IReadOnlyList<string>>([]),
                        scene.Children.ContainsKey,
                        scene.Path,
                        s => s,
                        scene.MakeRow,
                        new ColumnViewOptions { ColumnWidth = 200 }
                    )
                    .Width(400)
                    .Height(200);
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(scene.Before, scene.Box, scene.After);
            });
            _ = scene.App.PumpAndSettle();
            if (focus is not null)
            {
                _ = scene.App.Focus(scene.Row(focus));
                _ = scene.App.PumpAndSettle();
            }

            return scene;
        }

        public string[] Keys(params Key[] keys) => Keys([.. keys.Select(k => (k, KeyModifiers.None))]);

        // The focused row and the path after each key.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i].Key, keys[i].Modifiers);
                _ = App.PumpAndSettle();
                seen[i] = State();
            }

            return seen;
        }

        public void Type(string text)
        {
            foreach (char c in text)
            {
                _ = App.Input.Handle(new TextInput(c.ToString(), App.Time.Elapsed));
                _ = App.PumpAndSettle();
            }
        }

        public string State() => $"{FocusedText()} {PathText()}";

        public string FocusedText()
        {
            NodeHandle focused = App.Tree.Focus.Focused;
            return focused == After.Node ? "after"
                : focused == Before.Node ? "before"
                : _names.TryGetValue(focused, out string? name) ? name
                : "other";
        }

        public string PathText() => "[" + string.Join(' ', Path.Get()) + "]";

        // The rows made, column by column from the left, each in the order of its positions.
        public string ColumnsText() =>
            string.Join(
                " | ",
                _rows
                    .Where(r => App.Tree.Nodes.IsAlive(r.Value.Node) && Visible(r.Value))
                    .GroupBy(r => App.Frames.WindowBox(r.Value.Node).X)
                    .OrderBy(g => g.Key)
                    .Select(g => string.Join(' ', g.OrderBy(r => App.Frames.WindowBox(r.Value.Node).Y).Select(r => r.Key)))
            );

        public Element Row(string item) => _rows[item];

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // A row is in a column the view shows while its node is below the view's box.
        private bool Visible(Element row)
        {
            for (NodeHandle at = row.Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == Box.Node)
                {
                    return true;
                }
            }

            return false;
        }

        // No text: a text needs HarfBuzz, which the headless tests on Linux and macOS do not load.
        private Element MakeRow(TreeRowLook<string> look)
        {
            string name = look.Item.Get();
            Element row = Box().Width(200).Height(20);
            _rows[name] = row;
            _names[row.Node] = name;
            return row;
        }
    }
}
