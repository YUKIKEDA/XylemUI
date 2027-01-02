using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The toasts (row B6's third PR, design §13.1, "The status and notification group", "Toast") in a headless window of 800 × 600: the
// window's one queue, the time from the OS's setting or the request, the pauses (the pointer, the focus, the window's deactivation, a
// modal popup in front), the 800 ms left when the time goes on, the key, the ways a toast closes, the role and the live setting of
// each severity, and the six placements. Unless a test says otherwise, the panel is a 200 × 40 row of the title and a 20 × 20 close button,
// and the host is taken in the root function. Time moves with Pump, which fires the timers that fall due; nothing settles after the
// start, which would run the clock until the toasts' timers fire.
// The title and the message are text, which needs HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in
// XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class ToastTests
{
    // What Shown reads when no toast shows.
    private const string None = "(none)";

    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    // The motion of the tests whose toasts leave over time.
    private static readonly ShowMotion Fade = ShowMotion.Fade(TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// A window shows one toast at a time, in the order they were shown, whichever host showed them; the next shows once the one
    /// before has left (design §13.1, "Toast"; decided in the 11th round).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two hosts of the window.
    ///
    /// Steps:
    /// - Show "A" from the first host, then "B" from the second and "C" from the first, each for 1 second; settle and read the
    ///   statuses; pump 1 second and read; pump 1 second and read; pump 1 second and read.
    ///
    /// Expected:
    /// - "A" alone; then "B" alone; then "C" alone; then none. Each read finds one popup at most.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Queue_ShowsOneAtATime_InTheOrderShown_AcrossHosts()
    {
        ToastHost? second = null;
        await using Scene scene = await Scene.StartAsync(extra: () => second = Toasts.Use(new ToastHostOptions { Panel = Scene.Panel }));
        var seen = new List<string>();

        _ = scene.Host.Show(new ToastRequest("A") { Duration = Second });
        _ = second!.Show(new ToastRequest("B") { Duration = Second });
        _ = scene.Host.Show(new ToastRequest("C") { Duration = Second });
        scene.Settle();
        seen.Add(scene.Shown());
        for (int i = 0; i < 3; i++)
        {
            scene.App.Pump(Second);
            seen.Add(scene.Shown());
        }

        Assert.Equal(["A", "B", "C", None], seen);
    }

    /// <summary>
    /// A toast with no time of its own shows for the OS's time, read as it shows, so that a change of the setting holds from the
    /// next toast; one with a time of its own shows for that time (design §13.1, PR #1303's question 1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The OS's time is 5 seconds, the default of a host that cannot read it.
    ///
    /// Steps:
    /// - Show "A" with no time and "B" with no time; make the OS's time 7 seconds; pump 4,999 ms and read; pump 1 ms and read; pump
    ///   6,999 ms and read; pump 1 ms and read. Show "C" with 300 ms; pump 299 ms and read; pump 1 ms and read.
    ///
    /// Expected:
    /// - "A" at 4,999 ms, "B" at 5 seconds (it showed after the change), "B" at 6,999 ms after that, none at 7 seconds; "C" at 299
    ///   ms, none at 300 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Duration_IsTheOsTimeReadAsItShows_OrTheRequests()
    {
        await using Scene scene = await Scene.StartAsync();
        var seen = new List<string>();

        _ = scene.Host.Show(new ToastRequest("A"));
        _ = scene.Host.Show(new ToastRequest("B"));
        scene.Settle();
        scene.App.SetMessageDuration(TimeSpan.FromSeconds(7));
        scene.App.Pump(4_999 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(6_999 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());
        _ = scene.Host.Show(new ToastRequest("C") { Duration = 300 * Ms });
        scene.Settle();
        scene.App.Pump(299 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        Assert.Equal(["A", "B", "B", None, "C", None], seen);
    }

    /// <summary>
    /// A timer that fires before the toast's time has passed by the timestamp is set again for the time left: the system's timer
    /// counts on a coarser clock than the timestamp and can fire up to one of its ticks early (15.6 ms on Windows). On the CI runner a
    /// toast whose timer fired early stayed until it was closed, and the toast after it waited (Status's error toast, PR #1472).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window's clock fires each timer it makes 16 ms before the due time the timer is made with; a time set again by
    ///   <see cref="ITimer.Change"/> is not early.
    ///
    /// Steps:
    /// - Show "A" of 1 second and "B" of 1 second; pump 984 ms (the timer fires) and read; pump 15 ms and read; pump 1 ms and read.
    ///
    /// Expected:
    /// - "A" at 984 ms and at 999 ms; none of "A" at 1 second: "B" shows next.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EarlyTimer_IsSetAgainForTheTimeLeft()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.App.Tree.MainWindow.Time = new EarlyTime(scene.App.Time, 16 * Ms);
        var seen = new List<string>();

        _ = scene.Host.Show(new ToastRequest("A") { Duration = Second });
        _ = scene.Host.Show(new ToastRequest("B") { Duration = Second });
        scene.Settle();
        scene.App.Pump(984 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(15 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        Assert.Equal(["A", "A", "B"], seen);
    }

    /// <summary>
    /// A timer that fires less than a millisecond early closes the toast: the system's timers count whole milliseconds, and one set
    /// for the rest would ring at once, again and again (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window's clock fires each timer 0.5 ms before the due time the timer is made with.
    ///
    /// Steps:
    /// - Show "A" of 1 second and "B" of 1 second; pump 999.5 ms (the timer fires) and read.
    ///
    /// Expected:
    /// - "B".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EarlyTimer_ByLessThanAMillisecond_ClosesTheToast()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.App.Tree.MainWindow.Time = new EarlyTime(scene.App.Time, 0.5 * Ms);

        _ = scene.Host.Show(new ToastRequest("A") { Duration = Second });
        _ = scene.Host.Show(new ToastRequest("B") { Duration = Second });
        scene.Settle();
        scene.App.Pump(999.5 * Ms);
        string seen = scene.Shown();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("B", seen);
    }

    /// <summary>
    /// A toast with an action does not close by itself, even with a time of its own; its button runs the action, then closes the
    /// toast (design §13.1, "Toast"; decided in the 11th round, WCAG 2.2's 2.2.1, and on PR #1418's question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A panel that puts the action after the title.
    ///
    /// Steps:
    /// - Show "Deleted" with a time of 1 second and an action "Undo" that records whether the toast still showed and whether its
    ///   task had ended; pump an hour and read; click "Undo"; settle and read.
    ///
    /// Expected:
    /// - "Deleted" after an hour; the action ran once, while "Deleted" showed and its task had not ended; after the click, none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Action_KeepsTheToast_AndItsButtonRunsItThenCloses()
    {
        await using Scene scene = await Scene.StartAsync(new ToastHostOptions { Panel = Scene.PanelWithAction });
        var ran = new List<(string Shown, bool Ended)>();
        ToastHandle? handle = null;
        handle = scene.Host.Show(
            new ToastRequest("Deleted")
            {
                Duration = Second,
                Action = new ToastAction("Undo", () => ran.Add((scene.Shown(), handle!.Closed.IsCompleted))),
            }
        );
        scene.Settle();

        scene.App.Pump(TimeSpan.FromHours(1));
        string afterHour = scene.Shown();
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button, "Undo")[0]);
        scene.Settle();

        Assert.Equal("Deleted", afterHour);
        Assert.Equal([("Deleted", false)], ran);
        Assert.Equal(None, scene.Shown());
    }

    /// <summary>
    /// The action of a toast is read out with the toast, and its close button is not: the action's button takes the toast's live
    /// setting, and the close button's is Off (design §13.1, "Toast"; Issue #1935).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host whose panel lays out the title, the action, and the close button.
    ///
    /// Steps:
    /// - Show "Deleted" of the severity with the action "Undo"; read the live settings of the two buttons.
    ///
    /// Expected:
    /// - Undo: Polite for Informational, Assertive for Error; Close: Off for both.
    /// </remarks>
    /// <param name="severity">The severity.</param>
    /// <param name="live">The live setting expected of the action's button.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(InfoSeverity.Informational, SemanticsLive.Polite)]
    [InlineData(InfoSeverity.Error, SemanticsLive.Assertive)]
    public async Task Buttons_TheActionIsReadWithTheToast_AndTheCloseButtonIsNot(InfoSeverity severity, SemanticsLive live)
    {
        await using Scene scene = await Scene.StartAsync(
            new ToastHostOptions { Panel = static parts => Row(parts.Title, parts.Action!.Value, parts.CloseButton) }
        );

        _ = scene.Host.Show(new ToastRequest("Deleted") { Severity = severity, Action = new ToastAction("Undo", static () => { }) });
        scene.Settle();

        Element undo = Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Undo"));
        Element close = Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Close"));
        Assert.Equal((live, SemanticsLive.Off), (scene.App.AccessibilityOf(undo).Live, scene.App.AccessibilityOf(close).Live));
    }

    /// <summary>
    /// A toast that closes leaves with its motion: its task ends once it has left, the next toast shows only after that, and while
    /// it leaves, its key shows a new toast (design §13.1, "Toast"; decided on PR #1418's questions 2 and 4, and PR #1303's
    /// question 7, "shows or waits").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host whose toasts fade in and out in 100 ms.
    ///
    /// Steps:
    /// - Show "A" with the key "a", then "B"; run 200 ms of frames and read the toasts in the window. Close "A"; run 50 ms; read the
    ///   toasts and "A"'s task; show "A2" with the key "a". Run 100 ms; read the toasts and "A"'s task. Close "B"; run 200 ms; read.
    ///
    /// Expected:
    /// - "A" alone; while it leaves, "A" alone, and its task has not ended; "A2"'s handle is not "A"'s; after the motion, "B" alone,
    ///   and "A"'s task has ended; then "A2".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Leaving_EndsTheTaskAfterItsMotion_AndTheNextWaitsForIt()
    {
        await using Scene scene = await Scene.StartAsync(new ToastHostOptions { Panel = Scene.Panel, Motion = Fade });
        var seen = new List<string>();

        ToastHandle a = scene.Host.Show(new ToastRequest("A") { Key = "a" });
        ToastHandle b = scene.Host.Show(new ToastRequest("B"));
        scene.Frames(200 * Ms);
        seen.Add(scene.InWindow());
        a.Close();
        scene.Frames(50 * Ms);
        seen.Add(scene.InWindow());
        bool endedWhileLeaving = a.Closed.IsCompleted;
        ToastHandle a2 = scene.Host.Show(new ToastRequest("A2") { Key = "a" });
        scene.Frames(100 * Ms);
        seen.Add(scene.InWindow());
        bool endedAfter = a.Closed.IsCompleted;
        b.Close();
        scene.Frames(200 * Ms);
        seen.Add(scene.InWindow());

        Assert.Equal(["A", "A", "B", "A2"], seen);
        Assert.Equal((false, true), (endedWhileLeaving, endedAfter));
        Assert.NotSame(a, a2);
    }

    /// <summary>
    /// The pointer over a toast stops its time; when it leaves, the time goes on from what was left, and at least 800 ms is left
    /// (design §13.1, decided in the 11th round and PR #1303's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A toast of 5 seconds, at the bottom right.
    ///
    /// Steps:
    /// - Pump 1 second; move over the toast; pump 10 seconds and read; move away; pump 3,999 ms and read; pump 1 ms and read. Show
    ///   another of 5 seconds; pump 4,900 ms; move over it; pump 1 second; move away; pump 799 ms and read; pump 1 ms and read.
    ///
    /// Expected:
    /// - The first shows after 10 seconds over it and 3,999 ms after (4 seconds were left), and closes at 4 seconds. The second
    ///   shows 799 ms after the pointer left (100 ms were left), and closes at 800 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Hover_StopsTheTime_AndAtLeast800MsIsLeft()
    {
        await using Scene scene = await Scene.StartAsync();
        var seen = new List<string>();

        _ = scene.Host.Show(new ToastRequest("A"));
        scene.Settle();
        scene.App.Pump(Second);
        scene.MoveOverToast();
        scene.App.Pump(10 * Second);
        seen.Add(scene.Shown());
        scene.App.Pointer.Move(10, 10);
        scene.App.Pump(3_999 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        _ = scene.Host.Show(new ToastRequest("B"));
        scene.Settle();
        scene.App.Pump(4_900 * Ms);
        scene.MoveOverToast();
        scene.App.Pump(Second);
        scene.App.Pointer.Move(10, 10);
        scene.App.Pump(799 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        Assert.Equal(["A", "A", None, "B", None], seen);
    }

    /// <summary>
    /// The focus in a toast stops its time, also while it moves between the toast's nodes; when it leaves, at least 800 ms is left
    /// (design §13.1, decided in the 11th round).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box in the window; a panel that holds the title, a focusable box, and the close button.
    ///
    /// Steps:
    /// - Show "A" of 1 second; pump 500 ms; focus the box in the toast; pump 600 ms; focus the close button; pump 10 seconds and
    ///   read; focus the window's box; pump 799 ms and read; pump 1 ms and read.
    ///
    /// Expected:
    /// - "A" after 10 seconds with the focus in it and 799 ms after it left; none at 800 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_StopsTheTime_WhileItMovesInTheToast()
    {
        Element inside = default;
        await using Scene scene = await Scene.StartAsync(
            new ToastHostOptions
            {
                Panel = parts => Row(parts.Title, inside = Box().Width(20).Height(20).Focusable(), parts.CloseButton).Width(200).Height(40),
            }
        );
        var seen = new List<string>();

        _ = scene.Host.Show(new ToastRequest("A") { Duration = Second });
        scene.Settle();
        scene.App.Pump(500 * Ms);
        _ = scene.App.Focus(inside);
        scene.App.Pump(600 * Ms);
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.Button, "Close")[0]);
        scene.App.Pump(10 * Second);
        seen.Add(scene.Shown());
        _ = scene.App.Focus(scene.Outside);
        scene.App.Pump(799 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        Assert.Equal(["A", "A", None], seen);
    }

    /// <summary>
    /// The time stops while the window is not active, and a toast that shows while it is not active waits for it (design §13.1,
    /// PR #1303's question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A toast of 1 second.
    ///
    /// Steps:
    /// - Pump 500 ms; make the window inactive; pump 10 seconds and read; make it active; pump 799 ms and read; pump 1 ms and read.
    ///   Make the window inactive; show "B" of 1 second; pump 10 seconds and read; make it active; pump 999 ms and read; pump 1 ms
    ///   and read.
    ///
    /// Expected:
    /// - "A", "A", none; "B", "B", none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InactiveWindow_StopsTheTime()
    {
        await using Scene scene = await Scene.StartAsync();
        var seen = new List<string>();

        _ = scene.Host.Show(new ToastRequest("A") { Duration = Second });
        scene.Settle();
        scene.App.Pump(500 * Ms);
        scene.App.SetActive(false);
        scene.App.Pump(10 * Second);
        seen.Add(scene.Shown());
        scene.App.SetActive(true);
        scene.App.Pump(799 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        scene.App.SetActive(false);
        _ = scene.Host.Show(new ToastRequest("B") { Duration = Second });
        scene.Settle();
        scene.App.Pump(10 * Second);
        seen.Add(scene.Shown());
        scene.App.SetActive(true);
        scene.App.Pump(999 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        Assert.Equal(["A", "A", None, "B", "B", None], seen);
    }

    /// <summary>
    /// A toast shown while a modal dialog is open goes behind it, and its time stops while it is behind; a dialog that opens over a
    /// toast stops it too, and when the dialog leaves, the time goes on with at least 800 ms (design §13.1, PR #1303's question 4;
    /// design §7.3, "Layers").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dialog host of the window.
    ///
    /// Steps:
    /// - Show "A" of 1 second; pump 500 ms; open a message dialog; pump 10 seconds and read the toast and the order of the popups;
    ///   press Enter (closing the dialog); pump 799 ms and read; pump 1 ms and read. Open a dialog; show "B" of 1 second; pump 10
    ///   seconds and read the toast and the order; press Enter; pump 999 ms and read; pump 1 ms and read.
    ///
    /// Expected:
    /// - "A" behind the dialog (the first of the two popups); "A"; none. "B" behind the dialog; "B"; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ModalInFront_StopsTheTime()
    {
        DialogHost? dialogs = null;
        await using Scene scene = await Scene.StartAsync(extra: () => dialogs = Dialogs.Use());
        var seen = new List<string>();
        var behind = new List<bool>();

        _ = scene.Host.Show(new ToastRequest("A") { Duration = Second });
        scene.Settle();
        scene.App.Pump(500 * Ms);
        _ = dialogs!.MessageAsync("Title", "Message");
        scene.Settle();
        scene.App.Pump(10 * Second);
        seen.Add(scene.Shown());
        behind.Add(scene.ToastIsFirstOfTwo());
        _ = scene.App.Keyboard.Press(Key.Enter);
        scene.Settle();
        scene.App.Pump(799 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        _ = dialogs.MessageAsync("Title", "Message");
        scene.Settle();
        _ = scene.Host.Show(new ToastRequest("B") { Duration = Second });
        scene.Settle();
        scene.App.Pump(10 * Second);
        seen.Add(scene.Shown());
        behind.Add(scene.ToastIsFirstOfTwo());
        _ = scene.App.Keyboard.Press(Key.Enter);
        scene.Settle();
        scene.App.Pump(999 * Ms);
        seen.Add(scene.Shown());
        scene.App.Pump(Ms);
        seen.Add(scene.Shown());

        Assert.Equal(["A", "A", None, "B", "B", None], seen);
        Assert.Equal([true, true], behind);
    }

    /// <summary>
    /// While a toast with a key shows or waits, showing another with the same key adds nothing and gives its handle; once it has
    /// closed, the key shows again (design §13.1, PR #1303's question 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Show "A" with the key "a" and "B" with the key "b", each of 1 second; show "A2" with "a" and "B2" with "b"; pump 1 second
    ///   and read; pump 1 second and read. Show "A3" with "a"; settle and read.
    ///
    /// Expected:
    /// - The handles of the second calls are those of the first; "B" after 1 second, none after 2; "A3" then, with a new handle.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Key_GivesTheToastThatShowsOrWaits()
    {
        await using Scene scene = await Scene.StartAsync();

        ToastHandle a = scene.Host.Show(new ToastRequest("A") { Key = "a", Duration = Second });
        ToastHandle b = scene.Host.Show(new ToastRequest("B") { Key = "b", Duration = Second });
        ToastHandle a2 = scene.Host.Show(new ToastRequest("A2") { Key = "a", Duration = Second });
        ToastHandle b2 = scene.Host.Show(new ToastRequest("B2") { Key = "b", Duration = Second });
        scene.Settle();
        scene.App.Pump(Second);
        string first = scene.Shown();
        scene.App.Pump(Second);
        string second = scene.Shown();
        ToastHandle a3 = scene.Host.Show(new ToastRequest("A3") { Key = "a", Duration = Second });
        scene.Settle();

        Assert.Same(a, a2);
        Assert.Same(b, b2);
        Assert.Equal(("B", None), (first, second));
        Assert.Equal("A3", scene.Shown());
        Assert.NotSame(a, a3);
    }

    /// <summary>
    /// The close button, named Close, closes the toast; a handle closes one that shows and one that waits, whose task then ends;
    /// Esc and a press outside close nothing (design §13.1, "Toast"; design §7.3, "Closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Show "A", "B", and "C", with no time of their own. Press Esc with the focus outside, and click outside; settle and read.
    ///   Close "B" by its handle and read its task. Click the close button; settle and read. Close "C" by its handle; settle and
    ///   read.
    ///
    /// Expected:
    /// - "A" after Esc and the click; "B"'s task ended at once; "C" after the close button ("B" was taken out of the queue); none
    ///   after "C"'s handle, and each task has ended.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CloseButtonAndHandle_Close_EscAndOutsidePressDoNot()
    {
        await using Scene scene = await Scene.StartAsync();
        ToastHandle a = scene.Host.Show(new ToastRequest("A"));
        ToastHandle b = scene.Host.Show(new ToastRequest("B"));
        ToastHandle c = scene.Host.Show(new ToastRequest("C"));
        scene.Settle();
        _ = scene.App.Focus(scene.Outside);

        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Click(scene.Outside);
        scene.Settle();
        string afterEsc = scene.Shown();
        b.Close();
        bool bEnded = b.Closed.IsCompleted;
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button, "Close")[0]);
        scene.Settle();
        string afterButton = scene.Shown();
        c.Close();
        scene.Settle();

        Assert.Equal("A", afterEsc);
        Assert.True(bEnded);
        Assert.Equal("C", afterButton);
        Assert.Equal(None, scene.Shown());
        Assert.True(a.Closed.IsCompleted && c.Closed.IsCompleted);
    }

    /// <summary>
    /// <see cref="ToastHost.CloseAll"/> closes the toast that shows and empties the queue, whichever host showed them (design §13.1,
    /// PR #1303's question 22).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two hosts of the window.
    ///
    /// Steps:
    /// - Show "A" from the first, "B" from the second, "C" from the first; call the first's CloseAll; settle and read; show "D" from
    ///   the second; settle and read.
    ///
    /// Expected:
    /// - None, and the three tasks ended; then "D".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CloseAll_EmptiesTheWindowsQueue()
    {
        ToastHost? second = null;
        await using Scene scene = await Scene.StartAsync(extra: () => second = Toasts.Use(new ToastHostOptions { Panel = Scene.Panel }));
        ToastHandle[] handles = [scene.Host.Show(new ToastRequest("A")), second!.Show(new ToastRequest("B")), scene.Host.Show(new ToastRequest("C"))];
        scene.Settle();

        scene.Host.CloseAll();
        scene.Settle();
        string after = scene.Shown();
        _ = second.Show(new ToastRequest("D"));
        scene.Settle();

        Assert.Equal(None, after);
        Assert.All(handles, h => Assert.True(h.Closed.IsCompleted));
        Assert.Equal("D", scene.Shown());
    }

    /// <summary>
    /// The disposal of the scope a host was taken in closes that host's toasts, the one that shows and the ones that wait, and not
    /// another host's; the host then shows nothing (design §13.1, "Toast").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A second host taken in a scope of its own under the root's.
    ///
    /// Steps:
    /// - Show "A" from the second host, "B" from the first, "C" from the second; dispose the second's scope; settle and read. Show
    ///   "D" from the second; settle and read.
    ///
    /// Expected:
    /// - "B", and the tasks of "A" and "C" ended; "D"'s handle is closed from the start, and "B" still shows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerDisposed_ClosesItsToasts()
    {
        ToastHost? second = null;
        ScopeHandle scope = default;
        await using Scene scene = await Scene.StartAsync(extra: () =>
            scope = Scope.Create(() => second = Toasts.Use(new ToastHostOptions { Panel = Scene.Panel }), "Second")
        );
        ToastHandle a = second!.Show(new ToastRequest("A"));
        _ = scene.Host.Show(new ToastRequest("B"));
        ToastHandle c = second.Show(new ToastRequest("C"));
        scene.Settle();

        Scope.Dispose(scope);
        scene.Settle();
        string after = scene.Shown();
        ToastHandle d = second.Show(new ToastRequest("D"));
        scene.Settle();

        Assert.Equal("B", after);
        Assert.True(a.Closed.IsCompleted && c.Closed.IsCompleted && d.Closed.IsCompleted);
        Assert.Equal("B", scene.Shown());
    }

    /// <summary>
    /// The disposal of a host's scope ends the tasks of its toasts at once, the one that shows and the ones that wait, with no motion
    /// to wait for (design §13.1, "Toast").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A second host, in a scope of its own under the root's, whose toasts fade in and out in 100 ms.
    ///
    /// Steps:
    /// - Show "A" and "B" from the second host; run 200 ms of frames; dispose the second's scope; settle; read the tasks and the
    ///   toasts.
    ///
    /// Expected:
    /// - Both tasks have ended, and no toast is in the window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerDisposed_EndsTheTasksAtOnce()
    {
        ToastHost? second = null;
        ScopeHandle scope = default;
        await using Scene scene = await Scene.StartAsync(extra: () =>
            scope = Scope.Create(() => second = Toasts.Use(new ToastHostOptions { Panel = Scene.Panel, Motion = Fade }), "Second")
        );
        ToastHandle a = second!.Show(new ToastRequest("A"));
        ToastHandle b = second.Show(new ToastRequest("B"));
        scene.Frames(200 * Ms);

        Scope.Dispose(scope);
        scene.Settle();

        Assert.True(a.Closed.IsCompleted && b.Closed.IsCompleted);
        Assert.Equal(None, scene.InWindow());
    }

    /// <summary>
    /// An informational and a successful toast are statuses, read politely; a warning and an error are alerts, read at once; each is
    /// named by its title and its message, its close button is named Close, and it takes no focus (design §13.1, PR #1303's
    /// questions 8 and 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The default panel; a focused box in the window.
    ///
    /// Steps:
    /// - Show a toast "Saved" with the message "All files are on the disk." and the severity; settle; read the toast's box.
    ///
    /// Expected:
    /// - Status and Polite, or Alert and Assertive; the name "Saved All files are on the disk."; a button "Close"; the focus still on
    ///   the box.
    /// </remarks>
    /// <param name="severity">The severity.</param>
    /// <param name="role">The role expected.</param>
    /// <param name="live">The live setting expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(InfoSeverity.Informational, SemanticsRole.Status, SemanticsLive.Polite)]
    [InlineData(InfoSeverity.Success, SemanticsRole.Status, SemanticsLive.Polite)]
    [InlineData(InfoSeverity.Warning, SemanticsRole.Alert, SemanticsLive.Assertive)]
    [InlineData(InfoSeverity.Error, SemanticsRole.Alert, SemanticsLive.Assertive)]
    public async Task Severity_ChoosesTheRoleAndTheLiveSetting(InfoSeverity severity, SemanticsRole role, SemanticsLive live)
    {
        await using Scene scene = await Scene.StartAsync(new ToastHostOptions());
        _ = scene.App.Focus(scene.Outside);

        _ = scene.Host.Show(new ToastRequest("Saved") { Message = "All files are on the disk.", Severity = severity });
        scene.Settle();
        Element box = scene.App.FindByRole(role).Single();
        AccessibilityNodeInfo read = scene.App.AccessibilityOf(box);

        Assert.Equal((live, "Saved All files are on the disk."), (read.Live, read.Name));
        Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Close"));
        Assert.Equal(scene.Outside.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A toast shows inside the window, at the edge and the side its host's placement names; the bottom right by default (design
    /// §13.1, PR #1303's questions 5 and 22).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host with the placement, and the 200 × 40 panel.
    ///
    /// Steps:
    /// - Show a toast; settle; read the center of the panel.
    ///
    /// Expected:
    /// - The center expected in the 800 × 600 window.
    /// </remarks>
    /// <param name="placement">The placement.</param>
    /// <param name="x">The center's x expected.</param>
    /// <param name="y">The center's y expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ToastPlacement.BottomEnd, 700, 580)]
    [InlineData(ToastPlacement.BottomCenter, 400, 580)]
    [InlineData(ToastPlacement.BottomStart, 100, 580)]
    [InlineData(ToastPlacement.TopEnd, 700, 20)]
    [InlineData(ToastPlacement.TopCenter, 400, 20)]
    [InlineData(ToastPlacement.TopStart, 100, 20)]
    public async Task Placement_PutsTheToastAtTheEdge(ToastPlacement placement, int x, int y)
    {
        await using Scene scene = await Scene.StartAsync(new ToastHostOptions { Placement = placement, Panel = Scene.Panel });

        _ = scene.Host.Show(new ToastRequest("A"));
        scene.Settle();

        Assert.Equal((x, y), scene.App.CenterOf(scene.LastPanel));
    }

    /// <summary>
    /// The default placement is the bottom right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host with the 200 × 40 panel and no placement given.
    ///
    /// Steps:
    /// - Show a toast; settle; read the center of the panel.
    ///
    /// Expected:
    /// - 700 and 580.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placement_ByDefault_IsTheBottomEnd()
    {
        await using Scene scene = await Scene.StartAsync();

        _ = scene.Host.Show(new ToastRequest("A"));
        scene.Settle();

        Assert.Equal((700, 580), scene.App.CenterOf(scene.LastPanel));
    }

    /// <summary>
    /// <see cref="ToastHost.Show"/> checks its request and the UI thread's synchronization context.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Show a request with no title, one with a time of 0, one with a negative time, one whose action has no label, one whose
    ///   action has no delegate; show a good one with no synchronization context.
    ///
    /// Expected:
    /// - ArgumentException, ArgumentOutOfRangeException twice, ArgumentException twice, InvalidOperationException; no toast shows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Show_ChecksItsRequest()
    {
        await using Scene scene = await Scene.StartAsync();

        _ = Assert.Throws<ArgumentException>(() => scene.Host.Show(new ToastRequest(null!)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => scene.Host.Show(new ToastRequest("A") { Duration = TimeSpan.Zero }));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => scene.Host.Show(new ToastRequest("A") { Duration = -Ms }));
        _ = Assert.Throws<ArgumentException>(() => scene.Host.Show(new ToastRequest("A") { Action = new ToastAction(null!, static () => { }) }));
        _ = Assert.Throws<ArgumentException>(() => scene.Host.Show(new ToastRequest("A") { Action = new ToastAction("Undo", null!) }));
        SynchronizationContext? context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            _ = Assert.Throws<InvalidOperationException>(() => scene.Host.Show(new ToastRequest("A")));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        scene.Settle();
        Assert.Equal(None, scene.Shown());
    }

    /// <summary>
    /// <see cref="Toasts.Use"/> is called while a window's part is made, in its scope.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A running app.
    ///
    /// Steps:
    /// - Call it outside the root function.
    ///
    /// Expected:
    /// - InvalidOperationException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Use_OutsideAPart_Throws()
    {
        await using Scene scene = await Scene.StartAsync();

        _ = Assert.Throws<InvalidOperationException>(() => Toasts.Use());
    }

    // The test clock, whose timers fire early by a given time at their first due time, as the system's timer can.
    private sealed class EarlyTime(TestTime time, TimeSpan early) : TimeProvider
    {
        public override long TimestampFrequency => time.TimestampFrequency;

        public override long GetTimestamp() => time.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            time.CreateTimer(callback, state, dueTime > early ? dueTime - early : dueTime, period);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

        private readonly List<Element> _panels;

        private Scene(HeadlessApp app, ToastHost host, Element outside, List<Element> panels) =>
            (App, Host, Outside, _panels) = (app, host, outside, panels);

        public HeadlessApp App { get; }

        public ToastHost Host { get; }

        public Element Outside { get; }

        public Element LastPanel => _panels[^1];

        public static Element Panel(ToastParts parts) => Row(parts.Title, parts.CloseButton.Width(20).Height(20)).Width(200).Height(40);

        public static Element PanelWithAction(ToastParts parts) => Row(parts.Title, parts.Action!.Value, parts.CloseButton).Width(200).Height(40);

        public static async Task<Scene> StartAsync(ToastHostOptions? options = null, Action? extra = null)
        {
            ToastHost? host = null;
            Element outside = default;
            var panels = new List<Element>();
            Func<ToastParts, Element> panel = options?.Panel ?? Panel;
            ToastHostOptions given = (options ?? new ToastHostOptions()) with
            {
                Panel = options is { Panel: null }
                    ? null
                    : parts =>
                    {
                        Element made = panel(parts);
                        panels.Add(made);
                        return made;
                    },
            };
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                host = Toasts.Use(given);
                extra?.Invoke();
                return Column(outside = Box().Width(100).Height(30).Focusable());
            });
            _ = app.PumpAndSettle();
            return new Scene(app, host!, outside, panels);
        }

        // The name of the toast that shows and has not started to leave, or None: the name of its status or alert.
        public string Shown()
        {
            foreach (Element box in App.FindByRole(SemanticsRole.Status).Concat(App.FindByRole(SemanticsRole.Alert)))
            {
                return App.AccessibilityOf(box).Name ?? None;
            }

            return None;
        }

        // The names of the toasts in the window, those that leave too, joined by commas; or None.
        public string InWindow()
        {
            var names = new List<string>();
            foreach (Element box in App.FindByRole(SemanticsRole.Status).Concat(App.FindByRole(SemanticsRole.Alert)))
            {
                names.Add(App.AccessibilityOf(box).Name ?? None);
            }

            return names.Count == 0 ? None : string.Join(",", names);
        }

        public void MoveOverToast()
        {
            (int x, int y) = App.CenterOf(LastPanel);
            App.Pointer.Move(x, y);
        }

        // Whether two popups are open and the toast's is the first, behind the dialog.
        public bool ToastIsFirstOfTwo()
        {
            IReadOnlyList<Element> popups = App.Popups;
            return popups.Count == 2 && IsUnder(LastPanel, popups[0]);
        }

        // Moves the clock in frames of 10 ms: a motion counts from its first frame, and a pump of a longer time runs one frame.
        public void Frames(TimeSpan time)
        {
            for (TimeSpan done = TimeSpan.Zero; done < time; done += Step)
            {
                App.Pump(Step);
            }
        }

        // Runs the work that is due without moving the clock: settling would fire the toasts' timers.
        public void Settle() => App.Pump(TimeSpan.Zero);

        // The timers left fire, and the toasts close, before the app ends.
        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private bool IsUnder(Element node, Element root)
        {
            for (NodeHandle at = node.Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == root.Node)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
