using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Theme.Fluent;

namespace XylemUI.DevToolsScreenTests;

// The record of why the parts are drawn again, in the tab "Redraws" of the tools' window (design §12.6, "描き直した理由"). The app's writes
// are the lines of RedrawScene.cs.
public sealed class ToolRedrawsTests
{
    /// <summary>
    /// A recording lists each line that wrote, the one with the most parts first, with its numbers and its parts, and says what it found.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four boxes of one color and a count; the tools' window open, on the tab "Redraws".
    ///
    /// Steps:
    /// - Press "Record redraws"; change the color and the count; draw; press "Stop".
    ///
    /// Expected:
    /// - The line of the color first: RedrawScene.cs, its method, "1 write, 4 parts, 1 frame: paint 4", and the first three boxes. Then the line of
    ///   the count. The window and the changes above them; the numbers said to a screen reader; the button "Record redraws" again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Recording_ListsTheLinesThatWrote_TheOneWithMostPartsFirst()
    {
        var scene = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene);

        Press(app, "Record redraws");
        Assert.NotNull(app.Screen.Recording);
        Assert.Same(app.Screen.Recording!.Log, ChangeLog.Current);
        scene.Paint();
        scene.Count();
        _ = app.App.PumpAndSettle();
        Press(app, "Stop");

        Assert.Null(ChangeLog.Current);
        Assert.Equal(2, app.Screen.Redraws.Count);
        ToolRedraw color = app.Screen.Redraws[0];
        Assert.EndsWith("RedrawScene.cs", color.Place!.File, StringComparison.Ordinal);
        Assert.EndsWith("RedrawScene.Paint", color.Title, StringComparison.Ordinal);
        Assert.Equal("1 write, 4 parts, 1 frame: paint 4", color.Counts);
        Assert.Equal(["Box #b1", "Box #b2", "Box #b3"], color.Examples.Select(static example => example.Label));
        Assert.EndsWith("RedrawScene.Count", app.Screen.Redraws[1].Title, StringComparison.Ordinal);
        Assert.Matches("^Window \".*\": [0-9.]+ s, [0-9]+ changes$", Text(app, "recorded"));
        Assert.Matches("^Recorded 2 lines of code, [0-9]+ changes$", app.Window.Announcements[^1].Message);
        _ = app.Window.FindByRole(SemanticsRole.Button, "Record redraws").Single();
    }

    /// <summary>
    /// While it records, the tab tells the seconds and the changes, and the recording ends by itself after five minutes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of four boxes; the tools' window open, on the tab "Redraws".
    ///
    /// Steps:
    /// - Record; change the color; let three seconds pass; then five minutes.
    ///
    /// Expected:
    /// - "Recording… 3 s, 4 changes" and the button "Stop", with no list; then the list, "Stopped after 5 minutes", and no recording.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Recording_TellsSecondsAndChanges_AndEndsAtTheLimit()
    {
        var scene = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene);

        Press(app, "Record redraws");
        scene.Paint();
        _ = app.App.PumpAndSettle();
        app.Clock.Advance(3000);
        _ = app.App.PumpAndSettle();
        Assert.Equal("Recording… 3 s, 4 changes", Text(app, "recorded"));
        _ = app.Window.FindByRole(SemanticsRole.Button, "Stop").Single();
        Assert.Empty(app.Screen.Redraws);

        app.Clock.Advance(DevToolsServer.RecordingLimit.TotalMilliseconds);
        _ = app.App.PumpAndSettle();
        Assert.Null(app.Screen.Recording);
        Assert.Null(ChangeLog.Current);
        Assert.Single(app.Screen.Redraws);
        Assert.Equal("Stopped after 5 minutes", Text(app, "record-note"));
    }

    /// <summary>
    /// The button does not start while the terminal or an agent records the app, and says so; once that ends, it starts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of four boxes, which a recording of the commands records; the tools' window open, on the tab "Redraws".
    ///
    /// Steps:
    /// - Press "Record redraws"; end the other recording; press it again.
    ///
    /// Expected:
    /// - No recording of the window's, and the text that says why; then its recording, without the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnotherRecording_KeepsTheButtonFromStarting()
    {
        await using ScreenApp app = await StartAsync(new RedrawScene());
        var other = new ChangeRecording(app.Host.Windows[0], TimeProvider.System);
        other.Start();

        Press(app, "Record redraws");
        Assert.Null(app.Screen.Recording);
        Assert.Same(other.Log, ChangeLog.Current);
        Assert.Equal(ToolScreen.RecordingBlocked, Text(app, "record-note"));

        other.Stop();
        Press(app, "Record redraws");
        Assert.NotNull(app.Screen.Recording);
        Assert.Empty(app.Window.FindAll("record-note"));
        Press(app, "Stop");
    }

    /// <summary>
    /// A recording keeps the window it started on when a part of another window is selected while it records.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows of four boxes each, the second "Other"; the tools' window open, on the tab "Redraws", a part of the first selected.
    ///
    /// Steps:
    /// - Press "Record redraws"; search "b2" until the box of the second window is selected; change the color of both; press "Stop".
    ///
    /// Expected:
    /// - The recording is of the first window: the first window above the list, and the color's line with its four boxes alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Recording_StaysOnItsWindow_WhenAPartOfAnotherIsSelected()
    {
        var scene = new RedrawScene();
        var second = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene);
        HeadlessWindow other = app.OpenWindow(second.Root, "Other");
        Settle(app);
        WindowCore first = app.Screen.Selected!.Window.Core;
        Assert.NotSame(other.Core, first);

        // The window that opened took the activation, and with it the keys.
        other.SetActive(false);
        app.Window.SetActive(true);
        Press(app, "Record redraws");
        app.Window.Focus(app.Window.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.Window.Keyboard.Type("b2");
        Settle(app);
        for (int press = 0; press < 3 && app.Screen.Selected!.Window.Core != other.Core; press++)
        {
            _ = app.Window.Keyboard.Press(Key.Enter);
            Settle(app);
        }

        Assert.Same(other.Core, app.Screen.Selected!.Window.Core);
        Assert.Same(first, app.Screen.Recording!.Window.Core);
        scene.Paint();
        second.Paint();
        _ = app.App.PumpAndSettle();
        Press(app, "Stop");

        Assert.StartsWith("Window \"XylemUI\": ", Text(app, "recorded"), StringComparison.Ordinal);
        Assert.Equal("1 write, 4 parts, 1 frame: paint 4", app.Screen.Redraws[0].Counts);
    }

    /// <summary>
    /// A press on a part selects it in the tree; one that is gone by then says that it is not shown now, and cannot be pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A recording of a change of the color of four boxes, which ended.
    ///
    /// Steps:
    /// - Press "Box #b2"; take the first box away, and press it.
    ///
    /// Expected:
    /// - "Box #b2" selected; then the first box is told as not shown now and is disabled, and the selection stays.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Example_SelectsItsPart_OrIsNotShownNow()
    {
        var scene = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene);
        Record(app, scene.Paint);

        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.Hyperlink, "Box #b2").Single());
        _ = app.App.PumpAndSettle();
        Assert.Equal("Box #b2", PartValues.LabelOf(app.Screen.Selected!));

        scene.HideFirst();
        _ = app.App.PumpAndSettle();
        Element first = app.Window.FindByRole(SemanticsRole.Hyperlink, "Box #b1").Single();
        app.Window.Pointer.Click(first);
        _ = app.App.PumpAndSettle();
        Assert.True(app.Screen.Redraws[0].Examples[0].IsGone.Peek());
        Element gone = app.Window.FindByRole(SemanticsRole.Hyperlink, "Box #b1 (not shown now)").Single();
        Assert.True(app.Window.AccessibilityOf(gone).IsDisabled);
        Assert.Equal("Box #b2", PartValues.LabelOf(app.Screen.Selected!));
    }

    /// <summary>
    /// A press on the line opens it in the editor, or puts it in the clipboard and says so in the tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A recording of a change of the color, which ended.
    ///
    /// Steps:
    /// - Press the line with an editor running; then with none.
    ///
    /// Expected:
    /// - The editor gets the file and the line; then the clipboard has them, and the tab says so.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Place_OpensInTheEditor_OrIsCopied()
    {
        var scene = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene);
        Record(app, scene.Paint);
        ChangePlace place = app.Screen.Redraws[0].Place!;
        string where = place.File + ":" + place.Line.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Element link = app.Window.FindByRole(SemanticsRole.Hyperlink, Path.GetFileName(where)).Single();

        app.Editors.Chosen = "Code.exe";
        app.Window.Pointer.Click(link);
        _ = app.App.PumpAndSettle();
        Assert.Equal(["-r", "-g", where], Assert.Single(app.Editors.Started).Arguments);

        app.Editors.Chosen = null;
        app.Window.Pointer.Click(link);
        _ = app.App.PumpAndSettle();
        Assert.Equal(where, app.App.Clipboard.Text);
        Assert.Equal("No editor is running. Copied " + where + ".", Text(app, "redraw-message"));
    }

    /// <summary>
    /// A recording in which nothing was drawn again says so; one that kept fewer changes than were made tells how many it dropped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of four boxes; the tools' window open, on the tab "Redraws".
    ///
    /// Steps:
    /// - Record and stop with no change; then record 1,100 changes of the color, each drawn, and stop.
    ///
    /// Expected:
    /// - "No part was drawn again" and no line; then "Dropped 304 older changes" over the line of the color, and no such text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Result_SaysWhenNothingChanged_AndWhatItDropped()
    {
        var scene = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene);
        Record(app, () => { });
        Assert.Empty(app.Screen.Redraws);
        _ = app.Window.Find("no-redraws");

        Record(app, () =>
        {
            for (int i = 0; i < 1100; i++)
            {
                scene.Paint();
                _ = app.App.PumpAndSettle();
            }
        });
        Assert.Equal("Dropped 304 older changes", Text(app, "record-note"));
        Assert.Single(app.Screen.Redraws);
        Assert.Empty(app.Window.FindAll("no-redraws"));
    }

    /// <summary>
    /// The tools' window that closes ends its recording and drops it, and the app's frames allocate nothing after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of four boxes; the tools' window open, on the tab "Redraws".
    ///
    /// Steps:
    /// - Record, then close the window; draw 300 frames that change the color.
    ///
    /// Expected:
    /// - No recording; none of the last 100 frames allocates.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Closing_DropsTheRecording_AndTheFramesAllocateNothing()
    {
        var scene = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene);
        Press(app, "Record redraws");
        scene.Paint();
        _ = app.App.PumpAndSettle();

        app.Toggle();
        Assert.Null(ChangeLog.Current);
        for (int frame = 0; frame < 300; frame++)
        {
            scene.Paint();
            _ = app.App.PumpAndSettle();
        }

        FrameLog log = app.App.Windows[0].Core.Frames.Log!;
        Assert.Equal(0, Enumerable.Range(log.Count - 100, 100).Sum(index => log[index].Allocated));
    }

    /// <summary>
    /// The tab with a result and while it records, in the OS's three appearances.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of four boxes and a count; the OS light, dark, or in high contrast.
    ///
    /// Steps:
    /// - Record a change of the color and two of the count, and stop; or record one change and let two seconds pass.
    ///
    /// Expected:
    /// - The golden picture.
    /// </remarks>
    /// <param name="name">The picture's name.</param>
    /// <param name="scheme">The OS's color scheme.</param>
    /// <param name="highContrast">Whether the OS is in high contrast.</param>
    /// <param name="stops">Whether the recording ends before the picture.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("tool-redraws-light", ColorScheme.Light, false, true)]
    [InlineData("tool-redraws-dark", ColorScheme.Dark, false, true)]
    [InlineData("tool-redraws-high-contrast", ColorScheme.Dark, true, true)]
    [InlineData("tool-redraws-recording", ColorScheme.Light, false, false)]
    public async Task Tab_LooksAsTheOSDoes(string name, ColorScheme scheme, bool highContrast, bool stops)
    {
        var options = new HeadlessOptions
        {
            RootWrapper = FluentRoot.Wrap,
            Renderer = () => new WarpRenderer(),
            SystemAppearance = new SystemAppearance(scheme, highContrast, null, highContrast ? ToolPicturesTests.Contrast : null),
        };
        var scene = new RedrawScene();
        await using ScreenApp app = await StartAsync(scene, options);
        Press(app, "Record redraws");
        scene.Paint();
        _ = app.App.PumpAndSettle();
        if (stops)
        {
            scene.Count();
            _ = app.App.PumpAndSettle();
            scene.Count();
            _ = app.App.PumpAndSettle();
            app.Clock.Advance(2000);
            Press(app, "Stop");
        }
        else
        {
            app.Clock.Advance(2000);
            _ = app.App.PumpAndSettle();
        }

        Color[] pixels = app.CaptureWithoutFrames(out int width, out int height);
        if (!stops)
        {
            Press(app, "Stop");
        }

        await Goldens.MatchAsync(name + ".png", pixels, width, height, GoldenTolerance.Default);
    }

    private static async Task<ScreenApp> StartAsync(RedrawScene scene, HeadlessOptions? options = null)
    {
        ScreenApp app = await ScreenApp.StartAsync(scene.Root, options: options ?? new HeadlessOptions { RootWrapper = FluentRoot.Wrap });
        app.Toggle();
        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.TabItem, "Redraws").Single());
        _ = app.App.PumpAndSettle();
        return app;
    }

    private static void Record(ScreenApp app, Action changes)
    {
        Press(app, "Record redraws");
        changes();
        _ = app.App.PumpAndSettle();
        Press(app, "Stop");
    }

    // Lets the tools read the app, which they do at most five times a second.
    private static void Settle(ScreenApp app)
    {
        app.App.Pump(TimeSpan.FromSeconds(1));
        _ = app.App.PumpAndSettle();
    }

    private static void Press(ScreenApp app, string button)
    {
        app.Window.Pointer.Click(app.Window.FindByRole(SemanticsRole.Button, button).Single());
        _ = app.App.PumpAndSettle();
    }

    private static string Text(ScreenApp app, string testId) => app.Window.Core.UiWindow.AccessibleTextOf(app.Window.Find(testId).Node);
}
