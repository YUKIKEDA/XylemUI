using System.Text.Json;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.DevToolsScreenTests;

// The tree, the search, the values, and the line of code in the window of the developer tools (design §12.6, "画面にある物").
public sealed class ToolTreeTests
{
    private static readonly HeadlessOptions Fluently = new() { RootWrapper = FluentRoot.Wrap };

    /// <summary>
    /// The tree shows the app's parts, a button as one row with what the app gave it; the button of the window shows also what XylemUI
    /// made inside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Fluent button with a text, in a column, in a window wrapped by the theme; the window open and all its rows opened.
    ///
    /// Steps:
    /// - Read the rows; press "Show library parts", and read them again; press it again.
    ///
    /// Expected:
    /// - The window, the column, the button, and the text; then more rows, those among them; then the first rows again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_AreTheAppsParts_UntilTheOthersAreAskedFor()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(
            () => Column(Fluent.Button(Elements.Text("Save"), () => { }).TestId("save")),
            options: Fluently
        );
        app.Toggle();
        OpenAll(app);

        string[] first = app.Rows();
        Assert.Equal(["Window \"XylemUI\"", "  Column", "    Button \"Save\" #save", "      Text \"Save\""], first);

        app.Window.Pointer.Click(app.Window.Find("library"));
        _ = app.App.PumpAndSettle();
        OpenAll(app);
        string[] all = app.Rows();
        Assert.True(all.Length > first.Length, string.Join('\n', all));
        Assert.All(first, row => Assert.Contains(all, other => other.Trim() == row.Trim()));

        app.Window.Pointer.Click(app.Window.Find("library"));
        _ = app.App.PumpAndSettle();
        Assert.Equal(first, app.Rows());
    }

    /// <summary>
    /// Parts that one line of a function that calls itself makes are each a row, one under the other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A function that makes a column around what it makes with one less, three deep.
    ///
    /// Steps:
    /// - Open the window and all its rows.
    ///
    /// Expected:
    /// - Three columns and the box in them, each one level below the last.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_OfAFunctionThatCallsItself_AreAllThere()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Nest(3));
        app.Toggle();
        OpenAll(app);

        Assert.Equal(["Window \"XylemUI\"", "  Column", "    Column", "      Column", "        Box"], app.Rows());
    }

    /// <summary>
    /// In a build without the lines of the code, all parts are shown, and the button that would show them cannot be pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The lines are not kept while the app starts.
    ///
    /// Steps:
    /// - Open the window; read the button's state, and the rows after opening them all.
    ///
    /// Expected:
    /// - The button is disabled, and the rows have the parts inside the button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_WithoutTheLines_AreAllParts()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(
            () =>
            {
                CreationPlaces.SetActive(false);
                return Fluent.Button(Elements.Text("Save"), () => { }).TestId("save");
            },
            options: Fluently
        );
        app.Toggle();
        OpenAll(app);

        Assert.Equal(CountNodes(app.App.Tree, app.App.RootNode), app.Rows().Length);
        Assert.True(app.Window.AccessibilityOf(app.Window.Find("library")).IsDisabled);
    }

    /// <summary>
    /// Every open window of the app is in the tree, in the order they opened, and one that closes leaves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with the window open.
    ///
    /// Steps:
    /// - Open a second window of the app; close it.
    ///
    /// Expected:
    /// - Two windows in the tree, then one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Windows_AreAllInTheTree()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Box());
        app.Toggle();
        HeadlessWindow second = app.OpenWindow(() => Box(), "Second");
        _ = app.App.PumpAndSettle();
        Assert.Equal(["Window \"XylemUI\"", "Window \"Second\""], app.Rows().Where(row => row[0] != ' '));

        second.Close();
        _ = app.App.PumpAndSettle();
        Assert.Equal(["Window \"XylemUI\""], app.Rows().Where(row => row[0] != ' '));
    }

    /// <summary>
    /// A window that another one owns is in the tree beside its owner, with its own parts, also when it is modal, and leaves it when it
    /// closes; the tools' window stays open and is owned by none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with the tools' window open, whose column declares a modal window with a box "inside".
    ///
    /// Steps:
    /// - Open the owned window and all the rows; activate the tools' window, and choose the part "inside" by a search; close the owned
    ///   window.
    ///
    /// Expected:
    /// - The rows of both windows, "inside" under the owned one only; it is the part chosen; then the app's window alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnedWindow_IsBesideItsOwner_WithItsOwnParts()
    {
        var open = Signal.Create(false);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(Box().TestId("main"), Window(open, () => Box().TestId("inside"), new OwnedWindowOptions("Owned") { IsModal = true }))
        );
        app.Toggle();
        open.Set(true);
        _ = app.App.PumpAndSettle();
        app.Tell(app.App.Windows[1]);
        _ = app.App.PumpAndSettle();
        OpenAll(app);

        string[] rows = app.Rows();
        int owned = Array.IndexOf(rows, "Window \"Owned\"");
        Assert.Equal("Window \"XylemUI\"", rows[0]);
        Assert.Contains(rows[..owned], row => row.EndsWith("Box #main", StringComparison.Ordinal));
        Assert.DoesNotContain(rows[..owned], row => row.Contains("#inside", StringComparison.Ordinal));
        Assert.Equal("  Box #inside", rows[owned + 1]);
        Assert.Null(app.Window.Owner);

        // The window that opened took the activation; a press in the tools' window takes it back.
        app.Window.SetActive(true);
        Search(app, "inside");
        Assert.Equal(["1 of 1, Box #inside"], app.Window.Announcements.Select(static said => said.Message));

        open.Set(false);
        _ = app.App.PumpAndSettle();
        Assert.Equal(["Window \"XylemUI\""], app.Rows().Where(row => row[0] != ' '));
        Assert.Single(app.App.ToolWindows);
    }

    /// <summary>
    /// The window reads the app at most five times a second while it changes, and not at all while it does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that shows a box while a signal is set; the window open, and its first reading done.
    ///
    /// Steps:
    /// - Set the signal, another value each time, 60 times with a frame of 1/60 s after each; then run frames with no change.
    ///
    /// Expected:
    /// - From four to six readings in the first second, the last of which has the last change; none in the next.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Readings_AreAtMostFiveASecond()
    {
        var shown = Signal.Create(false);
        await using ScreenApp app = await ScreenApp.StartAsync(() => Column(Show(shown, () => Box().TestId("box"))));
        app.Toggle();
        app.App.Pump(TimeSpan.FromSeconds(1));
        int before = app.Screen.Readings;

        for (int frame = 0; frame < 60; frame++)
        {
            shown.Set(!shown.Peek());
            app.App.Pump(TimeSpan.FromSeconds(1d / 60));
        }

        Assert.InRange(app.Screen.Readings - before, 4, 6);
        shown.Set(true);
        _ = app.App.PumpAndSettle();
        Assert.Contains("#box", PartValues.LabelOf(app.RowOf(app.App.Windows[0], app.App.Find("box"))), StringComparison.Ordinal);
        before = app.Screen.Readings;
        for (int frame = 0; frame < 60; frame++)
        {
            app.App.Pump(TimeSpan.FromSeconds(1d / 60));
        }

        Assert.Equal(before, app.Screen.Readings);
    }

    /// <summary>
    /// The part with the focus is selected at first, with the rows above it open; without one, the window that got the key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that takes the focus, in two columns.
    ///
    /// Steps:
    /// - Open the window with nothing focused, and close it; focus the box, and open it.
    ///
    /// Expected:
    /// - The window's row is selected, then the box's, which is among the rows shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Opening_SelectsTheFocusedPart()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Column(Column(Box().Focusable().TestId("box"))));
        app.Toggle();
        Assert.Equal(app.App.RootNode, app.Screen.Selected!.Node);
        app.Toggle();

        app.App.Focus(app.App.Find("box"));
        app.Toggle();
        Assert.Equal(app.App.Find("box").Node, app.Screen.Selected!.Node);
        Assert.Contains("      Box #box", app.Rows());
    }

    /// <summary>
    /// The search finds what <c>find_all</c> does, one after the other, and shows the parts of XylemUI when one of them is found.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes with one test ID, and a button with a node of XylemUI's inside, which gets a test ID here, all in a column.
    ///
    /// Steps:
    /// - Type the test ID and press Enter three times; search for the inner node's, and for one that nothing has.
    ///
    /// Expected:
    /// - The first, the second, the first, with their places among two; then the inner node, and the button is on.
    /// - A search for what nothing has leaves the selection.
    /// - Each result is announced, with the row of the part it selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_GoesThroughWhatFindAllFinds()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(
            () => Column(Box().TestId("same"), Box().TestId("same"), Fluent.Button(Elements.Text("Save"), () => { }).TestId("save")),
            options: Fluently
        );
        IReadOnlyList<Element> same = app.App.FindAll("same");
        NodeHandle inner = app.App.Tree.Nodes.GetRef(app.App.Find("save").Node).FirstChild;
        Assert.False(app.App.Tree.IsMadeByApp(inner));
        new Element(app.App.Tree, inner).TestId("inner");
        app.Toggle();

        Search(app, "same");
        Assert.Equal((same[0].Node, "1 of 2"), (app.Screen.Selected!.Node, Found(app)));
        Search(app, null);
        Assert.Equal((same[1].Node, "2 of 2"), (app.Screen.Selected!.Node, Found(app)));
        Search(app, null);
        Assert.Equal((same[0].Node, "1 of 2"), (app.Screen.Selected!.Node, Found(app)));

        Search(app, "inner");
        Assert.Equal((inner, "1 of 1"), (app.Screen.Selected!.Node, Found(app)));
        Assert.Contains(app.Rows(), row => row.EndsWith("#inner", StringComparison.Ordinal));
        Search(app, "none");
        Assert.Equal((inner, "No part"), (app.Screen.Selected!.Node, Found(app)));

        string label = PartValues.LabelOf(app.Screen.Selected);
        Assert.Equal(
            ["1 of 2, Box #same", "2 of 2, Box #same", "1 of 2, Box #same", "1 of 1, " + label, "No part"],
            app.Window.Announcements.Select(static said => said.Message)
        );
    }

    /// <summary>
    /// The values shown are the answer of the command <c>tree</c> for the part's number, and follow the part.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a padding that a signal sets, a background, and rounded corners.
    ///
    /// Steps:
    /// - Select it; compare the lines with the command's answer; change the padding.
    ///
    /// Expected:
    /// - Every value of the answer but the line of code is a line, with the same text, and no other is; the changed padding is shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Values_AreTheCommandsAnswer()
    {
        var wide = Signal.Create(false);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
        {
            Element box = Box().Background(Color.FromRgb(0x102030)).CornerRadius(4).TestId("box");
            _ = Effect.Create(() => box.Padding(wide.Get() ? 24 : 8));
            return Column(box);
        });
        app.Toggle();
        Search(app, "box");

        Assert.Equal(Answer(app, app.App.Find("box").Node), Lines(app));
        Assert.Contains("/layout/padding/left=8px", Lines(app));
        Assert.Contains("/look/background=#102030", Lines(app));

        wide.Set(true);
        _ = app.App.PumpAndSettle();
        Assert.Contains("/layout/padding/left=24px", Lines(app));
        Assert.Equal(Answer(app, app.App.Find("box").Node), Lines(app));
    }

    /// <summary>
    /// A selected part whose node goes is said to be gone, and is selected again when the same line makes it again, at its place among
    /// its siblings.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three boxes that one line makes, shown while a signal is set; the second selected.
    ///
    /// Steps:
    /// - Take the boxes away; bring them back.
    ///
    /// Expected:
    /// - The message that the part is gone, with no values; then the new second box, selected, and its values.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectedPart_ThatIsMadeAgain_IsSelectedAgain()
    {
        var shown = Signal.Create(true);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(Show(shown, () => Column([.. Enumerable.Range(1, 3).Select(number => Box().TestId("box" + number))])))
        );
        app.Toggle();
        Search(app, "box2");
        NodeHandle old = app.Screen.Selected!.Node;

        shown.Set(false);
        _ = app.App.PumpAndSettle();
        Assert.Empty(app.Screen.Values);
        Assert.Equal("The part is gone.", TextOf(app, "message"));

        shown.Set(true);
        _ = app.App.PumpAndSettle();
        Assert.NotEqual(old, app.App.Find("box2").Node);
        Assert.Equal(app.App.Find("box2").Node, app.Screen.Selected!.Node);
        Assert.Contains("/testId=box2", Lines(app));
        Assert.Empty(app.Window.FindAll("message"));
    }

    /// <summary>
    /// A selected part of a popup is selected again when the popup opens again, in the row of the same item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A popup with a list of three items, open while "Keep popups open" is on; the second item's box selected.
    ///
    /// Steps:
    /// - Close the popup, take the first item away, and open the popup again.
    ///
    /// Expected:
    /// - The box of the same item is selected, which is the first now.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectedPart_OfAPopup_IsSelectedAgain()
    {
        var open = Signal.Create(false);
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([1, 2, 3]);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
        {
            Element anchor = Box().Width(50).Height(30);
            _ = anchor.Popup(open, () => Column().For(items, static item => item, item => Box().Width(20).Height(20).TestId("item" + item.Get())));
            return Column(anchor);
        });
        app.Toggle();
        app.Window.Pointer.Click(app.Window.Find("keep"));
        open.Set(true);
        _ = app.App.PumpAndSettle();
        Search(app, "item2");
        NodeHandle old = app.App.Find("item2").Node;
        Assert.Equal(old, app.Screen.Selected!.Node);

        open.Set(false);
        _ = app.App.PumpAndSettle();
        Assert.Equal("The part is gone.", TextOf(app, "message"));

        items.Set([2, 3]);
        open.Set(true);
        _ = app.App.PumpAndSettle();
        Assert.NotEqual(old, app.App.Find("item2").Node);
        Assert.Equal(app.App.Find("item2").Node, app.Screen.Selected!.Node);
    }

    /// <summary>
    /// The line that made the part opens in the editor; when none can be opened, it is in the clipboard, and the window says so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box selected; the environment variable names an editor; then no editor runs.
    ///
    /// Steps:
    /// - Press the line in each case.
    ///
    /// Expected:
    /// - The editor gets this file and the line of the box; then the clipboard has the path and the line, and the message has both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Place_OpensInTheEditor_OrIsCopied()
    {
        await using ScreenApp app = await ScreenApp.StartAsync(() => Column(Box().TestId("box")));
        app.Toggle();
        Search(app, "box");
        ChangePlace place = app.App.Tree.PlaceOf(app.App.Find("box").Node)!;
        string where = place.File + ":" + place.Line.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.EndsWith("ToolTreeTests.cs", place.File, StringComparison.Ordinal);

        app.Editors.Chosen = "Code.exe";
        app.Window.Pointer.Click(app.Window.Find("place"));
        _ = app.App.PumpAndSettle();
        Assert.Equal(["-r", "-g", where], Assert.Single(app.Editors.Started).Arguments);
        Assert.Empty(app.Window.FindAll("message"));

        app.Editors.Chosen = null;
        app.Window.Pointer.Click(app.Window.Find("place"));
        _ = app.App.PumpAndSettle();
        Assert.Equal(where, app.App.Clipboard.Text);
        Assert.Equal("No editor is running. Copied " + where + ".", TextOf(app, "message"));
    }

    /// <summary>
    /// A row that the user presses is the selected part, and a branch opened stays open when the app changes elsewhere.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a box, and a box shown while a signal is set; the window open.
    ///
    /// Steps:
    /// - Press the row of the column, and open it; set the signal.
    ///
    /// Expected:
    /// - The column is selected before and after, and its rows are there, the new one too.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressedRow_IsSelected_AndStaysOpen()
    {
        var shown = Signal.Create(false);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column(Box().TestId("one"), Show(shown, () => Box().TestId("two"))).TestId("column")
        );
        app.Toggle();
        app.Window.Pointer.Click(app.Window.Find("Column #column"));
        _ = app.App.PumpAndSettle();
        Assert.Equal(app.App.Find("column").Node, app.Screen.Selected!.Node);
        _ = app.Window.Keyboard.Press(Key.Right);
        _ = app.App.PumpAndSettle();
        Assert.Contains("    Box #one", app.Rows());

        shown.Set(true);
        _ = app.App.PumpAndSettle();
        OpenAll(app);
        Assert.Equal(app.App.Find("column").Node, app.Screen.Selected!.Node);
        Assert.Contains("    Box #one", app.Rows());
        Assert.Contains(app.Rows(), row => row.EndsWith("Box #two", StringComparison.Ordinal));
    }

    private static Element Nest(int depth) => depth == 0 ? Box() : Column(Nest(depth - 1));

    private static void Search(ScreenApp app, string? key)
    {
        if (key is not null)
        {
            Element field = Assert.Single(app.Window.FindByRole(SemanticsRole.SearchBox));
            app.Window.Focus(field);
            _ = app.Window.Keyboard.Press(Key.A, KeyModifiers.Control);
            _ = app.Window.Keyboard.Type(key);
        }

        _ = app.Window.Keyboard.Press(Key.Enter);
        _ = app.App.PumpAndSettle();
    }

    private static string Found(ScreenApp app) => TextOf(app, "found");

    private static string TextOf(ScreenApp app, string testId) => app.Window.Tree.Nodes.GetRef(app.Window.Find(testId).Node).Text!.Text.ToString();

    private static string[] Lines(ScreenApp app) => [.. app.Screen.Values.Select(line => line.Path + "=" + line.Text)];

    // The values of the command's answer, as the window writes them.
    private static string[] Answer(ScreenApp app, NodeHandle node)
    {
        var request = new DevToolsRequest();
        request.Read(System.Text.Encoding.UTF8.GetBytes("{\"id\":1,\"command\":\"tree\",\"node\":\"" + NodeWriter.IdOf(node) + "\",\"depth\":0}"));
        var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            new DevToolsCommands(() => app.Host.Windows).Run(request, json);
        }

        using var read = JsonDocument.Parse(stream.ToArray());
        var lines = new List<string>();
        Collect(Assert.Single(read.RootElement.GetProperty("nodes").EnumerateArray()), string.Empty, lines);
        return [.. lines];
    }

    private static void Collect(JsonElement value, string path, List<string> lines)
    {
        foreach (JsonProperty property in value.EnumerateObject().Where(property => property.Name != "madeAt"))
        {
            string at = path + "/" + property.Name;
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                lines.Add(at + "=");
                Collect(property.Value, at, lines);
            }
            else
            {
                lines.Add(at + "=" + property.Value);
            }
        }
    }

    private static int CountNodes(UiTree tree, NodeHandle node)
    {
        int count = 1;
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            count += CountNodes(tree, child);
        }

        return count;
    }

    private static void OpenAll(ScreenApp app)
    {
        var all = new HashSet<PartRow>();
        Add(app.Screen.Parts.Windows);
        app.Screen.Parts.Expanded.Set(all);
        _ = app.App.PumpAndSettle();

        void Add(IReadOnlyList<PartRow> rows)
        {
            foreach (PartRow row in rows)
            {
                _ = all.Add(row);
                Add(row.Rows);
            }
        }
    }
}
