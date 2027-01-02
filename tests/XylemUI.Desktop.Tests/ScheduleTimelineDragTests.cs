using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Desktop.Tests.ScheduleScene;

namespace XylemUI.Desktop.Tests;

// The drag in a schedule's timeline (row SC9, design §13.1, "予定表のタイムライン", "選択とドラッグ") in a headless window of the "en"
// locale: the timeline of Monday 2000-01-03, 764 × 500 at the window's corner. The names take 160, and the time from 6:00 is 60 an
// hour, a slot of 30 minutes 30; the heads of the hours take 24, and a row of one line 36. The rows are those given to nobody, when an
// appointment is, then Ann (a), Bob (b), and Cid (c). The app keeps the appointments in a signal and takes each change unless the test
// says otherwise.
public sealed class ScheduleTimelineDragTests
{
    private const int Row = 36;

    // The place of 6:00 and the top of the first row.
    private const int Six = 160;
    private const int Top = 24;

    private static readonly ScheduleResource[] People = [new("a", "Ann"), new("b", "Bob"), new("c", "Cid")];

    /// <summary>
    /// A drag to another row gives the appointment that row's resource in place of the one it was held in; a row it is already in, and
    /// its own, change only the times; the row of nobody's takes the one held away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann and Bob, 9:00 to 10:00, and n of nobody, 12:00 to 13:00: the rows are nobody's, Ann, Bob, Cid.
    ///
    /// Steps:
    /// - Press m in Ann's row, move an hour to the right and to the row, and release.
    ///
    /// Expected:
    /// - One change, to 10:00 to 11:00, with the resources of the row. The focus is on the box held, in Ann's row, or where the drop took
    ///   Ann away, on the one in the row of the drop, or on Bob's where nobody's row took it.
    /// </remarks>
    /// <param name="rows">How many rows down from Ann's.</param>
    /// <param name="resources">The resources after, joined by commas.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(2, "c,b")]
    [InlineData(1, "a,b")]
    [InlineData(-1, "b")]
    [InlineData(0, "a,b")]
    public async Task Move_ToARow_GivesItsResource(int rows, string resources)
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a", "b"), At("n", 12, 13)]);
        (int x, int y) = Inside(scene, "m", 0);

        scene.Drag((x, y), (x + 60, y + (rows * Row)));

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal((At("m", 10, 11).Start, At("m", 10, 11).End), (change.After.Start, change.After.End));
        Assert.Equal(resources.Split(','), change.After.Resources);
        if (resources == "a,b")
        {
            Assert.Same(change.Before.Resources, change.After.Resources);
        }

        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        Assert.False(focused.IsNone);
        Assert.Equal(Boxes(scene, "m")[rows == 2 ? 1 : 0], scene.App.Tree.WindowBoxOf(focused));
    }

    /// <summary>
    /// An appointment of nobody's dropped on a row becomes that row's alone, and every box of an appointment moves with its times.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - n of nobody, 12:00 to 13:00; m of Ann and Bob, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Drag n to Bob's row, at the same times; drag m in Bob's row an hour to the right.
    ///
    /// Expected:
    /// - n is Bob's; both boxes of m are 60 to the right, in Ann's row and in Bob's, and the focus is on the one in Bob's row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Moves_GiveTheRowAndMoveEveryBox()
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a", "b"), At("n", 12, 13)]);
        (int x, int y) = Inside(scene, "n", 0);
        scene.Drag((x, y), (x, y + (2 * Row)));
        Rect[] before = Boxes(scene, "m");
        (x, y) = Inside(scene, "m", 1);
        scene.Drag((x, y), (x + 60, y));
        Rect[] after = Boxes(scene, "m");

        Assert.Equal(["b"], scene.Changes[0].After.Resources);
        Assert.Equal([before[0].X + 60, before[1].X + 60], after.Select(static box => box.X));
        Assert.Equal([before[0].Y, before[1].Y], after.Select(static box => box.Y));
        Assert.Equal(after[1], scene.App.Tree.WindowBoxOf(scene.App.Tree.MainWindow.Focus.Focused));
    }

    /// <summary>
    /// The app is asked once for each slot and each row the pointer comes to, and a row it refuses leaves the appointment as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann, 9:00 to 10:00; the app refuses any appointment of Cid's.
    ///
    /// Steps:
    /// - Press m; move right a pixel at a time for 60; move down a pixel at a time for two rows; read the cursor; release.
    ///
    /// Expected:
    /// - Asked about 9:30 and 10:00 in Ann's row, then Bob's and Cid's at 10:00; the cursor of a refused drop; no change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanChange_IsAskedOnceForEachPlace()
    {
        List<string> asked = [];
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")], options =>
            options with
            {
                CanChange = change =>
                {
                    asked.Add($"{change.After.Start:HH:mm} {string.Join(",", change.After.Resources)}");
                    return !change.After.Resources.Contains("c");
                },
            }
        );
        (int x, int y) = Inside(scene, "m", 0);

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        for (int i = 1; i <= 60; i++)
        {
            scene.App.Pointer.Move(x + i, y);
            scene.App.Pump(TimeSpan.Zero);
        }

        for (int i = 1; i <= 2 * Row; i++)
        {
            scene.App.Pointer.Move(x + 60, y + i);
            scene.App.Pump(TimeSpan.Zero);
        }

        CursorKind cursor = scene.Cursor();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["09:30 a", "10:00 a", "10:00 b", "10:00 c"], asked);
        Assert.Equal(CursorKind.NotAllowed, cursor);
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// The heading of a group takes no drop: it names no resource.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ann in no group, and Bob and Cid in Sales, whose heading is the row under Ann's; m of Ann, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Press m, move to the heading, read the cursor, and release.
    ///
    /// Expected:
    /// - The cursor of a refused drop; the app is not asked, and there is no change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Heading_TakesNoDrop()
    {
        int asked = 0;
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")], options =>
            options with
            {
                Resources = static () => [new("a", "Ann"), new("b", "Bob") { Group = "Sales" }, new("c", "Cid") { Group = "Sales" }],
                CanChange = _ =>
                {
                    asked++;
                    return true;
                },
            }
        );
        (int x, int y) = Inside(scene, "m", 0);

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 10);
        scene.App.Pointer.Move(x, y + Row);
        CursorKind cursor = scene.Cursor();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((CursorKind.NotAllowed, 0), (cursor, asked));
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// A folded group that a drag is held over stays folded and takes no drop (the owner's decision in Issue #2030).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ann in no group, and Bob and Cid in Sales, folded, whose heading is the row under Ann's; m of Ann, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Press m, move to the heading, hold there for 1.5 s of frames, read the cursor, and release.
    ///
    /// Expected:
    /// - Sales is still folded; the cursor of a refused drop; the app is not asked, and there is no change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FoldedGroup_HeldOver_StaysFolded()
    {
        int asked = 0;
        Signal<IReadOnlySet<string>> folded = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Sales" });
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")], options =>
            options with
            {
                Resources = static () => [new("a", "Ann"), new("b", "Bob") { Group = "Sales" }, new("c", "Cid") { Group = "Sales" }],
                CollapsedGroups = folded,
                CanChange = _ =>
                {
                    asked++;
                    return true;
                },
            }
        );
        (int x, int y) = Inside(scene, "m", 0);

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 10);
        scene.App.Pointer.Move(x, y + Row);
        for (int i = 0; i < 90; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        CursorKind cursor = scene.Cursor();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["Sales"], folded.Peek());
        Assert.Equal((CursorKind.NotAllowed, 0), (cursor, asked));
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// A drag of the left or the right edge changes the start or the end by the slots the pointer went, and the row stays the one the
    /// drag started in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Read the cursor over the edge; press 2 inside it, move by the amount and a row down, and release.
    ///
    /// Expected:
    /// - The cursor that resizes across; the times; Ann's alone.
    /// </remarks>
    /// <param name="isStart">Whether the drag holds the start.</param>
    /// <param name="by">How far across.</param>
    /// <param name="start">The start after, in hours.</param>
    /// <param name="end">The end after, in hours.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, 60, 9, 11)]
    [InlineData(true, -30, 8.5, 10)]
    [InlineData(false, -90, 9, 9.5)]
    public async Task Edge_ChangesTheLength_InItsRow(bool isStart, int by, double start, double end)
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")]);
        Rect box = Boxes(scene, "m")[0];
        int x = (int)(isStart ? box.X + 2 : box.X + box.Width - 2);
        int y = (int)(box.Y + (box.Height / 2));

        scene.App.Pointer.Move(x, y);
        CursorKind cursor = scene.Cursor();
        scene.Drag((x, y), (x + by, y + Row));

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal(CursorKind.ResizeEW, cursor);
        Assert.Equal((At("m", start, end).Start, At("m", start, end).End), (change.After.Start, change.After.End));
        Assert.Same(change.Before.Resources, change.After.Resources);
    }

    /// <summary>
    /// A drag over the free times of a row opens the editor for a new appointment of the row's resource, over the slots traced, which
    /// stay in that row when the pointer leaves it; one in the row of nobody's gives nobody.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - n of nobody, 7:00 to 8:00; the app opens its own editor.
    ///
    /// Steps:
    /// - Press a free time of the row at 11:00, move to 12:30 and a row down, and release.
    ///
    /// Expected:
    /// - One request, for 11:00 to 13:00 with the row's resources.
    /// </remarks>
    /// <param name="row">The row, from nobody's at 0.</param>
    /// <param name="resources">The resources, joined by commas.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(2, "b")]
    [InlineData(0, "")]
    public async Task Trace_OpensANewAppointmentOfTheRow(int row, string resources)
    {
        List<AppointmentRequest<string>> requests = [];
        await using ScheduleScene scene = await StartAsync([At("n", 7, 8)], options => options with { OpenEditor = requests.Add });
        int x = Six + (5 * 60) + 10;
        int y = Top + (row * Row) + (Row / 2);

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x + 45, y);
        scene.App.Pointer.Move(x + 90, y + Row);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        AppointmentRequest<string> request = Assert.Single(requests);
        Assert.Null(request.Existing);
        Assert.Equal((At("x", 11, 13).Start, At("x", 11, 13).End, false), (request.Draft.Start, request.Draft.End, request.Draft.AllDay));
        Assert.Equal(resources.Split(',', StringSplitOptions.RemoveEmptyEntries), request.Draft.Resources);
    }

    /// <summary>
    /// In the timeline of a month, a drag to another day and row changes the day and the resource and keeps the times; a trace over
    /// free days opens the editor for a new appointment of the whole days traced, of the row's resource.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The timeline of January 2000: m of Ann on Monday the 3rd, 9:00 to 10:00; n of Bob on the 4th, 9:00 to 10:00; the app opens its
    ///   own editor.
    ///
    /// Steps:
    /// - Drag m from its box to n's, by the distance between them.
    /// - Press Ann's row three days after m, move a day to the right, and release.
    ///
    /// Expected:
    /// - One change: m on the 4th, 9:00 to 10:00, of Bob.
    /// - One request: all of the 6th and the 7th, of Ann.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Month_MovesTheDay_AndTracesWholeDays()
    {
        List<AppointmentRequest<string>> requests = [];
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a"), Of(At("n", 9, 10, 1), "b")], options =>
            options with
            {
                View = Signal.Create(ScheduleView.TimelineMonth),
                OpenEditor = requests.Add,
            }
        );
        (int x, int y) = Inside(scene, "m", 0);
        (int nx, int ny) = Inside(scene, "n", 0);
        int day = nx - x;

        scene.Drag((x, y), (nx, ny));
        int free = x + (3 * day);
        scene.App.Pointer.Move(free, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(free + (day / 2), y);
        scene.App.Pointer.Move(free + day, y);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal((At("m", 9, 10, 1).Start, At("m", 9, 10, 1).End, false), (change.After.Start, change.After.End, change.After.AllDay));
        Assert.Equal(["b"], change.After.Resources);
        AppointmentRequest<string> request = Assert.Single(requests);
        Assert.Equal((AllDay("x", 3, 5).Start, AllDay("x", 3, 5).End, true), (request.Draft.Start, request.Draft.End, request.Draft.AllDay));
        Assert.Equal(["a"], request.Draft.Resources);
    }

    /// <summary>
    /// A drag does not turn an appointment of whole days into one of times, nor one of times into one of whole days.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The timeline of January 2000, with Ann's row: d, all of Monday the 3rd; t, the 3rd 9:00 to 10:00; n, the 4th 9:00 to 10:00.
    ///
    /// Steps:
    /// - Drag d, then t, by the distance from t's box to n's, in the row.
    ///
    /// Expected:
    /// - d is of all of the 4th; t is of the 4th 9:00 to 10:00, and not of whole days.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WholeDaysAndTimes_StayWhatTheyAre()
    {
        await using ScheduleScene scene = await StartAsync(
            [Of(AllDay("d", 0, 1), "a"), Of(At("t", 9, 10), "a"), Of(At("n", 9, 10, 1), "a")],
            options => options with { View = Signal.Create(ScheduleView.TimelineMonth) }
        );
        (int tx, int ty) = Inside(scene, "t", 0);
        (int nx, _) = Inside(scene, "n", 0);
        (int dx, int dy) = Inside(scene, "d", 0);
        int day = nx - tx;

        scene.Drag((dx, dy), (dx + day, dy));
        (tx, ty) = Inside(scene, "t", 0);
        scene.Drag((tx, ty), (tx + day, ty));

        Assert.Equal(2, scene.Changes.Count);
        Appointment<string> d = scene.Changes[0].After;
        Appointment<string> t = scene.Changes[1].After;
        Assert.Equal((AllDay("d", 1, 2).Start, AllDay("d", 1, 2).End, true), (d.Start, d.End, d.AllDay));
        Assert.Equal((At("t", 9, 10, 1).Start, At("t", 9, 10, 1).End, false), (t.Start, t.End, t.AllDay));
    }

    /// <summary>
    /// A finger drags an appointment to another row after a long press alone; a finger that moves at once changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Touch m, move an hour to the right and a row down at once, in six steps of 50 ms, and lift.
    /// - Touch m for 500 ms, move an hour to the right and a row down, and lift.
    ///
    /// Expected:
    /// - No change after the first; after the second, one change, to 10:00 to 11:00, of Bob.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Touch_MovesToARowAfterALongPress()
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")]);
        (int x, int y) = Inside(scene, "m", 0);
        scene.Send(PointerInputKind.Down, x, y, PointerType.Touch);
        for (int i = 1; i <= 6; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(50));
            scene.Send(PointerInputKind.Move, x + (10 * i), y + (6 * i), PointerType.Touch);
        }

        scene.App.Pump(TimeSpan.FromMilliseconds(300));
        scene.Send(PointerInputKind.Up, x + 60, y + Row, PointerType.Touch);
        _ = scene.App.PumpAndSettle();
        int none = scene.Changes.Count;

        (x, y) = Inside(scene, "m", 0);
        scene.Send(PointerInputKind.Down, x, y, PointerType.Touch);
        scene.App.Pump(TimeSpan.FromMilliseconds(500));
        scene.Send(PointerInputKind.Move, x + 60, y + Row, PointerType.Touch);
        scene.Send(PointerInputKind.Up, x + 60, y + Row, PointerType.Touch);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(0, none);
        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal((At("m", 10, 11).Start, At("m", 10, 11).End), (change.After.Start, change.After.End));
        Assert.Equal(["b"], change.After.Resources);
    }

    /// <summary>
    /// Enter on the slot opens the editor for a new appointment of the slot's row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No appointment; the app opens its own editor.
    ///
    /// Steps:
    /// - Press a free time of Bob's row at 11:00; press Enter.
    ///
    /// Expected:
    /// - One request, for 11:00 to 11:30 of Bob's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_OpensANewAppointmentOfTheSlotsRow()
    {
        List<AppointmentRequest<string>> requests = [];
        await using ScheduleScene scene = await StartAsync([], options => options with { OpenEditor = requests.Add });

        scene.App.Pointer.Click(Six + (5 * 60) + 10, Top + Row + (Row / 2));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        AppointmentRequest<string> request = Assert.Single(requests);
        Assert.Equal((At("x", 11, 11.5).Start, At("x", 11, 11.5).End), (request.Draft.Start, request.Draft.End));
        Assert.Equal(["b"], request.Draft.Resources);
    }

    /// <summary>
    /// Shift with Right and Left stretches the times from the slot in its row, and Enter opens them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No appointment; the app opens its own editor.
    ///
    /// Steps:
    /// - Press a free time of Bob's row at 11:00; press Shift with Right twice, then Shift with Left; press Enter.
    ///
    /// Expected:
    /// - One request, for 11:00 to 12:00 of Bob's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShiftArrows_StretchTheSlot_ThatEnterOpens()
    {
        List<AppointmentRequest<string>> requests = [];
        await using ScheduleScene scene = await StartAsync([], options => options with { OpenEditor = requests.Add });

        scene.App.Pointer.Click(Six + (5 * 60) + 10, Top + Row + (Row / 2));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        AppointmentRequest<string> request = Assert.Single(requests);
        Assert.Equal((At("x", 11, 12).Start, At("x", 11, 12).End), (request.Draft.Start, request.Draft.End));
        Assert.Equal(["b"], request.Draft.Resources);
    }

    /// <summary>
    /// When the app changes the dragged appointment during the drag, a slot the pointer comes back to gives the changed appointment,
    /// not the one the drag made there before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Press m; move 60 pixels right, then 90; the app renames m to m2; move back to 60 and release.
    ///
    /// Expected:
    /// - One change, whose appointment is m2, moved from 9:00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DataChange_DuringTheDrag_GivesTheChangedAppointment()
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")]);
        (int x, int y) = Inside(scene, "m", 0);

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x + 60, y);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        scene.App.Pointer.Move(x + 90, y);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        scene.Data.Set([Of(At("m", 9, 10), "a") with { Title = "m2" }]);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        scene.App.Pointer.Move(x + 60, y);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        Appointment<string> after = Assert.Single(scene.Changes).After;

        Assert.Equal("m2", after.Title);
        Assert.NotEqual(new DateTime(2000, 1, 3, 9, 0, 0), after.Start);
    }

    /// <summary>
    /// A release where the drag started, or on the same slot of the same row, asks for no change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Press m, move a row down and an hour across, come back to 10 pixels from the press, and release.
    ///
    /// Expected:
    /// - No change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SamePlace_ChangesNothing()
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")]);
        (int x, int y) = Inside(scene, "m", 0);

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x + 60, y + Row);
        scene.App.Pointer.Move(x + 10, y);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// After a drag that comes back to its place, the start of the same appointment still drags.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann, 9:00 to 10:00; the app is asked about every change.
    ///
    /// Steps:
    /// - Press m, move half an hour across, then an hour across and a row down, come back to the press, and release. Then hold m's
    ///   start, move half an hour earlier, then an hour earlier.
    ///
    /// Expected:
    /// - The app was asked about 8:30 and then 8:00 as m's start.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Start_AfterADragBack_StillDrags()
    {
        List<string> asked = [];
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")], options =>
            options with
            {
                CanChange = change =>
                {
                    asked.Add($"{change.After.Start:HH:mm}");
                    return true;
                },
            }
        );
        (int x, int y) = Inside(scene, "m", 0);
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x + 30, y);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pointer.Move(x + 60, y + Row);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        asked.Clear();

        Rect box = Boxes(scene, "m")[0];
        int at = (int)box.X + 2;
        scene.App.Pointer.Move(at, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(at - 30, y);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pointer.Move(at - 60, y);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["08:30", "08:00"], asked);
    }

    /// <summary>
    /// Near the right and the bottom edges, the rows scroll along the time and down at once; a resize scrolls only along the time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 30 resources; m of the first, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Press m, move to 5 from the right and the bottom edges, and let half a second go; release with Escape first. Then, in a new
    ///   schedule of the same, hold the right edge of m and do the same.
    ///
    /// Expected:
    /// - m's box went left and up; then only left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Edges_ScrollBothWays()
    {
        static Task<ScheduleScene> Many() =>
            StartAsync([Of(At("m", 9, 10), "0")], options =>
                options with
                {
                    Resources = static () => [.. Enumerable.Range(0, 30).Select(static i => new ScheduleResource($"{i}", $"P{i}"))],
                }
            );

        Rect before;
        Rect moved;
        await using (ScheduleScene scene = await Many())
        {
            before = Boxes(scene, "m")[0];
            moved = Scroll(scene, (int)(before.X + 20), (int)(before.Y + (before.Height / 2)));
        }

        Rect resized;
        await using (ScheduleScene scene = await Many())
        {
            resized = Scroll(scene, (int)(before.X + before.Width - 2), (int)(before.Y + (before.Height / 2)));
        }

        Assert.True(moved.X < before.X && moved.Y < before.Y, $"{before} to {moved}");
        Assert.True(resized.X < before.X && resized.Y == before.Y, $"{before} to {resized}");
    }

    /// <summary>
    /// A frame of a drag that comes to no other slot or row allocates nothing, and neither does one that comes back to a slot and a row
    /// the target has been in, nor the move back itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 60 resources, each with 6 appointments on the day; m of the first two, 9:00 to 10:00, dragged. The target went through every
    ///   slot and row it comes to.
    ///
    /// Steps:
    /// - 200 times, move a pixel within the slot and pump a frame.
    /// - 200 times, move to another slot or row, not measured, and pump a frame.
    /// - 200 times, move back and forth between two slots it has been in, and pump a frame.
    ///
    /// Expected:
    /// - Zero bytes in all three.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_FramesDoNotAllocate()
    {
        var random = new Random(2030);
        var data = new List<Appointment<string>> { Of(At("m", 9, 10), "0", "1") };
        for (int i = 0; data.Count < 361; i++)
        {
            double start = random.Next(0, 44) / 2.0;
            data.Add(Of(At($"t{i}", start, start + (random.Next(1, 4) / 2.0)), $"{i % 60}"));
        }

        await using ScheduleScene scene = await StartAsync(data, options =>
            options with
            {
                Resources = static () => [.. Enumerable.Range(0, 60).Select(static i => new ScheduleResource($"{i}", $"P{i}"))],
            }
        );
        (int x, int y) = Inside(scene, "m", 0);
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        for (int i = 0; i < 8; i++)
        {
            scene.App.Pointer.Move(x + ((i % 4) * 30), y + ((i / 4) * Row));
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Stay(int i)
        {
            scene.App.Pointer.Move(x + (i & 1), y);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Come(int i) => scene.App.Pointer.Move(x + ((i & 3) * 30), y + (((i >> 2) & 1) * Row));

        void Back(int i)
        {
            scene.App.Pointer.Move(x + ((i & 1) * 30), y);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        _ = PerformanceAssert.DoesNotAllocate(200, Stay);
        _ = PerformanceAssert.DoesNotAllocate(200, Come, _ => scene.App.Pump(TimeSpan.FromMilliseconds(16)));
        _ = PerformanceAssert.DoesNotAllocate(200, Back);
        scene.App.Pointer.Up();
    }

    // The timeline of a day with Ann, Bob, and Cid.
    private static Task<ScheduleScene> StartAsync(
        IReadOnlyList<Appointment<string>> data,
        Func<ScheduleOptions<string>, ScheduleOptions<string>>? options = null
    ) => ScheduleScene.StartAsync(data, given =>
        {
            ScheduleOptions<string> timeline = given with { View = Signal.Create(ScheduleView.TimelineDay), Resources = static () => People };
            return options?.Invoke(timeline) ?? timeline;
        });

    private static Appointment<string> Of(Appointment<string> appointment, params string[] resources) => appointment with { Resources = resources };

    // The boxes of an appointment, one in each of its rows, from the top.
    private static Rect[] Boxes(ScheduleScene scene, string title) =>
        [
            .. scene
                .App.FindByRole(SemanticsRole.ListItem)
                .Where(e => scene.App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal))
                .Select(e => scene.App.Tree.WindowBoxOf(e.Node))
                .OrderBy(static box => box.Y),
        ];

    private static (int X, int Y) Inside(ScheduleScene scene, string title, int row)
    {
        Rect box = Boxes(scene, title)[row];
        return ((int)(box.X + (box.Width / 4)), (int)(box.Y + (box.Height / 2)));
    }

    /// <summary>
    /// A schedule's first drag to an edge allocates no more than a later one: the scroll at the edge is made with the schedule, not in
    /// that frame (review of PR #2358). Both moves come to a cell and a row the drag has not been in, whose appointment each makes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 30 resources; m of the first, 9:00 to 10:00; a new schedule. The window's animation list has had a thing in it, which grows
    ///   it once for the window.
    /// - Another schedule of the same kind went through the steps before, which makes what the process makes once: run alone, the first
    ///   drag of the process allocated 88 bytes more (Issue #2557).
    ///
    /// Steps:
    /// - Press m, move it 10 and pump a frame; end a background GC in progress (<see cref="PerformanceAssert.EndBackgroundGc"/>); move
    ///   near the right and the bottom edges, measured; pump 2 frames, which scroll a little;
    ///   Escape and release.
    /// - The same again.
    ///
    /// Expected:
    /// - The two moves to the edges allocate the same; the first drag scrolled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstDragToAnEdge_AllocatesAsALaterOne()
    {
        await using (ScheduleScene other = await StartOfThirty())
        {
            _ = ToTheEdges(other);
        }

        await using ScheduleScene scene = await StartOfThirty();
        Rect before = Boxes(scene, "m")[0];
        long first = ToTheEdges(scene);
        Rect moved = Boxes(scene, "m")[0];
        long later = ToTheEdges(scene);

        Assert.Equal(later, first);
        Assert.True(moved.X < before.X, $"{before} to {moved}");

        static async Task<ScheduleScene> StartOfThirty()
        {
            ScheduleScene made = await StartAsync([Of(At("m", 9, 10), "0")], options =>
                options with
                {
                    Resources = static () => [.. Enumerable.Range(0, 30).Select(static i => new ScheduleResource($"{i}", $"P{i}"))],
                }
            );
            var warm = new Idle();
            made.App.Tree.MainWindow.Animations.Add(warm);
            made.App.Tree.MainWindow.Animations.Remove(warm);
            return made;
        }

        static long ToTheEdges(ScheduleScene scene)
        {
            (int x, int y) = Inside(scene, "m", 0);
            scene.App.Pointer.Move(x, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(x + 10, y + 10);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            PerformanceAssert.EndBackgroundGc();
            long start = GC.GetAllocatedBytesForCurrentThread();
            scene.App.Pointer.Move(764 - 5, 500 - 5);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            _ = scene.App.Keyboard.Press(Key.Escape);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
            return bytes;
        }
    }

    // A thing for the window's animation list that ends at once.
    private sealed class Idle : Ticking
    {
        internal override bool Tick(TimeSpan now) => false;
    }

    // Presses at a place, moves near the right and the bottom edges, waits half a second, and cancels: where the first box of m is then.
    private static Rect Scroll(ScheduleScene scene, int x, int y)
    {
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x + 10, y + 10);
        scene.App.Pointer.Move(764 - 5, 500 - 5);
        for (int i = 0; i < 30; i++)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        Rect box = Boxes(scene, "m")[0];
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        return box;
    }
}
