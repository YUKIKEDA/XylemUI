using System.Text.Json;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// The commands of the developer tools that press, type, and take a picture (design §12.6): on a headless app, next to the harness's own
// input, which they must equal. The trees hold no text; a click by a text, and the picture of a real renderer, are in
// XylemUI.Desktop.Tests.
public sealed class DevToolsInputTests
{
    /// <summary>
    /// The command click presses what the harness's Pointer.Click presses, by a node's number, by its test ID, and at a point, and the reply
    /// names the node that took the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row of two boxes of 40 by 20, "left" and "right", that count their clicks.
    ///
    /// Steps:
    /// - Click "left" by its test ID, "right" by its number, and the point (45, 5); then click both with the harness.
    ///
    /// Expected:
    /// - One click of "left" and two of "right" from the tools, each reply settled, the number of "right" as what was hit; one more of each
    ///   from the harness.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_PressesWhatTheHarnessPresses()
    {
        (int left, int right) = (0, 0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(Box().Width(40).Height(20).TestId("left").OnClick(() => left++), Box().Width(40).Height(20).TestId("right").OnClick(() => right++))
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        JsonElement found = await client.AskAsync("""{"id":1,"command":"find","key":"right"}""");
        string id = found.GetProperty("result").GetProperty("node").GetProperty("id").GetString()!;

        JsonElement first = await Tools.AskAsync(app, client, """{"id":2,"command":"click","key":"left"}""");
        JsonElement second = await Tools.AskAsync(app, client, "{\"id\":3,\"command\":\"click\",\"node\":\"" + id + "\"}");
        JsonElement third = await Tools.AskAsync(app, client, """{"id":4,"command":"click","x":45,"y":5}""");

        Assert.Equal((1, 2), (left, right));
        Assert.True(first.GetProperty("result").GetProperty("settled").GetBoolean());
        JsonElement result = second.GetProperty("result");
        Assert.Equal((60f, 10f), (result.GetProperty("x").GetSingle(), result.GetProperty("y").GetSingle()));
        Assert.Equal(id, result.GetProperty("hit").GetString());
        Assert.Equal(id, third.GetProperty("result").GetProperty("hit").GetString());

        app.Pointer.Click(app.Find("left"));
        app.Pointer.Click(app.Find("right"));
        Assert.Equal((2, 3), (left, right));
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A click that ends the app, as one on the Close button of its last window does, still gets its reply before the connection closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "close" whose click has the tools end right after the command, as the app's message loop ends.
    ///
    /// Steps:
    /// - Click "close"; read again.
    ///
    /// Expected:
    /// - The reply names the window and is settled; then the end of the connection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_ThatEndsTheApp_IsAnswered()
    {
        Tools? tools = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(40).Height(20).TestId("close").OnClick(() => HeadlessSession.Dispatcher.PostCallback(_ => tools!.Dispose(), null))
        );
        using var running = tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        // Off the UI thread, as the tool in its own process is: the end of the app holds that thread until the reply is read.
        JsonElement reply = await Task.Run(() => client.AskAsync("""{"id":1,"command":"click","key":"close"}"""));

        JsonElement result = reply.GetProperty("result");
        Assert.Equal(1, result.GetProperty("window").GetInt32());
        Assert.True(result.GetProperty("settled").GetBoolean());
        Assert.Null(await client.ReadLineAsync());
    }

    /// <summary>
    /// Each command acts on the window it names and says which it was; one that names none is for the first that is open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of two windows, each a box "target" that counts its clicks: 40 wide in the first, and 60 in the second.
    ///
    /// Steps:
    /// - Ask each command of window 2. Click with no window; close the first window; click with no window, and find in window 1.
    ///
    /// Expected:
    /// - Window 2 in each reply, the node 60 wide, and one click of the second. Then a click of the first; then
    ///   one more of the second, and an error for the window that closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Commands_ActOnTheWindowTheyName()
    {
        (int first, int second) = (0, 0);
        var options = new HeadlessOptions { Renderer = () => new FakeRenderer([]) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(40).Height(20).TestId("target").OnClick(() => first++), options);
        _ = app.OpenWindow(() => Box().Width(60).Height(20).TestId("target").OnClick(() => second++));
        _ = app.PumpAndSettle();
        using var tools = new Tools(app, frames: new ManualClock());
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        string[] commands =
        [
            "\"tree\"",
            "\"find\",\"key\":\"target\"",
            "\"find_all\",\"key\":\"target\"",
            "\"find_by_role\",\"role\":\"button\"",
            "\"click\",\"key\":\"target\"",
            "\"press\",\"stroke\":\"f5\"",
            "\"type\",\"text\":\"a\"",
            "\"screenshot\"",
            "\"frames\"",
        ];
        foreach (string command in commands)
        {
            JsonElement reply = await Tools.AskAsync(app, client, "{\"id\":1,\"window\":2,\"command\":" + command + "}");
            Assert.True(reply.TryGetProperty("result", out JsonElement result), command + ": " + reply);
            Assert.Equal(2, result.GetProperty("window").GetInt32());
        }

        Assert.Equal((0, 1), (first, second));
        Assert.Equal(60, await WidthAsync());
        _ = await Tools.AskAsync(app, client, """{"id":2,"command":"click","key":"target"}""");
        Assert.Equal((1, 1), (first, second));

        app.Windows[0].Handle!.Close();
        _ = app.PumpAndSettle();
        _ = await Tools.AskAsync(app, client, """{"id":3,"command":"click","key":"target"}""");
        Assert.Equal((1, 2), (first, second));
        Assert.Equal("not_found", await client.ErrorOfAsync("""{"id":4,"command":"find","window":1,"key":"target"}"""));

        async Task<float> WidthAsync()
        {
            JsonElement found = await client.AskAsync("""{"id":5,"command":"find","window":2,"key":"target"}""");
            return found.GetProperty("result").GetProperty("node").GetProperty("box").GetProperty("width").GetSingle();
        }
    }

    /// <summary>
    /// After a click, the next command sees what the click changed: its reply waits for the frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "add" and, while a signal is set, a box "added"; the click sets it.
    ///
    /// Steps:
    /// - Click "add"; find "added" at once.
    ///
    /// Expected:
    /// - The node, 30 wide: the layout of the frame after the click has run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_ThenFind_SeesTheNewTree()
    {
        var shown = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Width(40).Height(20).TestId("add").OnClick(() => shown.Set(true)),
                Show(shown, () => Box().Width(30).Height(10).TestId("added"))
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        _ = await Tools.AskAsync(app, client, """{"id":1,"command":"click","key":"add"}""");
        JsonElement found = await client.AskAsync("""{"id":2,"command":"find","key":"added"}""");

        Assert.Equal(30, found.GetProperty("result").GetProperty("node").GetProperty("box").GetProperty("width").GetSingle());
    }

    /// <summary>
    /// A click whose point another node takes presses nothing and says which node that is: a box over a button, and the backdrop of a modal
    /// popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "under" that counts its clicks, with a box "over" that takes the pointer over its center; a button "behind" with a modal
    ///   popup that covers the window while a signal is set.
    ///
    /// Steps:
    /// - Click "under"; open the popup and click "behind"; close it and click "behind".
    ///
    /// Expected:
    /// - The error covered with the number of "over", then covered, with no click; then one click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_BehindAnotherNode_IsCovered()
    {
        var modal = Signal.Create(false);
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    Column(
                            Box().Width(40).Height(20).TestId("under").OnClick(() => clicks++),
                            Box().Absolute(left: 10, top: 0).Width(20).Height(20).TestId("over").OnClick(() => { })
                        )
                        .Width(40)
                        .Height(20),
                    Box().Width(40).Height(20).TestId("behind").OnClick(() => clicks++)
                )
                .Popup(modal, () => Box().Width(20).Height(10), new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill })
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        JsonElement over = await client.AskAsync("""{"id":1,"command":"find","key":"over"}""");

        JsonElement error = (await client.AskAsync("""{"id":2,"command":"click","key":"under"}""")).GetProperty("error");
        Assert.Equal("covered", error.GetProperty("code").GetString());
        Assert.Equal(over.GetProperty("result").GetProperty("node").GetProperty("id").GetString(), error.GetProperty("node").GetString());

        modal.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal("covered", await client.ErrorOfAsync("""{"id":3,"command":"click","key":"behind"}"""));
        Assert.Equal(0, clicks);

        modal.Set(false);
        _ = app.PumpAndSettle();
        _ = await Tools.AskAsync(app, client, """{"id":4,"command":"click","key":"behind"}""");
        Assert.Equal(1, clicks);
    }

    /// <summary>
    /// A click on a node that takes no pointer presses the node around it that does, as a label in a button; a node cut off by a box that
    /// does not scroll, a hidden one, and one with no size are not pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button of 40 by 20 with a box "label" in it. A box of 40 by 20 that clips its children, in a button, with a button "cut" below
    ///   its edge. A button "hidden" that is hidden, and one "empty" of no size.
    ///
    /// Steps:
    /// - Click "label"; click "cut", "hidden", and "empty".
    ///
    /// Expected:
    /// - One click of the button; the error not_shown for each of the others, and no other click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_ReachesTheNodeOrNothing()
    {
        (int button, int others) = (0, 0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box(Box().Width(10).Height(10).TestId("label")).Width(40).Height(20).OnClick(() => button++),
                Box(
                        Column(
                                Box().Width(40).Height(40).FlexShrink(0),
                                Box().Width(40).Height(20).FlexShrink(0).TestId("cut").OnClick(() => others++)
                            )
                            .Width(40)
                            .Height(20)
                            .Overflow(Overflow.Clip, Overflow.Clip)
                    )
                    .Width(40)
                    .Height(60)
                    .OnClick(() => others++),
                Box().Width(40).Height(20).TestId("hidden").Visibility(Visibility.Hidden).OnClick(() => others++),
                Box().TestId("empty").Height(0).OnClick(() => others++)
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        _ = await Tools.AskAsync(app, client, """{"id":1,"command":"click","key":"label"}""");
        Assert.Equal(1, button);
        foreach (string key in (string[])["cut", "hidden", "empty"])
        {
            Assert.Equal("not_shown", await client.ErrorOfAsync("{\"id\":2,\"command\":\"click\",\"key\":\"" + key + "\"}"));
        }

        Assert.Equal((1, 0), (button, others));
    }

    /// <summary>
    /// The commands press and type give the focused node what the harness's Keyboard.Press and Keyboard.Type give, and say whether it was
    /// handled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a column, a focusable box that logs each key pressed with its modifiers, and each text, and stops both.
    ///
    /// Steps:
    /// - Type "x" with the tools; focus the box; press Ctrl+S and type "a😀" and a Tab with the tools, then with the harness.
    ///
    /// Expected:
    /// - The same log twice: S with Control, "a", "😀". The replies say handled; that of "x", with no focus, does not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressAndType_GiveWhatTheHarnessGives()
    {
        var log = new List<string>();
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                field = Box()
                    .Width(20)
                    .Height(20)
                    .Focusable()
                    .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                    {
                        log.Add(e.Key + " " + e.Modifiers);
                        e.StopPropagation();
                    })
                    .OnTextInput(EventPhase.Bubble, (in TextInputEvent e) =>
                    {
                        log.Add(e.Text);
                        e.StopPropagation();
                    })
            )
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        JsonElement before = await Tools.AskAsync(app, client, """{"id":3,"command":"type","text":"x"}""");
        Assert.True(app.Focus(field));
        _ = app.PumpAndSettle();

        JsonElement pressed = await Tools.AskAsync(app, client, """{"id":1,"command":"press","stroke":"Ctrl+S"}""");
        JsonElement typed = await Tools.AskAsync(app, client, """{"id":2,"command":"type","text":"a😀\t"}""");
        string[] byTools = [.. log];
        log.Clear();
        _ = app.Keyboard.Press(Key.S, KeyModifiers.Control);
        _ = app.Keyboard.Type("a😀\t");

        Assert.False(before.GetProperty("result").GetProperty("handled").GetBoolean());
        Assert.Equal(["S Control", "a", "😀"], byTools);
        Assert.Equal(byTools, log);
        Assert.True(pressed.GetProperty("result").GetProperty("handled").GetBoolean());
        Assert.True(typed.GetProperty("result").GetProperty("handled").GetBoolean());
    }

    /// <summary>
    /// The press and the release of a click are inputs of their own: an effect of the press has run when the release comes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose press sets a signal that an effect copies, and whose release reads the copy.
    ///
    /// Steps:
    /// - Click the box with the tools.
    ///
    /// Expected:
    /// - The release read the new value.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_RunsTheEffectsOfThePressBeforeTheRelease()
    {
        var pressed = Signal.Create(false);
        bool copy = false;
        bool atRelease = false;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Effect.Create(() => copy = pressed.Get());
            return Box()
                .Width(20)
                .Height(20)
                .TestId("a")
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => pressed.Set(true))
                .On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent _) => atRelease = copy);
        });
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        _ = await Tools.AskAsync(app, client, """{"id":1,"command":"click","key":"a"}""");

        Assert.True(atRelease);
    }

    /// <summary>
    /// A window that keeps asking for frames is waited for no longer than the limit, and the reply says that it did not come to rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose click asks for a frame that nothing runs; a clock that goes on by 1 second each time it is read.
    ///
    /// Steps:
    /// - Click it; do not run a frame until the reply came.
    ///
    /// Expected:
    /// - The reply says settled false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_InAWindowThatDoesNotRest_IsAnsweredAtTheLimit()
    {
        var shown = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Box().Width(40).Height(20).TestId("a").OnClick(() => shown.Set(true)), Show(shown, () => Box().Width(10).Height(10)))
        );
        using var tools = new Tools(app, time: new SteppingTime());
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        JsonElement reply = await client.AskAsync("""{"id":1,"command":"click","key":"a"}""");

        Assert.False(reply.GetProperty("result").GetProperty("settled").GetBoolean());
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The command screenshot draws the window again and gives its picture as a PNG file, read between the draw and the present, with the
    /// alpha taken out of the colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app on a renderer that notes its calls and reads back an opaque pixel and one of half alpha.
    ///
    /// Steps:
    /// - Ask for a screenshot; decode the PNG.
    ///
    /// Expected:
    /// - "draw", "read", "present"; 2 by 1; the first pixel as it was, and the second with its colors doubled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Screenshot_IsTheFrameDrawn()
    {
        var log = new List<string>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { Renderer = () => new FakeRenderer(log) });
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        log.Clear();

        JsonElement result = (await Tools.AskAsync(app, client, """{"id":1,"command":"screenshot"}""")).GetProperty("result");

        Assert.Equal(["draw", "read", "present"], log);
        Assert.Equal((2, 1), (result.GetProperty("width").GetInt32(), result.GetProperty("height").GetInt32()));
        Color[]? pixels = Png.Decode(result.GetProperty("png").GetBytesFromBase64(), out int width, out int height);
        Assert.Equal((2, 1), (width, height));
        Assert.NotNull(pixels);
        Assert.Equal<Color>([new Color(1, 2, 3, 255), new Color(128, 64, 0, 128)], pixels);
    }

    /// <summary>
    /// A frame that the renderer could not hold gives no picture: the program is told at once, and does not wait for a later frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app on a renderer that drops every frame and notes its calls.
    ///
    /// Steps:
    /// - Ask for a screenshot; hide the window and ask again.
    ///
    /// Expected:
    /// - The error not_shown each time; the frame was drawn, and neither read back nor presented.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Screenshot_OfADroppedFrame_IsNotShown()
    {
        var log = new List<string>();
        var options = new HeadlessOptions { Renderer = () => new FakeRenderer(log, drops: true) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box(), options);
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        log.Clear();

        Assert.Equal("not_shown", CodeOf(await Tools.AskAsync(app, client, """{"id":1,"command":"screenshot"}""")));
        Assert.Equal(["draw"], log);

        app.SetVisible(false);
        Assert.Equal("not_shown", await client.ErrorOfAsync("""{"id":2,"command":"screenshot"}"""));
        Assert.Equal(["draw", "draw"], log);
        app.SetVisible(true);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A screenshot of a window that does not show draws one frame and presents nothing; the window stays as it is, and what the frame
    /// took from the tree is drawn again and presented when the window shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app on a renderer that notes its calls and reads back two known pixels. The window is hidden, and then its tree changes.
    ///
    /// Steps:
    /// - Ask for a screenshot; pump. Show the window; pump.
    ///
    /// Expected:
    /// - The picture, with one draw and one read and no present, and the window still hidden. Shown, one draw and one present.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Screenshot_OfAHiddenWindow_IsDrawnAndNotPresented()
    {
        var log = new List<string>();
        Signal<Paint> color = Signal.Create(new Paint(Color.FromRgb(0xFF0000)));
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Box().Width(10).Height(10).Background(color),
            new HeadlessOptions { Renderer = () => new FakeRenderer(log) }
        );
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        app.SetVisible(false);
        color.Set(new Paint(Color.FromRgb(0x0000FF)));
        log.Clear();

        JsonElement reply = await Tools.AskAsync(app, client, """{"id":1,"command":"screenshot"}""");

        Assert.Equal(2, reply.GetProperty("result").GetProperty("width").GetInt32());
        _ = app.PumpAndSettle();
        Assert.Equal(["draw", "read"], log);
        Assert.False(app.Core.Frames.IsVisible);

        log.Clear();
        app.SetVisible(true);
        _ = app.PumpAndSettle();
        Assert.Equal(["draw", "present"], log);
    }

    /// <summary>
    /// A screenshot whose frame finds the GPU device lost, in its draw or as it is read back, waits for the device to be made again and
    /// gives the picture of the frame after it, of a hidden window too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app on a renderer that loses its device in the next draw, or in the next read.
    ///
    /// Steps:
    /// - Ask for a screenshot; when the device is lost, make it again.
    ///
    /// Expected:
    /// - No reply while the device is lost; then the picture, drawn once more and read from that draw.
    /// </remarks>
    /// <param name="call">The call that finds the loss.</param>
    /// <param name="visible">Whether the window shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("draw", true)]
    [InlineData("read", true)]
    [InlineData("draw", false)]
    [InlineData("read", false)]
    public async Task Screenshot_WhileTheDeviceIsLost_WaitsForTheNewOne(string call, bool visible)
    {
        var log = new List<string>();
        var renderer = new FakeRenderer(log);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { Renderer = () => renderer });
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();
        app.SetVisible(visible);
        log.Clear();
        renderer.LosesAt = call;

        Task<JsonElement> reply = client.AskAsync("""{"id":1,"command":"screenshot"}""");
        while (renderer.LosesAt is not null)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
            _ = app.PumpAndSettle();
        }

        Assert.False(reply.IsCompleted);
        Assert.Equal(call == "draw" ? ["draw"] : ["draw", "read"], log.Where(static made => made != "present"));
        log.Clear();
        renderer.MakeAgain();
        while (!reply.IsCompleted)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(2, (await reply).GetProperty("result").GetProperty("width").GetInt32());
        Assert.Equal(["draw", "read"], log.Where(static made => made != "present"));
        app.SetVisible(true);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A window that draws nothing has no picture, and a hidden one is not pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with no renderer.
    ///
    /// Steps:
    /// - Ask for a screenshot; hide the window; click a point.
    ///
    /// Expected:
    /// - The error not_shown each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AWindowThatDoesNotShow_IsNotShown()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        using var tools = new Tools(app);
        await using PipeClient client = await PipeClient.ConnectAsync(tools.Name);
        _ = await client.ReadAsync();

        Assert.Equal("not_shown", CodeOf(await Tools.AskAsync(app, client, """{"id":1,"command":"screenshot"}""")));

        app.SetVisible(false);
        Assert.Equal("not_shown", await client.ErrorOfAsync("""{"id":2,"command":"click","x":1,"y":1}"""));
        app.SetVisible(true);
    }

    /// <summary>
    /// The command press reads a key as a key binding is written, and with a plus between, and finds the key of a character of the US layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the text.
    ///
    /// Expected:
    /// - The key and its modifiers.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifiers.</param>
    [Theory]
    [InlineData("a", Key.A, KeyModifiers.None)]
    [InlineData("Ctrl+S", Key.S, KeyModifiers.Control)]
    [InlineData("ctrl-shift-p", Key.P, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData("Enter", Key.Enter, KeyModifiers.None)]
    [InlineData("Shift+F10", Key.F10, KeyModifiers.Shift)]
    [InlineData("Ctrl++", Key.OemPlus, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData("Ctrl+-", Key.OemMinus, KeyModifiers.Control)]
    [InlineData("?", Key.OemQuestion, KeyModifiers.Shift)]
    [InlineData("+", Key.OemPlus, KeyModifiers.Shift)]
    public void Stroke_IsReadAsAKey(string text, Key key, KeyModifiers modifiers)
    {
        Assert.True(DevToolsInput.TryParse(text, out Key read, out KeyModifiers held));
        Assert.Equal((key, modifiers), (read, held));
    }

    private static string? CodeOf(JsonElement reply) => reply.GetProperty("error").GetProperty("code").GetString();

    // A clock that goes on by 1 second each time it is read; its timers are the system's.
    private sealed class SteppingTime : TimeProvider
    {
        private long _seconds;

        public override long TimestampFrequency => 1;

        public override long GetTimestamp() => Interlocked.Increment(ref _seconds);
    }
}
