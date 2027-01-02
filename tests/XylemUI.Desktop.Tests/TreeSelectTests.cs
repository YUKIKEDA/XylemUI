using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The tree selects (row B2b, design §13.1, "選ぶ組の残り", "ツリーから選ぶ Select") in a headless window of the "en" locale: opening
// and closing, choosing one node, checking many and the tags, the search, and the roles. The roots are a and b; a has a1 and a2, a1
// has a1x and a1y, and b has b1. Each row is a 200 × 20 box; a focusable box comes before the select and one after it.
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
            (value.Peek(), scene.App.FindByRole(SemanticsRole.Tree).Count, scene.App.Tree.MainWindow.Focus.Focused == scene.Box.Node, scene.BoxText())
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
        (string[] after, string name, int open) = (scene.Tags(), scene.BoxText(), scene.App.FindByRole(SemanticsRole.Tree).Count);
        _ = scene.App.Focus(scene.Item("a2"));
        scene.Press(Key.Space);
        bool off = !checkedKeys.Peek().Contains("a2");
        scene.Press(Key.Space);

        Assert.Equal(["a1x", "b1"], before);
        Assert.Equal((places[0].Y, places[0].X + 30), (places[1].Y, places[1].X));
        Assert.Equal(["a1x", "a2"], after);
        Assert.Equal(("a1x a2 +1", 1), (name, open));
        Assert.Equal((true, true), (off, checkedKeys.Peek().Contains("a2")));
    }

    /// <summary>
    /// The linked checks skip the nodes that cannot be chosen, as Ant Design's tree select (rc-tree v5.13.1's conductUtil.ts): a toggle
    /// sets and clears only the descendants that can be chosen, through nodes that can, and a parent counts only its children that can
    /// be chosen; a node that cannot, or whose children all cannot, has its own key's check, and a checked node that cannot be chosen
    /// keeps its check, and its tag, when its parent is cleared.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Selects of many with no search, over a (a1 (a1x, a1y), a2) and b (b1), the tags of the default way: one with a1 not enabled
    ///   and nothing checked; one with a1 and a2 not enabled and nothing checked; one with a2 not enabled and a, a1, a1x, a1y, and a2
    ///   checked.
    ///
    /// Steps:
    /// - In each, focus the box, press Down (the focus on a's row), and Space; read the checked keys, a's check, and the tags.
    ///
    /// Expected:
    /// - a and a2, a checked, the tag a2 (a1's children kept, as a1 is); a alone, a checked, the tag a; a2 alone, a unchecked, the
    ///   tag a2.
    /// </remarks>
    /// <param name="disabled">The nodes that cannot be chosen.</param>
    /// <param name="before">The keys checked at the start.</param>
    /// <param name="after">The keys checked after the toggle of a.</param>
    /// <param name="parent">a's check after the toggle.</param>
    /// <param name="tags">The tags after the toggle.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("a1", "", "a a2", CheckState.Checked, "a2")]
    [InlineData("a1 a2", "", "a", CheckState.Checked, "a")]
    [InlineData("a2", "a a1 a1x a1y a2", "a2", CheckState.Unchecked, "a2")]
    public async Task Many_LinkedChecks_SkipTheNodesThatCannotBeChosen(string disabled, string before, string after, CheckState parent, string tags)
    {
        HashSet<string> off = [.. disabled.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        var checkedKeys = Signal.Create<IReadOnlySet<string>>(new HashSet<string>(before.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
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
                new TreeSelectOptions<string, string> { Search = false, IsEnabled = k => !off.Contains(k) }
            )
        );

        _ = scene.App.Focus(scene.Box);
        scene.Press(Key.Down);
        scene.Press(Key.Space);

        Assert.Equal(after.Split(' '), checkedKeys.Peek().Order(StringComparer.Ordinal));
        Assert.Equal(parent, scene.Check("a"));
        Assert.Equal(tags.Split(' '), scene.Tags());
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
        bool focused = scene.App.Tree.MainWindow.Focus.Focused == field.Node;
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
    /// Closing the tree empties the search, in a select of one and in one of many, though the focus stays in the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select with a search and no value, whose tree is closed.
    ///
    /// Steps:
    /// - Press the box; type "A1" and read the field's text and the rows; press Esc; read the text, the trees, and the focus; press Down;
    ///   read the rows.
    ///
    /// Expected:
    /// - "A1" with a a1 a1x a1y; then no text, no tree, and the focus in the field; then a and b, both closed.
    /// </remarks>
    /// <param name="many">Whether the select is one of many.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Search_IsEmptiedWhenTheTreeCloses(bool many)
    {
        var value = Signal.Create(string.Empty);
        var checkedKeys = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        await using Scene scene = await Scene.StartAsync(s =>
            many
                ? TreeMultiSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, checkedKeys, k => k, s.Row, k => Box().Width(30).Height(20))
                : TreeSelect(
                    s.Roots,
                    k => k,
                    s.ChildrenOf,
                    s.HasChildren,
                    value,
                    k => k,
                    s.Row,
                    new TreeSelectOptions<string, string> { Search = true }
                )
        );
        scene.App.Pointer.Click(scene.Box);
        _ = scene.App.PumpAndSettle();
        Element field = scene.App.FindByRole(SemanticsRole.ComboBox)[0];
        string Text() => scene.App.AccessibilityOf(field).Value ?? string.Empty;

        _ = scene.App.Keyboard.Type("A1");
        _ = scene.App.PumpAndSettle();
        (string typed, string[] found) = (Text(), scene.Rows());
        scene.Press(Key.Escape);
        (string closed, int trees, bool focused) = (Text(), scene.Trees, scene.App.Tree.MainWindow.Focus.Focused == field.Node);
        scene.Press(Key.Down);
        string[] again = scene.Rows();

        Assert.Equal("A1", typed);
        Assert.Equal(["a", "a1", "a1x", "a1y"], found);
        Assert.Equal((string.Empty, 0, true), (closed, trees, focused));
        Assert.Equal(["a", "b"], again);
    }

    /// <summary>
    /// The text of a search that keeps nothing is a polite live text, which assistive technology reads as it appears: it stays the
    /// same node with the same words while another search keeps nothing either, so it is not read again, and it leaves with a
    /// search that keeps something, so the next one is read anew (Issue #1742).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one with a search.
    ///
    /// Steps:
    /// - Click the box; type "a", "z", and "q", then take the two last letters out, reading the texts "No results found" and their live
    ///   settings after each search.
    ///
    /// Expected:
    /// - None; one, polite; the same one, polite; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_NothingMatches_ReadsTheTextOnce_Politely()
    {
        var value = Signal.Create("b");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row, new TreeSelectOptions<string, string> { Search = true })
        );

        (Element Text, SemanticsLive Live)[] Read() =>
            [.. scene.App.FindByRole(SemanticsRole.Text, "No results found").Select(e => (e, scene.App.AccessibilityOf(e).Live))];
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
    /// A check on a node while the search hides some of its descendants checks the hidden ones too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of many, which takes the search by default, with nothing checked.
    ///
    /// Steps:
    /// - Press the box; type "a1x"; read the rows; press Up twice and Enter on a; read the set; empty the search; read a's check and the set.
    ///
    /// Expected:
    /// - a a1 a1x shown, a1y and a2 hidden; then a, a1, a1x, a1y, and a2 checked; after, a checked and the same set.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Many_CheckWhileSearching_ChecksTheHiddenDescendants()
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
        _ = scene.App.Keyboard.Type("a1x");
        _ = scene.App.PumpAndSettle();
        string[] shown = scene.Rows();
        scene.Press(Key.Up);
        scene.Press(Key.Up);
        scene.Press(Key.Enter);
        string[] set = [.. checkedKeys.Peek().Order(StringComparer.Ordinal)];
        for (int i = 0; i < 3; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Back);
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal(["a", "a1", "a1x"], shown);
        Assert.Equal(["a", "a1", "a1x", "a1y", "a2"], set);
        Assert.Equal(CheckState.Checked, scene.Check("a"));
        Assert.Equal(["a", "a1", "a1x", "a1y", "a2"], checkedKeys.Peek().Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The keys of a select with no search: F4, Alt+Down, Enter, Space, and Down open the tree; F4, Alt+Up, and Esc close it with the
    /// value kept; Left goes to the parent and closes it; Page Down and Page Up go to the last and the first row; Tab and Shift+Tab
    /// close the tree and move the focus on from the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused select of one whose value is "a1y".
    ///
    /// Steps:
    /// - Press F4, F4, Alt+Down, Alt+Up, Enter, Esc, Space, Esc, reading the trees after each; press Down, Left, Left; read the focused
    ///   row and the rows; press Page Down, Page Up, reading the focused row; press Tab; read the trees and the focus; focus the box, press
    ///   Down and Shift+Tab; read the trees and the focus.
    /// - Read the value.
    ///
    /// Expected:
    /// - 1 0 1 0 1 0 1 0; a1, with a a1 a2 b; b, then a; no tree and the focus on the box after the select; no tree and the focus on the
    ///   box before it; the value a1y.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task One_KeysOfTheDesign()
    {
        var value = Signal.Create("a1y");
        await using Scene scene = await Scene.StartAsync(s => TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row));
        _ = scene.App.Focus(scene.Box);

        var trees = new List<int>();
        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.F4, KeyModifiers.None),
                (Key.F4, KeyModifiers.None),
                (Key.Down, KeyModifiers.Alt),
                (Key.Up, KeyModifiers.Alt),
                (Key.Enter, KeyModifiers.None),
                (Key.Escape, KeyModifiers.None),
                (Key.Space, KeyModifiers.None),
                (Key.Escape, KeyModifiers.None),
            }
        )
        {
            scene.Press(key, modifiers);
            trees.Add(scene.Trees);
        }

        scene.Press(Key.Down);
        scene.Press(Key.Left);
        scene.Press(Key.Left);
        (string? parent, string[] rows) = (scene.FocusedName(), scene.Rows());
        scene.Press(Key.PageDown);
        string? last = scene.FocusedName();
        scene.Press(Key.PageUp);
        string? first = scene.FocusedName();
        scene.Press(Key.Tab);
        (int afterTab, bool onAfter) = (scene.Trees, scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node);
        _ = scene.App.Focus(scene.Box);
        scene.Press(Key.Down);
        scene.Press(Key.Tab, KeyModifiers.Shift);

        Assert.Equal([1, 0, 1, 0, 1, 0, 1, 0], trees);
        Assert.Equal("a1", parent);
        Assert.Equal(["a", "a1", "a2", "b"], rows);
        Assert.Equal(("b", "a"), (last, first));
        Assert.Equal((0, true), (afterTab, onAfter));
        Assert.Equal((0, true), (scene.Trees, scene.App.Tree.MainWindow.Focus.Focused == scene.Before.Node));
        Assert.Equal("a1y", value.Peek());
    }

    /// <summary>
    /// The keys of a select that takes the search in its box: Down and Alt+Down open the tree; Esc and Alt+Up close it; Page Down and
    /// Page Up move the active row to the last and the first row; Left goes to the parent and closes it; Tab and Shift+Tab close the tree and
    /// move the focus on from the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one with a search whose value is "a1", its field focused.
    ///
    /// Steps:
    /// - Press Down, Esc, Alt+Down, Alt+Up, reading the trees after each; press Down; read the active row; press Left twice (a1 is
    ///   closed, so the first goes to a); read the rows and the active row; press Page Down, Page Up, reading the active row; press Tab; read the trees and the focus; press Shift+Tab
    ///   (back in the field), Down, Shift+Tab; read the trees and the focus.
    ///
    /// Expected:
    /// - 1 0 1 0; a1; then a, with a b; b, then a; no tree and the focus on the box after the select; no tree and the focus on the
    ///   box before it; the value a1 still.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_KeysOfTheDesign()
    {
        var value = Signal.Create("a1");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row, new TreeSelectOptions<string, string> { Search = true })
        );
        Element field = scene.App.FindByRole(SemanticsRole.ComboBox)[0];
        _ = scene.App.Focus(field);
        string? Active() => scene.NameOf(scene.App.AccessibilityOf(field).ActiveDescendant);

        var trees = new List<int>();
        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.Down, KeyModifiers.None),
                (Key.Escape, KeyModifiers.None),
                (Key.Down, KeyModifiers.Alt),
                (Key.Up, KeyModifiers.Alt),
            }
        )
        {
            scene.Press(key, modifiers);
            trees.Add(scene.Trees);
        }

        scene.Press(Key.Down);
        string? start = Active();
        scene.Press(Key.Left);
        scene.Press(Key.Left);
        (string[] rows, string? parent) = (scene.Rows(), Active());
        scene.Press(Key.PageDown);
        string? last = Active();
        scene.Press(Key.PageUp);
        string? first = Active();
        scene.Press(Key.Tab);
        (int afterTab, bool onAfter) = (scene.Trees, scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node);
        scene.Press(Key.Tab, KeyModifiers.Shift);
        scene.Press(Key.Down);
        scene.Press(Key.Tab, KeyModifiers.Shift);

        Assert.Equal([1, 0, 1, 0], trees);
        Assert.Equal("a1", start);
        Assert.Equal(["a", "b"], rows);
        Assert.Equal("a", parent);
        Assert.Equal(("b", "a"), (last, first));
        Assert.Equal((0, true), (afterTab, onAfter));
        Assert.Equal((0, true), (scene.Trees, scene.App.Tree.MainWindow.Focus.Focused == scene.Before.Node));
        Assert.Equal("a1", value.Peek());
    }

    /// <summary>
    /// In a select that takes the search in its box, Home and End stay the field's keys: they move the caret to the ends of the
    /// search's text, and the tree stays open with its active row (design §13.1, "検索の文字を打つ場所").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one with a search whose value is "a1", its field focused.
    ///
    /// Steps:
    /// - Type "a"; read the active row; press Home; read the trees and the active row; type "x"; press End; read the trees and the
    ///   active row; type "y"; read the field's text.
    ///
    /// Expected:
    /// - The active row a after the typing, and after Home and End; one tree throughout; the text "xay".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_HomeAndEnd_MoveTheCaret_AndKeepTheTree()
    {
        var value = Signal.Create("a1");
        await using Scene scene = await Scene.StartAsync(s =>
            TreeSelect(s.Roots, k => k, s.ChildrenOf, s.HasChildren, value, k => k, s.Row, new TreeSelectOptions<string, string> { Search = true })
        );
        Element field = scene.App.FindByRole(SemanticsRole.ComboBox)[0];
        _ = scene.App.Focus(field);
        string? Active() => scene.NameOf(scene.App.AccessibilityOf(field).ActiveDescendant);

        _ = scene.App.Keyboard.Type("a");
        _ = scene.App.PumpAndSettle();
        string? typed = Active();
        scene.Press(Key.Home);
        (int, string?) home = (scene.Trees, Active());
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.End);
        (int, string?) end = (scene.Trees, Active());
        _ = scene.App.Keyboard.Type("y");
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a", typed);
        Assert.Equal((1, "a"), home);
        Assert.Equal(1, end.Item1);
        Assert.Equal("xay", scene.App.AccessibilityOf(field).Value);
    }

    /// <summary>
    /// The tree's most height is a positive, finite number, as the select's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options of the heights 0, -1, NaN, and positive infinity, and of 100.
    ///
    /// Expected:
    /// - The first four throw ArgumentOutOfRangeException; 100 is kept.
    /// </remarks>
    [Fact]
    public void MaxDropDownHeight_IsAPositiveFiniteNumber()
    {
        foreach (float height in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TreeSelectOptions<string, string> { MaxDropDownHeight = height });
        }

        Assert.Equal(100f, new TreeSelectOptions<string, string> { MaxDropDownHeight = 100 }.MaxDropDownHeight);
    }

    /// <summary>
    /// In a box that takes the search, the tree opens under the whole box, not under the field after the value or the tags, and the
    /// focus stays in the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select of one with a search whose value is "a1" shown in a box 30 wide, and a select of many with a1x checked, each with
    ///   its field focused and its tree in a panel 150 wide.
    ///
    /// Steps:
    /// - Press Down; read the place of the popup's content, the box's, the field's, and the focus.
    ///
    /// Expected:
    /// - In both, the popup's content's start at the box's start, past which the field starts, and its top at the box's bottom; the focus on
    ///   the field.
    /// </remarks>
    /// <param name="many">Whether the select chooses many.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Search_TheTreeOpensUnderTheBox(bool many)
    {
        await using Scene scene = await Scene.StartAsync(s =>
            many
                ? TreeMultiSelect(
                    s.Roots,
                    k => k,
                    s.ChildrenOf,
                    s.HasChildren,
                    Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1x" }),
                    k => k,
                    s.Row,
                    k => Box().Width(30).Height(20),
                    new TreeSelectOptions<string, string> { Panel = Narrow }
                )
                : TreeSelect(
                    s.Roots,
                    k => k,
                    s.ChildrenOf,
                    s.HasChildren,
                    Signal.Create("a1"),
                    k => k,
                    s.Row,
                    new TreeSelectOptions<string, string>
                    {
                        Search = true,
                        Label = _ => Box().Width(30).Height(20),
                        Panel = Narrow,
                    }
                )
        );
        Element field = scene.App.FindByRole(SemanticsRole.ComboBox)[0];
        _ = scene.App.Focus(field);
        scene.Press(Key.Down);
        Rect popup = scene.App.Tree.GetRect(scene.App.Tree.Nodes.GetRef(scene.App.Popups[^1].Node).FirstChild);
        Rect box = scene.App.Tree.GetRect(scene.Box.Node);

        Assert.True(scene.App.Tree.GetRect(field.Node).X > box.X);
        Assert.Equal((box.X, box.Y + box.Height), (popup.X, popup.Y));
        Assert.Equal(field.Node, scene.App.Tree.MainWindow.Focus.Focused);

        // A panel narrower than the window, so that the window does not move the popup back to its start.
        static Element Narrow(Element list) => Box(list).Width(150);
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

        public Element Before { get; private set; }

        public Element After { get; private set; }

        public int Trees => App.FindByRole(SemanticsRole.Tree).Count;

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
                    holder.Before = Elements.Box().Width(20).Height(20).Focusable();
                    holder.After = Elements.Box().Width(20).Height(20).Focusable();
                    return Column(holder.Before, box, holder.After);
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

        public string? FocusedName() => _names.GetValueOrDefault(App.Tree.MainWindow.Focus.Focused);

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
