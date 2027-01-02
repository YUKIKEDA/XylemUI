using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Desktop.Tests.ScheduleScene;

namespace XylemUI.Desktop.Tests;

// The drag in a schedule's columns of resources (row SC12, design §13.1, "予定表の列の表示", "ドラッグ") in a headless window of the
// "en" locale: the schedule is 764 × 500 at the window's corner. The hours' labels take 64, which leaves the columns 700, and an hour is
// 48, a slot of 30 minutes 24. The columns are those given to nobody, when an appointment is, then Ann (a), Bob (b), and Cid (c). The app
// keeps the appointments in a signal and takes each change unless the test says otherwise.
public sealed class ScheduleColumnsDragTests
{
    private const int Axis = 64;
    private const int Hour = 48;
    private const int Right = 764;

    private static readonly ScheduleResource[] People = [new("a", "Ann"), new("b", "Bob"), new("c", "Cid")];

    // Ten resources in a day take 1,200 at their least width, 120, of which 700 show: the columns scroll by 500.
    private static readonly ScheduleResource[] Many = [.. Enumerable.Range(0, 10).Select(static i => new ScheduleResource($"{i}", $"P{i}"))];

    /// <summary>
    /// A drag to another column gives the appointment that column's resource in place of the one it was held in; a resource it has, and
    /// its own, change only the times; the column of nobody's takes the one held away. Every box of it moves with its times.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day with m of Ann and Bob, 9:00 to 10:00, and n of nobody, 9:00 to 10:00: the columns are nobody's, Ann, Bob, and Cid.
    ///
    /// Steps:
    /// - Press m in Ann's column, move an hour down and to the column; count the targets; release.
    ///
    /// Expected:
    /// - One target. One change, to 10:00 to 11:00, with the resources of the column. Each box of m is then an hour down, and the
    ///   focus is on the one held, in Ann's column, or where the drop took Ann away, on the one in the column of the drop, or on
    ///   Bob's where nobody's column took it.
    /// </remarks>
    /// <param name="columns">How many columns to the right of Ann's.</param>
    /// <param name="resources">The resources after, joined by commas.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(2, "c,b")]
    [InlineData(1, "a,b")]
    [InlineData(-1, "b")]
    [InlineData(0, "a,b")]
    public async Task Move_ToAColumn_GivesItsResource(int columns, string resources)
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a", "b"), At("n", 9, 10)]);
        int width = 700 / 4;
        Rect held = Boxes(scene, "m")[0];
        (int x, int y) = Middle(held);

        Hold(scene, (x, y), (x + (columns * width), y + Hour));
        int targets = scene.Targets().Count;
        float[] dimmed = [.. BoxesOf(scene, "m").Select(scene.OpacityOf)];
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal(1, targets);
        Assert.Equal([0.4f, 0.4f], dimmed);
        Assert.Equal((At("m", 10, 11).Start, At("m", 10, 11).End), (change.After.Start, change.After.End));
        Assert.Equal(resources.Split(','), change.After.Resources);
        Rect[] after = Boxes(scene, "m");
        Assert.Equal(change.After.Resources.Count, after.Length);
        Assert.All(after, box => Assert.Equal(held.Y + Hour, box.Y));
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        Assert.False(focused.IsNone);
        Assert.Equal(after[columns == 2 ? 1 : 0], scene.App.Tree.WindowBoxOf(focused));
    }

    /// <summary>
    /// A drag to another resource's column of another day changes both, in either order of the columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days of Ann, Bob, and Cid: m of Ann on Monday, 9:00 to 10:00, and n of Cid on Tuesday, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Drag m to n's column, an hour up.
    ///
    /// Expected:
    /// - m is Cid's on Tuesday, 8:00 to 9:00.
    /// </remarks>
    /// <param name="order">The order of the columns.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ScheduleResourceLayout.DaysFirst)]
    [InlineData(ScheduleResourceLayout.ResourcesFirst)]
    public async Task Move_ChangesTheDayAndTheResource(ScheduleResourceLayout order)
    {
        await using ScheduleScene scene = await StartAsync(
            [Of(At("m", 9, 10), "a"), Of(At("n", 9, 10, 1), "c")],
            options => options with { ResourceLayout = order },
            days: 2
        );
        (int x, int y) = Middle(Boxes(scene, "n")[0]);

        scene.Drag(Middle(Boxes(scene, "m")[0]), (x, y - Hour));

        Assert.Equal([Of(At("m", 8, 9, 1), "c")], scene.Changes.Select(static change => change.After), Same);
    }

    /// <summary>
    /// The app is asked once for each slot and each column the pointer comes to, and a column it refuses leaves the appointment as it
    /// was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - m of Ann, 9:00 to 10:00; the app refuses any appointment of Cid's.
    ///
    /// Steps:
    /// - Press m; move down a pixel at a time for an hour; move right to Cid's column by steps of 10; read the cursor; release.
    ///
    /// Expected:
    /// - Asked about 9:30 and 10:00 in Ann's column, then Bob's and Cid's at 10:00; the cursor of a refused drop; no change.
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
        (int x, int y) = Middle(Boxes(scene, "m")[0]);

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        for (int i = 1; i <= Hour; i++)
        {
            scene.App.Pointer.Move(x, y + i);
            scene.App.Pump(TimeSpan.Zero);
        }

        for (int i = 0; i <= 466; i += 10)
        {
            scene.App.Pointer.Move(x + i, y + Hour);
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
    /// A folded group's column and the heading of an open group take no drop, and the group stays as it is however long the pointer is
    /// there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ann in no group, Bob and Cid in Sales; m of Ann, 9:00 to 10:00. Sales is folded in one case.
    ///
    /// Steps:
    /// - Press m, move an hour down, then to the folded column, or to the heading of Sales, which is under the day's; wait 2 s; read the cursor; release.
    ///
    /// Expected:
    /// - The cursor of a refused drop; the app is not asked about it; no change; Sales as folded as before.
    /// </remarks>
    /// <param name="folded">Whether Sales is folded.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Group_TakesNoDrop(bool folded)
    {
        int asked = 0;
        Signal<IReadOnlySet<string>> collapsed = Signal.Create<IReadOnlySet<string>>(new HashSet<string>(folded ? ["Sales"] : []));
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a"), Of(At("n", 9, 10), "b")], options =>
            options with
            {
                Resources = static () => [new("a", "Ann"), new("b", "Bob") { Group = "Sales" }, new("c", "Cid") { Group = "Sales" }],
                CollapsedGroups = collapsed,
                CanChange = _ =>
                {
                    asked++;
                    return true;
                },
            }
        );
        (int x, int y) = Middle(Boxes(scene, "m")[0]);

        Hold(scene, (x, y), (x, y + Hour));
        asked = 0;
        scene.App.Pointer.Move(Right - 100, folded ? y : 36);
        scene.App.Pump(TimeSpan.FromSeconds(2));
        CursorKind cursor = scene.Cursor();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((CursorKind.NotAllowed, 0), (cursor, asked));
        Assert.Empty(scene.Changes);
        Assert.Equal(folded ? 1 : 0, collapsed.Peek().Count);
    }

    /// <summary>
    /// A drag of an edge changes the start or the end by the slots and the days the pointer went, and the resource stays, over another
    /// one's column too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days of Ann, Bob, and Cid, the days first; m of Ann on Monday, 9:00 to 11:00.
    ///
    /// Steps:
    /// - Read the cursor over the edge; press 2 inside it, move by the amount down and by columns to the right, and release.
    ///
    /// Expected:
    /// - The cursor that resizes down; the times, a day later for a column of Tuesday; Ann's alone.
    /// </remarks>
    /// <param name="isStart">Whether the drag holds the start.</param>
    /// <param name="by">How far down.</param>
    /// <param name="columns">How many columns to the right.</param>
    /// <param name="start">The start after, in hours.</param>
    /// <param name="end">The end after, in hours.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, Hour, 1, 9, 12)]
    [InlineData(true, -Hour / 2, 2, 8.5, 11)]
    [InlineData(false, 0, 4, 9, 35)]
    public async Task Edge_ChangesTheTimes_OfItsResource(bool isStart, int by, int columns, double start, double end)
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 11), "a")], days: 2);
        Rect box = Boxes(scene, "m")[0];
        int x = (int)(box.X + (box.Width / 2));
        int y = (int)(isStart ? box.Y + 2 : box.Y + box.Height - 2);

        scene.App.Pointer.Move(x, y);
        CursorKind cursor = scene.Cursor();
        scene.Drag((x, y), (x + (columns * 700 / 6), y + by));

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal(CursorKind.ResizeNS, cursor);
        Assert.Equal((At("m", start, end).Start, At("m", start, end).End), (change.After.Start, change.After.End));
        Assert.Same(change.Before.Resources, change.After.Resources);
    }

    /// <summary>
    /// A drag over the free times of a column opens the editor for a new appointment of the column's resource, over the slots traced,
    /// which show in that column and stay there when the pointer is over another resource's; one in the column of nobody's gives nobody.
    /// So does a second press on a free time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day with n of nobody, 7:00 to 8:00; the app opens its own editor.
    ///
    /// Steps:
    /// - Press the column at 11:00, move to 12:30 and a column to the right; release. Press the column twice at 9:00.
    ///
    /// Expected:
    /// - Requests for 11:00 to 13:00 and for 9:00 to 9:30, with the column's resources.
    /// </remarks>
    /// <param name="column">The column, from nobody's at 0.</param>
    /// <param name="resources">The resources, joined by commas.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(2, "b")]
    [InlineData(0, "")]
    public async Task Trace_OpensANewAppointmentOfTheColumn(int column, string resources)
    {
        List<AppointmentRequest<string>> requests = [];
        List<Element> ranges = [];
        var dress = new ScheduleDress(
            (node, part) =>
            {
                if (part == SchedulePart.Range)
                {
                    ranges.Add(node);
                }
            }
        );
        await using ScheduleScene scene = await StartAsync([At("n", 7, 8)], options => options with { OpenEditor = requests.Add }, dress: dress);
        int x = Axis + (column * 175) + 80;
        int seven = (int)Boxes(scene, "n")[0].Y;
        int y = seven + (4 * Hour) + 10;

        Hold(scene, (x, y), (x + 175, y + (3 * Hour / 2)));
        _ = scene.App.PumpAndSettle();
        Rect traced = Assert.Single(ranges.Select(range => scene.App.Tree.WindowBoxOf(range.Node)), static box => box.Height > 0);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        y = seven + (2 * Hour) + 10;
        scene.App.Pointer.Click(x, y);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((Axis + (column * 175), 175f, seven + (4 * Hour), 2f * Hour), (traced.X, traced.Width, traced.Y, traced.Height));
        Assert.Equal(
            [(At("x", 11, 13).Start, At("x", 11, 13).End), (At("x", 9, 9.5).Start, At("x", 9, 9.5).End)],
            requests.Select(static request => (request.Draft.Start, request.Draft.End))
        );
        Assert.All(requests, request => Assert.Equal(resources.Split(',', StringSplitOptions.RemoveEmptyEntries), request.Draft.Resources));
    }

    /// <summary>
    /// In the row of whole days, a trace and a second press open the editor for whole days of the column's resource, and the trace stays
    /// in the row when the pointer leaves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days of Ann, Bob, and Cid, in either order of the columns; the app opens its own editor.
    ///
    /// Steps:
    /// - Press Bob's column of Monday in the row, move to his of Tuesday and 200 down, and release. Press Bob's of Tuesday twice.
    ///
    /// Expected:
    /// - Requests for all of both days, and for all of Tuesday, of Bob.
    /// </remarks>
    /// <param name="order">The order of the columns.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ScheduleResourceLayout.DaysFirst)]
    [InlineData(ScheduleResourceLayout.ResourcesFirst)]
    public async Task Trace_OfWholeDays_IsOfTheResource(ScheduleResourceLayout order)
    {
        List<AppointmentRequest<string>> requests = [];
        await using ScheduleScene scene = await StartAsync(
            [],
            options => options with { OpenEditor = requests.Add, ResourceLayout = order },
            days: 2
        );
        bool days = order == ScheduleResourceLayout.DaysFirst;
        (int monday, int tuesday) = ((int)(Axis + ((days ? 1.5 : 2.5) * 700 / 6)), (int)(Axis + ((days ? 4.5 : 3.5) * 700 / 6)));
        const int Y = 60;

        Hold(scene, (monday, Y), (tuesday, Y + 200));
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(tuesday, Y);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            [(AllDay("x", 0, 2).Start, AllDay("x", 0, 2).End, true), (AllDay("x", 1, 2).Start, AllDay("x", 1, 2).End, true)],
            requests.Select(static request => (request.Draft.Start, request.Draft.End, request.Draft.AllDay))
        );
        Assert.All(requests, static request => Assert.Equal(["b"], request.Draft.Resources));
    }

    /// <summary>
    /// The target of an appointment of whole days is a bar for each of them where the days come first, and one where the resources do;
    /// dropped on the hours, it gets a time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three days of Ann, Bob, and Cid: d of Ann, all of Monday and Tuesday.
    ///
    /// Steps:
    /// - Press d in Monday's column and move to Bob's of Tuesday; count the targets; release. Drag it from there down into the hours.
    ///
    /// Expected:
    /// - Two targets with the days first, one with the resources first. d is Bob's from Tuesday to Wednesday, then is not of whole days.
    /// </remarks>
    /// <param name="order">The order of the columns.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ScheduleResourceLayout.DaysFirst)]
    [InlineData(ScheduleResourceLayout.ResourcesFirst)]
    public async Task WholeDays_ShowABarInEachDay(ScheduleResourceLayout order)
    {
        await using ScheduleScene scene = await StartAsync(
            [Of(AllDay("d", 0, 2), "a")],
            options => options with { ResourceLayout = order, ResourceMinWidth = 40 },
            days: 3
        );
        bool days = order == ScheduleResourceLayout.DaysFirst;
        Rect box = Boxes(scene, "d")[0];
        int y = (int)(box.Y + (box.Height / 2));
        int to = Axis + (int)((days ? 4.5 : 4.5) * 700 / 9);

        Hold(scene, ((int)(box.X + 30), y), (to, y));
        int targets = scene.Targets().Count;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        scene.Drag((to, y), (to, y + 150));

        Assert.Equal(days ? 2 : 1, targets);
        Assert.Equal(2, scene.Changes.Count);
        Assert.Equal(Of(AllDay("d", 1, 3), "b"), scene.Changes[0].After, Same);
        Assert.False(scene.Changes[1].After.AllDay);
        Assert.Equal(["b"], scene.Changes[1].After.Resources);
    }

    /// <summary>
    /// At a side edge the columns scroll first; only a second after they have scrolled to the end do the days turn, however long the
    /// hours still scroll, and the columns keep their place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of ten resources, which scroll by 500 across; m of the second, 9:00 to 10:00, and z of the last.
    ///
    /// Steps:
    /// - Drag m to 5 inside the right edge, or to its bottom corner, and pump frames of 16 ms until z has stopped moving across; then
    ///   for 900 ms; then for 160 ms; release.
    ///
    /// Expected:
    /// - The scroll takes some frames, and Monday shows until the 160 ms, which show Tuesday. m is the last resource's on Tuesday, and
    ///   in the corner, some hours later too.
    /// </remarks>
    /// <param name="corner">Whether the pointer is in the corner.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SideEdge_ScrollsThenTurnsTheDays(bool corner)
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 1, 2), "1"), Of(At("z", 1, 2, 1), "9")], options =>
            options with
            {
                Resources = static () => Many,
                InitialTime = TimeOnly.MinValue,
                HourHeight = 200,
            }
        );
        (int x, int y) = Middle(Boxes(scene, "m")[0]);
        Hold(scene, (x, y), (Right - 5, corner ? 495 : y));
        int frames = 0;
        float at = float.NaN;
        float before = HeadOf(scene, "P5");
        while (frames < 5 || (at != before && frames < 600))
        {
            at = before;
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            before = HeadOf(scene, "P5");
            frames++;
        }

        DateOnly scrolled = scene.Date.Peek();
        PumpFor(scene, 900);
        DateOnly waited = scene.Date.Peek();
        PumpFor(scene, 160);
        DateOnly turned = scene.Date.Peek();
        float kept = HeadOf(scene, "P5");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.True(frames > 20, $"{frames} frames");
        Assert.Equal((Monday, Monday, Monday.AddDays(1)), (scrolled, waited, turned));
        Assert.Equal(before, kept);
        Appointment<string> after = Assert.Single(scene.Changes).After;
        Assert.Equal(["9"], after.Resources);
        Assert.Equal(Monday.AddDays(1), DateOnly.FromDateTime(after.Start));
        Assert.Equal(corner, after.Start.Hour >= 4);
        Assert.Equal("m", scene.Focused.Name![..1]);
    }

    /// <summary>
    /// A trace scrolls at a side edge, and never turns the days.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of ten resources, which scroll across; the app opens its own editor.
    ///
    /// Steps:
    /// - Press a free time of the second resource, move to 5 inside the right edge, and pump frames for 5 s; release.
    ///
    /// Expected:
    /// - The columns scrolled to the end; the date is the same; the request is of the second resource.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Trace_TurnsNoDays()
    {
        List<AppointmentRequest<string>> requests = [];
        await using ScheduleScene scene = await StartAsync([], options => options with { Resources = static () => Many, OpenEditor = requests.Add });
        float before = HeadOf(scene, "P5");
        Hold(scene, (Axis + 180, 300), (Right - 5, 300));
        PumpFor(scene, 5000);
        float after = HeadOf(scene, "P5");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(500, before - after, 0.5f);
        Assert.Equal(Monday, scene.Date.Peek());
        Assert.Equal(["1"], Assert.Single(requests).Draft.Resources);
    }

    /// <summary>
    /// A long press selects an appointment and leaves handles on the box it held alone, whose drag changes the length; the box of its
    /// other resource has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day with m of Ann and Cid, 9:00 to 11:00.
    ///
    /// Steps:
    /// - Touch m in Cid's column for 500 ms and lift. Touch 10 below Ann's box, where a handle would be, move 24 down, and lift. Touch
    ///   the same place of Cid's box, move 24 down, and lift.
    ///
    /// Expected:
    /// - No change but the last: 9:00 to 11:30, of Ann and Cid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Touch_HasHandlesOnTheBoxHeldAlone()
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 11), "a", "c")]);
        Rect[] boxes = Boxes(scene, "m");
        (int x, int y) = Middle(boxes[1]);
        scene.Send(PointerInputKind.Down, x, y, PointerType.Touch);
        scene.App.Pump(TimeSpan.FromMilliseconds(500));
        scene.Send(PointerInputKind.Up, x, y, PointerType.Touch);
        _ = scene.App.PumpAndSettle();
        int none = scene.Changes.Count;
        Handle(boxes[0]);
        int other = scene.Changes.Count;
        Handle(boxes[1]);

        Assert.Equal((0, 0), (none, other));
        Assert.Equal([Of(At("m", 9, 11.5), "a", "c")], scene.Changes.Select(static change => change.After), Same);

        void Handle(Rect box)
        {
            (int hx, int hy) = ((int)(box.X + box.Width) - 16, (int)(box.Y + box.Height) + 10);
            scene.Send(PointerInputKind.Down, hx, hy, PointerType.Touch);
            scene.Send(PointerInputKind.Move, hx, hy + 24, PointerType.Touch);
            scene.Send(PointerInputKind.Up, hx, hy + 24, PointerType.Touch);
            _ = scene.App.PumpAndSettle();
        }
    }

    /// <summary>
    /// When the app gives other resources during a drag, the column that is then under the pointer has the target.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of Ann, Bob, and Cid, with m of Ann.
    ///
    /// Steps:
    /// - Press m, and move to the middle of Bob's column. The app takes Ann away. Release.
    ///
    /// Expected:
    /// - m, whose resource has no column then, makes the one of nobody's: three columns, and the pointer over the second, Bob's. The
    ///   target is in it, and m is Bob's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Resources_ChangedDuringTheDrag_DecideAgain()
    {
        Signal<IReadOnlyList<ScheduleResource>> people = Signal.Create<IReadOnlyList<ScheduleResource>>(People);
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")], options => options with { Resources = () => people.Get() });
        (int x, int y) = Middle(Boxes(scene, "m")[0]);
        Hold(scene, (x, y), (Axis + 360, y));
        people.Set([new("b", "Bob"), new("c", "Cid")]);
        scene.App.Pump(TimeSpan.FromMilliseconds(16));
        float target = Assert.Single(scene.Targets()).X;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(Axis + (700 / 3f), target, 2f);
        Assert.Equal(["b"], Assert.Single(scene.Changes).After.Resources);
    }

    /// <summary>
    /// No column of nobody's comes during a drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of Ann, Bob, and Cid, with m of Ann.
    ///
    /// Steps:
    /// - Press m and move an hour down; count the columns; press Escape and release.
    ///
    /// Expected:
    /// - Three columns; no target and no change after Escape.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_MakesNoColumn_AndEscapeEndsIt()
    {
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")]);
        (int x, int y) = Middle(Boxes(scene, "m")[0]);
        Hold(scene, (x, y), (x, y + Hour));
        scene.App.Pump(TimeSpan.Zero);
        int columns = scene.App.FindByRole(SemanticsRole.List).Count;
        _ = scene.App.Keyboard.Press(Key.Escape);
        int targets = scene.Targets().Count;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((3, 0), (columns, targets));
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// Shift and the arrows down and up stretch the times from the slot, which Enter opens for the slot's resource; Shift and the arrows
    /// across do nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days of Ann, Bob, and Cid; the app opens its own editor.
    ///
    /// Steps:
    /// - Press Bob's column of Monday; press Shift with Down three times, Up once, and Right once; read the slot's name; press Enter.
    ///
    /// Expected:
    /// - The name has the three slots' times; one request for them, of Bob.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShiftArrows_StretchTheTimes()
    {
        List<AppointmentRequest<string>> requests = [];
        await using ScheduleScene scene = await StartAsync([Of(At("m", 9, 10), "a")], options => options with { OpenEditor = requests.Add }, days: 2);
        scene.App.Pointer.Click(Axis + 175, (int)Boxes(scene, "m")[0].Y + 5);
        _ = scene.App.PumpAndSettle();
        foreach (Key key in (Key[])[Key.Down, Key.Down, Key.Down, Key.Up, Key.Right])
        {
            _ = scene.App.Keyboard.Press(key, KeyModifiers.Shift);
            _ = scene.App.PumpAndSettle();
        }

        string name = scene.Focused.Name!;
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("9:00\u2009–\u200910:30\u202fAM, Monday, January 3, 2000", name);
        AppointmentRequest<string> request = Assert.Single(requests);
        Assert.Equal((At("x", 9, 10.5).Start, At("x", 9, 10.5).End), (request.Draft.Start, request.Draft.End));
        Assert.Equal(["b"], request.Draft.Resources);
    }

    /// <summary>
    /// A frame of a drag that comes to no other slot or column allocates nothing, and neither does one that comes back to a slot and a
    /// column the target has been in, nor the move back itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 60 resources, each with 6 appointments on the day; m of the first two, 9:00 to 10:00, dragged. The target went through every
    ///   slot and column it comes to.
    ///
    /// Steps:
    /// - 200 times, move a pixel within the slot and pump a frame.
    /// - 200 times, move to another slot or column, not measured, and pump a frame.
    /// - 200 times, move back and forth between two columns it has been in, and pump a frame.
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
        (int x, int y) = Middle(Boxes(scene, "m")[0]);
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        for (int i = 0; i < 16; i++)
        {
            Come(i);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Stay(int i)
        {
            scene.App.Pointer.Move(x + (i & 1), y);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Come(int i) => scene.App.Pointer.Move(x + (((i >> 2) & 1) * 120), y + ((i & 3) * 24));

        void Back(int i)
        {
            scene.App.Pointer.Move(x + ((i & 1) * 120), y);
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        _ = PerformanceAssert.DoesNotAllocate(200, Stay);
        _ = PerformanceAssert.DoesNotAllocate(200, Come, _ => scene.App.Pump(TimeSpan.FromMilliseconds(16)));
        _ = PerformanceAssert.DoesNotAllocate(200, Back);
        scene.App.Pointer.Up();
    }

    // The columns of Ann, Bob, and Cid in a number of days from Monday.
    private static Task<ScheduleScene> StartAsync(
        IReadOnlyList<Appointment<string>> data,
        Func<ScheduleOptions<string>, ScheduleOptions<string>>? options = null,
        int days = 1,
        ScheduleDress? dress = null
    ) =>
        ScheduleScene.StartAsync(
            data,
            given =>
            {
                ScheduleOptions<string> columns = given with
                {
                    View = Signal.Create(ScheduleView.ResourceDays(days)),
                    Resources = static () => People,
                    HourHeight = Hour,
                    ResourceMinWidth = days == 1 ? 120 : 100,
                };
                return options?.Invoke(columns) ?? columns;
            },
            dress: dress
        );

    private static Appointment<string> Of(Appointment<string> appointment, params string[] resources) => appointment with { Resources = resources };

    // A record compares its list of resources by the list itself.
    private static bool Same(Appointment<string> x, Appointment<string> y) =>
        x.Resources.SequenceEqual(y.Resources) && x with { Resources = [] } == y with { Resources = [] };

    private static IEnumerable<Element> BoxesOf(ScheduleScene scene, string title) =>
        scene
            .App.FindByRole(SemanticsRole.ListItem)
            .Where(e => scene.App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal));

    // The boxes of an appointment, one in each of its columns, from the left.
    private static Rect[] Boxes(ScheduleScene scene, string title) =>
        [.. BoxesOf(scene, title).Select(e => scene.App.Tree.WindowBoxOf(e.Node)).OrderBy(static box => box.X)];

    private static (int X, int Y) Middle(Rect box) => ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));

    // Presses at a place and moves to another, without a release.
    private static void Hold(ScheduleScene scene, (int X, int Y) from, (int X, int Y) to)
    {
        scene.App.Pointer.Move(from.X, from.Y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move((from.X + to.X) / 2, (from.Y + to.Y) / 2);
        scene.App.Pointer.Move(to.X, to.Y);
    }

    private static void PumpFor(ScheduleScene scene, int milliseconds)
    {
        for (int at = 0; at < milliseconds; at += 20)
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(20));
        }
    }

    // Where the list of a resource is across the window, which the scroll moves.
    private static float HeadOf(ScheduleScene scene, string name) =>
        scene
            .App.FindByRole(SemanticsRole.List)
            .Where(e => scene.App.AccessibilityOf(e).Name!.StartsWith(name + ",", StringComparison.Ordinal))
            .Select(e => scene.App.Tree.WindowBoxOf(e.Node).X)
            .First();
}
