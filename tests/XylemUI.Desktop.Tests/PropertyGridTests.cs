using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The property grid (row B4, design §13.1, "The list and data group", "PropertyGrid"): by default the items "p0" to "p49" in the
/// categories "Appearance" (p0 to p9), "Editor" (p10 to p29), and "Files" (p30 to p49), each named "Item n" with the description
/// "Sets the value n" and a text field as its editor, whose test ID is the item's key, in a grid tall enough to make every row.
/// </summary>
public sealed class PropertyGridTests
{
    /// <summary>
    /// Each item's editor is named by its name and described by its description, in a list item under its category's group, which is
    /// named by its header; the grid is a list, and an item's place and count are within its category.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items.
    ///
    /// Steps:
    /// - Read p2's editor, the list item that holds it, the group "Appearance", and the list.
    ///
    /// Expected:
    /// - The editor an edit named "Item 2" and described by "Sets the value 2"; its list item the 3rd, with no count of its own; the group "Appearance" of 10; the list a list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_EditorNamedByItsName_ItemsInGroupsOfTheirCategories()
    {
        await using Scene scene = await Scene.StartAsync();

        AccessibilityNodeInfo editor = scene.App.AccessibilityOf(scene.Editor("p2"));
        AccessibilityNodeInfo item = scene.App.AccessibilityOf(scene.ItemOf("p2"));
        AccessibilityNodeInfo group = scene.App.AccessibilityOf(scene.Group("Appearance"));
        AccessibilityNodeInfo list = scene.App.AccessibilityOf(scene.List);

        Assert.Equal((SemanticsRole.Edit, "Item 2", "Sets the value 2"), (editor.Role, editor.Name, editor.Description));
        Assert.Equal((SemanticsRole.ListItem, 3, 0), (item.Role, item.PositionInSet, item.SizeOfSet));
        Assert.Equal((SemanticsRole.Group, 10), (group.Role, group.SizeOfSet));
        Assert.Equal(SemanticsRole.List, list.Role);
    }

    /// <summary>
    /// The categories and the items are in the app's order, each run of a category under one header; an item with no description
    /// has none, to the eye or to assistive technology.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of four items: b1 (Behavior), a1 and a2 (Appearance), c1 (Advanced); a2 with no description.
    ///
    /// Steps:
    /// - Read the headers and the items shown, in order, and a2's editor's description.
    ///
    /// Expected:
    /// - Behavior, Appearance, Advanced; b1, a1, a2, c1; a2's editor has no description.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Order_CategoriesAndItemsInTheAppsOrder()
    {
        PropertyItem[] items =
        [
            Item("b1", "B one", "Behavior", "First"),
            Item("a1", "A one", "Appearance", "Second"),
            Item("a2", "A two", "Appearance", null),
            Item("c1", "C one", "Advanced", "Fourth"),
        ];
        await using Scene scene = await Scene.StartAsync(items);

        AccessibilityNodeInfo a2 = scene.App.AccessibilityOf(scene.Editor("a2"));

        Assert.Equal(["Behavior", "Appearance", "Advanced"], scene.Headers());
        Assert.Equal(["b1", "a1", "a2", "c1"], scene.ShownKeys());
        Assert.Null(a2.Description);
    }

    /// <summary>
    /// A query hides the items of which some word typed starts no word of the name, the description, or the category, compared as
    /// ordinal text with the case ignored, and the categories left empty; a part inside a word does not match, and a query of white
    /// space shows every item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items.
    ///
    /// Steps:
    /// - Write the queries, reading the items shown and the headers after each: "item 1" (names), "SETS value 4" (descriptions, the
    ///   case ignored), "files 3" (a category and a name), "tem" (inside a word), "   " (white space).
    ///
    /// Expected:
    /// - "item 1": p1 and p10 to p19, under Appearance and Editor. "SETS value 4": p4 and p40 to p49, under Appearance and Files.
    ///   "files 3": p30 to p39, under Files (p3 is not in Files). "tem": nothing. "   ": the 50, under the three.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_EachWordStartsAWordOfTheNameDescriptionOrCategory()
    {
        await using Scene scene = await Scene.StartAsync();

        (string[] Keys, string[] Headers) names = scene.Search("item 1");
        (string[] Keys, string[] Headers) description = scene.Search("SETS value 4");
        (string[] Keys, string[] Headers) category = scene.Search("files 3");
        (string[] Keys, string[] Headers) inside = scene.Search("tem");
        (string[] Keys, string[] Headers) blank = scene.Search("   ");

        Assert.Equal(["p1", .. Keys(10, 10)], names.Keys);
        Assert.Equal(["Appearance", "Editor"], names.Headers);
        Assert.Equal(["p4", .. Keys(40, 10)], description.Keys);
        Assert.Equal(["Appearance", "Files"], description.Headers);
        Assert.Equal(Keys(30, 10), category.Keys);
        Assert.Equal(["Files"], category.Headers);
        Assert.Empty(inside.Keys);
        Assert.Empty(inside.Headers);
        Assert.Equal(Keys(0, 50), blank.Keys);
        Assert.Equal(["Appearance", "Editor", "Files"], blank.Headers);
    }

    /// <summary>
    /// What is typed in the search field is the query: typing hides the items, and Escape, which clears the field, shows them all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items with its own query, its search field focused.
    ///
    /// Steps:
    /// - Type "item 4"; read the items shown. Press Escape; read them.
    ///
    /// Expected:
    /// - p4 and p40 to p49; then the 50.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_TypedInTheField_IsTheQuery()
    {
        await using Scene scene = await Scene.StartAsync(ownQuery: false);
        _ = scene.App.Focus(scene.SearchBox);
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Type("item 4");
        _ = scene.App.PumpAndSettle();
        string[] typed = scene.ShownKeys();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        string[] cleared = scene.ShownKeys();

        Assert.Equal(["p4", .. Keys(40, 10)], typed);
        Assert.Equal(Keys(0, 50), cleared);
    }

    /// <summary>
    /// While nothing matches, the grid shows "No results found", a polite live text; while something matches, or nothing is typed,
    /// it is out of the accessibility tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items.
    ///
    /// Steps:
    /// - Read whether the text is in the accessibility tree. Write "zz"; read its live setting and its name. Write "item"; read
    ///   whether it is in the tree.
    ///
    /// Expected:
    /// - Not in the tree; then polite, "No results found"; then not in the tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_NothingMatches_ShowsNoResultsFound_Politely()
    {
        await using Scene scene = await Scene.StartAsync();

        bool before = scene.InTree(scene.Empty);
        _ = scene.Search("zz");
        AccessibilityNodeInfo empty = scene.App.AccessibilityOf(scene.Empty);
        _ = scene.Search("item");
        bool after = scene.InTree(scene.Empty);

        Assert.False(before);
        Assert.Equal((SemanticsLive.Polite, "No results found"), (empty.Live, empty.Name));
        Assert.False(after);
    }

    /// <summary>
    /// The search field is a search box named "Search" (its name in Japanese is in PrimitiveTranslationsTests); without
    /// <see cref="PropertyGridOptions.Search"/> the grid has no search field and shows every item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items, and another with the search off.
    ///
    /// Steps:
    /// - Read the search field's role and name. Read the search boxes of the second grid and the items it shows.
    ///
    /// Expected:
    /// - A search box "Search". No search box, and the 50 items.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SearchField_NamedSearch_OffWithoutSearch()
    {
        AccessibilityNodeInfo field;
        await using (Scene scene = await Scene.StartAsync())
        {
            field = scene.App.AccessibilityOf(scene.SearchBox);
        }

        await using Scene off = await Scene.StartAsync(options: new PropertyGridOptions { Search = false });

        Assert.Equal((SemanticsRole.SearchBox, "Search"), (field.Role, field.Name));
        Assert.Empty(off.App.FindByRole(SemanticsRole.SearchBox));
        Assert.Equal(Keys(0, 50), off.ShownKeys());
    }

    /// <summary>
    /// An item with a reset shows a "Reset to default" button while its value is not the default, and none, to the eye or to
    /// assistive technology, while it is; an item whose default is not known shows it always, and an item with no reset none. A press
    /// runs the reset; the button is named "Reset to default" and shows it as a tooltip (in Japanese in PrimitiveTranslationsTests).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three items: r1 with a reset and a default signal, false; r2 with a reset and no default signal; r3 with neither. The
    ///   buttons have no look of their own: the test gives r1's a size of 20 × 20.
    ///
    /// Steps:
    /// - Read the items whose button is in the accessibility tree, and the buttons' names. Click r1's button; read the resets run.
    ///   Set r1's default to true; read the items. Set it to false; read them. Move the pointer onto r1's button and pump past the
    ///   tooltip's delay; read the popups and the texts "Reset to default".
    ///
    /// Expected:
    /// - r1 and r2, both named "Reset to default"; one reset, r1's; then r2 alone; then r1 and r2; one popup, which holds the one
    ///   text "Reset to default".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reset_ShownWhileNotTheDefault_APressRunsIt()
    {
        var isDefault = Signal.Create(false);
        var resets = new List<string>();
        PropertyItem[] items =
        [
            Item("r1", "One", "Values", null) with
            {
                Reset = () => resets.Add("r1"),
                IsDefault = isDefault,
            },
            Item("r2", "Two", "Values", null) with
            {
                Reset = () => resets.Add("r2"),
            },
            Item("r3", "Three", "Values", null),
        ];
        await using Scene scene = await Scene.StartAsync(items);
        Element button = scene.ResetButton("r1");
        UiTree tree = scene.App.Tree;
        tree.SetStyle(button.Node, tree.Nodes.GetRef(button.Node).Layout.Style with { Width = Length.Px(20), Height = Length.Px(20) });
        _ = scene.App.PumpAndSettle();

        string[] first = scene.ResetRows();
        string?[] names = [.. scene.App.FindByRole(SemanticsRole.Button).Select(b => scene.App.AccessibilityOf(b).Name)];
        scene.App.Pointer.Click(button);
        _ = scene.App.PumpAndSettle();
        string[] pressed = [.. resets];
        isDefault.Set(true);
        _ = scene.App.PumpAndSettle();
        string[] atDefault = scene.ResetRows();
        isDefault.Set(false);
        _ = scene.App.PumpAndSettle();
        string[] again = scene.ResetRows();
        (int x, int y) = scene.App.CenterOf(button);
        scene.App.Pointer.Move(x, y);
        scene.App.Pump(TimeSpan.FromSeconds(1));
        int popups = scene.App.Popups.Count;
        int tips = scene.App.FindAll("Reset to default").Count;
        scene.App.Pointer.Move(700, 500);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["r1", "r2"], first);
        Assert.Equal(["Reset to default", "Reset to default"], names);
        Assert.Equal(["r1"], pressed);
        Assert.Equal(["r2"], atDefault);
        Assert.Equal(["r1", "r2"], again);
        Assert.Equal(1, popups);
        Assert.Equal(1, tips);
    }

    /// <summary>
    /// A press of "Reset to default" with Space that puts the value back to the default hides the button and gives its focus to the
    /// item's editor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An item whose reset writes true to its default signal, false at the start; its button focused.
    ///
    /// Steps:
    /// - Press Space and settle; read the focused node and whether the button is in the accessibility tree.
    ///
    /// Expected:
    /// - The item's editor has the focus; the button is not in the tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reset_ToTheDefault_GivesTheFocusToTheEditor()
    {
        var isDefault = Signal.Create(false);
        PropertyItem[] items = [Item("r1", "One", "Values", null) with { Reset = () => isDefault.Set(true), IsDefault = isDefault }];
        await using Scene scene = await Scene.StartAsync(items);
        Element button = scene.ResetButton("r1");
        _ = scene.App.Focus(button);
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Space);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("r1", scene.FocusedKey());
        Assert.False(scene.InTree(button));
    }

    /// <summary>
    /// The "Reset to default" button is made only while the item has a reset (the owner's decision on PR #1496's question 13): an
    /// item with none has no button node, an item that gains a reset makes its button, and one that loses it, written again under
    /// the same key, disposes the button and gives the focus the button had to the item's editor (question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two items: r1 with a reset, r2 with none.
    ///
    /// Steps:
    /// - Count the nodes in each row whose role is Button. Write the items again with a reset on r2; count r2's, read the button's
    ///   name, and focus it. Write the items again with no reset on r2; count r2's and read the focused node.
    ///
    /// Expected:
    /// - One in r1's row and none in r2's; then one in r2's, named "Reset to default"; then none, and r2's editor has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reset_ButtonMadeOnlyWhileTheItemHasAReset()
    {
        PropertyItem r1 = Item("r1", "One", "Values", null) with { Reset = static () => { } };
        PropertyItem r2 = Item("r2", "Two", "Values", null);
        await using Scene scene = await Scene.StartAsync([r1, r2]);

        int first = scene.ButtonsIn("r1");
        int none = scene.ButtonsIn("r2");
        scene.Items.Set([r1, r2 with { Reset = static () => { } }]);
        _ = scene.App.PumpAndSettle();
        int gained = scene.ButtonsIn("r2");
        Element button = scene.ResetButton("r2");
        string? name = scene.App.AccessibilityOf(button).Name;
        _ = scene.App.Focus(button);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set([r1, r2]);
        _ = scene.App.PumpAndSettle();
        int lost = scene.ButtonsIn("r2");

        Assert.Equal(1, first);
        Assert.Equal(0, none);
        Assert.Equal(1, gained);
        Assert.Equal("Reset to default", name);
        Assert.Equal(0, lost);
        Assert.Equal("r2", scene.FocusedKey());
    }

    /// <summary>
    /// A row with no "Reset to default" button lays out as one with a button that is hidden: the name at the start of its row and
    /// the editor at the end, where the editor of a row with a button is; and Tab goes from the editor before it to its editor,
    /// with no stop between.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two items: r1 with a reset, r2 with none; the search field focused.
    ///
    /// Steps:
    /// - Read r2's name's place in its row, the place of the node after the name, and the centers of both editors. Press Tab 4
    ///   times, reading the node focused after each.
    ///
    /// Expected:
    /// - The name at 0, the node after it 0 wide; the editors at the same x; r1's button (no test ID), r1, r2, then the box after
    ///   the grid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reset_NoButton_KeepsThePlacesAndTheTabOrder()
    {
        PropertyItem r1 = Item("r1", "One", "Values", null) with { Reset = static () => { } };
        PropertyItem r2 = Item("r2", "Two", "Values", null);
        await using Scene scene = await Scene.StartAsync([r1, r2]);
        _ = scene.App.Focus(scene.SearchBox);
        _ = scene.App.PumpAndSettle();

        UiTree tree = scene.App.Tree;
        NodeHandle name = scene.App.Find("Two").Node;
        float nameX = tree.Nodes.GetRef(name).Layout.Rect.X;
        NodeHandle after = tree.Nodes.GetRef(name).NextSibling;
        float afterWidth = tree.Nodes.GetRef(after).Layout.Rect.Width;
        int r1X = scene.App.CenterOf(scene.Editor("r1")).X;
        int r2X = scene.App.CenterOf(scene.Editor("r2")).X;
        var focused = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
            focused.Add(scene.FocusedKey());
        }

        Assert.Equal(0, nameX);
        Assert.Equal(0, afterWidth);
        Assert.Equal(r1X, r2X);
        Assert.Equal(["none", "r1", "r2", "after"], focused);
    }

    /// <summary>
    /// An editor whose field has a message (a part that reports a problem) keeps no line for it while the field shows none: its row
    /// is as tall as a row without one. The message shows under the name while the part reports a problem, and the row is as tall
    /// as before once it stops (Issue #2410).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of "Item 1", whose editor reports a problem that is none, and "Item 2", a text field, in one category.
    ///
    /// Steps:
    /// - Read the heights of both rows. Report the problem "Bad"; read the first row and the message. Report none; read the first row.
    ///
    /// Expected:
    /// - The rows equally tall; the first row taller, the message "Bad" in the layout; the first row as tall as the second again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Message_NoneShown_TakesNoLine_ShownUnderTheName()
    {
        var problem = Signal.Create<string?>(null);
        PropertyItem m = new("Item 1", "Values", () =>
        {
            FieldContext.Current.Use()!.ReportProblem(problem);
            return TextField(Signal.Create(string.Empty)).TestId("p1");
        });
        await using Scene scene = await Scene.StartAsync([m, Item("p2", "Item 2", "Values", null)]);
        float Height(string key) => scene.App.Tree.Nodes.GetRef(scene.RowOf(key).Node).Layout.Rect.Height;

        float plain = Height("p2");
        float before = Height("p1");
        problem.Set("Bad");
        _ = scene.App.PumpAndSettle();
        float shown = Height("p1");
        NodeHandle message = scene.App.Find("Bad").Node;
        bool inLayout = scene.App.Tree.Nodes.GetRef(message).Layout.Rect.Height > 0;
        problem.Set(null);
        _ = scene.App.PumpAndSettle();
        float after = Height("p1");

        Assert.Equal(plain, before);
        Assert.True(shown > plain, $"{shown} > {plain}");
        Assert.True(inLayout);
        Assert.Equal(plain, after);
    }

    /// <summary>
    /// The rows take no focus and the list holds no stop of Tab: Tab walks the editors in the order of the items, from the search
    /// field, making the rows past the ones made, and leaves the grid after the last; Shift+Tab walks back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items, 300 high, between two focusable boxes; the search field focused.
    ///
    /// Steps:
    /// - Press Tab 51 times, reading the editor focused after each. Press Shift+Tab 51 times, reading the same. Try to focus p49's
    ///   row and the list.
    ///
    /// Expected:
    /// - p0 to p49, then the box after the grid; p49 back to p0, then the search field. Neither the row nor the list takes the
    ///   focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_WalksTheEditorsInTheOrderOfTheItems_PastTheRowsMade()
    {
        await using Scene scene = await Scene.StartAsync(height: 300);
        _ = scene.App.Focus(scene.SearchBox);
        _ = scene.App.PumpAndSettle();

        string[] forward = scene.Tabs(51, KeyModifiers.None);
        string[] back = scene.Tabs(51, KeyModifiers.Shift);
        bool row = scene.App.Focus(scene.RowOf("p0"));
        bool list = scene.App.Focus(scene.List);

        Assert.Equal([.. Keys(0, 50), "after"], forward);
        Assert.Equal([.. Keys(0, 50).Reverse(), "search"], back);
        Assert.False(row);
        Assert.False(list);
    }

    /// <summary>
    /// The list's keys are not the grid's: the arrows, Home, End, and Space in an editor go on to the grid's ancestors and move no
    /// focus between the rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items whose editors are focusable boxes that take no key, p3's focused; the root counts the keys it gets.
    ///
    /// Steps:
    /// - Press Down, Up, End, Home, and Space; read the editor focused after each, and the keys the root got.
    ///
    /// Expected:
    /// - p3 after each; the root got the 5 keys.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_InAnEditor_GoOnToTheAncestors()
    {
        await using Scene scene = await Scene.StartAsync(plainEditors: true);
        _ = scene.App.Focus(scene.Editor("p3"));
        _ = scene.App.PumpAndSettle();

        var focused = new List<string>();
        foreach (Key key in (Key[])[Key.Down, Key.Up, Key.End, Key.Home, Key.Space])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            focused.Add(scene.FocusedKey());
        }

        Assert.Equal(["p3", "p3", "p3", "p3", "p3"], focused);
        Assert.Equal(5, scene.RootKeys);
    }

    /// <summary>
    /// With a list signal, a splice with nothing typed is the same splice of the rows, and one while a query hides items shows the new
    /// items that match and takes out the removed ones; an item written again writes its row's name and description again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of a list signal of the 50 items.
    ///
    /// Steps:
    /// - Take p5 out and splice q0 ("Item 100", Appearance) in at 1; read the items shown. Write "item 1"; take p12 out and splice q1
    ///   ("Item 101", Editor) and q2 ("Other", Editor) in at its place; read the items shown. Write ""; read them. Write p1 again as
    ///   "Renamed", described "Now described"; read its editor's name and description.
    ///
    /// Expected:
    /// - p0, q0, p1 to p4, p6 to p49. Under "item 1": q0, p1, p10, p11, q1, p13 to p19 (q2 and p12 are not). With nothing typed: p0,
    ///   q0, p1 to p4, p6 to p11, q1, q2, p13 to p49. p1's editor "Renamed", "Now described".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_SplicesFollow_WithAndWithoutAQuery()
    {
        await using Scene scene = await Scene.StartAsync(spliced: true);
        ListSignal<PropertyItem, string> list = scene.Spliced!;

        list.Splice(5, 1, []);
        list.Splice(1, 0, [Item("q0", "Item 100", "Appearance", null)]);
        _ = scene.App.PumpAndSettle();
        string[] plain = scene.ShownKeys();
        _ = scene.Search("item 1");
        list.Splice(list.IndexOf("p12"), 1, [Item("q1", "Item 101", "Editor", null), Item("q2", "Other", "Editor", null)]);
        _ = scene.App.PumpAndSettle();
        string[] searched = scene.ShownKeys();
        _ = scene.Search(string.Empty);
        string[] cleared = scene.ShownKeys();
        list.Splice(list.IndexOf("p1"), 1, [Item("p1", "Renamed", "Appearance", "Now described")]);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo renamed = scene.App.AccessibilityOf(scene.Editor("p1"));

        Assert.Equal(["p0", "q0", .. Keys(1, 4), .. Keys(6, 44)], plain);
        Assert.Equal(["q0", "p1", "p10", "p11", "q1", .. Keys(13, 7)], searched);
        Assert.Equal(["p0", "q0", .. Keys(1, 4), .. Keys(6, 6), "q1", "q2", .. Keys(13, 37)], cleared);
        Assert.Equal(("Renamed", "Now described"), (renamed.Name, renamed.Description));
    }

    /// <summary>
    /// A category put apart (its items again after another category's) is reported once, and each run is shown under a header of its
    /// own; two items of one key are reported, and the grid keeps what it showed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of a signal of the 50 items.
    ///
    /// Steps:
    /// - Set the items to p0 (Appearance), p10 (Editor), p1 (Appearance); take the reports; read the headers. Set them to p0 twice;
    ///   take the reports; read the items shown.
    ///
    /// Expected:
    /// - One InvalidOperationException; Appearance, Editor, Appearance. Then one InvalidOperationException, and p0, p10, p1 still.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Items_ApartOrOfOneKey_AreReported()
    {
        await using Scene scene = await Scene.StartAsync();
        IReadOnlyList<PropertyItem> all = scene.Items.Get();

        scene.Items.Set([all[0], all[10], all[1]]);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<ErrorReport> apart = scene.App.TakeExceptions();
        string[] headers = scene.Headers();
        scene.Items.Set([all[0], all[0]]);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<ErrorReport> twice = scene.App.TakeExceptions();

        Assert.IsType<InvalidOperationException>(Assert.Single(apart).Exception);
        Assert.Equal(["Appearance", "Editor", "Appearance"], headers);
        Assert.IsType<InvalidOperationException>(Assert.Single(twice).Exception);
        Assert.Equal(["p0", "p10", "p1"], scene.ShownKeys());
    }

    /// <summary>
    /// A query that keeps the items shown, the steady state of a search as a word is typed out, allocates nothing (design §13.1,
    /// "What the implementation PRs measure"): the comparison reads the texts in place and splices nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the 50 items, 300 high; the queries "item" and "it" made before, and warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: write "item" or "it", in turn, and settle.
    ///
    /// Expected:
    /// - No allocation; the 50 items and the 3 headers still in the list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_AQueryThatKeepsTheMatches_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(height: 300);
        Signal<string> query = scene.Query;
        string[] words = ["item", "it"];
        void Step(int i)
        {
            query.Set(words[i & 1]);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

        Assert.Equal(53, scene.Host.Count);
    }

    /// <summary>
    /// A word of an item's text is a run of letters, digits, and marks: punctuation and symbols part words, as zed's settings split
    /// them, so a word typed matches the start of a word after a hyphen, an underscore, an apostrophe, or a dot, and a word typed
    /// with punctuation in it matches none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An item named "font_size.default", in "Editor-Text", described "Café's niños".
    ///
    /// Steps:
    /// - Compare queries with the item.
    ///
    /// Expected:
    /// - "size", "DEFAULT", "text", "caf", "ni", "café" (with its combining accent), and "" match; "ont", "font_size", and
    ///   "editor text zz" do not.
    /// </remarks>
    [Fact]
    public void Matches_WordsArePartedByPunctuation()
    {
        PropertyItem item = new("font_size.default", "Editor-Text", () => Box()) { Description = "Cafe\u0301's ni\u00f1os" };

        Assert.All(["size", "DEFAULT", "text", "caf", "ni", "cafe\u0301", string.Empty], q => Assert.True(Primitive.PropertyMatches(item, q), q));
        Assert.All(["ont", "font_size", "editor text zz"], q => Assert.False(Primitive.PropertyMatches(item, q), q));
    }

    private static PropertyItem Item(string key, string name, string category, string? description) =>
        new(name, category, () => TextField(Signal.Create(string.Empty)).TestId(key)) { Description = description };

    private static string[] Keys(int start, int count) => [.. Enumerable.Range(start, count).Select(i => $"p{i}")];

    private sealed class Scene : IAsyncDisposable
    {
        private int _rootKeys;

        private Scene(Signal<IReadOnlyList<PropertyItem>> items, Signal<string> query)
        {
            Items = items;
            Query = query;
        }

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<PropertyItem>> Items { get; }

        public ListSignal<PropertyItem, string>? Spliced { get; private set; }

        // The query the grid reads, written in place of the search field's text.
        public Signal<string> Query { get; }

        public int RootKeys => _rootKeys;

        public Element Grid { get; private set; }

        // The grid's last child: the list, whose children are the rows.
        public Element List => new(App.Tree, LastChild(Grid.Node));

        // The text shown while nothing matches, before the list.
        public Element Empty => new(App.Tree, Before(Grid.Node, List.Node));

        public IVirtualHost Host => App.Tree.VirtualHostOf(List.Node)!;

        public Element SearchBox => Assert.Single(App.FindByRole(SemanticsRole.SearchBox));

        public static async Task<Scene> StartAsync(
            PropertyItem[]? items = null,
            PropertyGridOptions? options = null,
            bool spliced = false,
            bool plainEditors = false,
            float height = 5_000,
            bool ownQuery = true
        )
        {
            items ??=
            [
                .. Enumerable.Range(0, 50).Select(i => plainEditors ? Plain(i) : Item($"p{i}", $"Item {i}", CategoryOf(i), $"Sets the value {i}")),
            ];
            var scene = new Scene(Signal.Create<IReadOnlyList<PropertyItem>>(items), Signal.Create(string.Empty));
            options ??= new PropertyGridOptions();
            if (ownQuery)
            {
                options = options with { Query = scene.Query };
            }

            if (spliced)
            {
                scene.Spliced = Signal.CreateList<PropertyItem, string>(items, KeyOf);
            }

            scene.App = await HeadlessApp.StartAsync(() =>
            {
                Element before = Box().Width(50).Height(20).Focusable();
                scene.Grid = (scene.Spliced is { } list ? PropertyGrid(list, options) : PropertyGrid(scene.Items, KeyOf, options))
                    .Width(400)
                    .Height(height);
                Element after = Box().Width(50).Height(20).Focusable().TestId("after");
                return Column(before, scene.Grid, after).On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => scene._rootKeys++);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public Element Editor(string key) => App.Find(key);

        // The list item of an item in the accessibility tree: its editor's ancestor of that role.
        public Element ItemOf(string key)
        {
            AccessibilityTree tree = App.AccessibilityTree();
            for (NodeHandle at = Editor(key).Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (tree.Find(at) is { Role: SemanticsRole.ListItem })
                {
                    return new Element(App.Tree, at);
                }
            }

            throw new InvalidOperationException(key);
        }

        // The row of an item: the list's child that holds its editor.
        public Element RowOf(string key) => new(App.Tree, RowHolding(Editor(key).Node));

        public Element Group(string category) => Assert.Single(App.FindByRole(SemanticsRole.Group, category));

        public Element ResetButton(string key) =>
            Assert.Single(App.FindByRole(SemanticsRole.Button), b => RowHolding(b.Node) == RowHolding(Editor(key).Node));

        // The items whose reset button is in the accessibility tree, in their order.
        public string[] ResetRows() => [.. App.FindByRole(SemanticsRole.Button).Select(b => KeyIn(RowHolding(b.Node)) ?? "none")];

        // The nodes in an item's row, made and alive, whose role is Button, whether shown or not.
        public int ButtonsIn(string key)
        {
            NodeHandle row = RowHolding(Editor(key).Node);
            int count = 0;
            var stack = new Stack<NodeHandle>([row]);
            while (stack.TryPop(out NodeHandle at))
            {
                if (App.Tree.PartAccessibilityOf(at) is { Role: SemanticsRole.Button })
                {
                    count++;
                }

                for (NodeHandle child = App.Tree.Nodes.GetRef(at).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
                {
                    stack.Push(child);
                }
            }

            return count;
        }

        public bool InTree(Element element) => App.AccessibilityTree().Find(element.Node) is not null;

        // Writes a query, and returns the items shown and the headers.
        public (string[] Keys, string[] Headers) Search(string text)
        {
            Query.Set(text);
            _ = App.PumpAndSettle();
            return (ShownKeys(), Headers());
        }

        // The items shown, in the order of the accessibility tree: every row is made in a grid as tall as the default.
        public string[] ShownKeys() => [.. App.FindByRole(SemanticsRole.ListItem).Select(item => KeyIn(item.Node) ?? "none")];

        // The names of the list's groups, in order (the boxes before and after the grid are groups too, of the window).
        public string[] Headers() =>
            [
                .. App.FindByRole(SemanticsRole.Group)
                    .Select(g => App.AccessibilityTree().Find(g.Node)!)
                    .Where(g => g.Parent?.Role == SemanticsRole.List)
                    .Select(g => g.Name ?? "none"),
            ];

        // Presses Tab, or Shift+Tab, a number of times, and returns the editor focused after each.
        public string[] Tabs(int count, KeyModifiers modifiers)
        {
            string[] seen = new string[count];
            for (int i = 0; i < count; i++)
            {
                _ = App.Keyboard.Press(Key.Tab, modifiers);
                _ = App.PumpAndSettle();
                seen[i] = FocusedKey();
            }

            return seen;
        }

        // The test ID of the focused node or of its nearest ancestor that has one; "search" in the search field.
        public string FocusedKey()
        {
            NodeHandle search = App.Tree.Nodes.GetRef(Grid.Node).FirstChild;
            for (NodeHandle at = App.Tree.MainWindow.Focus.Focused; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.Tree.TestIdOf(at) is { } id)
                {
                    return id;
                }

                if (at == search)
                {
                    return "search";
                }
            }

            return "none";
        }

        private static PropertyItem Plain(int i) =>
            new($"Item {i}", CategoryOf(i), () => Box().Width(40).Height(20).Focusable().TestId($"p{i}")) { Description = $"Sets the value {i}" };

        // An item's key, the test ID its editor has: "Item n" is pn below 100 and q(n - 100) from 100; the others by their names.
        private static string KeyOf(PropertyItem item)
        {
            if (item.Name.StartsWith("Item ", StringComparison.Ordinal))
            {
                int n = int.Parse(item.Name.AsSpan(5), CultureInfo.InvariantCulture);
                return n < 100 ? $"p{n}" : $"q{n - 100}";
            }

            return item.Name switch
            {
                "B one" => "b1",
                "A one" => "a1",
                "A two" => "a2",
                "C one" => "c1",
                "One" => "r1",
                "Two" => "r2",
                "Three" => "r3",
                "Other" => "q2",
                "Renamed" => "p1",
                _ => throw new InvalidOperationException(item.Name),
            };
        }

        private static string CategoryOf(int i) =>
            i < 10 ? "Appearance"
            : i < 30 ? "Editor"
            : "Files";

        // The test ID of the first node under a node that has one.
        private string? KeyIn(NodeHandle node)
        {
            if (node.IsNone)
            {
                return null;
            }

            if (App.Tree.TestIdOf(node) is { } id)
            {
                return id;
            }

            for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (KeyIn(child) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        // The list's child that holds a node.
        private NodeHandle RowHolding(NodeHandle node)
        {
            NodeHandle list = List.Node;
            for (NodeHandle at = node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.Tree.Nodes.GetRef(at).Parent == list)
                {
                    return at;
                }
            }

            return default;
        }

        // The child of a node before one of its children.
        private NodeHandle Before(NodeHandle node, NodeHandle next)
        {
            NodeHandle before = default;
            for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; child != next; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                before = child;
            }

            return before;
        }

        private NodeHandle LastChild(NodeHandle node)
        {
            NodeHandle last = default;
            for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                last = child;
            }

            return last;
        }
    }
}
