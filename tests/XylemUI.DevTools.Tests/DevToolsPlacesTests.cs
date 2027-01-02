using System.Runtime.CompilerServices;
using System.Text.Json;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.DevToolsTests;

// The line of the app's code that made a node (design §12.6, "部品と、作ったコードの行"): which line it is, and that it stays the node's own.
public sealed class DevToolsPlacesTests : IDisposable
{
    public DevToolsPlacesTests() => CreationPlaces.SetActive(true);

    public void Dispose() => CreationPlaces.SetActive(false);

    /// <summary>
    /// A node has the line of the app that made it: in the function that makes a part, that function's line, and not its caller's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a box "a", and of the boxes "b" and "c" that two overloads of a function make.
    ///
    /// Steps:
    /// - Ask for the tree.
    ///
    /// Expected:
    /// - "a" has its line in this method, and "b" and "c" each the line in their own function, with the method's name and the file's path
    ///   as the compiler writes it: the full path, or the one the build maps it to, as CI's builds do.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tree_HasTheLineThatMadeANode()
    {
        int line = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Box().TestId(Here("a", out line)), Part("b"), Part(3)));

        Dictionary<string, JsonElement> places = await PlacesAsync(app);

        Assert.Equal((line, "XylemUI.DevToolsTests.DevToolsPlacesTests.Tree_HasTheLineThatMadeANode"), LineOf(places["a"]));
        Assert.Equal((TextLine, "XylemUI.DevToolsTests.DevToolsPlacesTests.Part"), LineOf(places["b"]));
        Assert.Equal((NumberLine, "XylemUI.DevToolsTests.DevToolsPlacesTests.Part"), LineOf(places["c"]));
        Assert.Equal(ThisFile(), places["b"].GetProperty("file").GetString());
    }

    /// <summary>
    /// A node that takes the number of one that is gone has its own line, also when it is made by an effect that runs later.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "old" and a box "c", made by two functions while a signal of its own is set; only that of "old" is.
    ///
    /// Steps:
    /// - Take "old" away and run the frames; then make "c" and run them.
    ///
    /// Expected:
    /// - "c" is in the slot of "old", and has its own line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NodeInAFreedSlot_HasItsOwnLine()
    {
        var isOld = Signal.Create(true);
        var isNew = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Show(isOld, () => Part("old")), Show(isNew, () => Part(10))));
        var old = app.Find("old").Node;
        Assert.Equal(TextLine, app.Core.Tree.PlaceOf(old)?.Line);

        isOld.Set(false);
        _ = app.PumpAndSettle();
        isNew.Set(true);
        _ = app.PumpAndSettle();
        var made = app.Find("c").Node;

        Assert.Equal(old.Index, made.Index);
        Assert.NotEqual(TextLine, NumberLine);
        Assert.Equal(NumberLine, app.Core.Tree.PlaceOf(made)?.Line);
    }

    /// <summary>
    /// What a control of XylemUI makes has the line of the app that calls the control; a part that XylemUI makes later by itself, from a
    /// method of its own given as a delegate, has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A checkbox "check" with a box "content", in a window; and what a signal shows, made by <c>Elements.Box</c> given as a delegate.
    ///
    /// Steps:
    /// - Start the app; then set the signal and run the frames.
    ///
    /// Expected:
    /// - The checkbox's nodes have its line, also those inside it that the app did not make. The box shown has no line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlsNodes_HaveTheAppsLine_AndAMethodOfXylemUIGivenAsADelegateHasNone()
    {
        int line = 0;
        var shown = Signal.Create(false);
        var isChecked = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Checkbox(Box().TestId("content"), isChecked).TestId(Here("check", out line)), Show(shown, Box).TestId("shown"))
        );
        UiTree tree = app.Core.Tree;
        NodeHandle check = app.Find("check").Node;

        Assert.Equal(line, tree.PlaceOf(check)?.Line);
        Assert.All(Below(tree, check), node => Assert.Equal(line, tree.PlaceOf(node)?.Line));

        var before = new HashSet<NodeHandle>(Below(tree, tree.MainWindow.Root));
        shown.Set(true);
        _ = app.PumpAndSettle();

        NodeHandle made = Assert.Single(Below(tree, tree.MainWindow.Root), node => !before.Contains(node));
        Assert.Null(tree.PlaceOf(made));
    }

    /// <summary>
    /// The line of the app that runs, which a written signal is shown with, is not in the code that the generator puts into the app.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A method in the namespace of the generated code, in this assembly, that asks for the line.
    ///
    /// Steps:
    /// - Call it.
    ///
    /// Expected:
    /// - The method of the line is this one.
    /// </remarks>
    [UiFact]
    public void TheAppsLine_IsNotTheGeneratorsCode() =>
        Assert.Equal("XylemUI.DevToolsTests.DevToolsPlacesTests.TheAppsLine_IsNotTheGeneratorsCode", Generated.AsGenerated.Ask()?.Method);

    /// <summary>
    /// A node made while nothing is recorded has no line in the tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The recording is off; a box "a".
    ///
    /// Steps:
    /// - Ask for the tree.
    ///
    /// Expected:
    /// - No node has "madeAt".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tree_WithoutTheRecording_HasNoLine()
    {
        CreationPlaces.SetActive(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Box().TestId("a")));

        Assert.Empty(await PlacesAsync(app));
    }

    // The lines in the two functions, which they write as they run.
    private static int TextLine { get; set; }

    private static int NumberLine { get; set; }

    private static Element Part(string id)
    {
        return Box().TestId(Here(id, out int line)).Width(TextLine = line);
    }

    private static Element Part(int width)
    {
        return Box().TestId(Here("c", out int line)).Width(width).Height(NumberLine = line);
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private static string Here(string id, out int line, [CallerLineNumber] int here = 0)
    {
        line = here;
        return id;
    }

    private static List<NodeHandle> Below(UiTree tree, NodeHandle node)
    {
        List<NodeHandle> all = [];
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            all.Add(child);
            all.AddRange(Below(tree, child));
        }

        return all;
    }

    private static (int Line, string? Method) LineOf(JsonElement place) =>
        (place.GetProperty("line").GetInt32(), place.GetProperty("method").GetString());

    private static async Task<Dictionary<string, JsonElement>> PlacesAsync(HeadlessApp app)
    {
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        JsonElement reply = await client.AskAsync("""{"id":1,"command":"tree"}""");
        return reply
            .GetProperty("result")
            .GetProperty("nodes")
            .EnumerateArray()
            .Where(node => node.TryGetProperty("madeAt", out _) && node.TryGetProperty("testId", out _))
            .ToDictionary(node => node.GetProperty("testId").GetString()!, node => node.GetProperty("madeAt"));
    }
}
