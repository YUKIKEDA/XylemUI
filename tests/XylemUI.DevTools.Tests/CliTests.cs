using System.Runtime.Versioning;
using System.Text.Json;
using XylemUI.DevToolsCli;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The commands of the terminal (design §12.6): what they write for a person and with --json, and the numbers they end with.
public sealed class CliTests
{
    private const string Node =
        """{"id":"2.1","parent":"1.1","box":{"x":0,"y":10.126,"width":40,"height":20},"text":"Save\nall","testId":"save","role":"Button","name":"Save"}""";

    private const string Root = """{"id":"1.1","box":{"x":0,"y":0,"width":40,"height":30},"hidden":true}""";

    /// <summary>
    /// Each command writes its result for a person, and with --json the app's own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that answers with a result.
    ///
    /// Steps:
    /// - Run the command, then again with --json.
    ///
    /// Expected:
    /// - The text, a node in one line whatever its text holds; the result as the app wrote it; the exit code 0 and no error.
    /// </remarks>
    /// <param name="line">The command line, its arguments separated by a bar.</param>
    /// <param name="result">The app's result.</param>
    /// <param name="text">The text, its lines separated by a bar.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [Theory]
    [InlineData(
        "tree",
        """{"window":1,"nodes":[""" + Root + "," + Node + "]}",
        """1.1 at 0,0 40 x 30 hidden|  2.1 Button "Save" #save text "Save\nall" at 0,10.13 40 x 20"""
    )]
    [InlineData(
        "tree|--node|1.1",
        """{"window":1,"nodes":[{"id":"1.1","parent":"0.1","box":{"x":0,"y":0,"width":4,"height":3},"layout":{"width":"40px","padding":{"left":"1px"}},"look":{"opacity":1}}]}""",
        "1.1 at 0,0 4 x 3|    layout|      width: 40px|      padding|        left: 1px|    look|      opacity: 1"
    )]
    [InlineData("find|save", """{"window":1,"node":""" + Node + "}", """2.1 Button "Save" #save text "Save\nall" at 0,10.13 40 x 20""")]
    [InlineData(
        "find|part",
        """{"window":1,"node":{"id":"1.1","box":{"x":0,"y":0,"width":4,"height":3},"hidden":true,"madeAt":{"method":"App.Part"}}}""",
        "1.1 at 0,0 4 x 3 hidden from App.Part"
    )]
    [InlineData("find_all|x", """{"window":1,"nodes":[]}""", "No node.")]
    [InlineData("find_by_role|Button", """{"window":1,"nodes":[""" + Root + "]}", "1.1 at 0,0 40 x 30 hidden")]
    [InlineData("click|save", """{"window":1,"x":20,"y":5.5,"hit":"2.1","settled":true}""", "Pressed 20,5.5, node 2.1.")]
    [InlineData(
        "click|--at|1,2",
        """{"window":1,"x":1,"y":2,"settled":false}""",
        "Pressed 1,2, where nothing takes the pointer. The window still draws after 1 second."
    )]
    [InlineData("click|2.1", """{"window":1,"x":1,"y":2,"hit":"2.1","disabled":true,"settled":true}""", "Pressed 1,2, node 2.1, which is disabled.")]
    [InlineData("click|2.1", """{"window":1,"x":1,"y":2,"hit":"2.1","scrolled":true,"settled":true}""", "Scrolled, then pressed 1,2, node 2.1.")]
    [InlineData("press|ctrl-s", """{"window":1,"handled":true,"settled":true}""", "The app took it.")]
    [InlineData("type|a", """{"window":1,"handled":false,"settled":true}""", "Nothing in the app took it.")]
    public async Task Run_WritesTheResult(string line, string result, string text)
    {
        string prefix = FakeApp.NewPrefix();
        await using var app = new FakeApp(prefix, 1, "Todo", _ => "\"result\":" + result);

        Run person = await RunAsync(prefix, line.Split('|'));
        Run program = await RunAsync(prefix, [.. line.Split('|'), "--json"]);

        Assert.Equal(new Run(ExitCode.Success, text.Replace("|", Environment.NewLine, StringComparison.Ordinal), string.Empty), person);
        Assert.Equal((ExitCode.Success, string.Empty), (program.Exit, program.Errors));
        Assert.True(JsonElement.DeepEquals(Parse(result), Parse(program.Output)));
        Assert.Equal(line.Split('|')[0], app.Requests[0].GetProperty("command").GetString());
    }

    /// <summary>
    /// The command screenshot writes the picture to a file: the one named, over what it held, or one named after the time in the current
    /// folder, which keeps an earlier one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that answers with a picture of three bytes; an empty folder; a clock that stands still.
    ///
    /// Steps:
    /// - Take a picture without a name twice; with --out twice and --json; with --out in a folder that is not there.
    ///
    /// Expected:
    /// - Two files with the time's name, the second with "-2"; "a.png" with the bytes, its full path in the JSON, and no "png" there; the
    ///   error "cannot_write" and the exit code 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Screenshot_WritesAFile()
    {
        string prefix = FakeApp.NewPrefix();
        string folder = Directory.CreateTempSubdirectory("xylemui-cli-").FullName;
        try
        {
            await using var app = new FakeApp(prefix, 1, "Todo", _ => "\"result\":" + """{"window":1,"width":3,"height":2,"png":"AQID"}""");

            Run first = await RunAsync(prefix, ["screenshot"], folder: folder);
            Run second = await RunAsync(prefix, ["screenshot"], folder: folder);
            _ = await RunAsync(prefix, ["screenshot", "--out", "a.png"], folder: folder);
            Run named = await RunAsync(prefix, ["screenshot", "--out", "a.png", "--json"], folder: folder);
            Run failed = await RunAsync(prefix, ["screenshot", "--out", "none/a.png", "--json"], folder: folder);

            string file = Path.Combine(folder, "xylemui-20260102-030405");
            Assert.Equal(file + ".png (3 x 2)", first.Output);
            Assert.Equal(file + "-2.png (3 x 2)", second.Output);
            JsonElement json = Parse(named.Output);
            Assert.Equal(Path.Combine(folder, "a.png"), json.GetProperty("file").GetString());
            Assert.False(json.TryGetProperty("png", out _));
            Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(Path.Combine(folder, "a.png"), TestContext.Current.CancellationToken));
            Assert.Equal(ExitCode.Failed, failed.Exit);
            Assert.Equal("cannot_write", CodeOf(failed));
            Assert.Equal(3, Directory.GetFiles(folder).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The tool ends with 1 for what the app says failed, 2 for a request it does not take, and 3 when it speaks another protocol or
    /// leaves; the error goes to the errors as text, and with --json to the output as the app wrote it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Apps that answer with an error, that speak version 2, and that answer with no reply.
    ///
    /// Steps:
    /// - Run the command find, with and without --json.
    ///
    /// Expected:
    /// - The exit codes, the kinds of error, and the field "node" that the app added.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Run_EndsWithTheErrorsNumber()
    {
        Run covered = await AskAsync("\"error\":{\"code\":\"covered\",\"message\":\"In front.\",\"node\":\"9.1\"}", 1, "--json");
        Run person = await AskAsync("\"error\":{\"code\":\"not_found\",\"message\":\"None.\"}", 1);
        Run refused = await AskAsync("\"error\":{\"code\":\"bad_request\",\"message\":\"No role.\"}", 1);
        Run other = await AskAsync("\"result\":{}", 2, "--json");
        Run nonsense = await AskAsync("\"nothing\":1", 1, "--json");

        Assert.Equal((ExitCode.Failed, "covered", string.Empty), (covered.Exit, CodeOf(covered), covered.Errors));
        Assert.Equal("9.1", Parse(covered.Output).GetProperty("error").GetProperty("node").GetString());
        Assert.Equal(new Run(ExitCode.Failed, string.Empty, "None."), person);
        Assert.Equal(new Run(ExitCode.Usage, string.Empty, "No role."), refused);
        Assert.Equal((ExitCode.NoApp, "other_protocol"), (other.Exit, CodeOf(other)));
        Assert.Equal((ExitCode.NoApp, "no_connection"), (nonsense.Exit, CodeOf(nonsense)));

        static async Task<Run> AskAsync(string answer, int protocol, params string[] options)
        {
            string prefix = FakeApp.NewPrefix();
            await using var app = new FakeApp(prefix, 1, "Todo", _ => answer, protocol);
            return await RunAsync(prefix, ["find", "save", .. options]);
        }
    }

    /// <summary>
    /// With several apps the tool lists them and stops; --app chooses one, and wins over the environment variable.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The apps "Todo" 10 and "Counter" 20.
    ///
    /// Steps:
    /// - Run press without a choice, as text and as JSON; with the variable "Counter"; with it and --app 10; run apps with the variable.
    ///
    /// Expected:
    /// - The exit code 3 and the two apps, without a request to either; then a request to "Counter"; then to "Todo"; both in the list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Run_AsksTheAppChosen()
    {
        const string Took = "\"result\":" + """{"window":1,"handled":true,"settled":true}""";
        string prefix = FakeApp.NewPrefix();
        await using var todo = new FakeApp(prefix, 10, "Todo", _ => Took);
        await using var counter = new FakeApp(prefix, 20, "Counter", _ => Took);

        Run person = await RunAsync(prefix, ["press", "enter"]);
        Run program = await RunAsync(prefix, ["press", "enter", "--json"]);
        Assert.Equal((ExitCode.NoApp, ExitCode.NoApp), (person.Exit, program.Exit));
        Assert.Contains("10       Todo     1.2.3    1: Main", person.Errors, StringComparison.Ordinal);
        Assert.Contains("20       Counter  1.2.3    1: Main", person.Errors, StringComparison.Ordinal);
        Assert.Equal(
            [10, 20],
            Parse(program.Output).GetProperty("error").GetProperty("apps").EnumerateArray().Select(app => app.GetProperty("process").GetInt32())
        );
        Assert.Empty(todo.Requests);
        Assert.Empty(counter.Requests);

        Assert.Equal(ExitCode.Success, (await RunAsync(prefix, ["press", "enter"], variable: "Counter")).Exit);
        Assert.Equal((0, 1), (todo.Requests.Count, counter.Requests.Count));
        Assert.Equal(ExitCode.Success, (await RunAsync(prefix, ["press", "enter", "--app", "10"], variable: "Counter")).Exit);
        Assert.Equal((1, 1), (todo.Requests.Count, counter.Requests.Count));

        Run list = await RunAsync(prefix, ["apps", "--json"], variable: "Counter");
        Assert.Equal(2, Parse(list.Output).GetArrayLength());
    }

    /// <summary>
    /// Without an app, the list is empty and no error, and a command ends with 3; what is written wrongly ends with 2 before an app is
    /// looked for; the help and the version need no app.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No app.
    ///
    /// Steps:
    /// - Run apps, find, a command that is not there, nothing, --help, and --version.
    ///
    /// Expected:
    /// - The exit codes 0, 3, 2, 2, 0, and 0; the help has each command.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Run_WithoutAnApp()
    {
        string prefix = FakeApp.NewPrefix();

        Assert.Equal(new Run(ExitCode.Success, "No app takes a connection.", string.Empty), await RunAsync(prefix, ["apps"]));
        Assert.Equal(new Run(ExitCode.Success, "[]", string.Empty), await RunAsync(prefix, ["apps", "--json"]));
        Run find = await RunAsync(prefix, ["find", "save"]);
        Assert.Equal((ExitCode.NoApp, string.Empty), (find.Exit, find.Output));
        Assert.Contains("DevTools.Enable()", find.Errors, StringComparison.Ordinal);
        Run wrong = await RunAsync(prefix, ["nothing", "--json"]);
        Assert.Equal((ExitCode.Usage, "usage"), (wrong.Exit, CodeOf(wrong)));
        Assert.Equal((ExitCode.Usage, string.Empty), ((await RunAsync(prefix, [])).Exit, (await RunAsync(prefix, [])).Output));
        Run help = await RunAsync(prefix, ["click", "--help"]);
        Assert.Equal(ExitCode.Success, help.Exit);
        Assert.All(AppCommand.Terminal, command => Assert.Contains(command.Name + " " + command.Usage, help.Output, StringComparison.Ordinal));
        Assert.Equal(new Run(ExitCode.Success, Cli.Version, string.Empty), await RunAsync(prefix, ["--version"]));
    }

    /// <summary>
    /// The tool and a real app's pipe speak the same language: find, click by the number it wrote, find again, and a node that is gone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with a button that counts its clicks and, until the first, a box "old".
    ///
    /// Steps:
    /// - Find both; click the button by its number; ask for the tree from the number of "old".
    ///
    /// Expected:
    /// - One click; then the exit code 1 with "not_found".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Run_OnARealApp()
    {
        var clicks = Signal.Create(0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Width(40).Height(20).TestId("add").OnClick(() => clicks.Set(clicks.Get() + 1)),
                Show(Computed.Create(() => clicks.Get() == 0), () => Box().Width(10).Height(10).TestId("old"))
            )
        );
        using var tools = new Tools(app);
        string add = Parse((await RunOnAsync(app, tools, ["find", "add", "--json"])).Output).GetProperty("node").GetProperty("id").GetString()!;
        string old = Parse((await RunOnAsync(app, tools, ["find", "old", "--json"])).Output).GetProperty("node").GetProperty("id").GetString()!;

        Run click = await RunOnAsync(app, tools, ["click", add]);
        Run gone = await RunOnAsync(app, tools, ["tree", "--node", old, "--json"]);

        Assert.Equal((ExitCode.Success, "Pressed 20,10, node " + add + "."), (click.Exit, click.Output));
        Assert.Equal(1, clicks.Get());
        Assert.Equal((ExitCode.Failed, "not_found"), (gone.Exit, CodeOf(gone)));
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string? CodeOf(Run run) => Parse(run.Output).GetProperty("error").GetProperty("code").GetString();

    /// <summary>
    /// A tool that does not run as administrator is told so by an app that does: the app refuses it, and the message says what to do. The
    /// list of the apps leaves such an app out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows; an app's pipe, and the tool one integrity level below the app, as between an administrator's program and the others.
    ///
    /// Steps:
    /// - Run find and apps.
    ///
    /// Expected:
    /// - find ends with 3 and the error "refused", which names the administrator; the list is empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    [SupportedOSPlatform("windows")]
    public async Task Run_BelowTheAppsIntegrityLevel_SaysWhy()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Integrity levels are of Windows.");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);

        Run find = default;
        Run list = default;
        LowerIntegrity.Run(() =>
        {
            find = Task.Run(() => RunAsync(tools.Name, ["find", "save", "--json"])).GetAwaiter().GetResult();
            list = Task.Run(() => RunAsync(tools.Name, ["apps", "--json"])).GetAwaiter().GetResult();
        });

        Assert.Equal((ExitCode.NoApp, "refused"), (find.Exit, CodeOf(find)));
        Assert.Contains("administrator", find.Output, StringComparison.Ordinal);
        Assert.Equal(new Run(ExitCode.Success, "[]", string.Empty), list);
    }

    private static async Task<Run> RunAsync(string prefix, string[] arguments, string? variable = null, string? folder = null)
    {
        await using var output = new StringWriter();
        await using var errors = new StringWriter();
        var cli = new Cli(FakeApp.Finder(prefix), output, errors, new StoppedClock(), folder ?? Path.GetTempPath(), variable);
        int exit = await Step.EndsAsync(string.Join(' ', arguments), cli.RunAsync(arguments, TestContext.Current.CancellationToken));
        return new Run(exit, output.ToString().TrimEnd(), errors.ToString().TrimEnd());
    }

    // The app's frames run while the command waits for them.
    private static async Task<Run> RunOnAsync(HeadlessApp app, Tools tools, string[] arguments)
    {
        Task<Run> run = RunAsync(tools.Name, arguments);
        while (!run.IsCompleted)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
            _ = app.PumpAndSettle();
        }

        return await run;
    }

    private readonly record struct Run(int Exit, string Output, string Errors);

    // 2026-01-02 03:04:05, in a zone without an offset.
    private sealed class StoppedClock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    }
}
