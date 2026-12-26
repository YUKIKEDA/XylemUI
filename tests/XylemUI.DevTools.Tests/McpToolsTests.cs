using System.IO.Pipes;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using XylemUI.DevToolsCli;

namespace XylemUI.DevToolsTests;

// The command mcp (design §12.6): the commands of the terminal as the tools of an AI agent, asked by the client of the same package.
public sealed class McpToolsTests
{
    /// <summary>
    /// The server has a tool for the list of the apps and one for each command, with the fields of its request as the arguments.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The server, and a client on its streams.
    ///
    /// Steps:
    /// - List the tools.
    ///
    /// Expected:
    /// - The names; find wants "key" and takes "window" and "app"; the commands that press or type are not read-only.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Tools_AreTheCommands()
    {
        await using Agent agent = await Agent.StartAsync(FakeApp.NewPrefix());

        IList<McpClientTool> tools = await agent.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            AppCommand.All.Select(command => command.Name).Append("apps").Order(StringComparer.Ordinal),
            tools.Select(tool => tool.Name).Order(StringComparer.Ordinal)
        );
        JsonElement find = tools.Single(tool => tool.Name == "find").ProtocolTool.InputSchema;
        Assert.Equal(["key", "window", "app"], find.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.Equal("key", Assert.Single(find.GetProperty("required").EnumerateArray()).GetString());
        Assert.Equal(
            ["click", "press", "set_style", "type", "unset_style"],
            tools.Where(tool => tool.ProtocolTool.Annotations?.ReadOnlyHint != true).Select(tool => tool.Name).Order(StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// A tool answers with what --json writes, as structured content and as text, and sends the app the arguments but its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The apps "Todo" and "Counter".
    ///
    /// Steps:
    /// - Call find with "app"; call apps.
    ///
    /// Expected:
    /// - The app's result twice; one request, to "Todo", with "key" and "window" and without "app"; the two apps.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Call_AnswersWithTheJson()
    {
        const string Found = """{"window":2,"node":{"id":"2.1","text":"保存"}}""";
        string prefix = FakeApp.NewPrefix();
        await using var todo = new FakeApp(prefix, 10, "Todo", _ => "\"result\":" + Found);
        await using var counter = new FakeApp(prefix, 20, "Counter");
        await using Agent agent = await Agent.StartAsync(prefix);

        CallToolResult found = await agent.CallAsync("find", ("key", "保存"), ("window", 2), ("app", "todo"));
        CallToolResult apps = await agent.CallAsync("apps");

        Assert.NotEqual(true, found.IsError);
        Assert.Equal(Found, Assert.IsType<TextContentBlock>(Assert.Single(found.Content)).Text);
        using var expected = JsonDocument.Parse(Found);
        Assert.True(JsonElement.DeepEquals(expected.RootElement, found.StructuredContent!.Value));
        JsonElement request = Assert.Single(todo.Requests);
        Assert.Equal(["id", "command", "key", "window"], request.EnumerateObject().Select(property => property.Name));
        Assert.Empty(counter.Requests);
        Assert.Equal(
            [10, 20],
            apps.StructuredContent!.Value.GetProperty("apps").EnumerateArray().Select(app => app.GetProperty("process").GetInt32())
        );
    }

    /// <summary>
    /// A picture is an image of the result, and its bytes are not in the JSON.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that answers with a picture of three bytes.
    ///
    /// Steps:
    /// - Call screenshot.
    ///
    /// Expected:
    /// - A text with the sizes, and a PNG of the three bytes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Screenshot_IsAnImage()
    {
        string prefix = FakeApp.NewPrefix();
        await using var app = new FakeApp(prefix, 10, "Todo", _ => "\"result\":" + """{"window":1,"width":3,"height":2,"png":"AQID"}""");
        await using Agent agent = await Agent.StartAsync(prefix);

        CallToolResult result = await agent.CallAsync("screenshot");

        Assert.Equal("""{"window":1,"width":3,"height":2}""", Assert.IsType<TextContentBlock>(result.Content[0]).Text);
        ImageContentBlock image = Assert.IsType<ImageContentBlock>(result.Content[1]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal([1, 2, 3], image.DecodedData.ToArray());
    }

    /// <summary>
    /// What fails is a result that says so, with the error that --json writes, so the agent can read it and go on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that answers with an error.
    ///
    /// Steps:
    /// - Call click; call find with an argument it does not have; end the app and call find.
    ///
    /// Expected:
    /// - The errors "covered" with its node, "usage", and "no_app".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Call_ThatFails_AnswersWithTheError()
    {
        string prefix = FakeApp.NewPrefix();
        await using Agent agent = await Agent.StartAsync(prefix);
        await using (new FakeApp(prefix, 10, "Todo", _ => "\"error\":{\"code\":\"covered\",\"message\":\"In front.\",\"node\":\"9.1\"}"))
        {
            JsonElement covered = ErrorOf(await agent.CallAsync("click", ("key", "save")));
            JsonElement unknown = ErrorOf(await agent.CallAsync("find", ("kye", "save")));

            Assert.Equal(("covered", "9.1"), (covered.GetProperty("code").GetString(), covered.GetProperty("node").GetString()));
            Assert.Equal("usage", unknown.GetProperty("code").GetString());
        }

        Assert.Equal("no_app", ErrorOf(await agent.CallAsync("find", ("key", "save"))).GetProperty("code").GetString());

        static JsonElement ErrorOf(CallToolResult result)
        {
            Assert.True(result.IsError);
            return result.StructuredContent!.Value.GetProperty("error");
        }
    }

    /// <summary>
    /// A recording's connection stays open from its start to its stop, on one connection with the app; one that goes on when another
    /// starts is stopped first; and a stop without a start, or after the app is gone, is an error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that answers with an empty result.
    ///
    /// Steps:
    /// - Stop; start twice, call find, and stop; start, end the app, and stop.
    ///
    /// Expected:
    /// - The error "failed"; the requests in the order start, stop, start, find, stop; the error "no_connection".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Recording_KeepsItsConnection()
    {
        string prefix = FakeApp.NewPrefix();
        await using Agent agent = await Agent.StartAsync(prefix);
        await using (var app = new FakeApp(prefix, 10, "Todo"))
        {
            Assert.Equal("failed", CodeOf(await agent.CallAsync("invalidations_stop")));
            Assert.NotEqual(true, (await agent.CallAsync("invalidations_start", ("window", 2))).IsError);
            Assert.NotEqual(true, (await agent.CallAsync("invalidations_start")).IsError);
            Assert.NotEqual(true, (await agent.CallAsync("find", ("key", "a"))).IsError);
            Assert.NotEqual(true, (await agent.CallAsync("invalidations_stop")).IsError);
            Assert.Equal(
                ["invalidations_start", "invalidations_stop", "invalidations_start", "find", "invalidations_stop"],
                app.Requests.Select(request => request.GetProperty("command").GetString())
            );
            Assert.Equal(2, app.Requests[0].GetProperty("window").GetInt32());
            Assert.NotEqual(true, (await agent.CallAsync("invalidations_start")).IsError);
        }

        Assert.Equal("no_connection", CodeOf(await agent.CallAsync("invalidations_stop")));

        static string? CodeOf(CallToolResult result) => result.StructuredContent!.Value.GetProperty("error").GetProperty("code").GetString();
    }

    // The server and its client, joined by two pipes of this process.
    private sealed class Agent : IAsyncDisposable
    {
        private readonly McpServer _server;
        private readonly KeptConnection _recording;
        private readonly Task _serving;

        private Agent(McpServer server, KeptConnection recording, Task serving, McpClient client)
        {
            _server = server;
            _recording = recording;
            _serving = serving;
            Client = client;
        }

        public McpClient Client { get; }

        public static async Task<Agent> StartAsync(string prefix)
        {
            CancellationToken stop = TestContext.Current.CancellationToken;
            var toServer = new AnonymousPipeServerStream(PipeDirection.Out);
            var toClient = new AnonymousPipeServerStream(PipeDirection.Out);
            var recording = new KeptConnection();
            McpServerOptions options = McpTools.Options(FakeApp.Finder(prefix), null, recording);
            var transport = new StreamServerTransport(new AnonymousPipeClientStream(PipeDirection.In, toServer.ClientSafePipeHandle), toClient);
            var server = McpServer.Create(transport, options);
            Task serving = server.RunAsync(stop);
            McpClient client = await McpClient.CreateAsync(
                new StreamClientTransport(toServer, new AnonymousPipeClientStream(PipeDirection.In, toClient.ClientSafePipeHandle)),
                cancellationToken: stop
            );
            return new Agent(server, recording, serving, client);
        }

        public async Task<CallToolResult> CallAsync(string tool, params (string Name, object Value)[] arguments) =>
            await Step.EndsAsync(
                tool,
                Client
                    .CallToolAsync(
                        tool,
                        arguments.ToDictionary(argument => argument.Name, argument => (object?)argument.Value),
                        cancellationToken: TestContext.Current.CancellationToken
                    )
                    .AsTask()
            );

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await _server.DisposeAsync();
            await _serving;
            await _recording.DisposeAsync();
        }
    }
}
