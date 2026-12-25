using System.Runtime.CompilerServices;
using System.Text.Json;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The line of the app's code that made a node (design §12.6, "部品と、作ったコードの行"): which line it is, and that it stays the node's own.
public sealed class DevToolsPlacesTests : IDisposable
{
    public DevToolsPlacesTests() => AppCode.RecordsNodes = true;

    public void Dispose() => AppCode.RecordsNodes = false;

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
    /// - "a" has its line in this method, and "b" and "c" each the line in their own function, with the file's full path and the method's
    ///   name.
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
        Assert.True(Path.IsPathFullyQualified(places["b"].GetProperty("file").GetString()!));
        Assert.EndsWith("DevToolsPlacesTests.cs", places["b"].GetProperty("file").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A node that takes the number of one that is gone has its own line, also when it is made by an effect that runs later.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "old" and, on another line, a box "new", each made while its signal is set; only that of "old" is.
    ///
    /// Steps:
    /// - Take "old" away and run the frames; then make "new" and run them.
    ///
    /// Expected:
    /// - "new" is in the slot of "old", and has its own line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NodeInAFreedSlot_HasItsOwnLine()
    {
        int before = 0;
        int after = 0;
        var isOld = Signal.Create(true);
        var isNew = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Show(isOld, () => Box().TestId(Here("old", out before))), Show(isNew, () => Box().TestId(Here("new", out after))))
        );
        var old = app.Find("old").Node;
        Assert.Equal(before, app.Core.Tree.PlaceOf(old)?.Line);

        isOld.Set(false);
        _ = app.PumpAndSettle();
        isNew.Set(true);
        _ = app.PumpAndSettle();
        var made = app.Find("new").Node;

        Assert.Equal(old.Index, made.Index);
        Assert.NotEqual(before, after);
        Assert.Equal(after, app.Core.Tree.PlaceOf(made)?.Line);
    }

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
        AppCode.RecordsNodes = false;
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

    private static string Here(string id, out int line, [CallerLineNumber] int here = 0)
    {
        line = here;
        return id;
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
