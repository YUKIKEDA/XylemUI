using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.DevToolsScreenTests;

// The graphs of the frames (design §12.6, "フレームのグラフの形"): in the tools' window, and over the app's window. The frames take the times
// that the tests give them.
public sealed class ToolGraphTests
{
    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly Color Green = Color.FromRgb(0x2E8B57);

    /// <summary>
    /// The graph has the frames that the command <c>frames</c> counts, with its numbers, and turns to the window of the part that is
    /// selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows; the first drew frames of 3, 20, and 5 ms, the second one of 7 ms.
    ///
    /// Steps:
    /// - Open the tools' window; draw a frame of the tools' own; select a part of the second window.
    ///
    /// Expected:
    /// - The three frames of the first, whose slow one is counted, and none that the tools asked for; then the one of the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_AreThoseTheCommandCounts_OfTheSelectedPartsWindow()
    {
        var first = new Scene();
        var second = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(first.Root);
        first.Clock = second.Clock = app.Clock;
        HeadlessWindow other = app.OpenWindow(second.Root, "Other");
        Settle(app);
        app.DrawToolsFirst();
        first.Draw(app, 3, 20, 5);
        second.Draw(app, 7);

        app.Toggle();
        app.App.Windows[0].Core.Frames.RedrawOverlay();
        Settle(app);
        Assert.Equal(Counted(app, 0), Times(app));
        Assert.Equal([3f, 20f, 5f], Times(app)[^3..]);
        Assert.Contains(FrameMarks.Drawn | FrameMarks.Tools, Log(app, 0).Select(static frame => frame.Marks));
        Assert.EndsWith($"{Times(app).Length} frames, 1 slow", Text(app, "frames"), StringComparison.Ordinal);

        Select(app, other, other.Find("box"));
        Assert.Equal(Counted(app, 1), Times(app));
        Assert.Equal(7f, Times(app)[^1]);
        Assert.StartsWith("Other: ", Text(app, "frames"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The bars are drawn again at most five times a second while the app draws, and not at all while it does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box; the tools' window open, and its first reading done.
    ///
    /// Steps:
    /// - Draw 60 frames in a second; then let a second pass with no change.
    ///
    /// Expected:
    /// - From four to six updates; then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Updates_AreAtMostFiveASecond()
    {
        var scene = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root);
        scene.Clock = app.Clock;
        app.Toggle();
        app.App.Pump(TimeSpan.FromSeconds(1));
        int before = app.Screen.Graph.Updates;

        for (int frame = 0; frame < 60; frame++)
        {
            scene.Change(1);
            app.App.Pump(TimeSpan.FromSeconds(1d / 60));
        }

        Assert.InRange(app.Screen.Graph.Updates - before, 4, 6);
        Settle(app);
        before = app.Screen.Graph.Updates;
        for (int frame = 0; frame < 60; frame++)
        {
            app.App.Pump(TimeSpan.FromSeconds(1d / 60));
        }

        Assert.Equal(before, app.Screen.Graph.Updates);
    }

    /// <summary>
    /// A press on a bar selects its frame and stops the graph while the recording goes on, and the end of the pause shows the frames of now.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Frames of 3, 20, and 5 ms; the tools' window open.
    ///
    /// Steps:
    /// - Press on the second last bar; draw a frame of 9 ms; turn "Pause" off.
    ///
    /// Expected:
    /// - The frame of 20 ms with its stages, and "Pause" on; the same bars after the new frame, which the record has; then the new frame as
    ///   the last bar, and nothing selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_SelectsAndPauses_UntilPauseIsOff()
    {
        var scene = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root);
        scene.Clock = app.Clock;
        app.DrawToolsFirst();
        scene.Draw(app, 3, 20, 5);
        app.Toggle();
        FrameGraph graph = app.Screen.Graph;
        FrameRecord slow = graph.Frames[^2];

        PressBar(app, 1);
        Assert.True(graph.IsPaused);
        Assert.Equal(slow.Number, graph.Selected);
        string details = Text(app, "frame");
        Assert.StartsWith($"Frame {slow.Number}: 20.0 ms, slow  layout 0.0", details, StringComparison.Ordinal);
        Assert.Contains("  displayList 20.0", details, StringComparison.Ordinal);
        Assert.Contains("\nBefore the frame: ", details, StringComparison.Ordinal);

        float[] shown = Times(app);
        scene.Draw(app, 9);
        app.App.Pump(TimeSpan.FromSeconds(1));
        Assert.Equal(shown, Times(app));
        Assert.Equal(9f, Log(app, 0)[^1].Total);

        app.Window.Pointer.Click(app.Window.Find("pause"));
        Settle(app);
        Assert.Equal((false, 0, string.Empty), (graph.IsPaused, graph.Selected, graph.Details));
        Assert.Equal(9f, Times(app)[^1]);
    }

    /// <summary>
    /// The arrows, Home, and End select a frame, which assistive technology reads as the value, and Esc selects none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Frames of 3, 20, and 5 ms; the tools' window open, the graph focused.
    ///
    /// Steps:
    /// - Press Left twice, Right, Home, End, and Esc.
    ///
    /// Expected:
    /// - The last frame, the one before it, the last, the first, and the last; then none, with the graph still paused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_SelectAFrame()
    {
        var scene = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root);
        scene.Clock = app.Clock;
        app.DrawToolsFirst();
        scene.Draw(app, 3, 20, 5);
        app.Toggle();
        FrameGraph graph = app.Screen.Graph;
        int first = graph.Frames[0].Number;
        int last = graph.Frames[^1].Number;
        app.Window.Focus(app.Window.Find("graph"));

        Assert.Equal(last, Press(Key.Left));
        Assert.Equal(last - 1, Press(Key.Left));
        AccessibilityNodeInfo node = app.Window.AccessibilityOf(app.Window.Find("graph"));
        Assert.Equal((SemanticsRole.Slider, "Frames", $"Frame {last - 1}, 20.0 ms, slow"), (node.Role, node.Name, node.Value));
        Assert.Equal(last, Press(Key.Right));
        Assert.Equal(first, Press(Key.Home));
        Assert.Equal(last, Press(Key.End));
        Assert.Equal(0, Press(Key.Escape));
        Assert.True(graph.IsPaused);

        int Press(Key key)
        {
            _ = app.Window.Keyboard.Press(key);
            Settle(app);
            return graph.Selected;
        }
    }

    /// <summary>
    /// The graph over the app is not there at first, comes and goes with its button, builds nothing of the app, asks for no frame, takes no
    /// pointer, and ends with the tools' window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box as large as its window, which counts its clicks; the tools' window open.
    ///
    /// Steps:
    /// - Press "Graph over app"; let a second pass; click where the graph is; press the button again; press it a third time, and close the
    ///   tools' window; open it again.
    ///
    /// Expected:
    /// - No graph, then one, in one frame marked as the tools' that built none of the app's lists; no frame in the second; the box is
    ///   clicked; no graph; and none after the close and the opening.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overlay_ComesAndGoes_AndAsksForNoFrame()
    {
        var scene = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root);
        scene.Clock = app.Clock;
        app.Toggle();
        WindowFrames frames = app.App.Windows[0].Core.Frames;
        Assert.Null(frames.Graph);

        int builds = frames.Builds;
        int written = frames.Log!.Written;
        ToggleOverlay(app);
        Assert.NotNull(frames.Graph);
        Assert.Equal((builds, written + 1), (frames.Builds, frames.Log.Written));
        Assert.Equal(FrameMarks.Drawn | FrameMarks.Tools, frames.Log[^1].Marks);

        for (int frame = 0; frame < 60; frame++)
        {
            app.App.Pump(TimeSpan.FromSeconds(1d / 60));
        }

        Assert.Equal(written + 1, frames.Log.Written);
        Rect box = app.App.Tree.WindowBoxOf(app.App.Windows[0].Core.RootNode);
        app.App.Pointer.Click((int)box.Width - 40, 30);
        Settle(app);
        Assert.Equal(1, scene.Clicks);

        ToggleOverlay(app);
        Assert.Null(frames.Graph);
        ToggleOverlay(app);
        app.Toggle();
        Assert.Null(frames.Graph);
        app.Toggle();
        Assert.Null(frames.Graph);
    }

    /// <summary>
    /// The graph over the app goes to the window of the part that is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows; the tools' window open with the graph over the first.
    ///
    /// Steps:
    /// - Select a part of the second; close the second.
    ///
    /// Expected:
    /// - The second has the graph, and the first has none; then no window has one, and the tools go on.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overlay_IsOnTheSelectedPartsWindow()
    {
        var first = new Scene();
        var second = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(first.Root);
        first.Clock = second.Clock = app.Clock;
        HeadlessWindow other = app.OpenWindow(second.Root, "Other");
        Settle(app);
        app.Toggle();
        ToggleOverlay(app);
        Assert.NotNull(app.App.Windows[0].Core.Frames.Graph);

        Select(app, other, other.Find("box"));
        Assert.Null(app.App.Windows[0].Core.Frames.Graph);
        Assert.NotNull(other.Core.Frames.Graph);

        other.Close();
        Settle(app);
        Assert.Null(app.App.Windows[0].Core.Frames.Graph);
        _ = Assert.Single(app.App.ToolWindows);
    }

    /// <summary>
    /// The graph in the tools' window in the OS's three appearances, with a slow frame selected; and the one over an app, whose picture for
    /// the tools has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 100 frames of 2 to 11 ms, each after 1 to 4 ms of the app's code. Among them one of 14 ms after 11, which only the two together
    ///   make slow, one of 2 ms after 26, and one of 50 after 8, over the top of the axis.
    ///
    /// Steps:
    /// - Open the tools' window, put the graph over the app, select the frame of 14 ms, and draw both windows.
    ///
    /// Expected:
    /// - The golden pictures: each bar has the frame below and the app's code above, in two colors, and the slow ones in two others.
    /// </remarks>
    /// <param name="name">The pictures' name.</param>
    /// <param name="scheme">The OS's color scheme.</param>
    /// <param name="highContrast">Whether the OS is in high contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("light", ColorScheme.Light, false)]
    [InlineData("dark", ColorScheme.Dark, false)]
    [InlineData("high-contrast", ColorScheme.Dark, true)]
    public async Task Graphs_LookAsTheOSDoes(string name, ColorScheme scheme, bool highContrast)
    {
        var scene = new Scene();
        var options = new HeadlessOptions
        {
            Width = 480,
            Height = 120,
            RootWrapper = FluentRoot.Wrap,
            Renderer = () => new WarpRenderer(),
            SystemAppearance = new SystemAppearance(scheme, highContrast, null, highContrast ? ToolPicturesTests.Contrast : null),
        };
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root, options: options);
        scene.Clock = app.Clock;
        app.Toggle();
        ToggleOverlay(app);
        app.Toggle();
        app.ForgetFrames();
        DrawUsual(60);
        scene.DrawAfter(app, 11, 14);
        scene.DrawAfter(app, 4, 3);
        scene.DrawAfter(app, 26, 2);
        scene.DrawAfter(app, 4, 3);
        scene.DrawAfter(app, 8, 50);
        DrawUsual(40);
        app.Toggle();
        ToggleOverlay(app);
        PressBar(app, 44);
        FrameRecord selected = app.Screen.Graph.Frames[^45];
        Assert.Equal((11f, 14f, true, app.Screen.Graph.Selected), (selected.OutsideLongest, selected.Total, selected.IsSlow, selected.Number));
        Assert.Contains("\nBefore the frame: pointer 11.0 ms", app.Screen.Graph.Details, StringComparison.Ordinal);

        Color[] pixels = app.Window.Capture(out int width, out int height);
        await Goldens.MatchAsync($"tool-graph-{name}.png", pixels, width, height, GoldenTolerance.Default);
        pixels = app.App.Windows[0].Capture(out width, out height);
        await Goldens.MatchAsync($"tool-graph-over-{name}.png", pixels, width, height, GoldenTolerance.Default);

        void DrawUsual(int count)
        {
            for (int i = 0; i < count; i++)
            {
                scene.DrawAfter(app, 1 + ((i * 3) % 4), 2 + ((i * 7) % 10));
            }
        }
    }

    /// <summary>
    /// The graph lies over an open popup, and a window narrower than the graph shows the newest frames.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide, with a green popup of 150 by 50 for its top left; 100 frames, the last of which is slow.
    ///
    /// Steps:
    /// - Put the graph over the app, open the popup, and draw the window.
    ///
    /// Expected:
    /// - The popup's green beside the graph, and the graph where both are: the golden picture.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overlay_OfANarrowWindow_IsOverItsPopup()
    {
        var scene = new Scene { HasPopup = true };
        var options = new HeadlessOptions
        {
            Width = 200,
            Height = 120,
            Renderer = () => new WarpRenderer(),
        };
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root, options: options);
        scene.Clock = app.Clock;
        app.Toggle();
        ToggleOverlay(app);
        app.Toggle();
        app.ForgetFrames();
        scene.Draw(app, [.. Enumerable.Range(0, 99).Select(static i => 2d + (i % 10)), 25]);
        app.Toggle();
        ToggleOverlay(app);

        // The press of the tools' button closed a popup that was open.
        scene.IsPopupOpen.Set(true);
        Settle(app);

        Color[] pixels = app.App.Windows[0].Capture(out int width, out int height);
        Assert.Equal(Green, pixels[(20 * width) + 4]);
        Assert.NotEqual(Green, pixels[(12 * width) + 100]);
        await Goldens.MatchAsync("tool-graph-over-popup.png", pixels, width, height, GoldenTolerance.Default);
    }

    /// <summary>
    /// The picture an AI or a script takes of the app's window has no graph, and the window still shows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A white window with the graph over it.
    ///
    /// Steps:
    /// - Take the picture the command <c>screenshot</c> takes; read what the window shows.
    ///
    /// Expected:
    /// - Every pixel of the picture is white; the window's pixel in the graph's ground is not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Screenshot_HasNoGraph()
    {
        var scene = new Scene();
        var options = new HeadlessOptions
        {
            Width = 480,
            Height = 120,
            Renderer = () => new WarpRenderer(),
        };
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root, options: options);
        scene.Clock = app.Clock;
        app.Toggle();
        ToggleOverlay(app);

        Color[]? taken = null;
        app.App.Windows[0].Core.Frames.CaptureNextFrame((pixels, _, _) => taken = pixels);
        _ = app.App.PumpAndSettle();
        Color[] shown = app.App.Windows[0].Capture(out int width, out _);

        Assert.All(taken!, static pixel => Assert.Equal(White, pixel));
        Assert.NotEqual(White, shown[(20 * width) + width - 20]);
    }

    /// <summary>
    /// The graph keeps the last 600 frames and the one over the app shows 120 of them, and the bars in view stay in view while new frames
    /// come, unless the newest one is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 650 frames; the tools' window open.
    ///
    /// Steps:
    /// - Draw 10 frames; scroll 400 back, and draw 10 more.
    ///
    /// Expected:
    /// - 600 frames, and the view at the end before and after the first 10; after the others, 40 further back, as 10 bars of 4 went out of
    ///   the other end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bars_StayInView_WhileFramesCome()
    {
        var scene = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root);
        scene.Clock = app.Clock;
        app.DrawToolsFirst();
        scene.Draw(app, [.. Enumerable.Repeat(1d, 650)]);
        app.Toggle();
        ScrollState scroll = app.Screen.Graph.Scroll;
        Assert.Equal((FrameLog.Kept, 600, 120), (app.Screen.Graph.Frames.Length, FrameLog.Kept, FrameOverlay.Shown));
        float end = ToolScreen.Untracked(scroll.MaxOffset).X;
        Assert.True(end > 400);
        Assert.Equal(end, ToolScreen.Untracked(scroll.Offset).X);

        Ten();
        Assert.Equal(end, ToolScreen.Untracked(scroll.Offset).X);

        scroll.ScrollTo(new System.Numerics.Vector2(end - 400, 0));
        Settle(app);
        Ten();
        Assert.Equal(end - 440, ToolScreen.Untracked(scroll.Offset).X);

        void Ten()
        {
            scene.Draw(app, [.. Enumerable.Repeat(1d, 10)]);
            Settle(app);
        }
    }

    /// <summary>
    /// The axis is twice the time between two refreshes, and 33.3 ms when that is not known; no frame is slow then.
    /// </summary>
    /// <remarks>
    /// Preconditions: none.
    ///
    /// Steps:
    /// - Read the axis of 60 Hz, of 120 Hz, and of no known interval; read whether a frame of 50 ms with no known interval is slow.
    ///
    /// Expected:
    /// - 33.3, 16.7, and 33.3 ms; it is not.
    /// </remarks>
    [Fact]
    public void Axis_IsTwiceTheInterval()
    {
        Assert.Equal(33.333f, FrameBars.AxisOf(1000f / 60), 0.01f);
        Assert.Equal(16.667f, FrameBars.AxisOf(1000f / 120), 0.01f);
        Assert.Equal(33.333f, FrameBars.AxisOf(0), 0.01f);
        Assert.False(new FrameRecord { Total = 50 }.IsSlow);
    }

    /// <summary>
    /// The app's frames allocate nothing with the tools there and their window closed, before it was ever open and after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box whose color changes; the tools enabled.
    ///
    /// Steps:
    /// - Draw 200 frames, and read what each of the next 100 allocated; open and close the tools' window with the graph over the app, and do
    ///   the same again.
    ///
    /// Expected:
    /// - 0 bytes each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_AllocateNothing_WhileTheWindowIsClosed()
    {
        var scene = new Scene();
        await using ScreenApp app = await ScreenApp.StartAsync(scene.Root);
        scene.Clock = app.Clock;
        Assert.Equal(0, Allocated());

        app.Toggle();
        ToggleOverlay(app);
        app.Toggle();
        Assert.Equal(0, Allocated());

        long Allocated()
        {
            scene.Draw(app, [.. Enumerable.Repeat(1d, 300)]);
            return Log(app, 0)[^100..].Sum(static frame => frame.Allocated);
        }
    }

    private static void Settle(ScreenApp app)
    {
        app.App.Pump(TimeSpan.FromSeconds(1));
        _ = app.App.PumpAndSettle();
    }

    private static void ToggleOverlay(ScreenApp app)
    {
        app.Window.Pointer.Click(app.Window.Find("overlay"));
        Settle(app);
    }

    // The bar that many bars before the newest one, which ends at the right end.
    private static void PressBar(ScreenApp app, int before)
    {
        Rect bars = app.Window.Tree.WindowBoxOf(app.Window.Find("bars").Node);
        app.Window.Pointer.Click((int)(bars.X + bars.Width - (4 * before) - 3), (int)(bars.Y + (bars.Height / 2)));
        Settle(app);
    }

    private static void Select(ScreenApp app, HeadlessWindow window, Element part)
    {
        int row = app.Screen.Parts.IndexOf(app.RowOf(window, part));
        Assert.True(row >= 0);
        app.Window.Focus(app.Window.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Window.Keyboard.Type("box");
        _ = app.Window.Keyboard.Press(Key.Enter);
        Settle(app);
        if (app.Screen.Selected!.Window.Core != window.Core)
        {
            _ = app.Window.Keyboard.Press(Key.Enter);
            Settle(app);
        }

        Assert.Same(window.Core, app.Screen.Selected!.Window.Core);
    }

    private static string Text(ScreenApp app, string testId) => app.Window.Core.UiWindow.AccessibleTextOf(app.Window.Find(testId).Node);

    private static FrameRecord[] Log(ScreenApp app, int window)
    {
        FrameLog log = app.App.Windows[window].Core.Frames.Log!;
        return [.. Enumerable.Range(0, log.Count).Select(index => log[index])];
    }

    private static float[] Counted(ScreenApp app, int window) =>
        [.. Log(app, window).Where(static frame => frame.Marks == FrameMarks.Drawn).Select(static frame => frame.Total)];

    private static float[] Times(ScreenApp app)
    {
        float[] times = new float[app.Screen.Graph.Frames.Length];
        for (int i = 0; i < times.Length; i++)
        {
            times[i] = app.Screen.Graph.Frames[i].Total;
        }

        return times;
    }

    // A box over the whole window whose draw takes the time it is given.
    private sealed class Scene
    {
        private readonly Signal<Paint> _color = Signal.Create<Paint>(White);
        private double _takes;
        private int _changes;

        public ScreenApp.ManualClock? Clock { get; set; }

        public bool HasPopup { get; init; }

        public Signal<bool> IsPopupOpen { get; } = Signal.Create(false);

        public int Clicks { get; private set; }

        public Element Root()
        {
            Element box = Box()
                .WidthFraction(1)
                .HeightFraction(1)
                .Background(_color)
                .Draw(
                    (_, _) =>
                    {
                        Clock?.Advance(_takes);
                        _takes = 0;
                    }
                )
                .OnClick(() =>
                {
                    Clicks++;
                    Change(2);
                })
                .TestId("box");
            return HasPopup
                ? Column(
                    box.Popup(
                        IsPopupOpen,
                        static () => Box().Width(150).Height(50).Background(Green),
                        new PopupOptions { Placement = new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.BottomRight) }
                    )
                )
                : box;
        }

        // The next frame takes this long.
        public void Change(double milliseconds)
        {
            _takes = milliseconds;
            _color.Set(Color.FromRgb(0xFFFFFF - (uint)(++_changes % 2)));
        }

        // A frame after a run of the app's code, which the OS's window begins and ends where its input comes in; a headless one does not.
        public void DrawAfter(ScreenApp app, double before, double milliseconds)
        {
            Assert.True(UiWork.Begin(WorkKind.Pointer));
            Clock!.Advance(before);
            Change(milliseconds);
            UiWork.End();
            _ = app.App.PumpAndSettle();
        }

        public void Draw(ScreenApp app, params double[] milliseconds)
        {
            foreach (double one in milliseconds)
            {
                Change(one);
                _ = app.App.PumpAndSettle();
            }
        }
    }
}
