using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Text.Json;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The pipe of the developer tools (design §12.6, "外からの口"): what the app says first, its commands on a headless app's tree, and what it
// answers to a line it cannot take. The trees here hold no text, so these tests run on the three systems; the search by text is tested in
// XylemUI.Desktop.Tests.
public sealed class DevToolsServerTests
{
    private const string Tree = """{"id":1,"command":"tree"}""";

    /// <summary>
    /// The accessibility tree that the commands made for themselves stays for the commands that follow, and goes when none came for a
    /// time, when no program is connected any more, and before the details of frames are measured.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools on an app with a button, which no assistive technology reads, on a clock that the test moves.
    ///
    /// Steps:
    /// - Send <c>tree</c>, <c>find</c>, <c>find_all</c>, and <c>find_by_role</c>, and let the wait of each pass; send two in a row; ask
    ///   for the details of frames; send one more and close the connection.
    ///
    /// Expected:
    /// - Each answer has the button's name, and the window has an accessibility tree until the wait passed; the two in a row read the
    ///   same tree, and only one wait goes on; there is no tree while the frames are measured, nor after the connection closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibilityTree_MadeForCommands_GoesAfterThem()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(static () => SaveButton());
        var clock = new HeldClock();
        using var tools = new Tools(app, time: clock, frames: new ManualClock());
        PipeClient client = await tools.ConnectAsync();
        UiTree tree = app.Core.Tree;
        string[] commands = ["\"tree\"", "\"find\",\"key\":\"save\"", "\"find_all\",\"key\":\"save\"", "\"find_by_role\",\"role\":\"button\""];
        foreach (string rest in commands)
        {
            JsonElement reply = await client.AskAsync("{\"id\":1,\"command\":" + rest + "}");
            Assert.Contains("\"Save\"", reply.GetRawText(), StringComparison.Ordinal);
            Assert.True(tree.MainWindow.AccessibilityActive);
            clock.Pass();
            _ = app.PumpAndSettle();
            Assert.False(tree.MainWindow.HasAccessibilityTree);
        }

        _ = await client.AskAsync(Tree);
        AccessibilityTree first = tree.MainWindow.Accessibility;
        _ = await client.AskAsync(Tree);
        Assert.Same(first, tree.MainWindow.Accessibility);
        Assert.Equal(1, clock.Waiting);

        int begun = clock.Begun;
        Task<JsonElement> frames = client.AskAsync("""{"id":1,"command":"frames","details":true,"seconds":1}""");
        while (clock.Begun == begun)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.False(tree.MainWindow.HasAccessibilityTree);
        clock.Pass();
        _ = await frames;

        _ = await client.AskAsync(Tree);
        Assert.True(tree.MainWindow.AccessibilityActive);
        await client.DisposeAsync();
        while (tree.MainWindow.HasAccessibilityTree)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// An accessibility tree that a Platform took stays after the commands.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools on an app with a button, on a clock that the test moves.
    ///
    /// Steps:
    /// - Let a Platform make and take the tree, before a <c>tree</c> or after it; let the wait pass.
    ///
    /// Expected:
    /// - The tree is the one the Platform took.
    /// </remarks>
    /// <param name="before">Whether the Platform asked before the command.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AccessibilityTree_OfAPlatform_StaysAfterCommands(bool before)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(static () => SaveButton());
        var clock = new HeldClock();
        using var tools = new Tools(app, time: clock);
        await using PipeClient client = await tools.ConnectAsync();
        UiTree tree = app.Core.Tree;
        if (!before)
        {
            _ = await client.AskAsync(Tree);
        }

        AccessibilityTree taken = tree.MainWindow.Accessibility;
        taken.Bridge = new SilentBridge();
        taken.Start();
        if (before)
        {
            _ = await client.AskAsync(Tree);
        }

        clock.Pass();
        _ = app.PumpAndSettle();
        Assert.True(tree.MainWindow.AccessibilityActive);
        Assert.Same(taken, tree.MainWindow.Accessibility);
    }

    /// <summary>
    /// The app speaks first: the protocol's version, its process, its windows, and its commands.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools on an app with one window.
    ///
    /// Steps:
    /// - Connect and read a line.
    ///
    /// Expected:
    /// - Protocol 1, this process, one window with the number 1, and the eight commands.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Connect_TheAppTellsWhatItIs()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);

        JsonElement greeting = await client.ReadAsync();

        Assert.Equal(1, greeting.GetProperty("protocol").GetInt32());
        Assert.Equal(Environment.ProcessId, greeting.GetProperty("process").GetInt32());
        Assert.False(string.IsNullOrEmpty(greeting.GetProperty("app").GetString()));
        Assert.False(string.IsNullOrEmpty(greeting.GetProperty("version").GetString()));
        Assert.Equal(1, Assert.Single(greeting.GetProperty("windows").EnumerateArray()).GetProperty("id").GetInt32());
        Assert.Equal(
            [
                "tree",
                "find",
                "find_all",
                "find_by_role",
                "click",
                "press",
                "type",
                "screenshot",
                "frames",
                "invalidations_start",
                "invalidations_stop",
                "styles",
                "set_style",
                "unset_style",
                "style_changes",
            ],
            greeting.GetProperty("commands").EnumerateArray().Select(name => name.GetString())
        );
    }

    /// <summary>
    /// A window that another one owns has a number of its own: a command answers from the window it names, and from the app's window when
    /// it names none; one that closed is not found.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app's window with a box "main", which owns an open window with a box "owned".
    ///
    /// Steps:
    /// - Read the greeting; ask for the tree of window 2, of none, and for "owned" in window 1; close the owned window, and ask window 2.
    ///
    /// Expected:
    /// - Windows 1 and 2. Window 2 has "owned" only, the tree of none is window 1's with "main" only, and "owned" is not in window 1.
    ///   After it closed, window 2 is not found.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnedWindow_IsAWindowOfItsOwn()
    {
        var open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Box().TestId("main"), Window(open, () => Box().TestId("owned"), new OwnedWindowOptions("Owned")))
        );
        _ = app.PumpAndSettle();
        Assert.Same(app.Windows[0], app.Windows[1].Owner);
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        JsonElement greeting = await client.ReadAsync();
        Assert.Equal([1, 2], greeting.GetProperty("windows").EnumerateArray().Select(window => window.GetProperty("id").GetInt32()));

        JsonElement owned = await client.AskAsync("""{"id":1,"command":"tree","window":2}""");
        JsonElement first = await client.AskAsync("""{"id":2,"command":"tree"}""");
        JsonElement elsewhere = await client.AskAsync("""{"id":3,"command":"find","window":1,"key":"owned"}""");
        Assert.Equal(2, owned.GetProperty("result").GetProperty("window").GetInt32());
        Assert.Equal(["owned"], TestIds(owned));
        Assert.Equal(1, first.GetProperty("result").GetProperty("window").GetInt32());
        Assert.Equal(["main"], TestIds(first));
        Assert.True(elsewhere.TryGetProperty("error", out _));

        open.Set(false);
        _ = app.PumpAndSettle();
        JsonElement closed = await client.AskAsync("""{"id":4,"command":"tree","window":2}""");
        Assert.True(closed.TryGetProperty("error", out _));

        static string[] TestIds(JsonElement reply) => [.. NodesOf(reply).Select(TestIdOf).OfType<string>()];
    }

    /// <summary>
    /// The command tree lists the nodes in preorder, each with its number, its parent, its box in the window, its test ID, and its role
    /// and name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column at the window's top left of a box "a" of 30 by 10 and a box "b" of 40 by 20, which is a button named "Save".
    ///
    /// Steps:
    /// - Ask for the tree; then with the depth 0; then from the node of "b".
    ///
    /// Expected:
    /// - The window's root with no parent, the column in it, then "a" and "b" in the column; "b" at (0, 10) with its size, the
    ///   role Button, and its name. With the depth 0, the root only. From "b", that node only, with its layout's width and its look.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tree_ListsTheNodes()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().TestId("a").Width(30).Height(10),
                Box()
                    .TestId("b")
                    .Width(40)
                    .Height(20)
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Save" })
                    .Background(Color.FromRgb(0x102030))
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        JsonElement reply = await client.AskAsync("""{"id":7,"command":"tree"}""");
        JsonElement[] nodes = NodesOf(reply);

        Assert.Equal(7, reply.GetProperty("id").GetInt64());
        Assert.Equal(1, reply.GetProperty("result").GetProperty("window").GetInt32());
        JsonElement root = nodes[0];
        Assert.False(root.TryGetProperty("parent", out _));
        JsonElement column = nodes[1];
        Assert.Equal(IdOf(root), column.GetProperty("parent").GetString());
        JsonElement a = nodes.Single(node => TestIdOf(node) == "a");
        JsonElement b = nodes.Single(node => TestIdOf(node) == "b");
        string columnId = IdOf(column);
        Assert.Equal(columnId, a.GetProperty("parent").GetString());
        Assert.Equal(columnId, b.GetProperty("parent").GetString());
        JsonElement box = b.GetProperty("box");
        Assert.Equal(
            (0f, 10f, 40f, 20f),
            (
                box.GetProperty("x").GetSingle(),
                box.GetProperty("y").GetSingle(),
                box.GetProperty("width").GetSingle(),
                box.GetProperty("height").GetSingle()
            )
        );
        Assert.Equal("Button", b.GetProperty("role").GetString());
        Assert.Equal("Save", b.GetProperty("name").GetString());
        Assert.False(b.TryGetProperty("layout", out _));

        Assert.Equal(IdOf(root), IdOf(Assert.Single(NodesOf(await client.AskAsync("""{"id":8,"command":"tree","depth":0}""")))));

        JsonElement one = Assert.Single(NodesOf(await client.AskAsync("{\"id\":9,\"command\":\"tree\",\"node\":\"" + IdOf(b) + "\"}")));
        Assert.Equal(IdOf(b), IdOf(one));
        Assert.Equal("40px", one.GetProperty("layout").GetProperty("width").GetString());
        Assert.Equal("#102030", one.GetProperty("look").GetProperty("background").GetString());
        Assert.False(one.GetProperty("look").TryGetProperty("textStyle", out _));
    }

    /// <summary>
    /// The searches find by test ID and by role with the harness's rules: find wants one node, find_all lists them, and find_by_role
    /// takes a name too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a box "one", which is a button named "Save", and two boxes "two", buttons named "Open".
    ///
    /// Steps:
    /// - Find "one", "two", and "none"; find_all "two" and "none"; find_by_role the buttons, and those named "Save".
    ///
    /// Expected:
    /// - find: the node of "one"; the errors ambiguous and not_found. find_all: 2 nodes and none. find_by_role: 3 nodes, and the node of
    ///   "one".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_FollowsTheHarness()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().TestId("one").Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Save" }),
                Box().TestId("two").Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Open" }),
                Box().TestId("two").Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Open" })
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        JsonElement one = (await client.AskAsync("""{"id":1,"command":"find","key":"one"}""")).GetProperty("result").GetProperty("node");
        Assert.Equal("one", TestIdOf(one));
        Assert.Equal("ambiguous", await client.ErrorOfAsync("""{"id":2,"command":"find","key":"two"}"""));
        Assert.Equal("not_found", await client.ErrorOfAsync("""{"id":3,"command":"find","key":"none"}"""));
        Assert.Equal(2, NodesOf(await client.AskAsync("""{"id":4,"command":"find_all","key":"two"}""")).Length);
        Assert.Empty(NodesOf(await client.AskAsync("""{"id":5,"command":"find_all","key":"none"}""")));
        Assert.Equal(3, NodesOf(await client.AskAsync("""{"id":6,"command":"find_by_role","role":"button"}""")).Length);
        JsonElement save = Assert.Single(NodesOf(await client.AskAsync("""{"id":7,"command":"find_by_role","role":"Button","name":"Save"}""")));
        Assert.Equal(IdOf(one), IdOf(save));
    }

    /// <summary>
    /// The number of a node that is gone names no other node: the tree from it is the error not_found.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show whose content is a box "a" while a signal is set.
    ///
    /// Steps:
    /// - Read the number of "a"; clear the signal and run the frame; set it and run the frame, which makes a new box; ask for the tree
    ///   from the old number.
    ///
    /// Expected:
    /// - The error not_found.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tree_FromANodeThatIsGone_IsNotFound()
    {
        var shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Show(shown, () => Box().TestId("a"))));
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        JsonElement found = await client.AskAsync("""{"id":1,"command":"find","key":"a"}""");
        string id = IdOf(found.GetProperty("result").GetProperty("node"));

        shown.Set(false);
        _ = app.PumpAndSettle();
        shown.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal("not_found", await client.ErrorOfAsync("{\"id\":2,\"command\":\"tree\",\"node\":\"" + id + "\"}"));
    }

    /// <summary>
    /// A line that is no request gets an error, with the request's number when it was read, and the connection goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools on an app of one box.
    ///
    /// Steps:
    /// - Send the line; then ask for the tree.
    ///
    /// Expected:
    /// - The error's code and the number; then the tree.
    /// </remarks>
    /// <param name="line">The line.</param>
    /// <param name="code">The error's code.</param>
    /// <param name="id">The number in the reply; -1 for null.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("", "bad_json", -1)]
    [InlineData("tree", "bad_json", -1)]
    [InlineData("""{"id":1,"command":"tree"} x""", "bad_json", 1)]
    [InlineData("""{"id":1,"command":"tr""", "bad_json", 1)]
    [InlineData("[]", "bad_request", -1)]
    [InlineData("""{"command":"tree"}""", "bad_request", -1)]
    [InlineData("""{"id":1}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":2}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"tree","depth":-1}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"tree","deep":1}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"tree","key":"a"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"tree","node":"1"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"tree","window":2}""", "not_found", 1)]
    [InlineData("""{"id":1,"command":"find"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"find_by_role","role":"3"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"click"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"click","x":1}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"click","x":1,"y":"2"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"click","x":1,"y":2,"key":"a"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"click","key":"none"}""", "not_found", 1)]
    [InlineData("""{"id":1,"command":"press"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"press","stroke":"ctrl-"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"press","stroke":"あ"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"type"}""", "bad_request", 1)]
    [InlineData("""{"id":1,"command":"later","new":{"x":[1]}}""", "unknown_command", 1)]
    public async Task ALineThatIsNoRequest_GetsAnError(string line, string code, long id)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        JsonElement reply = await client.AskAsync(line);

        Assert.Equal(code, reply.GetProperty("error").GetProperty("code").GetString());
        JsonElement number = reply.GetProperty("id");
        Assert.Equal(id, number.ValueKind == JsonValueKind.Null ? -1 : number.GetInt64());
        Assert.NotEmpty(NodesOf(await client.AskAsync("""{"id":2,"command":"tree"}""")));
    }

    /// <summary>
    /// A line of more than 1 MiB gets the error line_too_long, and the app closes the connection; another program can still connect.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools on an app of one box.
    ///
    /// Steps:
    /// - Send 1 MiB and one byte with no line end; read twice; connect again.
    ///
    /// Expected:
    /// - The error, then the end; the second connection gets the app's first line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ALineOverTheLimit_ClosesTheConnection()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        await client.WriteAsync(new byte[(1 << 20) + 1]);

        Assert.Equal("line_too_long", (await client.ReadAsync()).GetProperty("error").GetProperty("code").GetString());
        Assert.Null(await client.ReadLineAsync());
        await using PipeClient next = await PipeClient.ConnectAsync(tools.Name);
        Assert.Equal(1, (await next.ReadAsync()).GetProperty("protocol").GetInt32());
    }

    /// <summary>
    /// Two programs connected at once each get the replies to their own requests.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools on an app of one box; two connections.
    ///
    /// Steps:
    /// - Send a request with the number 1 on the first and one with the number 2 on the second; read both replies.
    ///
    /// Expected:
    /// - The number 1 on the first and 2 on the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoPrograms_AreServedAtOnce()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);
        await using PipeClient first = await PipeClient.ConnectAsync(tools.Name);
        await using PipeClient second = await PipeClient.ConnectAsync(tools.Name);
        _ = await first.ReadAsync();
        _ = await second.ReadAsync();

        await first.WriteAsync("""{"id":1,"command":"tree"}""" + "\n");
        await second.WriteAsync("""{"id":2,"command":"tree"}""" + "\n");

        Assert.Equal(2, (await second.ReadAsync()).GetProperty("id").GetInt64());
        Assert.Equal(1, (await first.ReadAsync()).GetProperty("id").GetInt64());
    }

    /// <summary>
    /// A program on another machine is told nothing: its connection is closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools with a check that takes every client for one of another machine.
    ///
    /// Steps:
    /// - Connect and read.
    ///
    /// Expected:
    /// - The end, with no line before it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AProgramOfAnotherMachine_IsRefused()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app, static _ => false);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);

        Assert.Null(await client.ReadLineAsync());
    }

    /// <summary>
    /// When the app ends, a program that is connected sees the end of the connection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A connection that has read the app's first line.
    ///
    /// Steps:
    /// - Dispose the server; read.
    ///
    /// Expected:
    /// - The end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheAppEnds_ClosesTheConnection()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        tools.Dispose();

        Assert.Null(await client.ReadLineAsync());
    }

    /// <summary>
    /// A program that goes away while it is connected, in the middle of a request or before the reply to one, stops neither the app nor
    /// the next program.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools on an app of one box.
    ///
    /// Steps:
    /// - Connect, send half a line, and close the connection. Connect, send a whole request, and close it before the UI thread runs it.
    /// - Connect again and ask for the tree.
    ///
    /// Expected:
    /// - The third program gets the tree's two nodes, the window's root and the box; no error is reported, which the end of the test checks.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AProgramThatGoesAway_LeavesTheNextOneServed()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);
        foreach (string sent in new[] { """{"id":1,"comm""", """{"id":1,"command":"tree"}""" + "\n" })
        {
            await using PipeClient gone = await PipeClient.ConnectAsync(tools.Name);
            _ = await gone.ReadAsync();
            await gone.WriteAsync(sent);
        }

        await using PipeClient next = await PipeClient.ConnectAsync(tools.Name);
        _ = await next.ReadAsync();

        Assert.Equal(2, NodesOf(await next.AskAsync("""{"id":2,"command":"tree"}""")).Length);
    }

    /// <summary>
    /// The pipe is open for the next program before the app serves the one that came, so that a connection which ends at once does not
    /// take the pipe with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools with a check that has a second program connect while it runs, and then refuses the first, whose instance closes.
    ///
    /// Steps:
    /// - Connect the first program; read from both.
    ///
    /// Expected:
    /// - The second connects during the check. The first gets the end of the connection, and the second the app's greeting.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AProgramRefusedAtOnce_LeavesThePipeToTheNext()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        Task<PipeClient>? second = null;
        bool during = false;
        string name = string.Empty;
        using var tools = new Tools(app, _ =>
        {
            if (second is not null)
            {
                return true;
            }

            second = Task.Run(() => PipeClient.ConnectAsync(name));
            during = second.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            return false;
        });
        name = tools.Name;
        await using PipeClient first = await PipeClient.ConnectAsync(name);

        Assert.Null(await first.ReadLineAsync());
        await using PipeClient next = await second!;
        Assert.True(during, "The second program had no instance to connect to.");
        Assert.Equal(1, (await next.ReadAsync()).GetProperty("protocol").GetInt32());
    }

    /// <summary>
    /// The pipe lets in the user of the app only: on Windows the pipe's owner and the only one in its access list is the user, also in a
    /// program run as administrator, whose own objects belong to the group; elsewhere every instance has .NET's mark for that.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools with a check that keeps the connection's end of the app.
    ///
    /// Steps:
    /// - Connect twice, so that the first instance and a later one are seen; read each one's owner, access rules, and label, or its mark.
    ///
    /// Expected:
    /// - On Windows, for both: the owner is the user; one rule, the user is allowed; the label is of this program's integrity level and
    ///   refuses reading and writing from a lower one. Elsewhere, the mark on both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ThePipe_IsForTheCurrentUserOnly()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        var ends = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var tools = new Tools(app, pipe =>
        {
            ends.Enqueue(OperatingSystem.IsWindows() ? PipeRights.Of(pipe) : "marked " + IsCurrentUserOnly(pipe));
            return true;
        });
        await using PipeClient first = await PipeClient.ConnectAsync(tools.Name);
        _ = await first.ReadAsync();
        await using PipeClient second = await PipeClient.ConnectAsync(tools.Name);
        _ = await second.ReadAsync();

        string expected = OperatingSystem.IsWindows() ? PipeRights.OfTheUserOnly() : "marked True";
        Assert.Equal([expected, expected], ends);
    }

    /// <summary>
    /// A program of the same user at a lower integrity level cannot connect: one that does not run as administrator, to an app that does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows; the tools' pipe. This program is at the medium level, or on CI at the high one.
    ///
    /// Steps:
    /// - Connect with this program's token put one level down, then with the token as it is.
    ///
    /// Expected:
    /// - The first is refused; the second gets the greeting.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    [SupportedOSPlatform("windows")]
    public async Task AProgramOfALowerIntegrityLevel_IsRefused()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Integrity levels are of Windows.");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);

        _ = Assert.Throws<UnauthorizedAccessException>(() => LowerIntegrity.Run(() => Connect(tools.Name)));

        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        static void Connect(string name)
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut);
            pipe.Connect(5000);
        }
    }

    // The property is internal to .NET; the option it is set from cannot be read back otherwise.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IsCurrentUserOnly")]
    private static extern bool IsCurrentUserOnly(PipeStream pipe);

    private static JsonElement[] NodesOf(JsonElement reply)
    {
        Assert.False(reply.TryGetProperty("error", out _), reply.GetRawText());
        return [.. reply.GetProperty("result").GetProperty("nodes").EnumerateArray()];
    }

    private static string IdOf(JsonElement node) => node.GetProperty("id").GetString()!;

    private static string? TestIdOf(JsonElement node) => node.TryGetProperty("testId", out JsonElement id) ? id.GetString() : null;

    private static Element SaveButton() =>
        Box().Width(40).Height(20).TestId("save").Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Save" });

    private sealed class SilentBridge : IAccessibilityBridge
    {
        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes) { }
    }
}
