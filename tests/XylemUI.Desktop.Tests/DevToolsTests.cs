using System.Text.Json;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The developer tools (design §12.6) where they need a shaped text: the search by text. What XylemApp tells the tools is in
// DevToolsWindowTests, and the rest in XylemUI.DevTools.Tests.
[Collection(UiThreadGroup.Name)]
public sealed class DevToolsTests
{
    /// <summary>
    /// The command find_all finds a text by what it shows, and the node carries the text as it is, a lone surrogate replaced, and Japanese
    /// not escaped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the texts "保存" and one that ends with a lone surrogate.
    ///
    /// Steps:
    /// - Run find_all with "保存"; run tree; run tree from the number of the node found.
    ///
    /// Expected:
    /// - One node with the text "保存", whose bytes are in the JSON as they are. The tree is valid JSON, and the other text ends with
    ///   U+FFFD. The node asked for by its number has its text style.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FindAll_FindsAText()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Elements.Text(() => "保存"), Elements.Text(() => "x\uD83D")));
        InspectedWindow[] windows = [new InspectedWindow(1, "Headless", app.Core)];
        var commands = new DevToolsCommands(() => windows);

        string found = Run(commands, """{"id":1,"command":"find_all","key":"保存"}""");
        string tree = Run(commands, """{"id":2,"command":"tree"}""");
        using var foundJson = JsonDocument.Parse(found);
        string id = Assert.Single(foundJson.RootElement.GetProperty("nodes").EnumerateArray()).GetProperty("id").GetString()!;
        string one = Run(commands, "{\"id\":3,\"command\":\"tree\",\"node\":\"" + id + "\"}");

        Assert.Contains("\"text\":\"保存\"", found, StringComparison.Ordinal);
        using var oneJson = JsonDocument.Parse(one);
        JsonElement look = oneJson.RootElement.GetProperty("nodes")[0].GetProperty("look");
        Assert.True(look.GetProperty("textStyle").GetProperty("size").GetSingle() > 0);
        using var treeJson = JsonDocument.Parse(tree);
        Assert.Contains(treeJson.RootElement.GetProperty("nodes").EnumerateArray(), node =>
            node.TryGetProperty("text", out JsonElement text) && text.GetString() == "x\uFFFD"
        );
    }

    private static string Run(DevToolsCommands commands, string line)
    {
        var request = new DevToolsRequest();
        request.Read(System.Text.Encoding.UTF8.GetBytes(line));
        using var bytes = new MemoryStream();
        using (
            var json = new Utf8JsonWriter(
                bytes,
                new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }
            )
        )
        {
            commands.Run(request, json);
        }

        return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
    }
}
