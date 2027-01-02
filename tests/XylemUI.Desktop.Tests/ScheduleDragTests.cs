using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Desktop.Tests.ScheduleScene;

namespace XylemUI.Desktop.Tests;

// The drag of a schedule's appointments (row SC4, design §13.1, "予定表", "ドラッグ") in a headless window of the "en" locale: the week of
// Sunday 2000-01-02, 764 × 500 at the window's corner. A day is 100 wide from 64, a slot of 30 minutes 24 high, and the grid of the
// hours opens at 6:00. The app keeps the appointments in a signal and takes each change unless the test says otherwise.
public sealed class ScheduleDragTests
{
    /// <summary>
    /// How a drag can end with no change.
    /// </summary>
    public enum End
    {
        /// <summary>The Escape key.</summary>
        Escape,

        /// <summary>The window becomes inactive.</summary>
        Deactivation,

        /// <summary>The OS takes the capture.</summary>
        LostCapture,

        /// <summary>The app no longer gives the appointment.</summary>
        Removed,

        /// <summary>The app shows other days.</summary>
        OtherDays,

        /// <summary>The release on the slot the press was in.</summary>
        SamePlace,
    }

    /// <summary>
    /// A drag of an appointment's middle moves it by the days and the slots the pointer went, asks the app once, at the release, and
    /// the focus goes with the appointment.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:10 to 10:40.
    ///
    /// Steps:
    /// - Press its middle; move 3 pixels; move 100 to the right and 48 down in two moves; release.
    ///
    /// Expected:
    /// - No target after the 3 pixels. Before the release nothing is asked, a is faint and in its place, and the target is 100 to the
    ///   right and 48 down. The release asks for Tuesday 10:10 to 11:40, and a's box is there with the focus and the selection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_ChangesTheTimesAtTheRelease()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9 + (1 / 6.0), 10 + (2 / 3.0))]);
        Rect before = scene.BoxOf("a");
        (int x, int y) = scene.Middle("a");

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x + 3, y);
        scene.App.Pump(TimeSpan.Zero);
        int early = scene.Targets().Count;
        scene.App.Pointer.Move(x + 50, y + 20);
        scene.App.Pointer.Move(x + 100, y + 48);
        _ = scene.App.PumpAndSettle();
        Rect target = Assert.Single(scene.Targets());
        float opacity = scene.OpacityOf("a");
        int asked = scene.Changes.Count;
        Rect during = scene.BoxOf("a");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, 0, 0.4f), (early, asked, opacity));
        Assert.Equal(before, during);
        Assert.Equal((before.X + 100, before.Y + 48, 100f, 72f), (target.X, target.Y, MathF.Round(target.Width), target.Height));
        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal((At("a", 9 + (1 / 6.0), 10 + (2 / 3.0)), At("a", 10 + (1 / 6.0), 11 + (2 / 3.0), 1)), (change.Before, change.After));
        Assert.Equal(target, scene.BoxOf("a"));
        Assert.Empty(scene.Targets());
        Assert.Equal(1f, scene.OpacityOf("a"));
        Assert.Equal(scene.Box("a").Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(change.After, scene.Selected.Peek());
    }

    /// <summary>
    /// The appointment lands where the button is released, also when no move went there (Issue #2279).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Press its middle; move 24 down, a slot; release 48 down.
    ///
    /// Expected:
    /// - One change, to 10:00 to 11:00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Release_WhereNoMoveWent_LandsThere()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 10)]);
        (int x, int y) = scene.Middle("a");
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 24);
        var release = new PointerInput(
            PointerInputKind.Up,
            x,
            y + 48,
            PointerButton.Left,
            PointerButtons.None,
            KeyModifiers.None,
            1,
            scene.App.Time.Elapsed,
            PointerType.Mouse
        );
        scene.App.Input.Handle(release);
        _ = scene.App.PumpAndSettle();

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal(At("a", 10, 11), change.After);
    }

    /// <summary>
    /// The focus goes with the appointment to its new day when the app changes its data only later, and stays where the user has put it
    /// in the meantime.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a and b on Monday; an app that takes every change and does not change its data yet.
    ///
    /// Steps:
    /// - Drag a to Tuesday; focus b in the second case; give the data with a on Tuesday.
    ///
    /// Expected:
    /// - a's old box has the focus before the data changes. After it, a's new box has it, or b in the second case.
    /// </remarks>
    /// <param name="moves">Whether the focus goes to b before the data changes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateChange_KeepsTheFocus(bool moves)
    {
        AppointmentChange<string>? asked = null;
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 10), At("b", 11, 12)], options =>
            options with
            {
                Change = change =>
                {
                    asked = change;
                    return null;
                },
            }
        );
        (int x, int y) = scene.Middle("a");

        scene.Drag((x, y), (x + 100, y));
        bool kept = scene.App.Tree.MainWindow.Focus.Focused == scene.Box("a").Node;
        if (moves)
        {
            _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Box("b").Node);
        }

        scene.Data.Set([asked!.Value.After, At("b", 11, 12)]);
        _ = scene.App.PumpAndSettle();

        Assert.True(kept);
        Assert.Equal(At("a", 9, 10, 1), asked.Value.After);
        Assert.Equal(scene.Box(moves ? "b" : "a").Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A drag of an edge changes the start or the end, under the resize cursor, which the edge shows before the press too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00; the 5th pixel from its top and from its bottom.
    ///
    /// Steps:
    /// - Point at the edge and read the cursor; drag it 24 down and read it again; release.
    ///
    /// Expected:
    /// - Up and down both times. 9:30 to 11:00 for the top, 9:00 to 11:30 for the bottom.
    /// </remarks>
    /// <param name="isStart">Whether the top edge is dragged.</param>
    /// <param name="start">The hour of the start after it.</param>
    /// <param name="end">The hour of the end after it.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, 9.5, 11)]
    [InlineData(false, 9, 11.5)]
    public async Task Edge_ChangesTheLength(bool isStart, double start, double end)
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11)]);
        Rect box = scene.BoxOf("a");
        int x = (int)box.X + 50;
        int y = (int)(isStart ? box.Y + 4 : box.Y + box.Height - 5);

        scene.App.Pointer.Move(x, y);
        CursorKind over = scene.Cursor();
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 24);
        CursorKind during = scene.Cursor();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(x, (int)scene.BoxOf("a").Y + 30);

        Assert.Equal((CursorKind.ResizeNS, CursorKind.ResizeNS, CursorKind.Arrow), (over, during, scene.Cursor()));
        Assert.Equal(At("a", start, end), Assert.Single(scene.Changes).After);
    }

    /// <summary>
    /// An appointment goes from the grid of the hours to the all-day row and back, and a bar changes its days by its ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00, and trip, all of Wednesday and Thursday.
    ///
    /// Steps:
    /// - Drag a to the all-day row of Friday; drag it back to Friday 12:00; drag trip's right end to Friday.
    ///
    /// Expected:
    /// - All of Friday; Friday 12:00 to 13:00; Wednesday to Friday.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllDayRow_TakesAndGives()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11), AllDay("trip", 2, 4)]);
        Rect trip = scene.BoxOf("trip");
        Rect a = scene.BoxOf("a");

        scene.Drag(scene.Middle("a"), ((int)a.X + 450, (int)trip.Y + 10));
        scene.Drag(scene.Middle("a"), ((int)a.X + 450, (int)a.Y + (6 * 24) + 2));
        scene.Drag(((int)(trip.X + trip.Width) - 3, (int)trip.Y + 10), ((int)a.X + 450, (int)trip.Y + 10));

        Assert.Equal([AllDay("a", 4, 5), At("a", 12, 13, 4), AllDay("trip", 2, 5)], scene.Changes.Select(static change => change.After));
    }

    /// <summary>
    /// A drag over midnight shows the target in both days.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 20:00 to 22:00, with the grid scrolled to its end.
    ///
    /// Steps:
    /// - Drag it 3 hours down from the slot over its middle, and read the targets; release.
    ///
    /// Expected:
    /// - Two boxes: of an hour in Monday's column, and of an hour in Tuesday's, 100 to the right. Monday 23:00 to Tuesday 1:00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Midnight_SplitsTheTarget()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 20, 22)], static o => o with { InitialTime = new(23, 0) });
        (int x, int y) = scene.Middle("a");

        scene.App.Pointer.Move(x, y - 10);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 134);
        scene.App.Pump(TimeSpan.Zero);
        List<Rect> targets = scene.Targets();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([(164f, 48f), (264f, 48f)], targets.Select(static r => (r.X, MathF.Round(r.Height))));
        Assert.Equal(At("a", 23, 25), Assert.Single(scene.Changes).After);
    }

    /// <summary>
    /// The app is asked whether an appointment may go to a place each time the drag comes to other times, and not between; where
    /// it may not, the cursor shows it and a release changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00; the app refuses a start of 10:00 or later.
    ///
    /// Steps:
    /// - Press a's middle and move down a pixel at a time for 48; read the cursor; release.
    /// - Press it again, move 48 down and back up, and read the cursor; release.
    ///
    /// Expected:
    /// - Asked about 9:30 and 10:00, and about 10:00 the second time: its own times are not asked about. The cursor is the one of a
    ///   refused drop, then the arrow. No change, and a stays.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanChange_IsAskedOnceForEachPlace()
    {
        List<double> asked = [];
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11)], options =>
            options with
            {
                CanChange = change =>
                {
                    asked.Add(change.After.Start.TimeOfDay.TotalHours);
                    return change.After.Start.Hour < 10;
                },
            }
        );
        Rect before = scene.BoxOf("a");
        (int x, int y) = scene.Middle("a");

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        for (int i = 1; i <= 48; i++)
        {
            scene.App.Pointer.Move(x, y + i);
            scene.App.Pump(TimeSpan.Zero);
        }

        CursorKind refused = scene.Cursor();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 48);
        scene.App.Pointer.Move(x, y);
        CursorKind back = scene.Cursor();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([9.5, 10, 10], asked);
        Assert.Equal((CursorKind.NotAllowed, CursorKind.Arrow), (refused, back));
        Assert.Empty(scene.Changes);
        Assert.Equal(before, scene.BoxOf("a"));
    }

    /// <summary>
    /// When the app returns a reason at the release, the appointment stays, and the reason shows next to it, read out, until the next
    /// press; the focus stays on the appointment.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00; the app refuses each change with "The room is taken.".
    ///
    /// Steps:
    /// - Drag a an hour down; look for the reason; press a free time.
    ///
    /// Expected:
    /// - A polite text of the reason, below a's box from its left edge; a in its place with the focus. None after the press.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reason_ShowsNextToTheAppointment()
    {
        const string Reason = "The room is taken.";
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11)], reason: Reason);
        Rect before = scene.BoxOf("a");
        (int x, int y) = scene.Middle("a");

        scene.Drag((x, y), (x, y + 48));
        AccessibilityNodeInfo shown = Assert.Single(scene.Find(Reason));
        bool focused = scene.Box("a").Node == scene.App.Tree.MainWindow.Focus.Focused;
        scene.App.Pointer.Click(x + 300, y);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(SemanticsLive.Polite, shown.Live);
        Assert.Equal(before.X, shown.Bounds.X, 0.01f);
        Assert.InRange(shown.Bounds.Y, before.Y + before.Height, before.Y + before.Height + 8);
        Assert.Equal((before, true), (scene.BoxOf("a"), focused));
        Assert.Empty(scene.Find(Reason));
    }

    /// <summary>
    /// Every way out of a drag but a release on another place leaves the appointment, asks for no change, and takes the target away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00, dragged an hour down.
    ///
    /// Steps:
    /// - End the drag; then move and release the button.
    ///
    /// Expected:
    /// - No target, the arrow, and no change, before and after the release.
    /// </remarks>
    /// <param name="end">How the drag ends.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(End.Escape)]
    [InlineData(End.Deactivation)]
    [InlineData(End.LostCapture)]
    [InlineData(End.Removed)]
    [InlineData(End.OtherDays)]
    [InlineData(End.SamePlace)]
    public async Task OtherEnds_ChangeNothing(End end)
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11), At("b", 9, 11, 3)]);
        (int x, int y) = scene.Middle("a");
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 48);
        _ = scene.App.PumpAndSettle();
        int during = scene.Targets().Count;

        switch (end)
        {
            case End.Escape:
                _ = scene.App.Keyboard.Press(Key.Escape);
                break;
            case End.Deactivation:
                scene.App.SetActive(false);
                break;
            case End.LostCapture:
                scene.Send(PointerInputKind.CaptureLost, x, y + 48, PointerType.Mouse);
                break;
            case End.Removed:
                scene.Data.Set([At("b", 9, 11, 3)]);
                break;
            case End.OtherDays:
                scene.Date.Set(Monday.AddDays(7));
                break;
            default:
                scene.App.Pointer.Move(x, y);
                scene.App.Pointer.Up();
                break;
        }

        _ = scene.App.PumpAndSettle();
        int after = scene.Targets().Count;
        if (end != End.SamePlace)
        {
            scene.App.Pointer.Move(x, y + 100);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal((1, 0, 0), (during, after, scene.Targets().Count));
        Assert.Equal(CursorKind.Arrow, scene.Cursor());
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// An appointment that is read only does not drag, nor does any in a schedule that takes no change; the press still selects it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00: read only in a schedule with a change function, then as it is in one with none.
    ///
    /// Steps:
    /// - Drag it an hour down and read the targets before the release.
    ///
    /// Expected:
    /// - No target, no change, and a selected.
    /// </remarks>
    /// <param name="readOnly">Whether the appointment is read only; the schedule takes no change otherwise.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadOnly_DoesNotDrag(bool readOnly)
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11) with { ReadOnly = readOnly }], o =>
            readOnly ? o : o with { Change = null }
        );
        (int x, int y) = scene.Middle("a");

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 40);
        _ = scene.App.PumpAndSettle();
        int during = scene.Targets().Count;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(0, during);
        Assert.Empty(scene.Changes);
        Assert.Equal("a", scene.Selected.Peek()?.Key);
    }

    /// <summary>
    /// A pointer held in the last 20 pixels of the hours scrolls them, faster nearer the edge, and the target follows; it stops at
    /// the end of the day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00, dragged to 10 pixels above the bottom of the schedule.
    ///
    /// Steps:
    /// - Pump 100 ms in frames of 10, read how far a's box went; pump 10 s and count the frames that still run; release.
    ///
    /// Expected:
    /// - 50 up, 10 times 50 a second for 100 ms, but for the first frame, which starts the clock: 45 to 50. Then the grid stands at
    ///   its end with no frame asked for, and the change ends at the last slot under the pointer.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Edge_ScrollsTheHours()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11)]);
        (int x, int y) = scene.Middle("a");
        scene.App.Pointer.Move(x, y + 5);
        scene.App.Pointer.Down();
        float top = scene.BoxOf("a").Y;
        scene.App.Pointer.Move(x, 490);

        for (int i = 0; i <= 10; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(10));
        }

        float went = top - scene.BoxOf("a").Y;
        for (int i = 0; i < 1000; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(10));
        }

        float end = scene.BoxOf("a").Y;
        scene.App.Pump(TimeSpan.FromMilliseconds(10));
        bool stands = end == scene.BoxOf("a").Y;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.InRange(went, 45, 51);
        Assert.True(stands);

        // The slot of 10:00 was pressed; the last slot starts at 23:30.
        Assert.Equal(At("a", 22.5, 24.5), Assert.Single(scene.Changes).After);
    }

    /// <summary>
    /// A drag held at the right or the left edge of the days for a second shows the next or the previous week, and goes on there: the
    /// target follows the pointer, a second more turns again, and the release changes the appointment by the days it went.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday 2000-01-03, 9:00 to 11:00, and b a week later at the same time; the app gives no content of its own, so that boxes
    ///   are taken over.
    ///
    /// Steps:
    /// - Drag a to 5 pixels inside the right edge, or to 40 pixels outside the left one.
    /// - Pump 999 ms, 1 ms, and 1 s, reading the date shown and the targets each time; release.
    ///
    /// Expected:
    /// - The week stays before the second is over, and is one, then two weeks on. One target shows each time. a is asked for once,
    ///   on the edge's day two weeks on, and has the focus and the selection.
    /// </remarks>
    /// <param name="direction">1 for the right edge, -1 for the left.</param>
    /// <param name="x">Where the pointer is held.</param>
    /// <param name="day">The day dropped on, counted from Monday 2000-01-03.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1, 759, 19)]
    [InlineData(-1, 24, -15)]
    public async Task SideEdge_HeldForASecond_TurnsTheWeek(int direction, int x, int day)
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11), At("b", 9, 11, 7)]);
        (int from, int y) = scene.Middle("a");
        scene.App.Pointer.Move(from, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y);
        var seen = new List<(DateOnly Date, int Targets)>();
        foreach (int wait in (int[])[999, 1, 1000])
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(wait));
            scene.App.Pump(TimeSpan.Zero);
            seen.Add((scene.Date.Peek(), scene.Targets().Count));
        }

        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([(Monday, 1), (Monday.AddDays(7 * direction), 1), (Monday.AddDays(14 * direction), 1)], seen);
        Assert.Equal(new AppointmentChange<string>(At("a", 9, 11), At("a", 9, 11, day)), Assert.Single(scene.Changes));
        Assert.Equal(scene.Box("a").Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(At("a", 9, 11, day), scene.Selected.Peek());
    }

    /// <summary>
    /// The wait at an edge starts anew each time the pointer comes to it, and a press at the edge that moves along it turns nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00, and s on Saturday, 9:00 to 11:00, whose column ends at the right edge.
    ///
    /// Steps:
    /// - Drag a to the right edge for 900 ms, away for 200 ms, back for 900 ms, and away for 5 s; press Escape.
    /// - Press s 5 pixels inside the edge, move 48 down, and hold for 5 s; press Escape.
    ///
    /// Expected:
    /// - The week stays all the time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SideEdge_LeftOrOnlyPressedAt_TurnsNothing()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11), At("s", 9, 11, 5)]);
        (int x, int y) = scene.Middle("a");
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        foreach ((int at, int wait) in ((int, int)[])[(759, 900), (600, 200), (759, 900), (600, 5000)])
        {
            scene.App.Pointer.Move(at, y);
            scene.App.Pump(TimeSpan.FromMilliseconds(wait));
        }

        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        DateOnly left = scene.Date.Peek();
        scene.App.Pointer.Move(759, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(760, y + 48);
        scene.App.Pump(TimeSpan.FromSeconds(5));
        int during = scene.Targets().Count;
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();

        Assert.Equal((Monday, Monday, 1), (left, scene.Date.Peek(), during));
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// The box whose edge the mouse is over, which shows the resize cursor, goes with its appointment when other days show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday 2000-01-03, 9:00 to 11:00, and b a week later at the same time; the app gives no content of its own, so that boxes
    ///   are taken over.
    ///
    /// Steps:
    /// - Move the mouse to a's lower edge and show the next week.
    ///
    /// Expected:
    /// - b has another node than a had, and no cursor of its own.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoveredBox_IsNotTakenByTheNextWeek()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11), At("b", 9, 11, 7)], Reused);
        Handle<UiNode> a = scene.Box("a").Node;
        (int x, int y) = scene.Middle("a");
        scene.App.Pointer.Move(x, y + 46);
        Assert.Equal(CursorKind.ResizeNS, scene.Cursor());
        scene.Date.Set(Monday.AddDays(7));
        _ = scene.App.PumpAndSettle();
        Handle<UiNode> b = scene.Box("b").Node;
        Assert.NotEqual(a, b);
        Assert.Null(scene.App.Tree.Nodes.GetRef(b).Input?.Cursor);
    }

    /// <summary>
    /// Every box of a dragged appointment, also one that is not under the pointer, goes with it when the drag shows other days.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a from Monday 2000-01-03, 22:00, to Tuesday, 20:00, which has a box on each day, and b a week after that Monday, 9:00 to 11:00;
    ///   the app gives no content of its own, so that boxes are taken over.
    ///
    /// Steps:
    /// - Drag a by its box of Tuesday to the right edge and hold for a second, which shows the next week.
    ///
    /// Expected:
    /// - b has another node than a's box of Monday had, at the full opacity.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DraggedBoxes_AreNotTakenByTheNextWeek()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 22, 44), At("b", 9, 11, 7)], Reused);
        Element[] boxes =
        [
            .. scene
                .App.FindByRole(SemanticsRole.ListItem)
                .Where(e => scene.App.AccessibilityOf(e).Name!.StartsWith("a, ", StringComparison.Ordinal))
                .OrderBy(e => scene.App.Tree.WindowBoxOf(e.Node).X),
        ];
        Rect tuesday = scene.App.Tree.WindowBoxOf(boxes[1].Node);
        (int x, int y) = ((int)(tuesday.X + (tuesday.Width / 2)), (int)(tuesday.Y + (tuesday.Height / 2)));
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(759, y);
        scene.App.Pump(TimeSpan.FromSeconds(1));
        scene.App.Pump(TimeSpan.Zero);
        Assert.Equal(Monday.AddDays(7), scene.Date.Peek());
        Assert.NotEqual(boxes[0].Node, scene.Box("b").Node);
        Assert.Equal(1, scene.OpacityOf("b"));
        _ = scene.App.Keyboard.Press(Key.Escape);
    }

    /// <summary>
    /// After a turn, Escape ends the drag with no change and no further turn, and a refusal shows its reason where the drag ended.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00, in an app that refuses each change.
    ///
    /// Steps:
    /// - Drag a to the right edge, hold for a second, and press Escape; release and wait 5 s.
    /// - Show the first week again; drag and hold as before, and release.
    ///
    /// Expected:
    /// - No target and no change, and the week a turn on. Then the one change asked for, and the reason shown near the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SideEdge_AfterATurn_CanBeCanceledAndRefused()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11)], reason: "No");
        (int x, int y) = scene.Middle("a");
        void Turn()
        {
            scene.App.Pointer.Move(x, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(759, y);
            scene.App.Pump(TimeSpan.FromSeconds(1));
            scene.App.Pump(TimeSpan.Zero);
        }

        Turn();
        _ = scene.App.Keyboard.Press(Key.Escape);
        int after = scene.Targets().Count;
        scene.App.Pointer.Up();
        scene.App.Pump(TimeSpan.FromSeconds(5));
        (DateOnly date, int none) = (scene.Date.Peek(), scene.Changes.Count);
        scene.Date.Set(Monday);
        _ = scene.App.PumpAndSettle();
        Turn();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, Monday.AddDays(7), 0), (after, date, none));
        Assert.Equal(At("a", 9, 11, 12), Assert.Single(scene.Changes).After);
        Rect reason = Assert.Single(scene.Find("No")).Bounds;
        Assert.InRange(reason.X + (reason.Width / 2), 700, 800);
        Assert.InRange(reason.Y, y - 60, y + 60);
    }

    /// <summary>
    /// A finger drags an appointment after a long press alone, which selects it and leaves handles at its ends; a drag of a handle
    /// changes the length. A finger that moves before scrolls the hours.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00.
    ///
    /// Steps:
    /// - Touch a, move 48 up at once, and lift.
    /// - Touch it for 500 ms, move 48 down, and lift; touch 10 pixels below its bottom left corner, move 24 down, and lift.
    ///
    /// Expected:
    /// - No change, and a's box moved up. Then 10:00 to 12:00, and 10:00 to 12:30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Touch_DragsAfterALongPress()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11)]);
        float top = scene.BoxOf("a").Y;
        (int x, int y) = scene.Middle("a");
        scene.Send(PointerInputKind.Down, x, y, PointerType.Touch);
        for (int i = 1; i <= 6; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(50));
            scene.Send(PointerInputKind.Move, x, y - (8 * i), PointerType.Touch);
        }

        scene.App.Pump(TimeSpan.FromMilliseconds(300));
        scene.Send(PointerInputKind.Up, x, y - 48, PointerType.Touch);
        _ = scene.App.PumpAndSettle();
        bool scrolled = scene.BoxOf("a").Y < top;
        int none = scene.Changes.Count;

        (x, y) = scene.Middle("a");
        scene.Send(PointerInputKind.Down, x, y, PointerType.Touch);
        scene.App.Pump(TimeSpan.FromMilliseconds(500));
        scene.Send(PointerInputKind.Move, x, y + 48, PointerType.Touch);
        scene.Send(PointerInputKind.Up, x, y + 48, PointerType.Touch);
        _ = scene.App.PumpAndSettle();
        Rect box = scene.BoxOf("a");
        (x, y) = ((int)(box.X + box.Width) - 16, (int)(box.Y + box.Height) + 16);
        scene.Send(PointerInputKind.Down, x, y, PointerType.Touch);
        scene.Send(PointerInputKind.Move, x, y + 24, PointerType.Touch);
        scene.Send(PointerInputKind.Up, x, y + 24, PointerType.Touch);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, 0), (scrolled, none));
        Assert.Equal([At("a", 10, 12), At("a", 10, 12.5)], scene.Changes.Select(static change => change.After));
    }

    /// <summary>
    /// With 500 appointments in the week, no frame of a drag allocates, whether the pointer stays in a slot or came to another, and
    /// neither a move within a slot nor a move back to a slot the drag has been in does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 500 appointments of the week, a of them on Monday, 9:00 to 11:00, dragged. The target went through every slot it comes to. In the
    ///   second case, a is an occurrence of a series, and the release would ask which occurrences move.
    ///
    /// Steps:
    /// - 200 times, move a pixel within the slot and pump a frame.
    /// - 200 times, move to another slot, not measured, and pump a frame.
    /// - 200 times, move back and forth between two slots it has been in, and pump a frame.
    ///
    /// Expected:
    /// - Zero bytes in all three.
    /// </remarks>
    /// <param name="repeats">Whether the app tells the series of a.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Drag_FramesDoNotAllocate(bool repeats)
    {
        var random = new Random(1956);
        var data = new List<Appointment<string>> { At("a", 9, 11) };
        while (data.Count < 500)
        {
            double start = random.Next(0, 44) / 2.0;
            data.Add(At($"t{data.Count}", start, start + (random.Next(1, 4) / 2.0), random.Next(-1, 6)));
        }

        var first = new AppointmentDraft("a", data[0].Start, data[0].End, AllDay: false, null) { Recurrence = new(RecurrenceFrequency.Daily) };
        await using ScheduleScene scene = await ScheduleScene.StartAsync(data, options =>
            repeats ? options with { Series = one => one.Key == "a" ? new(first, Monday) : null, ChangeSeries = static _ => null } : options
        );
        (int x, int y) = scene.Middle("a");
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        for (int i = 0; i < 8; i++)
        {
            scene.App.Pointer.Move(x, y + ((i % 4) * 24));
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Stay(int i)
        {
            scene.App.Pointer.Move(x + (i & 1), y);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Come(int i) => scene.App.Pointer.Move(x, y + ((i & 3) * 24));

        void Back(int i)
        {
            scene.App.Pointer.Move(x, y + ((i & 1) * 24));
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        _ = PerformanceAssert.DoesNotAllocate(200, Stay);
        _ = PerformanceAssert.DoesNotAllocate(200, Come, _ => scene.App.Pump(TimeSpan.FromMilliseconds(16)));
        _ = PerformanceAssert.DoesNotAllocate(200, Back);
        scene.App.Pointer.Up();
    }

    // Without a content of the app's own, a box goes to the next appointment.
    private static ScheduleOptions<string> Reused(ScheduleOptions<string> options) => options with { Appointment = null };
}
