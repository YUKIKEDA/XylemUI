using XylemUI.DevToolsCli;

namespace XylemUI.DevToolsTests;

// The arguments of xylemui-devtools (design §12.6, "端末と AI から使うコマンド"), and that the tool's table of commands is the app's.
public sealed class CommandLineTests
{
    /// <summary>
    /// Each command's arguments become the fields of its request.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read a command line, its arguments separated by a bar.
    ///
    /// Expected:
    /// - The fields: a number of a node only where the command click has one, options in any order, and a text that starts with two
    ///   hyphens after a "--" of its own.
    /// </remarks>
    /// <param name="line">The command line.</param>
    /// <param name="fields">The request's fields.</param>
    [Theory]
    [InlineData("tree", "{}")]
    [InlineData("tree|--node|42.7|--depth|2|--window|3", """{"node":"42.7","depth":2,"window":3}""")]
    [InlineData("find|save", """{"key":"save"}""")]
    [InlineData("find|42.7", """{"key":"42.7"}""")]
    [InlineData("find_all|--json|保存", """{"key":"保存"}""")]
    [InlineData("find_by_role|Button|--name|OK", """{"role":"Button","name":"OK"}""")]
    [InlineData("click|save", """{"key":"save"}""")]
    [InlineData("click|42.7", """{"node":"42.7"}""")]
    [InlineData("click|--at|12.5,-3", """{"x":12.5,"y":-3}""")]
    [InlineData("press|-", """{"stroke":"-"}""")]
    [InlineData("type|-5", """{"text":"-5"}""")]
    [InlineData("type|--|--json", """{"text":"--json"}""")]
    [InlineData("type|", """{"text":""}""")]
    [InlineData("screenshot|--out|a.png", "{}")]
    [InlineData("frames", "{}")]
    [InlineData("frames|--last|30", """{"last":30}""")]
    [InlineData("frames|--details|--for|5|--top|3", """{"details":true,"seconds":5,"top":3}""")]
    [InlineData("invalidations|--for|5|--window|2", """{"window":2}""")]
    public void Read_MakesTheRequestsFields(string line, string fields)
    {
        string[] arguments = line.Split('|');

        var read = CommandLine.Read(arguments);

        Assert.Equal(arguments[0], read.Name);
        Assert.Equal(
            fields,
            Json.Text(json =>
            {
                json.WriteStartObject();
                read.WriteFields(json);
                json.WriteEndObject();
            })
        );
    }

    /// <summary>
    /// The options of the tool itself are no fields of the request.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "screenshot" with --app, --json, and --out; read "type" with "--json" after "--".
    ///
    /// Expected:
    /// - The values; no JSON for the second.
    /// </remarks>
    [Fact]
    public void Read_KeepsTheToolsOptions()
    {
        var read = CommandLine.Read(["screenshot", "--app", "Todo", "--json", "--out", "a.png"]);
        var typed = CommandLine.Read(["type", "--", "--json"]);

        Assert.Equal(("Todo", true, "a.png"), (read.App, read.IsJson, read.Out));
        Assert.False(typed.IsJson);
        Assert.False(CommandLine.AsksForJson(["type", "--", "--json"]));
        Assert.True(CommandLine.AsksForJson(["nothing", "--json"]));
    }

    /// <summary>
    /// A command that is written wrongly is refused, and the message says how to write it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read each line.
    ///
    /// Expected:
    /// - The error "usage", the exit code 2, and a message with the part given.
    /// </remarks>
    /// <param name="line">The command line.</param>
    /// <param name="part">What the message has.</param>
    [Theory]
    [InlineData("nothing", "no command \"nothing\"")]
    [InlineData("find", "wants its key")]
    [InlineData("find|a|b", "takes one of its arguments")]
    [InlineData("tree|a", "takes no \"a\"")]
    [InlineData("tree|--deep|2", "no option --deep")]
    [InlineData("tree|--depth", "--depth wants a value")]
    [InlineData("tree|--depth|-1", "\"-1\" is no whole number from 0")]
    [InlineData("tree|--depth|1|--depth|2", "takes one --depth")]
    [InlineData("tree|--out|a.png", "no option --out")]
    [InlineData("click", "wants a node or --at")]
    [InlineData("click|save|--at|1,2", "wants a node or --at")]
    [InlineData("click|save|42.7", "takes one of its arguments")]
    [InlineData("click|--at|12", "wants a point")]
    [InlineData("click|--at|1,NaN", "\"NaN\" is no number")]
    [InlineData("frames|--for|5", "--details and --for go together")]
    [InlineData("frames|--details", "--details and --for go together")]
    [InlineData("frames|--details|--for|0", "--for is from 1 to 60")]
    [InlineData("frames|--details|--for|61", "--for is from 1 to 60")]
    [InlineData("frames|--details|--for|2147483647", "--for is from 1 to 60")]
    [InlineData("frames|--details|--for|2147483648", "\"2147483648\" is no whole number from 0")]
    [InlineData("invalidations", "wants --for")]
    [InlineData("invalidations|--for|61", "--for is from 1 to 60")]
    [InlineData("invalidations_start", "no command \"invalidations_start\"")]
    [InlineData("apps|--app|1", "no option --app")]
    [InlineData("apps|x", "takes no \"x\"")]
    [InlineData("mcp|--json", "no option --json")]
    public void Read_RefusesWhatIsWrittenWrongly(string line, string part)
    {
        ToolException error = Assert.Throws<ToolException>(() => CommandLine.Read(line.Split('|')));

        Assert.Contains(part, error.Message, StringComparison.Ordinal);
        Assert.Equal(ExitCode.Usage, error.Exit);
        Assert.Equal("usage", error.Error.GetProperty("code").GetString());
    }

    /// <summary>
    /// The tool and the app are separate programs that share no code, so what both state must be equal: the commands with their fields,
    /// the protocol's version, and the pipe's name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Compare the tool's values with the app's.
    ///
    /// Expected:
    /// - They are equal, but for the order of a command's fields.
    /// </remarks>
    [Fact]
    public void Tool_StatesWhatTheAppDoes()
    {
        Assert.Equal(
            DevToolsCommands.Table.Select(command => command.Name + ": " + string.Join(' ', command.Fields.Order(StringComparer.Ordinal))),
            AppCommand.All.Select(command =>
                command.Name + ": " + string.Join(' ', command.Fields.Select(field => field.Name).Order(StringComparer.Ordinal))
            )
        );
        Assert.Equal(DevToolsServer.ProtocolVersion, AppConnection.ProtocolVersion);
        Assert.Equal(AppFinder.PipePrefix + "42", DevToolsHost.PipeName(42));
    }
}
