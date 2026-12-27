using System.Text;
using System.Text.Json;
using XylemUI.DevToolsCli;

namespace XylemUI.DevToolsTests;

// The text of the commands that try values, which a person reads (design §12.6, "動いているアプリの値を変えて試す"), and how a terminal asks for
// them.
public sealed class StylesFormatTests
{
    /// <summary>
    /// The changes are listed by node, each with its place in the code and the calls to write.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A node made in a file of the folder with two changes, one of them in a state, and one with no place. A change of all the nodes of a
    ///   line, one of a part that is gone now, and a value that was taken away.
    ///
    /// Steps:
    /// - Write the result, and one with no change.
    ///
    /// Expected:
    /// - A line for each node, and one below it for each value, with "none" where the app gives no value; "No value is tried.".
    /// </remarks>
    [Fact]
    public void Changes_WriteTheLinesOfTheCode()
    {
        string folder = Path.Combine(Path.GetTempPath(), "app");
        using var result = JsonDocument.Parse(
            $$"""
            {"parts":[
             {"window":1,"id":"42.7","testId":"row","madeAt":{"file":{{JsonSerializer.Serialize(
                Path.Combine(folder, "src", "Todo.cs")
            )}},"line":42,"method":"App.Todo.Row"},"values":[
              {"name":"Padding","app":"8","tried":"12, 8","code":".Padding(12, 8)"},
              {"name":"Opacity","state":"Hovered","app":null,"tried":"0.5","code":".Hovered(new PaintStyle { Opacity = 0.5f })"}]},
             {"window":1,"id":"5.1","values":[{"name":"Gap","app":"0","tried":"4","code":".Gap(4)"}]},
             {"window":1,"id":"6.1","all":true,"nodes":3,"values":[{"name":"Gap","app":"0","tried":"4","code":".Gap(4)"}]},
             {"window":1,"id":"7.1","shown":false,"values":[{"name":"Gap","app":"0","tried":"4","code":".Gap(4)"}]}],
             "droppedValues":[{"window":1,"id":"8.1","testId":"old","name":"Gap","app":"2","tried":"4","code":".Gap(4)","reason":"code_changed"}]}
            """
        );
        using var none = JsonDocument.Parse("""{"parts":[],"droppedValues":[]}""");

        Assert.Equal(
            [
                Path.Combine("src", "Todo.cs") + ":42 App.Todo.Row  42.7 #row",
                "  Padding  8 -> 12, 8   .Padding(12, 8)",
                "  Hovered Opacity  none -> 0.5   .Hovered(new PaintStyle { Opacity = 0.5f })",
                "5.1",
                "  Gap  0 -> 4   .Gap(4)",
                "6.1  all: 3 nodes",
                "  Gap  0 -> 4   .Gap(4)",
                "7.1  not shown now",
                "  Gap  0 -> 4   .Gap(4)",
                "8.1 #old  taken away: the app's code gives another value",
                "  Gap  2 -> 4   .Gap(4)",
            ],
            TextFormat.Of("style_changes", result.RootElement, folder).ReplaceLineEndings("\n").Split('\n')
        );
        Assert.Equal("No value is tried.", TextFormat.Of("style_changes", none.RootElement, folder));
    }

    /// <summary>
    /// The replies to a change and to its undoing tell what is shown now.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The results of set_style, of unset_style, and of styles.
    ///
    /// Steps:
    /// - Write each.
    ///
    /// Expected:
    /// - The app's value and the tried one; the number taken away; a line for each value.
    /// </remarks>
    /// <param name="command">The command.</param>
    /// <param name="result">Its result.</param>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("set_style", """{"window":1,"nodes":1,"app":null,"tried":"#FF0000","settled":true}""", "none -> #FF0000.")]
    [InlineData("set_style", """{"window":1,"nodes":3,"app":"8","tried":"4","settled":true}""", "8 -> 4 on 3 nodes.")]
    [InlineData("unset_style", """{"window":1,"unsetValues":0,"settled":true}""", "No such value was tried.")]
    [InlineData("unset_style", """{"window":1,"unsetValues":1,"settled":true}""", "1 value was taken away.")]
    [InlineData(
        "unset_style",
        """{"window":1,"unsetValues":3,"settled":false}""",
        "3 values were taken away. The window still draws after 1 second."
    )]
    [InlineData("styles", """{"values":[{"name":"Padding","app":"8","tried":"4"},{"name":"Gap","app":null}]}""", "Padding: 8 -> 4\nGap: none")]
    public void OtherCommands_WriteWhatShows(string command, string result, string text)
    {
        using var json = JsonDocument.Parse(result);

        Assert.Equal(text, TextFormat.Of(command, json.RootElement, "/").ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// The arguments of a command go to its fields in their order, also one that starts with a minus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read set_style with a number, a name, a value, a state, and all; unset_style with a number alone.
    ///
    /// Expected:
    /// - The fields of the request.
    /// </remarks>
    [Fact]
    public void Arguments_GoToTheFieldsInOrder()
    {
        Assert.Equal(
            """{"node":"42.7","name":"Margin","value":"-3, 8","state":"Hovered","all":true}""",
            FieldsOf("set_style", "42.7", "Margin", "-3, 8", "--state", "Hovered", "--all")
        );
        Assert.Equal("""{"node":"42.7"}""", FieldsOf("unset_style", "42.7"));
        Assert.Equal("{}", FieldsOf("unset_style"));
        _ = Assert.Throws<ToolException>(() => CommandLine.Read(["set_style", "42.7", "Margin"]));
        _ = Assert.Throws<ToolException>(() => CommandLine.Read(["set_style", "42.7", "Margin", "1", "2"]));
    }

    private static string FieldsOf(params string[] arguments)
    {
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes))
        {
            json.WriteStartObject();
            CommandLine.Read(arguments).WriteFields(json);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }
}
