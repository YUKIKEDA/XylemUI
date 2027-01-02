using System.Text.Json;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The times of the frames, of the app's code between them, and of the nodes (design §12.6, "記録"), and the command frames that writes
// them. The frames are a headless app's, on a clock that only the tests move.
public sealed class DevToolsFramesTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);

    /// <summary>
    /// The code a click runs is written with the frame it led to, and makes that frame slow, although the frame itself is fast.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose draw takes 2 ms and whose click takes a time and changes its color; the screen refreshes every 1/60 s.
    ///
    /// Steps:
    /// - Click it with the tools; ask for the frames.
    ///
    /// Expected:
    /// - One frame of 2 ms, all of it in the display list, with the run of the click before it as "pointer"; slow for a click of 30 ms and
    ///   not for one of 10 ms, whose sum with the frame is under the interval.
    /// </remarks>
    /// <param name="handler">How long the click takes, in milliseconds.</param>
    /// <param name="slow">Whether the frame is slow.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(30, true)]
    [InlineData(10, false)]
    public async Task Frames_AfterAClick_HaveItsTime(double handler, bool slow)
    {
        var clock = new ManualClock();
        await using HeadlessApp app = await StartAsync(clock, color =>
        {
            clock.Advance(handler);
            color.Set(Blue);
        });
        using var tools = new Tools(app, frames: clock);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        _ = await Tools.AskAsync(app, client, """{"id":1,"command":"click","key":"box"}""");
        JsonElement result = (await client.AskAsync("""{"id":2,"command":"frames"}""")).GetProperty("result");

        JsonElement frame = Assert.Single(result.GetProperty("frames").EnumerateArray());
        Assert.Equal(2, frame.GetProperty("total").GetDouble());
        Assert.Equal(2, frame.GetProperty("displayList").GetDouble());
        Assert.Equal(0, frame.GetProperty("layout").GetDouble());
        JsonElement outside = frame.GetProperty("outside");
        Assert.Equal(("pointer", handler), (outside.GetProperty("kind").GetString(), outside.GetProperty("longest").GetDouble()));
        Assert.Equal(slow, frame.TryGetProperty("slow", out _));
        Assert.Equal(16.667, result.GetProperty("interval").GetDouble());
        Assert.Equal(slow ? 1 : 0, result.GetProperty("summary").GetProperty("slow").GetInt32());
    }

    /// <summary>
    /// Each window keeps its own frames, and a run of the app's code is written with the frames of the window it led to only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows of a box each, timed by one clock.
    ///
    /// Steps:
    /// - Work of 30 ms that changes the first window's color, and its frame; then change the second window's color, and its frame.
    ///
    /// Expected:
    /// - One frame in each window's record: the first with the 30 ms of "work" before it, the second with nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FramesOfTwoWindows_AreKeptApart()
    {
        var clock = new ManualClock();
        var first = Signal.Create<Paint>(Red);
        var second = Signal.Create<Paint>(Red);
        await using HeadlessApp one = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(first));
        await using HeadlessApp two = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(second));
        using var tools = new Tools(one, frames: clock);
        var other = new FrameLog(two.Core.Frames, UiWork.Current!);
        two.Core.Frames.Log = other;
        UiWork.Current!.Add(other);

        HeadlessSession.Dispatcher.PostCallback(
            _ =>
            {
                clock.Advance(30);
                first.Set(Blue);
            },
            null
        );
        _ = one.PumpAndSettle();
        second.Set(Blue);
        _ = two.PumpAndSettle();

        FrameLog log = one.Core.Frames.Log!;
        Assert.Equal((1, 1), (log.Count, other.Count));
        Assert.Equal((WorkKind.Work, 30f), (log[0].OutsideKind, log[0].OutsideLongest));
        Assert.Equal((WorkKind.None, 0f), (other[0].OutsideKind, other[0].OutsideLongest));
    }

    /// <summary>
    /// A long run that asks for no frame is in the list of the long runs, and does not make a later frame slow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box, on a screen that refreshes every 1/60 s.
    ///
    /// Steps:
    /// - Post work that takes 30 ms and changes nothing, and work of 10 ms; then change the color, and ask for the frames.
    ///
    /// Expected:
    /// - The one long run, of 30 ms, as "work"; the frame has nothing outside it and is not slow.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Work_ThatLeadsToNoFrame_IsListedAlone()
    {
        var clock = new ManualClock();
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(color));
        using var tools = new Tools(app, frames: clock);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        HeadlessSession.Dispatcher.PostCallback(_ => clock.Advance(30), null);
        HeadlessSession.Dispatcher.PostCallback(_ => clock.Advance(10), null);
        _ = app.PumpAndSettle();
        color.Set(Blue);
        _ = app.PumpAndSettle();
        JsonElement result = (await client.AskAsync("""{"id":1,"command":"frames"}""")).GetProperty("result");

        JsonElement work = Assert.Single(result.GetProperty("work").EnumerateArray());
        Assert.Equal(("work", 30d), (work.GetProperty("kind").GetString(), work.GetProperty("duration").GetDouble()));
        JsonElement frame = Assert.Single(result.GetProperty("frames").EnumerateArray());
        Assert.False(frame.TryGetProperty("outside", out _));
        Assert.False(frame.TryGetProperty("slow", out _));
    }

    /// <summary>
    /// The tools' own work on the UI thread is no run of the app's code.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with the tools' times.
    ///
    /// Steps:
    /// - Post work of 30 ms as the tools do; take a screenshot; ask for the frames.
    ///
    /// Expected:
    /// - No long run; the frame of the screenshot is counted as captured and is not in the summary.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Work_OfTheTools_IsNotTimed()
    {
        var clock = new ManualClock();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { Renderer = () => new FakeRenderer([]) });
        using var tools = new Tools(app, frames: clock);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        HeadlessSession.Dispatcher.PostCallback(_ => clock.Advance(30), null, fromTools: true);
        _ = await Tools.AskAsync(app, client, """{"id":1,"command":"screenshot"}""");
        JsonElement result = (await client.AskAsync("""{"id":2,"command":"frames","last":10}""")).GetProperty("result");

        Assert.Empty(result.GetProperty("work").EnumerateArray());
        JsonElement summary = result.GetProperty("summary");
        Assert.Equal((0, 1), (summary.GetProperty("frames").GetInt32(), summary.GetProperty("captured").GetInt32()));
        Assert.True(Assert.Single(result.GetProperty("frames").EnumerateArray()).GetProperty("captured").GetBoolean());
    }

    /// <summary>
    /// Requests that read the tree are no run of the app's code, however long they take.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clock that moves by 30 ms at each reading, so that any run is a long one.
    ///
    /// Steps:
    /// - Ask for the tree, find a node, and ask for the frames.
    ///
    /// Expected:
    /// - No long run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Requests_ThatReadTheTree_AreNotTimed()
    {
        var clock = new ManualClock();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().TestId("box"));
        using var tools = new Tools(app, frames: clock);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        clock.Step = 30;

        _ = await client.AskAsync("""{"id":1,"command":"tree"}""");
        _ = await client.AskAsync("""{"id":2,"command":"find","key":"box"}""");
        JsonElement result = (await client.AskAsync("""{"id":3,"command":"frames"}""")).GetProperty("result");

        Assert.Empty(result.GetProperty("work").EnumerateArray());
    }

    /// <summary>
    /// Short runs that add up to more than the refresh interval do not make a frame slow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box, on a screen that refreshes every 1/60 s.
    ///
    /// Steps:
    /// - Begin and end three runs of 8 ms, each with the frame asked for; draw it.
    ///
    /// Expected:
    /// - 24 ms outside the frame, 8 ms the longest; not slow.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShortRuns_ThatAddUp_AreNotSlow()
    {
        var clock = new ManualClock();
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).Background(color));
        using var tools = new Tools(app, frames: clock);

        color.Set(Blue);
        for (int i = 0; i < 3; i++)
        {
            Assert.True(UiWork.Begin(WorkKind.Key));
            clock.Advance(8);
            UiWork.End();
        }

        _ = app.PumpAndSettle();

        FrameRecord frame = app.Core.Frames.Log![0];
        Assert.Equal((24f, 8f), (frame.OutsideTotal, frame.OutsideLongest));
        Assert.False(frame.IsSlow);
    }

    /// <summary>
    /// A frame that runs inside a run of the app's code, and a wait for the OS, take their time out of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box whose draw takes 2 ms.
    ///
    /// Steps:
    /// - Begin a run as a window's message does; after 5 ms resize the window, which draws at once; after 3 ms wait 100 ms for the OS,
    ///   in which a drop of 20 ms comes; end the run after 1 ms.
    ///
    /// Expected:
    /// - The frame has the 5 ms before it as "window"; the only long run is the drop; an entry inside the run begins none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Run_WithAFrameAndAWait_HasNeitherTime()
    {
        var clock = new ManualClock();
        await using HeadlessApp app = await StartAsync(clock, _ => { });
        using var tools = new Tools(app, frames: clock);
        FrameLog log = app.Core.Frames.Log!;

        Assert.True(UiWork.Begin(WorkKind.Window));
        Assert.False(UiWork.Begin(WorkKind.Pointer));
        clock.Advance(5);
        app.Core.Resize(new Size(300, 200), 1);
        clock.Advance(3);
        WorkKind paused = UiWork.Pause();
        clock.Advance(80);
        Assert.True(UiWork.Begin(WorkKind.Drop));
        clock.Advance(20);
        UiWork.End();
        UiWork.Resume(paused);
        clock.Advance(1);
        UiWork.End();

        FrameRecord frame = log[log.Count - 1];
        Assert.Equal((5f, WorkKind.Window, 2f), (frame.OutsideLongest, frame.OutsideKind, frame.Total));
        WorkRecord run = Assert.Single(UiWork.Current!.LongRuns);
        Assert.Equal((WorkKind.Drop, 20f), (run.Kind, run.Duration));
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A frame that the renderer could not hold took the GPU's time too: the frames after it keep their own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box on a renderer whose draws take 3 ms, and 1 ms when it drops them; the nodes and the GPU are measured.
    ///
    /// Steps:
    /// - Draw a frame that is dropped, then one that is not.
    ///
    /// Expected:
    /// - The first is not marked as drawn and has 1 ms; the second is, and has 3 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Gpu_AfterADroppedFrame_IsEachFramesOwn()
    {
        var clock = new ManualClock();
        var renderer = new FakeRenderer([]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { Renderer = () => renderer });
        using var tools = new Tools(app, frames: clock);
        FrameLog log = app.Core.Frames.Log!;
        log.StartDetails();

        renderer.SetDrops(true);
        app.Core.Resize(new Size(300, 200), 1);
        renderer.SetDrops(false);
        app.Core.Resize(new Size(310, 200), 1);

        FrameRecord dropped = log[log.Count - 2];
        FrameRecord drawn = log[log.Count - 1];
        _ = log.StopDetails();
        Assert.Equal((false, 1f), (dropped.Marks.HasFlag(FrameMarks.Drawn), dropped.Gpu));
        Assert.Equal((true, 3f), (drawn.Marks.HasFlag(FrameMarks.Drawn), drawn.Gpu));
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The same frame is slow on a screen that refreshes 144 times a second, and not on one of 60; without an interval nothing is slow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A frame of 10 ms.
    ///
    /// Steps:
    /// - Ask whether it is slow at an interval.
    ///
    /// Expected:
    /// - Slow at 6.9 ms; not at 16.7 ms, and not at none.
    /// </remarks>
    /// <param name="interval">The interval, in milliseconds; 0 for none.</param>
    /// <param name="slow">Whether it is slow.</param>
    [Theory]
    [InlineData(6.9f, true)]
    [InlineData(16.7f, false)]
    [InlineData(0f, false)]
    public void IsSlow_DependsOnTheScreen(float interval, bool slow) =>
        Assert.Equal(slow, new FrameRecord { Total = 10, Interval = interval }.IsSlow);

    /// <summary>
    /// The last 600 frames are kept, and writing them allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box, with the tools' times.
    ///
    /// Steps:
    /// - Write more than 1,000 frames, each after a run of the app's code.
    ///
    /// Expected:
    /// - The 600 frames written last; no byte allocated on the UI thread.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Log_KeepsTheLast600_AndAllocatesNothing()
    {
        var clock = new ManualClock();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app, frames: clock);
        FrameLog log = app.Core.Frames.Log!;

        int written = PerformanceAssert.DoesNotAllocate(1000, _ =>
        {
            if (UiWork.Begin(WorkKind.Key))
            {
                clock.Advance(20);
                UiWork.End();
            }

            log.Begin();
            log.Mark(FrameStage.Layout);
            log.End(drawn: true, layouts: 1);
        });

        Assert.Equal(FrameLog.Kept, log.Count);
        Assert.Equal((written - FrameLog.Kept + 1, written), (log[0].Number, log[FrameLog.Kept - 1].Number));
    }

    /// <summary>
    /// The stages of a real frame add up to no more than the frame, whose layout and drawing are both in them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 200 boxes that a signal shows, on the system's clock.
    ///
    /// Steps:
    /// - Show them.
    ///
    /// Expected:
    /// - One layout pass or more; a time above 0 for the layout and for the display list; the sum of the stages at most the total.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stages_OfAFrame_AddUpToItAtMost()
    {
        var shown = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Show(shown, () => Column([.. Enumerable.Range(0, 200).Select(_ => Box().Width(10).Height(1).Background(Red))])))
        );
        using var tools = new Tools(app, frames: TimeProvider.System);
        FrameLog log = app.Core.Frames.Log!;

        shown.Set(true);
        _ = app.PumpAndSettle();

        FrameRecord frame = log[0];
        float sum = 0;
        for (int stage = 0; stage < StageTimes.Count; stage++)
        {
            sum += frame.Stages[stage];
        }

        Assert.True(frame.Layouts >= 1);
        Assert.True(frame.Stages[(int)FrameStage.Layout] > 0);
        Assert.True(frame.Stages[(int)FrameStage.DisplayList] > 0);
        Assert.InRange(sum, 0, frame.Total + 0.001f);
    }

    /// <summary>
    /// What the tools draw over the window is in a stage of its own: it makes no frame of the app longer or slow (design §12.6, "数えない物").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that takes 2 ms to draw, a screen of 60 Hz, and an overlay that takes 30 ms.
    ///
    /// Steps:
    /// - Draw the box again with the overlay set as the part's frame, and as the graph.
    ///
    /// Expected:
    /// - The frame has 30 ms of the tools, a total of 2 ms, and is not slow.
    /// </remarks>
    /// <param name="graph">Whether it is the graph.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ToolsStage_IsNotInTheTotal(bool graph)
    {
        var clock = new ManualClock();
        await using HeadlessApp app = await StartAsync(clock, static color => color.Set(Blue));
        using var tools = new Tools(app, frames: clock);
        WindowFrames frames = app.Core.Frames;
        var slow = new SlowOverlay(clock);
        if (graph)
        {
            frames.SetGraph(slow);
        }
        else
        {
            frames.SetOverlay(slow);
        }

        _ = app.PumpAndSettle();
        app.Pointer.Click(app.Find("box"));
        _ = app.PumpAndSettle();

        FrameRecord frame = frames.Log![frames.Log.Count - 1];
        Assert.Equal(FrameMarks.Drawn, frame.Marks);
        Assert.Equal((30f, 2f, false), (frame.Stages[(int)FrameStage.Tools], frame.Total, frame.IsSlow));
        Assert.True(frame.Interval > 0);
    }

    /// <summary>
    /// The default lists the five slowest frames, the longest first; "last" lists the newest, in their order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that takes 1, 2, … 7 ms to draw in seven frames.
    ///
    /// Steps:
    /// - Ask for the frames, and for the last three.
    ///
    /// Expected:
    /// - The frames of 7 to 3 ms; then those of 5, 6, and 7 ms. The median is 4 ms, and the maximum 7 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_ListTheSlowest_OrTheLast()
    {
        var clock = new ManualClock();
        double draw = 0;
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(40).Height(20).Background(color).Draw((_, _) => clock.Advance(draw))
        );
        using var tools = new Tools(app, frames: clock);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        for (int i = 1; i <= 7; i++)
        {
            draw = i;
            color.Set(Color.FromRgb((uint)i));
            _ = app.PumpAndSettle();
        }

        JsonElement slowest = (await client.AskAsync("""{"id":1,"command":"frames"}""")).GetProperty("result");
        JsonElement last = (await client.AskAsync("""{"id":2,"command":"frames","last":3}""")).GetProperty("result");

        Assert.Equal([7, 6, 5, 4, 3], TotalsOf(slowest));
        Assert.Equal([5, 6, 7], TotalsOf(last));
        JsonElement total = slowest.GetProperty("summary").GetProperty("total");
        Assert.Equal((4d, 7d), (total.GetProperty("p50").GetDouble(), total.GetProperty("max").GetDouble()));
    }

    /// <summary>
    /// With details, the nodes are measured for the time asked for, the time of a node without its children's, and nothing is measured
    /// after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "outer" whose draw takes 2 ms with a box "inner" whose draw takes 5 ms; the renderer gives each draw a GPU time of 3 ms.
    ///
    /// Steps:
    /// - Ask for the details of one second, one node; draw a frame in it; then ask for the frames.
    ///
    /// Expected:
    /// - "inner" alone, with 5 ms of its own; the frame marked detailed, with 3 ms of the GPU; the summary counts no frame and one
    ///   detailed; afterwards the tree measures no node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Details_MeasureTheNodes_ForTheTimeAskedFor()
    {
        var clock = new ManualClock();
        var color = Signal.Create<Paint>(Red);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(Box().Width(10).Height(10).Background(color).TestId("inner").Draw((_, _) => clock.Advance(5)))
                    .TestId("outer")
                    .Draw((_, _) => clock.Advance(2)),
            new HeadlessOptions { Renderer = () => new FakeRenderer([]) }
        );
        using var tools = new Tools(app, frames: clock);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        Task<JsonElement> asked = client.AskAsync("""{"id":1,"command":"frames","details":true,"seconds":1,"top":1}""");
        while (!app.Core.Frames.Log!.IsDetailed)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        color.Set(Blue);
        _ = app.PumpAndSettle();
        JsonElement result = (await asked).GetProperty("result");

        JsonElement node = Assert.Single(result.GetProperty("nodes").EnumerateArray());
        Assert.Equal(("inner", 5d), (node.GetProperty("testId").GetString(), node.GetProperty("self").GetDouble()));
        Assert.Equal(0.714, node.GetProperty("share").GetDouble());
        JsonElement frame = Assert.Single(result.GetProperty("frames").EnumerateArray());
        Assert.Equal((3d, true), (frame.GetProperty("gpu").GetDouble(), frame.GetProperty("detailed").GetBoolean()));
        JsonElement summary = result.GetProperty("summary");
        Assert.Equal((0, 1), (summary.GetProperty("frames").GetInt32(), summary.GetProperty("detailed").GetInt32()));
        Assert.Null(app.Core.Tree.NodeTimes);
        Assert.False(app.Core.Frames.Log!.IsDetailed);
    }

    /// <summary>
    /// Fields that do not go together, or are out of their range, are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with the tools' times.
    ///
    /// Steps:
    /// - Ask for frames with the fields.
    ///
    /// Expected:
    /// - The error bad_request.
    /// </remarks>
    /// <param name="fields">The fields.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("\"last\":0")]
    [InlineData("\"details\":true")]
    [InlineData("\"details\":true,\"seconds\":0")]
    [InlineData("\"details\":true,\"seconds\":61")]
    [InlineData("\"details\":true,\"seconds\":1,\"last\":3")]
    [InlineData("\"details\":true,\"seconds\":1,\"top\":0")]
    [InlineData("\"details\":1")]
    [InlineData("\"seconds\":5")]
    [InlineData("\"top\":5")]
    public async Task Frames_WithWrongFields_AreRefused(string fields)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app, frames: new ManualClock());
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        Assert.Equal("bad_request", await client.ErrorOfAsync("{\"id\":1,\"command\":\"frames\"," + fields + "}"));
    }

    private static double[] TotalsOf(JsonElement result) =>
        [.. result.GetProperty("frames").EnumerateArray().Select(frame => frame.GetProperty("total").GetDouble())];

    private sealed class SlowOverlay(ManualClock clock) : IWindowOverlay
    {
        public Handle<UiNode> Draw(WindowFrames frames, DisplayList list)
        {
            clock.Advance(30);
            return default;
        }
    }

    // A box "box" whose draw takes 2 ms.
    private static Task<HeadlessApp> StartAsync(ManualClock clock, Action<Signal<Paint>> click)
    {
        var color = Signal.Create<Paint>(Red);
        return HeadlessApp.StartAsync(() =>
            Box().Width(40).Height(20).TestId("box").Background(color).Draw((_, _) => clock.Advance(2)).OnClick(() => click(color))
        );
    }
}
