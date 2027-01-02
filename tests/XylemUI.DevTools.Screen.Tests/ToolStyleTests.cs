using System.Text.Json;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.DevToolsScreenTests;

// The values tried from the tools' window and the list of them (design §12.6, "画面で値を試す").
public sealed class ToolStyleTests
{
    private static readonly string[] Rows = ["one", "two"];

    /// <summary>
    /// A value typed is on the app at every keystroke, looks as the same value of <c>set_style</c>, and is in the list as in
    /// <c>style_changes</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a padding of 4 and a color; the tools' window open with the box selected.
    ///
    /// Steps:
    /// - Type 1 and then 6 as the padding; draw the app. Undo it, and try the same with the command; draw again.
    ///
    /// Expected:
    /// - The padding is 1, then 16; the two pictures are the same, and so are the two answers of style_changes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Type_ShowsWhatTheCommandDoes()
    {
        var options = new HeadlessOptions
        {
            Width = 200,
            Height = 200,
            Renderer = () => new WarpRenderer(),
        };
        await using ScreenApp app = await StartAsync(options);
        NodeHandle box = app.App.Find("box").Node;

        Focus(app, "Padding");
        _ = app.Window.Keyboard.Type("1");
        _ = app.App.PumpAndSettle();
        Assert.Equal("1", Tried(app, "Padding"));
        _ = app.Window.Keyboard.Type("6");
        _ = app.App.PumpAndSettle();
        Assert.Equal("16", Tried(app, "Padding"));
        Color[] typed = app.App.Windows[0].Capture(out _, out _);
        string listed = Ask(app, "style_changes");

        _ = app.Window.Keyboard.Press(Key.Escape);
        _ = app.App.PumpAndSettle();
        Assert.Null(Tried(app, "Padding"));
        Assert.NotEqual(typed, app.App.Windows[0].Capture(out _, out _));
        _ = Ask(app, "set_style", $$""","node":"{{NodeWriter.IdOf(box)}}","name":"Padding","value":"16" """);
        _ = app.App.PumpAndSettle();

        Assert.Equal(typed, app.App.Windows[0].Capture(out _, out _));
        Assert.Equal(listed, Ask(app, "style_changes"));
        Assert.Equal("16", TextOf(app, "Padding"));
        Assert.Equal(["Box #box", "Padding  4 → 16"], app.Screen.Changes.Select(change => change.Text));
    }

    /// <summary>
    /// A text that is no value changes nothing, tells why under the field, and goes when the field is left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a padding of 4; the tools' window open with the box selected.
    ///
    /// Steps:
    /// - Type 12 and then x as the padding; then go to the next field.
    ///
    /// Expected:
    /// - The padding stays 12, and the field's description is the reason that set_style gives. After the field is left it shows 12, with no
    ///   reason.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Type_NoValue_TellsWhy_AndKeepsTheLast()
    {
        await using ScreenApp app = await StartAsync();
        Focus(app, "Padding");
        _ = app.Window.Keyboard.Type("12x");
        _ = app.App.PumpAndSettle();

        Assert.Equal("12", Tried(app, "Padding"));
        Assert.Equal("12x", TextOf(app, "Padding"));
        string reason = EntryOf(app, "Padding").Problem.Get()!;
        Assert.Contains("not \"12x\"", reason, StringComparison.Ordinal);
        Assert.NotEmpty(app.Window.FindAll(reason));

        _ = app.Window.Keyboard.Press(Key.Tab);
        _ = app.App.PumpAndSettle();
        Assert.Equal("12", TextOf(app, "Padding"));
        Assert.Null(EntryOf(app, "Padding").Problem.Get());
        Assert.Equal("12", Tried(app, "Padding"));
    }

    /// <summary>
    /// Esc brings back what was there before the typing: the value tried before, also one for all the parts of the line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two rows that one line makes; one of them selected, with a height of 30 tried on it or on both.
    ///
    /// Steps:
    /// - Type 50 as the height, for the one part or for all of them; press Esc.
    ///
    /// Expected:
    /// - Both rows have the heights from before the typing, and the list says the same as then.
    /// </remarks>
    /// <param name="allBefore">Whether the value before is for all the parts.</param>
    /// <param name="allTyped">Whether the typed one is.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Escape_BringsBackWhatWasTriedBefore(bool allBefore, bool allTyped)
    {
        await using ScreenApp app = await StartRowsAsync();
        app.Screen.Styles.ForAll.Set(allBefore);
        Focus(app, "Height");
        _ = app.Window.Keyboard.Type("30");
        _ = app.Window.Keyboard.Press(Key.Enter);
        _ = app.App.PumpAndSettle();
        string before = Ask(app, "style_changes");
        (float, float) heights = Heights(app);
        Assert.Equal((30, allBefore ? 30 : 20), heights);

        app.Screen.Styles.ForAll.Set(allTyped);
        Focus(app, "Height");
        _ = app.Window.Keyboard.Type("50");
        _ = app.App.PumpAndSettle();
        Assert.Equal((50, allTyped ? 50 : heights.Item2), Heights(app));

        _ = app.Window.Keyboard.Press(Key.Escape);
        _ = app.App.PumpAndSettle();
        Assert.Equal(heights, Heights(app));
        Assert.Equal(before, Ask(app, "style_changes"));
        Assert.Equal("30", TextOf(app, "Height"));
    }

    /// <summary>
    /// With no text left in a field the app's value shows again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a padding of 4; the tools' window open with the box selected.
    ///
    /// Steps:
    /// - Type 9 as the padding; delete the text; leave the field.
    ///
    /// Expected:
    /// - Nothing is tried, and the field shows 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Type_Nothing_TakesTheValueAway()
    {
        await using ScreenApp app = await StartAsync();
        Focus(app, "Padding");
        _ = app.Window.Keyboard.Type("9");
        _ = app.App.PumpAndSettle();
        Assert.Equal("9", Tried(app, "Padding"));

        _ = app.Window.Keyboard.Press(Key.Back);
        _ = app.App.PumpAndSettle();
        Assert.Null(Tried(app, "Padding"));
        _ = app.Window.Keyboard.Press(Key.Tab);
        _ = app.App.PumpAndSettle();
        Assert.Equal("4", TextOf(app, "Padding"));
        Assert.Empty(app.Screen.Changes);
    }

    /// <summary>
    /// One selector chooses the state whose look is shown; a value typed there shows the part in that state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a color and another one while the pointer is over it; the tools' window open with the box selected.
    ///
    /// Steps:
    /// - Choose Hovered; type a color as the background; take it back with Esc and try it with set_style; choose Normal.
    ///
    /// Expected:
    /// - Four values of the look, the background with the app's hovered color. The box, with no pointer over it, looks the same with both,
    ///   and the list names the state. Normal shows the box's own color.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task State_ChoosesTheLook()
    {
        var options = new HeadlessOptions
        {
            Width = 200,
            Height = 200,
            Renderer = () => new WarpRenderer(),
        };
        await using ScreenApp app = await StartAsync(options);
        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.TabItem, "Hovered").Single());
        _ = app.App.PumpAndSettle();
        Assert.Equal(["Background", "Foreground", "BorderPaint", "Opacity"], app.Screen.Styles.Entries.Get().Select(entry => entry.Value.Name));
        Assert.Equal("#00FF00", TextOf(app, "Background"));

        Focus(app, "Background");
        _ = app.Window.Keyboard.Type("#112233");
        _ = app.App.PumpAndSettle();
        Color[] typed = app.App.Windows[0].Capture(out _, out _);
        Assert.Equal("Hovered Background  #00FF00 → #112233", app.Screen.Changes[1].Text);

        // The frame of the selected part lies over its padding, so the look is compared with the command's.
        _ = app.Window.Keyboard.Press(Key.Escape);
        _ = app.App.PumpAndSettle();
        Assert.NotEqual(typed, app.App.Windows[0].Capture(out _, out _));
        string box = NodeWriter.IdOf(app.App.Find("box").Node);
        _ = Ask(app, "set_style", $$""","node":"{{box}}","name":"Background","state":"Hovered","value":"#112233" """);
        _ = app.App.PumpAndSettle();
        Assert.Equal(typed, app.App.Windows[0].Capture(out _, out _));

        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.TabItem, "Normal").Single());
        _ = app.App.PumpAndSettle();
        Assert.Equal("#336699", TextOf(app, "Background"));
    }

    /// <summary>
    /// With the check box on, a value goes to all the parts that the line makes; the box is off again for another part, and cannot be on for
    /// one whose line is not known.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two rows that one line makes; one of them selected.
    ///
    /// Steps:
    /// - Turn the box on and type 40 as the height; select the other row; select the window.
    ///
    /// Expected:
    /// - Both rows are 40 high, and the list tells the number of parts. The box is off for the other row, whose field shows 40; for the
    ///   window it is disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ForAll_GoesToThePartsOfTheLine()
    {
        await using ScreenApp app = await StartRowsAsync();
        app.Window.Pointer.Click(app.Window.Find("all"));
        _ = app.App.PumpAndSettle();
        Assert.True(app.Screen.Styles.ForAll.Peek());
        Focus(app, "Height");
        _ = app.Window.Keyboard.Type("40");
        _ = app.App.PumpAndSettle();
        Assert.Equal((40f, 40f), Heights(app));
        Assert.Equal("Box #one (all: 2 parts)", app.Screen.Changes[0].Text);

        Select(app, "two");
        Assert.False(app.Screen.Styles.ForAll.Peek());
        Assert.Equal("40", TextOf(app, "Height"));

        app.Window.Focus(app.Window.Find("parts"));
        _ = app.Window.Keyboard.Press(Key.Home);
        _ = app.App.PumpAndSettle();
        Assert.Null(app.Screen.Selected!.Parent);
        Assert.False(app.Screen.Styles.KnowsLine.Get());
    }

    /// <summary>
    /// The list undoes one value or all of them, copies them as code, and selects their parts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes; a padding and an opacity tried on the first, and a width on the second, by the command.
    ///
    /// Steps:
    /// - Choose Changes; copy one value, then all; press the line of the first box; undo its padding; undo all.
    ///
    /// Expected:
    /// - The tab tells three. The clipboard has the one call, then each part's calls under a comment with its line. The first box is
    ///   selected. The padding is the app's while the others stay; then nothing is tried, and the list says so.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Changes_AreUndoneCopiedAndFollowed()
    {
        await using ScreenApp app = await StartRowsAsync();
        foreach ((string id, string name, string value) in new[] { ("one", "Padding", "3, 5"), ("one", "Opacity", "0.5"), ("two", "Width", "70") })
        {
            string node = NodeWriter.IdOf(app.App.Find(id).Node);
            _ = Ask(app, "set_style", $$""","node":"{{node}}","name":"{{name}}","value":"{{value}}" """);
        }

        _ = app.App.PumpAndSettle();
        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.TabItem, "Changes (3)").Single());
        _ = app.App.PumpAndSettle();

        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.Button, "Copy Padding")[0]);
        _ = app.App.PumpAndSettle();
        Assert.Equal(".Padding(3, 5)", app.App.Clipboard.Text);

        app.Window.Pointer.Click(app.Window.Find("copy-all"));
        _ = app.App.PumpAndSettle();
        string[] code = app.App.Clipboard.Text!.Split(Environment.NewLine);
        Assert.Matches("^// ToolStyleTests.cs:[0-9]+  Box #one$", code[0]);
        Assert.Matches("^// ToolStyleTests.cs:[0-9]+  Box #two$", code[3]);
        Assert.Equal([".Padding(3, 5)", ".Opacity(0.5f)", ".Width(70)"], code.Where(line => line.StartsWith('.')));

        Select(app, "two");
        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.Hyperlink, "Box #one")[0]);
        _ = app.App.PumpAndSettle();
        Assert.Equal("Box #one", PartValues.LabelOf(app.Screen.Selected!));

        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.Button, "Undo Padding")[0]);
        _ = app.App.PumpAndSettle();
        Assert.Equal(["Opacity", "Width"], app.Host.Tried.Values().Select(value => value.Value.Name));

        app.Window.Pointer.Click(app.Window.Find("undo-all"));
        _ = app.App.PumpAndSettle();
        Assert.Empty(app.Host.Tried.Values());
        Assert.Empty(app.Screen.Changes);
        _ = app.Window.Find("no-changes");
        Assert.Equal("""{"parts":[],"droppedValues":[]}""", Ask(app, "style_changes"));
    }

    /// <summary>
    /// A value whose item left its list is told as taken away, with the reason, until all is undone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of two items; a height tried on the row of the first.
    ///
    /// Steps:
    /// - Take the first item out of the list; press Undo all.
    ///
    /// Expected:
    /// - The list has one line with the value and why it went, and the tab no number; then no line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Changes_TellWhatWasTakenAway()
    {
        Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(["one", "two"]);
        await using ScreenApp app = await ScreenApp.StartAsync(() =>
            Column().For(items, static item => item, static item => Box().Width(50).Height(20).TestId(item.Get()))
        );
        app.Toggle();
        Select(app, "one");
        Focus(app, "Height");
        _ = app.Window.Keyboard.Type("44");
        _ = app.App.PumpAndSettle();

        items.Set(["two"]);
        _ = app.App.PumpAndSettle();
        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.TabItem, "Changes").Single());
        _ = app.App.PumpAndSettle();
        Assert.Equal("Part #one: Height  44, taken away: its item is not in the list", Assert.Single(app.Screen.Changes).Text);

        app.Window.Pointer.Click(app.Window.Find("undo-all"));
        _ = app.App.PumpAndSettle();
        Assert.Empty(app.Screen.Changes);
    }

    /// <summary>
    /// The values that are tried stay on the app when the tools' window closes, and are listed when it opens again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a padding of 4; the tools' window open with the box selected.
    ///
    /// Steps:
    /// - Type 12 as the padding; close the window and open it.
    ///
    /// Expected:
    /// - The padding is 12 in both, and the list has it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Values_StayWhenTheWindowCloses()
    {
        await using ScreenApp app = await StartAsync();
        Focus(app, "Padding");
        _ = app.Window.Keyboard.Type("12");
        _ = app.App.PumpAndSettle();

        app.Toggle();
        Assert.Equal("12", Tried(app, "Padding"));
        app.Toggle();
        Assert.Equal("Padding  4 → 12", app.Screen.Changes[1].Text);
    }

    /// <summary>
    /// The group and the list look as the window does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a padding of 4; the tools' window open with the box selected.
    ///
    /// Steps:
    /// - Type 12x as the padding and draw the window; or type 12, choose Changes, and draw it.
    ///
    /// Expected:
    /// - The golden picture.
    /// </remarks>
    /// <param name="name">The picture's name.</param>
    /// <param name="changes">Whether the list is chosen.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("tool-style", false)]
    [InlineData("tool-changes", true)]
    public async Task Window_LooksAsDesigned(string name, bool changes)
    {
        var options = new HeadlessOptions { RootWrapper = FluentRoot.Wrap, Renderer = () => new WarpRenderer() };
        await using ScreenApp app = await StartAsync(options);
        Focus(app, "Padding");
        _ = app.Window.Keyboard.Type(changes ? "12" : "12x");
        _ = app.App.PumpAndSettle();
        if (changes)
        {
            app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.TabItem, "Changes (1)").Single());
            _ = app.App.PumpAndSettle();
        }

        Color[] pixels = app.CaptureWithoutFrames(out int width, out int height);
        await Goldens.MatchAsync(name + ".png", pixels, width, height, GoldenTolerance.Default);
    }

    private static async Task<ScreenApp> StartAsync(HeadlessOptions? options = null)
    {
        ScreenApp app = await ScreenApp.StartAsync(
            () =>
                Column(
                    Box(Box().Width(20).Height(20).Background(Color.FromRgb(0xFFFFFF)))
                        .Padding(4)
                        .Background(Color.FromRgb(0x336699))
                        .Hovered(new PaintStyle { Background = Color.FromRgb(0x00FF00) })
                        .TestId("box")
                ),
            options: options
        );
        app.Toggle();
        Select(app, "box");
        return app;
    }

    private static async Task<ScreenApp> StartRowsAsync()
    {
        ScreenApp app = await ScreenApp.StartAsync(static () => Column([.. Rows.Select(static id => Box().Width(50).Height(20).TestId(id))]));
        app.Toggle();
        Select(app, "one");
        return app;
    }

    private static void Select(ScreenApp app, string testId)
    {
        app.Window.SetActive(true);
        app.Window.Focus(app.Window.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Window.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Window.Keyboard.Type(testId);
        _ = app.Window.Keyboard.Press(Key.Enter);
        _ = app.App.PumpAndSettle();
        Assert.EndsWith("#" + testId, PartValues.LabelOf(app.Screen.Selected!), StringComparison.Ordinal);
    }

    // Goes to a value's field with its text selected, as a user who tabs to it.
    private static void Focus(ScreenApp app, string name)
    {
        Assert.True(app.Window.Focus(app.Window.Find("style-" + name)));
        _ = app.Window.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.App.PumpAndSettle();
    }

    private static StyleEntry EntryOf(ScreenApp app, string name) => app.Screen.Styles.Entries.Get().Single(entry => entry.Value.Name == name);

    private static string TextOf(ScreenApp app, string name) => EntryOf(app, name).Text.Peek();

    private static string? Tried(ScreenApp app, string name) => app.Host.Tried.Values().SingleOrDefault(value => value.Value.Name == name)?.Text;

    private static (float One, float Two) Heights(ScreenApp app) =>
        (app.App.Tree.WindowBoxOf(app.App.Find("one").Node).Height, app.App.Tree.WindowBoxOf(app.App.Find("two").Node).Height);

    // What a command answers in the app, as a program that is connected gets it.
    private static string Ask(ScreenApp app, string command, string fields = "")
    {
        var request = new DevToolsRequest();
        request.Read(System.Text.Encoding.UTF8.GetBytes("{\"id\":1,\"command\":\"" + command + "\"" + fields + "}"));
        var commands = new DevToolsCommands(() => app.Host.Windows, app.Host.Tried);
        var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            if (TriedValues.Changes(command))
            {
                json.WriteStartObject();
                commands.Tried.Change(app.Host.Windows[0], request)(json);
                json.WriteEndObject();
            }
            else
            {
                commands.Run(request, json);
            }
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
