using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using XylemUI.DevToolsCli;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// Why the nodes were drawn again (design §12.6, "描き直した理由"), asked over the pipe. The app's code is this file's, so the lines are
// its own. A write whose line a test tells from others is in code that the JIT does not optimize, as an app's is while it is written: in
// optimized code, which this project's is in Release, the runtime knows the line of a call only roughly.
public sealed class DevToolsInvalidationsTests
{
    private const string Start = """{"id":1,"command":"invalidations_start"}""";
    private const string Stop = """{"id":2,"command":"invalidations_stop"}""";

    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);

    /// <summary>
    /// Two writes of one batch that reach a node through one computed value are both its reasons, each with its line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "box" whose color is computed from two signals.
    ///
    /// Steps:
    /// - Record; set both signals in one batch; draw; stop.
    ///
    /// Expected:
    /// - Two reasons, with this file, the lines of the two calls, and this test's name; each one write, one node, one frame, and one
    ///   change of the paint, with "box" as the example.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoWritesOfABatch_ThroughAComputed_AreBothReasons()
    {
        var first = Signal.Create(0);
        var second = Signal.Create(0);
        IReadOnlySignal<Paint> color = Computed.Create<Paint>(() => first.Get() + second.Get() == 0 ? Red : Blue);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(color).TestId("box"));
        using var tools = new Tools(app);
        await using PipeClient client = await StartedAsync(tools);

        int line = 0;
        ReactiveRuntime.Batch([MethodImpl(MethodImplOptions.NoOptimization)] () =>
        {
            first.Set(1);
            second.Set(Line(out line));
        });
        _ = app.PumpAndSettle();
        JsonElement[] reasons = await ReasonsAsync(client);

        Assert.Equal([line - 1, line], reasons.Select(reason => reason.GetProperty("line").GetInt32()).Order());
        Assert.All(reasons, reason =>
        {
            Assert.EndsWith("DevToolsInvalidationsTests.cs", reason.GetProperty("file").GetString(), StringComparison.Ordinal);
            Assert.EndsWith(
                "DevToolsInvalidationsTests." + nameof(TwoWritesOfABatch_ThroughAComputed_AreBothReasons),
                reason.GetProperty("method").GetString(),
                StringComparison.Ordinal
            );
            Assert.Equal((1, 1, 1), CountsOf(reason));
            Assert.Equal("""{"paint":1}""", reason.GetProperty("changes").GetRawText());
            Assert.Equal("box", Assert.Single(reason.GetProperty("examples").EnumerateArray()).GetProperty("testId").GetString());
        });
    }

    /// <summary>
    /// A line that wrote once and had many nodes drawn again is one reason, with their number and three of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 boxes with the color of one signal.
    ///
    /// Steps:
    /// - Record; set the signal in a loop of two; stop.
    ///
    /// Expected:
    /// - One reason: two writes, 200 nodes, 400 changes of the paint, three examples.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyNodes_AreOneReason()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column([.. Enumerable.Range(0, 200).Select(_ => Box().Width(4).Height(2).Background(color))])
        );
        using var tools = new Tools(app);
        await using PipeClient client = await StartedAsync(tools);

        foreach (Color next in (Color[])[Blue, Red])
        {
            color.Set(next);
        }

        JsonElement reason = Assert.Single(await ReasonsAsync(client));

        _ = app.PumpAndSettle();
        Assert.Equal((2, 200, 1), CountsOf(reason));
        Assert.Equal("""{"paint":400}""", reason.GetProperty("changes").GetRawText());
        Assert.Equal(3, reason.GetProperty("examples").GetArrayLength());
    }

    /// <summary>
    /// What XylemUI changes by itself has a source instead of a line: a transition that moves on, and a scroll of the user's wheel.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose color takes 100 ms to change, above a container that scrolls.
    ///
    /// Steps:
    /// - Set the color and draw one frame; record; run the frames of the transition; turn the wheel over the container; stop.
    ///
    /// Expected:
    /// - The sources "animation", once in each frame it drew, and "scroll"; no line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnimationAndScroll_AreSources()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Width(40).Height(20).Background(color).Transition(NodeProperties.Background, TimeSpan.FromMilliseconds(100)),
                Box(Column(Box().Width(40).Height(500))).Width(40).Height(50).Overflow(Overflow.Visible, Overflow.Scroll)
            )
        );
        using var tools = new Tools(app, frames: new ManualClock());
        color.Set(Blue);
        app.Pump(TimeSpan.FromMilliseconds(16));
        await using PipeClient client = await StartedAsync(tools);

        _ = app.PumpAndSettle();
        app.Core.Input.Handle(
            new PointerInput(
                PointerInputKind.Wheel,
                20,
                40,
                PointerButton.None,
                PointerButtons.None,
                KeyModifiers.None,
                0,
                app.Time.Elapsed,
                PointerType.Mouse,
                new Vector2(0, 40)
            )
        );
        _ = app.PumpAndSettle();
        JsonElement[] reasons = await ReasonsAsync(client);

        Assert.All(reasons, reason => Assert.False(reason.TryGetProperty("line", out _), reason.GetRawText()));
        string?[] sources = [.. reasons.Select(reason => reason.GetProperty("source").GetString())];
        Assert.True(sources.Contains("animation") && sources.Contains("scroll"), string.Join(", ", reasons.Select(reason => reason.GetRawText())));
        JsonElement moved = reasons.Single(reason => reason.GetProperty("source").GetString() == "animation");
        Assert.Equal(moved.GetProperty("writes").GetInt32(), moved.GetProperty("frames").GetInt32());
    }

    /// <summary>
    /// A redraw of the whole window, which marks no node by itself, has its reason: a change of the OS's fonts, the GPU device made
    /// again, and a popup that closed, whose reason is the line that closed it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a popup that is open. Its color follows the number of changes of the fonts, as the font picker's list does.
    ///
    /// Steps:
    /// - Record. Raise a change of the fonts; lose the device, and make it again; close the popup, each with its frame. Stop.
    ///
    /// Expected:
    /// - The sources "fonts" and "device", and the line that closed the popup; each has a change of the window in one frame. The box's
    ///   new color has the reason "fonts" too.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RedrawOfTheWindow_HasItsReason()
    {
        var open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            IReadOnlySignal<int> changes = UiWindow.Current!.Tree.Text!.FontChanges.Changes;
            Computed<Paint> color = Computed.Create<Paint>(() => changes.Get() == 0 ? Red : Blue);
            return Box().Width(40).Height(20).Background(color).Popup(open, () => Box().Width(20).Height(10));
        });
        using var tools = new Tools(app);
        _ = app.PumpAndSettle();
        await using PipeClient client = await StartedAsync(tools);

        // From the queue and with no code of this file on the stack, as the OS's notices come.
        Task.Yield().GetAwaiter().OnCompleted(app.Fonts.RaiseFontsChanged);
        _ = app.PumpAndSettle();
        app.Core.Frames.TargetLost();
        Task.Yield().GetAwaiter().OnCompleted(app.Core.Frames.TargetRecreated);
        _ = app.PumpAndSettle();
        int line = Close();
        _ = app.PumpAndSettle();
        JsonElement[] reasons = await ReasonsAsync(client);

        string all = string.Join(", ", reasons.Select(reason => reason.GetRawText()));
        Assert.True(ChangesOf(reasons, "fonts", "window") == 1, all);
        Assert.True(ChangesOf(reasons, "device", "window") == 1, all);
        Assert.True(ChangesOf(reasons, "fonts", "paint") == 1, all);
        JsonElement closed = reasons.Single(reason => reason.TryGetProperty("line", out JsonElement at) && at.GetInt32() == line);
        Assert.Equal(1, closed.GetProperty("changes").GetProperty("window").GetInt32());

        [MethodImpl(MethodImplOptions.NoOptimization)]
        int Close()
        {
            open.Set(Line(out int line) == 0);
            return line;
        }
    }

    /// <summary>
    /// A write of a list is the reason of what its rows change, which happens before its readers are told.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column "list" with a row for each item of a list signal.
    ///
    /// Steps:
    /// - Record; insert an item; stop.
    ///
    /// Expected:
    /// - The line of the insertion, with a change of the children of "list".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListWrite_IsTheReasonOfItsRows()
    {
        ListSignal<string, string> items = Signal.CreateList<string, string>(["a", "b"], static item => item);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column().TestId("list").For(items, static _ => Box().Width(4).Height(2)));
        using var tools = new Tools(app);
        await using PipeClient client = await StartedAsync(tools);

        int line = Insert();
        JsonElement reason = Assert.Single(await ReasonsAsync(client));

        _ = app.PumpAndSettle();
        Assert.Equal(line, reason.GetProperty("line").GetInt32());
        Assert.True(reason.GetProperty("changes").TryGetProperty("children", out _), reason.GetRawText());
        Assert.Contains(
            "list",
            reason.GetProperty("examples").EnumerateArray().Select(node => node.TryGetProperty("testId", out JsonElement id) ? id.GetString() : null)
        );

        [MethodImpl(MethodImplOptions.NoOptimization)]
        int Insert()
        {
            items.Splice(Line(out int line), 0, ["c"]);
            return line;
        }
    }

    /// <summary>
    /// The last 4,096 changes are kept, and the others are counted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose color is a signal.
    ///
    /// Steps:
    /// - Record; set the signal 4,100 times on one line, then once on another; stop.
    ///
    /// Expected:
    /// - Five dropped; 4,095 writes of the first line and one of the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MoreThanAreKept_DropTheOldest()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(color));
        using var tools = new Tools(app);
        await using PipeClient client = await StartedAsync(tools);

        Write();
        JsonElement result = (await client.AskAsync(Stop)).GetProperty("result");

        _ = app.PumpAndSettle();
        Assert.Equal(5, result.GetProperty("dropped").GetInt64());
        Assert.Equal([1, 4095], result.GetProperty("reasons").EnumerateArray().Select(reason => reason.GetProperty("writes").GetInt32()).Order());

        [MethodImpl(MethodImplOptions.NoOptimization)]
        void Write()
        {
            for (int i = 0; i < 4100; i++)
            {
                color.Set(i % 2 == 0 ? Blue : Red);
            }

            color.Set(Blue);
        }
    }

    /// <summary>
    /// Nothing takes a stack while no program records, before a recording and after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose color is a signal, in an app with the tools.
    ///
    /// Steps:
    /// - Set the signal; record and stop; set it again.
    ///
    /// Expected:
    /// - The number of stacks taken does not change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NotRecording_TakesNoStack()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(color));
        using var tools = new Tools(app);
        int stacks = ChangeLog.StacksTaken;

        color.Set(Blue);
        await using PipeClient client = await StartedAsync(tools);
        Assert.Empty(await ReasonsAsync(client));
        color.Set(Red);
        _ = app.PumpAndSettle();

        Assert.Equal(stacks, ChangeLog.StacksTaken);
    }

    /// <summary>
    /// A recording belongs to the connection that started it: another one can neither start a second nor stop it, and it ends when the
    /// program leaves without stopping it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with the tools, and two programs.
    ///
    /// Steps:
    /// - The first records; the second starts and stops; the first leaves; the second starts.
    ///
    /// Expected:
    /// - Two errors "failed"; after the first left, nothing records; the second records.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Recording_EndsWithItsConnection()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20));
        using var tools = new Tools(app);
        PipeClient first = await StartedAsync(tools);
        await using PipeClient second = await PipeClient.ConnectAsync(tools.Name);
        _ = await second.ReadAsync();

        Assert.Equal("failed", await second.ErrorOfAsync(Start));
        Assert.Equal("failed", await second.ErrorOfAsync(Stop));
        Assert.NotNull(ChangeLog.Current);
        await first.DisposeAsync();
        while (ChangeLog.Current is not null)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.True((await second.AskAsync(Start)).TryGetProperty("result", out _));
    }

    /// <summary>
    /// A recording that nobody stops ends by itself after five minutes and keeps what it has until it is asked for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose color is a signal; the server's clock is one whose five minutes pass when the test says so.
    ///
    /// Steps:
    /// - Record; set the signal; let the five minutes pass; set the signal on another line; stop.
    ///
    /// Expected:
    /// - The reply says that the limit was reached, and has the first line alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Recording_EndsAtTheLimit()
    {
        var clock = new LimitClock();
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(color));
        using var tools = new Tools(app, time: clock);
        await using PipeClient client = await StartedAsync(tools);

        color.Set(Blue);
        await clock.PassAsync();
        while (ChangeLog.Current is not null)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        color.Set(Red);
        JsonElement result = (await client.AskAsync(Stop)).GetProperty("result");

        _ = app.PumpAndSettle();
        Assert.True(result.GetProperty("reachedLimit").GetBoolean());
        Assert.Equal(1, Assert.Single(result.GetProperty("reasons").EnumerateArray()).GetProperty("writes").GetInt32());
    }

    /// <summary>
    /// The terminal's command records for its seconds and writes the lines of the code from its folder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with a box "box" whose color is a signal; the terminal's folder is that of this file.
    ///
    /// Steps:
    /// - Run invalidations --for 1, and set the signal while it records.
    ///
    /// Expected:
    /// - The exit code 0, and one reason: this file's name, the line, the method, the counts, and "box" under it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Terminal_RecordsForItsSeconds()
    {
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(color).TestId("box"));
        using var tools = new Tools(app);
        await using var output = new StringWriter();
        await using var errors = new StringWriter();
        string folder = Path.GetDirectoryName(ThisFile())!;
        var cli = new Cli(FakeApp.Finder(tools.Name), output, errors, TimeProvider.System, folder, null);

        Task<int> run = cli.RunAsync(["invalidations", "--for", "1"], TestContext.Current.CancellationToken);
        while (ChangeLog.Current is null && !run.IsCompleted)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        int line = Change();
        string id = NodeWriter.IdOf(TreeSearch.FindAll(app.Core.Tree, app.Core.RootNode, "box")[0].Node);

        Assert.Equal((ExitCode.Success, string.Empty), (await run, errors.ToString()));
        _ = app.PumpAndSettle();
        Assert.Equal(
            [
                $"DevToolsInvalidationsTests.cs:{line} XylemUI.DevToolsTests.DevToolsInvalidationsTests.{nameof(Terminal_RecordsForItsSeconds)}: 1 write, 1 node in 1 frame (paint 1)",
                "  " + id + " #box",
            ],
            output.ToString().TrimEnd().ReplaceLineEndings("\n").Split('\n')
        );

        static Paint Next(out int line, [CallerLineNumber] int here = 0)
        {
            line = here;
            return Blue;
        }

        [MethodImpl(MethodImplOptions.NoOptimization)]
        int Change()
        {
            color.Set(Next(out int line));
            return line;
        }
    }

    // The line of the call, in the middle of a statement whose line is wanted.
    private static int Line(out int line, [CallerLineNumber] int here = 0)
    {
        line = here;
        return 1;
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private static async Task<PipeClient> StartedAsync(Tools tools)
    {
        PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        JsonElement started = (await client.AskAsync(Start)).GetProperty("result");
        Assert.Equal((1, 300), (started.GetProperty("window").GetInt32(), started.GetProperty("limit").GetInt32()));
        return client;
    }

    private static async Task<JsonElement[]> ReasonsAsync(PipeClient client) =>
        [.. (await client.AskAsync(Stop)).GetProperty("result").GetProperty("reasons").EnumerateArray()];

    // How often a source had the whole window drawn again.
    private static int ChangesOf(JsonElement[] reasons, string source, string change) =>
        reasons
            .Where(reason => reason.TryGetProperty("source", out JsonElement name) && name.GetString() == source)
            .Sum(reason => reason.GetProperty("changes").TryGetProperty(change, out JsonElement count) ? count.GetInt32() : 0);

    private static (int Writes, int Nodes, int Frames) CountsOf(JsonElement reason) =>
        (reason.GetProperty("writes").GetInt32(), reason.GetProperty("nodes").GetInt32(), reason.GetProperty("frames").GetInt32());

    // The system's clock, but for the timer of a recording's limit.
    private sealed class LimitClock : TimeProvider
    {
        private readonly TaskCompletionSource<Action> _limit = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task PassAsync() => (await _limit.Task)();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime != DevToolsServer.RecordingLimit)
            {
                return base.CreateTimer(callback, state, dueTime, period);
            }

            _limit.SetResult(() => callback(state));
            return base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, period);
        }
    }
}
