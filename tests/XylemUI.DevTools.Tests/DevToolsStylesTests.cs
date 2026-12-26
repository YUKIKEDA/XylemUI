using System.Text.Json;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The commands that try values on the running app (design §12.6, "動いているアプリの値を変えて試す"): how a value is written, what the node
// shows, and what the app's value is meanwhile and after. The trees here hold no text, so these tests run on the three systems.
public sealed class DevToolsStylesTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Green = Color.FromRgb(0x00FF00);

    /// <summary>
    /// Each value is taken as the chain's method takes it, is told back in one form, and has the call that writes it in the app's code; once
    /// taken away, the node has the values it had.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row with a gap of 2, in a column.
    ///
    /// Steps:
    /// - Try a value on the row by its name in lower case; ask for the changes; take it away.
    ///
    /// Expected:
    /// - The reply has one node and the value as the tools write it. The change has the method's name and the call. After, the command
    ///   styles tells what it told before.
    /// </remarks>
    /// <param name="name">The value's name.</param>
    /// <param name="value">The value as asked for.</param>
    /// <param name="tried">The value as told.</param>
    /// <param name="code">The call.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Padding", "8", "8", ".Padding(8)")]
    [InlineData("Padding", "12,8", "12, 8", ".Padding(12, 8)")]
    [InlineData("Padding", "1, 2, 3, 4.5", "1, 2, 3, 4.5", ".Padding(1, 2, 3, 4.5f)")]
    [InlineData("Margin", "-3", "-3", ".Margin(-3)")]
    [InlineData("Gap", "6", "6", ".Gap(6)")]
    [InlineData("Width", "120", "120", ".Width(120)")]
    [InlineData("Height", "20", "20", ".Height(20)")]
    [InlineData("MinWidth", "20", "20", ".MinWidth(20)")]
    [InlineData("MinHeight", "20", "20", ".MinHeight(20)")]
    [InlineData("MaxWidth", "20", "20", ".MaxWidth(20)")]
    [InlineData("MaxHeight", "20", "20", ".MaxHeight(20)")]
    [InlineData("WidthFraction", "0.5", "0.5", ".WidthFraction(0.5f)")]
    [InlineData("HeightFraction", "1", "1", ".HeightFraction(1)")]
    [InlineData("FlexGrow", "2", "2", ".FlexGrow(2)")]
    [InlineData("FlexShrink", "0", "0", ".FlexShrink(0)")]
    [InlineData("FlexBasis", "40", "40", ".FlexBasis(40)")]
    [InlineData("FlexBasis", "null", "null", ".FlexBasis(null)")]
    [InlineData("Direction", "column", "Column", "Column")]
    [InlineData("AlignItems", "center", "Center", ".AlignItems(AlignItems.Center)")]
    [InlineData("AlignItems", "End, Safe", "End, Safe", ".AlignItems(AlignItems.End, OverflowAlignment.Safe)")]
    [InlineData("AlignSelf", "Stretch", "Stretch", ".AlignSelf(AlignItems.Stretch)")]
    [InlineData("AlignContent", "SpaceAround", "SpaceAround", ".AlignContent(JustifyContent.SpaceAround)")]
    [InlineData("JustifyContent", "SpaceBetween", "SpaceBetween", ".JustifyContent(JustifyContent.SpaceBetween)")]
    [InlineData("JustifySelf", "null", "null", ".JustifySelf(null)")]
    [InlineData("Background", "#ff8000", "#FF8000", ".Background(Color.FromRgb(0xFF8000))")]
    [InlineData("Foreground", "#FF800040", "#FF800040", ".Foreground(new Color(0xFF, 0x80, 0x00, 0x40))")]
    [InlineData("Border", "2, #000000", "2, #000000", ".Border(2, Color.FromRgb(0x000000))")]
    [InlineData("Border", "1, 2, 3, 4, #000000", "1, 2, 3, 4, #000000", ".Border(new BorderWidths(1, 2, 3, 4), Color.FromRgb(0x000000))")]
    [InlineData("BorderPaint", "#000000", "#000000", ".BorderPaint(Color.FromRgb(0x000000))")]
    [InlineData("CornerRadius", "4", "4", ".CornerRadius(4)")]
    [InlineData("CornerRadius", "1, 2, 3, 4", "1, 2, 3, 4", ".CornerRadius(new CornerRadii(1, 2, 3, 4))")]
    [InlineData(
        "Shadow",
        "#00000040, 0, 2, 8",
        "#00000040, 0, 2, 8",
        ".Shadow(new BoxShadow(new Color(0x00, 0x00, 0x00, 0x40), new Vector2(0, 2), 8))"
    )]
    [InlineData(
        "Shadow",
        "#000000, 0, 2, 8, -1, TRUE",
        "#000000, 0, 2, 8, -1, true",
        ".Shadow(new BoxShadow(Color.FromRgb(0x000000), new Vector2(0, 2), 8, -1, true))"
    )]
    [InlineData("Opacity", "0.5", "0.5", ".Opacity(0.5f)")]
    [InlineData("FontSize", "20", "20", ".FontSize(20)")]
    [InlineData("FontWeight", "700", "700", ".FontWeight(new FontWeight(700))")]
    public async Task SetStyle_TakesEachValue_AndGivesTheAppsBack(string name, string value, string tried, string code)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Row(Box().Width(10).Height(10), Box().Width(10).Height(10)).Gap(2).TestId("row"))
        );
        using var tools = new Tools(app);
        await using PipeClient client = await ConnectAsync(tools);
        string node = NodeWriter.IdOf(app.Find("row").Node);
        string before = await StylesAsync(client, node);

        JsonElement set = await SetAsync(app, client, node, name.ToLowerInvariant(), value);
        JsonElement changes = Assert.Single(
            (await ResultAsync(client, """{"id":3,"command":"style_changes"}""")).GetProperty("changes").EnumerateArray()
        );
        JsonElement unset = await Tools.AskAsync(app, client, $$"""{"id":4,"command":"unset_style","node":"{{node}}","name":"{{name}}"}""");

        Assert.Equal(1, set.GetProperty("nodes").GetInt32());
        Assert.Equal(tried, set.GetProperty("tried").GetString());
        Assert.Equal(node, changes.GetProperty("id").GetString());
        Assert.Equal("row", changes.GetProperty("testId").GetString());
        JsonElement change = Assert.Single(changes.GetProperty("values").EnumerateArray());
        Assert.Equal(name, change.GetProperty("name").GetString());
        Assert.Equal(set.GetProperty("app").GetString(), change.GetProperty("app").GetString());
        Assert.Equal(tried, change.GetProperty("tried").GetString());
        Assert.Equal(code, change.GetProperty("code").GetString());
        Assert.Equal(1, unset.GetProperty("result").GetProperty("values").GetInt32());
        Assert.Equal(before, await StylesAsync(client, node));
    }

    /// <summary>
    /// A text that is no value of its name, or a value that the node cannot take, is told and changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box.
    ///
    /// Steps:
    /// - Try a value.
    ///
    /// Expected:
    /// - The error bad_request, and no value is tried.
    /// </remarks>
    /// <param name="name">The value's name.</param>
    /// <param name="value">The value.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Padding", "-1")]
    [InlineData("Padding", "1, 2, 3")]
    [InlineData("Padding", "wide")]
    [InlineData("Width", "NaN")]
    [InlineData("Width", "")]
    [InlineData("Gap", "4")]
    [InlineData("Direction", "Row")]
    [InlineData("AlignItems", "Center")]
    [InlineData("AlignSelf", "3")]
    [InlineData("AlignSelf", "Stretch, Safe")]
    [InlineData("Background", "red")]
    [InlineData("Background", "#F00")]
    [InlineData("Background", "#+F0000")]
    [InlineData("Border", "1")]
    [InlineData("Shadow", "#000000, 1, 2, -3")]
    [InlineData("Opacity", "1.5")]
    [InlineData("FontSize", "0")]
    [InlineData("FontWeight", "400.5")]
    [InlineData("FontWeight", "1000")]
    [InlineData("Disabled", "true")]
    public async Task SetStyle_OfAWrongValue_ChangesNothing(string name, string value)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10).TestId("box"));
        using var tools = new Tools(app);
        await using PipeClient client = await ConnectAsync(tools);
        string node = NodeWriter.IdOf(app.Find("box").Node);

        Assert.Equal("bad_request", await client.ErrorOfAsync(SetRequest(node, name, value)));

        Assert.Empty((await ResultAsync(client, """{"id":3,"command":"style_changes"}""")).GetProperty("changes").EnumerateArray());
        Assert.Equal(0, app.Core.Tree.Tried.Count);
    }

    /// <summary>
    /// The tried value stays while a signal writes the app's, both are told, and the app's last comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose background follows a signal, red at first.
    ///
    /// Steps:
    /// - Try blue; set the signal to green; take the tried value away.
    ///
    /// Expected:
    /// - The box stays blue while the app's value is told as green, then is green.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TriedBackground_StaysWhileTheAppWrites()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10).Background(color).TestId("box"));
        using var tools = new Tools(app);
        await using PipeClient client = await ConnectAsync(tools);
        var box = app.Find("box").Node;
        string node = NodeWriter.IdOf(box);

        JsonElement set = await SetAsync(app, client, node, "Background", "#0000FF");
        color.Set(Green);
        _ = app.PumpAndSettle();

        Assert.Equal("#FF0000", set.GetProperty("app").GetString());
        Assert.Equal((Paint)Color.FromRgb(0x0000FF), app.Core.Tree.Nodes.GetRef(box).Visual?.Background);
        JsonElement styles = await ResultAsync(client, $$"""{"id":2,"command":"styles","node":"{{node}}"}""");
        JsonElement background = styles.GetProperty("values").EnumerateArray().Single(value => value.GetProperty("name").GetString() == "Background");
        Assert.Equal("#00FF00", background.GetProperty("app").GetString());
        Assert.Equal("#0000FF", background.GetProperty("tried").GetString());

        _ = await Tools.AskAsync(app, client, """{"id":3,"command":"unset_style"}""");
        Assert.Equal((Paint)Green, app.Core.Tree.Nodes.GetRef(box).Visual?.Background);
    }

    /// <summary>
    /// A value tried in a state has the node show that state's look, without a press, until the last value of the state is taken away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a red background, and a green one while the pointer is over it, that counts its presses.
    ///
    /// Steps:
    /// - Try a background and an opacity in the state Hovered, and an opacity in the state Pressed; take the one away, then all.
    ///
    /// Expected:
    /// - The node shows the looks of both states, is in neither, and no press ran. Without the values it shows none, and its hovered
    ///   background is the app's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueInAState_ShowsTheStatesLook()
    {
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(10).Height(10).Background(Red).Hovered(new PaintStyle { Background = Green }).OnClick(() => clicks++).TestId("box")
        );
        using var tools = new Tools(app);
        await using PipeClient client = await ConnectAsync(tools);
        UiTree tree = app.Core.Tree;
        var box = app.Find("box").Node;
        string node = NodeWriter.IdOf(box);

        JsonElement set = await SetAsync(app, client, node, "Background", "#0000FF", "hovered");
        _ = await SetAsync(app, client, node, "Opacity", "0.5", "Hovered");
        _ = await SetAsync(app, client, node, "Opacity", "0.25", "Pressed");

        Assert.Equal("#00FF00", set.GetProperty("app").GetString());
        Assert.Equal(PseudoState.Hovered | PseudoState.Pressed, tree.Nodes.GetRef(box).Pseudo);
        Assert.Equal(PseudoState.None, tree.WrittenStatesOf(box));
        Assert.Equal(0, clicks);
        JsonElement changes = Assert.Single(
            (await ResultAsync(client, """{"id":5,"command":"style_changes"}""")).GetProperty("changes").EnumerateArray()
        );
        Assert.Equal(
            [
                ".Hovered(new PaintStyle { Background = Color.FromRgb(0x0000FF) })",
                ".Hovered(new PaintStyle { Opacity = 0.5f })",
                ".Pressed(new PaintStyle { Opacity = 0.25f })",
            ],
            changes.GetProperty("values").EnumerateArray().Select(value => value.GetProperty("code").GetString())
        );

        _ = await Tools.AskAsync(app, client, $$"""{"id":6,"command":"unset_style","node":"{{node}}","name":"Opacity","state":"Hovered"}""");
        Assert.Equal(PseudoState.Hovered | PseudoState.Pressed, tree.Nodes.GetRef(box).Pseudo);
        JsonElement all = await Tools.AskAsync(app, client, """{"id":7,"command":"unset_style"}""");
        Assert.Equal(2, all.GetProperty("result").GetProperty("values").GetInt32());
        Assert.Equal(PseudoState.None, tree.Nodes.GetRef(box).Pseudo);
        Assert.Equal((Paint)Green, tree.Nodes.GetRef(box).Visual?.States?.Hovered?.Background);
        Assert.Equal(0, tree.Tried.Count);
    }

    /// <summary>
    /// Of two values that write the same field, the one tried last shows, and the other shows once that one is taken away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 10 wide in a column 100 wide.
    ///
    /// Steps:
    /// - Try the width 40, then half of the column's; take the half away.
    ///
    /// Expected:
    /// - The box is 50 wide, then 40.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoValuesOfOneField_ShowTheLast()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Box().Width(10).Height(10).TestId("box")).Width(100));
        using var tools = new Tools(app);
        await using PipeClient client = await ConnectAsync(tools);
        var box = app.Find("box").Node;
        string node = NodeWriter.IdOf(box);

        _ = await SetAsync(app, client, node, "Width", "40");
        _ = await SetAsync(app, client, node, "WidthFraction", "0.5");
        Assert.Equal(50, app.Core.Tree.WindowBoxOf(box).Width);

        _ = await Tools.AskAsync(app, client, $$"""{"id":3,"command":"unset_style","node":"{{node}}","name":"WidthFraction"}""");
        Assert.Equal(40, app.Core.Tree.WindowBoxOf(box).Width);
    }

    private static async Task<PipeClient> ConnectAsync(Tools tools)
    {
        PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        return client;
    }

    private static string SetRequest(string node, string name, string value, string? state = null) =>
        $$"""{"id":1,"command":"set_style","node":"{{node}}","name":"{{name}}","value":"{{value}}"{{(
            state is null ? string.Empty : ",\"state\":\"" + state + "\""
        )}}}""";

    private static async Task<JsonElement> SetAsync(
        HeadlessApp app,
        PipeClient client,
        string node,
        string name,
        string value,
        string? state = null
    ) => (await Tools.AskAsync(app, client, SetRequest(node, name, value, state))).GetProperty("result");

    private static async Task<JsonElement> ResultAsync(PipeClient client, string request) => (await client.AskAsync(request)).GetProperty("result");

    private static async Task<string> StylesAsync(PipeClient client, string node) =>
        (await ResultAsync(client, $$"""{"id":2,"command":"styles","node":"{{node}}"}""")).GetRawText();
}
