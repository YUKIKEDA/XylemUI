using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The timeline of the schedule (row SC8, design §13.1, "予定表のタイムライン") in a headless window of the "en" locale, whose clock
// starts on Saturday 2000-01-01 at midnight (TestTime.Start). The schedule is 760 wide and 400 high; the names take 160, which leaves
// the time 600, or 10 hours at 60. The heads take 24 for the days and 24 for the hours, a line of a row 28, and the space over the
// first line and under the last 4, so that a row of one line is 36.
public sealed class ScheduleTimelineTests
{
    private const float Beside = 160;
    private const float OneLine = 36;
    private static readonly DateOnly Monday = new(2000, 1, 3);

    /// <summary>
    /// Each timeline asks for its days, and opens at the date's first time, or at the date in a month.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline whose date is Wednesday 2000-01-05, and one whose date is 2001-02-20.
    ///
    /// Steps:
    /// - Show the day, the week, the week without its weekend, and the month; read the days asked for, and how far across it is.
    ///
    /// Expected:
    /// - The day at 6 hours; the week from Sunday the 2nd, three days and 6 hours on; Monday to Friday, two days and 6 hours on; the
    ///   month's 31 days, 4 on; and February's 28 days, which end in the view.
    /// </remarks>
    /// <param name="view">The view: a day, a week, a week without its weekend, or a month.</param>
    /// <param name="date">The date.</param>
    /// <param name="first">The first day asked for.</param>
    /// <param name="last">The last.</param>
    /// <param name="across">How far across it opens.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, "2000-01-05", "2000-01-05", "2000-01-05", 6 * 60)]
    [InlineData(1, "2000-01-05", "2000-01-02", "2000-01-08", (3 * 1440) + (6 * 60))]
    [InlineData(2, "2000-01-05", "2000-01-03", "2000-01-07", (2 * 1440) + (6 * 60))]
    [InlineData(3, "2000-01-05", "2000-01-01", "2000-01-31", 4 * 40)]
    [InlineData(3, "2001-02-20", "2001-02-01", "2001-02-28", (28 * 40) - 600)]
    public async Task Timeline_ShowsItsDays_FromTheDate(int view, string date, string first, string last, float across)
    {
        List<DateRange> asked = [];
        ScheduleView[] views = [ScheduleView.TimelineDay, ScheduleView.TimelineWeek, ScheduleView.TimelineWorkWeek, ScheduleView.TimelineMonth];
        await using Scene scene = await Scene.StartAsync(
            range =>
            {
                asked.Add(range);
                return [];
            },
            Options(views[view]) with
            {
                Date = Signal.Create(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)),
            }
        );

        DateRange range = Assert.Single(asked);
        Assert.Equal((first, last), (range.Start.ToString("yyyy-MM-dd"), range.End.ToString("yyyy-MM-dd")));
        Assert.Equal(across, scene.Offset.X, 0.01f);
    }

    /// <summary>
    /// The time fills a view with room for all of it, and has its least width in a narrower one; the names no longer stay where they
    /// leave the time no room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a day, 1,440 at 60 an hour, with an appointment from 0:00 to 12:00.
    ///
    /// Steps:
    /// - Make the schedule 1 narrower than the names and the day, then 480 wider; then as wide as the names, and scroll 50 across.
    ///
    /// Expected:
    /// - The appointment, less the gap after it, is 718, then 958 wide with nothing to scroll; the name goes 50 to the left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Time_FillsTheView()
    {
        Signal<float> width = Signal.Create(Beside + 1439);
        ScheduleOptions<string> options = Options(ScheduleView.TimelineDay) with { InitialTime = TimeOnly.MinValue };
        await using Scene scene = await Scene.StartAsync(_ => [At("long", 0, 12, "a")], options, () => width.Get());

        float narrow = scene.BoxOf("long").Width;
        width.Set(Beside + 1920);
        _ = scene.App.PumpAndSettle();
        float wide = scene.BoxOf("long").Width;
        scene.Wheel(-500, 0);
        float scrolled = scene.Offset.X;
        width.Set(Beside);
        _ = scene.App.PumpAndSettle();
        float name = scene.TextOf("Ann").X;
        scene.Wheel(-50, 0);

        Assert.Equal((718f, 958f, 0f), (narrow, wide, scrolled));
        Assert.Equal(name - 50, scene.TextOf("Ann").X, 0.01f);
    }

    /// <summary>
    /// The rows are the appointments given to nobody, the resources in no group, and the groups as they first come; an appointment is
    /// in each of its rows, and once in the views that have no rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ann in no group, Bob and Dan in Sales, and Cid in Ops, given as Bob, Ann, Cid, Dan. An appointment of Ann and Bob, and one of
    ///   somebody who is not in the list.
    ///
    /// Steps:
    /// - Read the rows and the boxes; take the second appointment away; give no resources; show the day.
    ///
    /// Expected:
    /// - Unassigned, Ann, Bob, Dan, Cid with their counts, and two boxes of the first; no row of nobody's; one row of the count alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_AreInOrder()
    {
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([
            At("both", 8, 9, "a", "b"),
            At("gone", 8, 9, "x"),
        ]);
        Signal<ScheduleView> view = Signal.Create(ScheduleView.TimelineDay);
        ScheduleOptions<string> options = Options(ScheduleView.TimelineDay) with { View = view, Resources = static () => People };
        await using Scene scene = await Scene.StartAsync(_ => data.Get(), options);
        await using Scene alone = await Scene.StartAsync(_ => data.Get(), options with { Resources = null });
        string[] rows = scene.Names(SemanticsRole.List);
        int boxes = scene.Boxes("both").Length;
        string[] groups = scene.Names(SemanticsRole.Group);
        data.Set([data.Peek()[0]]);
        _ = scene.App.PumpAndSettle();
        string[] without = scene.Names(SemanticsRole.List);
        string[] ofAll = alone.Names(SemanticsRole.List);
        view.Set(ScheduleView.Days(1));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["Unassigned, 1 appointment", "Ann, 1 appointment", "Bob, 1 appointment", "Dan, No appointments", "Cid, No appointments"], rows);
        Assert.Equal(["Sales, 2 rows, 1 appointment", "Ops, 1 row, No appointments"], groups);
        Assert.Equal((2, rows[1..].Length), (boxes, without.Length));
        Assert.Equal(["1 appointment"], ofAll);
        _ = Assert.Single(scene.Boxes("both"));
    }

    /// <summary>
    /// The texts beside the time have their widths, stay as it scrolls, and are read with their heads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a week with the columns Seats, of the default width, and Floor, of 50.
    ///
    /// Steps:
    /// - Read where the texts are, and the row's name; scroll 300 across.
    ///
    /// Expected:
    /// - The seats start at 160 and the floor at 240; the time's first hour that shows is at 290. All stay as the time moves.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_StayAsTheTimeScrolls()
    {
        ScheduleOptions<string> options = Options(ScheduleView.TimelineWeek) with
        {
            ResourceColumns =
            [
                new ScheduleResourceColumn("Seats", static _ => "8"),
                new ScheduleResourceColumn("Floor", static _ => "2F") { Width = Signal.Create(50f) },
            ],
        };
        await using Scene scene = await Scene.StartAsync(_ => [At("nine", 9, 10, "a")], options);

        float[] before = [scene.TextOf("Ann").X, scene.TextOf("8").X, scene.TextOf("2F").X];
        float box = scene.BoxOf("nine").X;
        scene.Wheel(-60, 0);

        Assert.Equal([0f, 160f, 240f], before);
        Assert.Equal((290f + 180, 290f + 120), (box, scene.BoxOf("nine").X));
        float[] after = [scene.TextOf("Ann").X, scene.TextOf("8").X, scene.TextOf("2F").X];
        Assert.Equal(before, after);
        Assert.Equal("Ann, 1 appointment, Seats 8, Floor 2F", scene.Names(SemanticsRole.List)[0]);
    }

    /// <summary>
    /// The columns beside the time follow the widths the app writes, and the time starts after them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a week with the column Seats and the group Sales, each width the default's own signal.
    ///
    /// Steps:
    /// - Scroll 60 across; write 200 to the names' width, then 50 to the seats'; then −1, not a number, and infinity to it, each with
    ///   50 after it. Then widen the names to fill the view, and scroll to 60.
    ///
    /// Expected:
    /// - The seats go from 160 to 200, and the time's first hour that shows, from 240 to 280 and to 250; the rows show as far across as
    ///   before. With no room left for the time, the columns stay no more: the scroll moves them too, and the seats are at 700. Each
    ///   width that is no width is reported once, and the columns stay as they were.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_FollowTheirWidths()
    {
        var seats = new ScheduleResourceColumn("Seats", static _ => "8");
        ScheduleOptions<string> options = Options(ScheduleView.TimelineWeek) with { Resources = static () => People, ResourceColumns = [seats] };
        await using Scene scene = await Scene.StartAsync(_ => [At("nine", 9, 10, "a")], options);
        scene.Wheel(-60, 0);
        List<(float Seats, float Nine, float Offset)> seen = [];
        void See()
        {
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.TextOf("8").X, scene.BoxOf("nine").X, scene.Offset.X));
        }

        See();
        options.ResourceNameWidth.Set(200);
        See();
        seats.Width.Set(50);
        See();
        foreach (float width in new[] { -1, float.NaN, float.PositiveInfinity })
        {
            seats.Width.Set(width);
            _ = scene.App.PumpAndSettle();
            _ = Assert.IsType<ArgumentOutOfRangeException>(Assert.Single(scene.App.TakeExceptions()).Exception);
            Assert.Equal((200f, seen[2].Nine), (scene.TextOf("8").X, scene.BoxOf("nine").X));
            seats.Width.Set(50);
            _ = scene.App.PumpAndSettle();
        }

        options.ResourceNameWidth.Set(760);
        _ = scene.App.PumpAndSettle();
        (float Nine, float Offset) whole = (scene.BoxOf("nine").X, scene.Offset.X);
        scene.Wheel(1800, 0);

        // Monday is the second day.
        float nine = ((24 + 9) * 60) - 1860;
        Assert.Equal([(160f, 240 + nine, 1860f), (200f, 280 + nine, 1860f), (200f, 250 + nine, 1860f)], seen);
        Assert.Equal((810 + nine, 1860f), whole);
        Assert.Equal((760f - 60, 60f), (scene.TextOf("8").X, scene.Offset.X));
    }

    /// <summary>
    /// A drag of the end of a column's head gives the column a width between 40 and the one that leaves the time half of the view; a
    /// double press there fits the texts, without the name of a group; and a column the app keeps has no such end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline 760 wide with two groups, the first with a name longer than any resource's; the names 160 wide, a column Seats of
    ///   80, and a column Floor of 50, which the app keeps.
    ///
    /// Steps:
    /// - Drag the names' end 30 right in two moves, then 1000 right, then 1000 left, each from a press of its own; press it twice;
    ///   then press the end of Floor and move 30 right.
    ///
    /// Expected:
    /// - The names are 190, then 250, which with 80 and 50 is half of the view, then 40; then as wide as the widest of the resources'
    ///   names. Floor stays 50.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ChangesAColumnWithinItsLimits()
    {
        var seats = new ScheduleResourceColumn("Seats", static _ => "8");
        var floor = new ScheduleResourceColumn("Floor", static _ => "2F") { Width = Signal.Create(50f), IsResizable = false };
        ScheduleResource[] people = [new("a", "Ann") { Group = "A group with a long name" }, new("b", "Bartholomew") { Group = "Ops" }];
        ScheduleOptions<string> options = Options(ScheduleView.TimelineWeek) with { Resources = () => people, ResourceColumns = [seats, floor] };
        await using Scene scene = await Scene.StartAsync(static _ => [], options);
        Signal<float> names = options.ResourceNameWidth;
        int y = (int)scene.TextOf("Seats").Y + 2;
        float Drag(int end, params int[] by)
        {
            scene.App.Pointer.Move(end - 3, y);
            scene.App.Pointer.Down();
            foreach (int x in by)
            {
                scene.App.Pointer.Move(end - 3 + x, y);
                _ = scene.App.PumpAndSettle();
            }

            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
            return names.Peek();
        }

        float[] widths = [Drag(160, 10, 30), Drag(190, 1000), Drag(250, -1000)];
        float seatsAt = scene.TextOf("8").X;
        scene.App.Pointer.Move(37, y);
        for (int i = 1; i <= 2; i++)
        {
            scene.App.Pointer.Down(clickCount: i);
            scene.App.Pointer.Up();
        }

        _ = scene.App.PumpAndSettle();
        float fitted = names.Peek();
        float text = scene.TextOf("Bartholomew").Width;
        _ = Drag((int)fitted + 130, 30);

        Assert.Equal([190, 250, 40], widths);
        Assert.Equal(40, seatsAt);
        Assert.Equal(text, fitted, 0.01f);
        Assert.Equal((fitted, 80f, 50f), (names.Peek(), seats.Width.Peek(), floor.Width.Peek()));
    }

    /// <summary>
    /// Tab stops at one head of the columns the user can change; the arrows go between them, and Alt and the arrows change the width by
    /// 10, with Shift by 40, up to the limit, which is announced. Where the app keeps every column, no head is a stop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline 760 wide, the names 160 wide, and the columns Seats of 80 and Floor of 50, which the app keeps; then one whose
    ///   columns the app keeps all.
    ///
    /// Steps:
    /// - Tab from the box before it; Alt+Right, Alt+Shift+Left; Right, Right; Alt+Right, and Alt+Shift+Right three times; Home; Tab.
    ///
    /// Expected:
    /// - The head "Name", whose column goes to 170 and to 130; the head "Seats", where the second Right stays; the time stays where it
    ///   was at both. The column of "Seats" goes to 90, 130, 170, and 200, with which the columns have half of the view; "Name" again;
    ///   then the slot. Each width is announced. Where the app keeps all, Tab goes to the slot.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_ChangeAColumn()
    {
        var seats = new ScheduleResourceColumn("Seats", static _ => "8");
        var floor = new ScheduleResourceColumn("Floor", static _ => "2F") { Width = Signal.Create(50f), IsResizable = false };
        ScheduleOptions<string> options = Options(ScheduleView.TimelineWeek) with { ResourceColumns = [seats, floor] };
        await using Scene scene = await Scene.StartAsync(static _ => [], options);
        _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Before.Node);
        float across = scene.Offset.X;
        List<string> focused = [scene.Press(Key.Tab)];
        float focusedAt = scene.Offset.X;
        List<(float Names, float Seats)> widths = [];
        List<string> told = [];
        void Change(Key key, KeyModifiers with)
        {
            _ = scene.Press(key, with);
            widths.Add((options.ResourceNameWidth.Peek(), seats.Width.Peek()));
            told.Add(scene.App.Announcements[^1].Message);
            scene.App.Time.Advance(TimeSpan.FromSeconds(2));
            _ = scene.App.PumpAndSettle();
        }

        Change(Key.Right, KeyModifiers.Alt);
        Change(Key.Left, KeyModifiers.Alt | KeyModifiers.Shift);
        focused.Add(scene.Press(Key.Right));
        float movedAt = scene.Offset.X;
        focused.Add(scene.Press(Key.Right));
        Change(Key.Right, KeyModifiers.Alt);
        for (int i = 0; i < 3; i++)
        {
            Change(Key.Right, KeyModifiers.Alt | KeyModifiers.Shift);
        }

        focused.Add(scene.Press(Key.Home));
        string slot = scene.Press(Key.Tab);

        await using Scene kept = await Scene.StartAsync(static _ => [], options with { IsResourceNameResizable = false, ResourceColumns = [floor] });
        _ = kept.App.Tree.MainWindow.Focus.Focus(kept.Before.Node);

        Assert.Equal((across, across), (focusedAt, movedAt));
        Assert.Equal(["Name", "Seats", "Seats", "Name"], focused);
        Assert.Equal([(170f, 80f), (130f, 80f), (130f, 90f), (130f, 130f), (130f, 170f), (130f, 200f)], widths);
        Assert.Equal(
            [
                "Column Name width: 170 pixels.",
                "Column Name width: 130 pixels.",
                "Column Seats width: 90 pixels.",
                "Column Seats width: 130 pixels.",
                "Column Seats width: 170 pixels.",
                "Column Seats width: 200 pixels.",
            ],
            told
        );
        Assert.NotEqual(string.Empty, slot);
        Assert.Equal(slot, kept.Press(Key.Tab));
    }

    /// <summary>
    /// Where the columns leave the time no room and are scrolled away, Tab brings their head back, whose width the keys make smaller.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a week 760 wide, the names 800 wide, scrolled 1800 across.
    ///
    /// Steps:
    /// - Tab from the box before it; then Alt+Shift+Left and Alt+Right.
    ///
    /// Expected:
    /// - The focus is on the head "Name", which shows; the width goes to 760, then stays, as it is past half of the view.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Head_ComesBackWhereTheColumnsScroll()
    {
        ScheduleOptions<string> options = Options(ScheduleView.TimelineWeek) with { ResourceNameWidth = Signal.Create(800f) };
        await using Scene scene = await Scene.StartAsync(static _ => [], options);
        scene.Wheel(-1800, 0);
        _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Before.Node);
        string focused = scene.Press(Key.Tab);
        float at = scene.Offset.X;
        _ = scene.Press(Key.Left, KeyModifiers.Alt | KeyModifiers.Shift);
        float narrowed = options.ResourceNameWidth.Peek();
        _ = scene.Press(Key.Right, KeyModifiers.Alt);

        Assert.Equal(("Name", 760f, 760f), (focused, narrowed, options.ResourceNameWidth.Peek()));
        Assert.InRange(at, 0, 800);
    }

    /// <summary>
    /// Appointments that overlap are one under the other in a taller row, whose height is the list's own; those over the limit are
    /// behind a button, which shows them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four appointments of Ann from 8:00 to 9:00, one all day, and one of Bob; a limit of three in the second case.
    ///
    /// Steps:
    /// - Read the boxes; with the limit, press the button.
    ///
    /// Expected:
    /// - The one of all day on top, the others under it, 28 apart, and Bob's 5 lines and the space down. With the limit, 2 of the four
    ///   show, "+2 more" on the fourth line, and the popup has the other two.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_IsAsTallAsItsLines()
    {
        Appointment<string>[] data =
        [
            At("a", 8, 9, "a"),
            At("b", 8, 9, "a"),
            At("c", 8, 9, "a"),
            At("d", 8, 9, "a"),
            AllDay("day", 0, 1, "a"),
            At("bob", 8, 9, "b"),
        ];
        await using Scene scene = await Scene.StartAsync(_ => data, Options(ScheduleView.TimelineDay));
        string[] titles = ["day", "a", "b", "c", "d", "bob"];
        float[] tops = [.. titles.Select(title => scene.BoxOf(title).Y)];
        await using Scene limited = await Scene.StartAsync(_ => data, Options(ScheduleView.TimelineDay) with { TimelineMaxStack = 3 });
        Element more = Assert.Single(limited.App.FindByRole(SemanticsRole.Button));
        Rect button = limited.App.AccessibilityOf(more).Bounds;
        int shown = limited.App.FindByRole(SemanticsRole.ListItem).Count;
        limited.App.Pointer.Click(more);
        _ = limited.App.PumpAndSettle();

        Assert.Equal([28f, 56, 84, 112, 140, 24 + (5 * 28) + 8 + 4], tops);
        Assert.Equal((4, 24f + 4 + (3 * 28)), (shown, button.Y));
        Assert.Equal(6, limited.App.FindByRole(SemanticsRole.ListItem).Count);
        Assert.StartsWith("+2 more, ", limited.App.AccessibilityOf(more).Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// A group folds and opens with a press, with Enter and Space, and as the app writes; folded, it shows when somebody of it is
    /// taken.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Bob and Dan in Sales; the app's signal of the folded groups, which names one that is not there.
    ///
    /// Steps:
    /// - Press the heading; press Enter, then Space on it; write the signal empty.
    ///
    /// Expected:
    /// - Bob and Dan go, come back, go, and come back, and the signal follows, with the name it had kept.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Group_FoldsAndOpens()
    {
        Signal<IReadOnlySet<string>> folded = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "none" });
        ScheduleOptions<string> options = Options(ScheduleView.TimelineDay) with { Resources = static () => People, CollapsedGroups = folded };
        await using Scene scene = await Scene.StartAsync(_ => [At("b", 8, 9, "b"), At("d", 9, 10, "d")], options);
        Element Sales() => scene.Group("Sales");
        List<(int, string)> seen = [];
        void See() => seen.Add((scene.Names(SemanticsRole.List).Length, string.Join(' ', folded.Peek().Order())));

        See();
        scene.App.Pointer.Click(Sales());
        _ = scene.App.PumpAndSettle();
        See();
        foreach (Key key in new[] { Key.Enter, Key.Space })
        {
            _ = scene.Press(key);
            See();
        }

        folded.Set(new HashSet<string>());
        _ = scene.App.PumpAndSettle();
        See();

        Assert.Equal([(4, "none"), (2, "Sales none"), (4, "none"), (2, "Sales none"), (4, string.Empty)], seen);
    }

    /// <summary>
    /// The heads of the days and the hours stand over the times they name, wherever the time is scrolled to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of the week from Sunday 2000-01-02, opened at Monday, with an appointment on Tuesday from 8:00 to 9:00.
    ///
    /// Steps:
    /// - Scroll until Tuesday's first hours show, then 95 further, and read where the head of the hour 8 and the appointment are.
    ///
    /// Expected:
    /// - Both start at the same place each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Heads_AreOverTheirTimes()
    {
        ScheduleOptions<string> options = Options(ScheduleView.TimelineWeek) with { TimeLabel = static time => Elements.Text($"h{time.Hour}") };
        await using Scene scene = await Scene.StartAsync(_ => [At("tue", 8, 9, 1, "a")], options);
        scene.Wheel(-(18 + 6) * 60, 0);

        Assert.Equal(scene.BoxOf("tue").X, scene.TextOf("h8").X);
        scene.Wheel(-95, 0);
        Assert.Equal(scene.BoxOf("tue").X, scene.TextOf("h8").X);
    }

    /// <summary>
    /// Assistive technology reads an appointment's place among all of its row, and a row's among those of its group, also of what is
    /// not made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of the week of 30 people, 0 to 9 in no group, 10 to 19 in A, and 20 to 29 in B, whose P19 has an appointment on each
    ///   day at 8:00.
    ///
    /// Steps:
    /// - Scroll down to P19 at Tuesday, and read the box of Tuesday and P19's row.
    ///
    /// Expected:
    /// - The third of seven; the tenth of A.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Places_CountWhatIsNotMade()
    {
        await using Scene scene = await Scene.StartAsync(
            _ => [.. Enumerable.Range(0, 7).Select(static day => At($"d{day}", 8, 9, day - 1, "19"))],
            Options(ScheduleView.TimelineWeek) with
            {
                Resources = static () => Many,
                Date = Signal.Create(Monday.AddDays(1)),
            }
        );
        scene.Wheel(0, -13 * OneLine);

        AccessibilityNodeInfo box = scene.App.AccessibilityOf(scene.Item("d2"));
        AccessibilityNodeInfo row = scene
            .App.FindByRole(SemanticsRole.List)
            .Select(e => scene.App.AccessibilityOf(e))
            .Single(static info => info.Name!.StartsWith("P19,", StringComparison.Ordinal));
        Assert.Equal((3, 7), (box.PositionInSet, row.SizeOfSet));
        Assert.Equal(10, row.PositionInSet);
    }

    /// <summary>
    /// The heads stay over the rows as they scroll down, and a group's heading under them while a row of the group shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a day 400 high of 30 people, 0 to 9 in no group, 10 to 19 in A, and 20 to 29 in B.
    ///
    /// Steps:
    /// - Scroll until the 12th person is at the top, then to the end.
    ///
    /// Expected:
    /// - A's heading is at the heads' end, 24, then B's; an hour's label is at the top.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Heading_StaysWhileItsRowsShow()
    {
        await using Scene scene = await Scene.StartAsync(_ => [], Options(ScheduleView.TimelineDay) with { Resources = static () => Many });
        float Heading(string group) => scene.App.AccessibilityOf(scene.Group(group)).Bounds.Y;
        scene.Wheel(0, -13 * OneLine);
        float first = Heading("A");
        scene.Wheel(0, -10_000);

        Assert.Equal((24f, 24f), (first, Heading("B")));
    }

    /// <summary>
    /// The arrows move the slot by a slot across and by a row up and down, over the headings, and stop at the ends; Page Down and Page
    /// Up move by the rows that show, and with Alt by the days.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of the week from 2000-01-02, 30 people of whom the last 20 are in two groups, and a press on Monday at 8:00 in the
    ///   first row.
    ///
    /// Steps:
    /// - Press the keys, and read the slot's name and its row.
    ///
    /// Expected:
    /// - Half an hour a slot; the rows one after the other; a page down of 9 rows, whose tops are within the 352 under the heads, and
    ///   one up of 8, within the 316 under the heading that stays too; a week with Alt. The slot shows whole after each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheSlot()
    {
        await using Scene scene = await Scene.StartAsync(
            _ => [],
            Options(ScheduleView.TimelineWeek) with
            {
                Resources = static () => Many,
                Date = Signal.Create(Monday),
            }
        );
        scene.App.Pointer.Click((int)Beside + 125, 48 + 10);
        _ = scene.App.PumpAndSettle();
        List<(string, string)> seen = [(scene.Focused(), scene.RowOfFocus())];
        foreach (
            (Key key, KeyModifiers with) in new[]
            {
                (Key.Right, KeyModifiers.None),
                (Key.Left, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Down, KeyModifiers.None),
                (Key.PageDown, KeyModifiers.None),
                (Key.Down, KeyModifiers.None),
                (Key.PageDown, KeyModifiers.Alt),
                (Key.PageUp, KeyModifiers.Alt),
                (Key.PageUp, KeyModifiers.None),
            }
        )
        {
            string name = scene.Press(key, with);
            seen.Add((name, scene.RowOfFocus()));
            Rect slot = scene.App.Tree.WindowBoxOf(scene.App.Tree.MainWindow.Focus.Focused);
            Assert.True(slot.X >= Beside && slot.X + slot.Width <= 760.01f && slot.Y >= 48 && slot.Y + slot.Height <= 400.01f, $"{key}: {slot}");
        }

        Assert.Equal(
            [
                ("8:00 AM, Monday, January 3, 2000", "P0"),
                ("8:30 AM, Monday, January 3, 2000", "P0"),
                ("8:00 AM, Monday, January 3, 2000", "P0"),
                ("8:00 AM, Monday, January 3, 2000", "P0"),
                ("8:00 AM, Monday, January 3, 2000", "P1"),
                ("8:00 AM, Monday, January 3, 2000", "P9"),
                ("8:00 AM, Monday, January 3, 2000", "P10"),
                ("8:00 AM, Monday, January 10, 2000", "P10"),
                ("8:00 AM, Monday, January 3, 2000", "P10"),
                ("8:00 AM, Monday, January 3, 2000", "P3"),
            ],
            seen.Select(static one => (one.Item1.Replace('\u202F', ' '), one.Item2))
        );
    }

    /// <summary>
    /// The arrows move from an appointment to the one before and after of its row and to the nearest in time of another row, also to
    /// one that is not made yet, which shows then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of the week: of P0, one on Sunday at 8:00 and one on Friday at 9:00; of P25, one on Sunday at 1:00 and one on Friday
    ///   at 8:00.
    ///
    /// Steps:
    /// - Press the first, then Right, Down, Left, Up, and Right.
    ///
    /// Expected:
    /// - The second of P0; Friday's of P25; its Sunday's; the first of P0; the second. Each shows in the view with the focus, and is
    ///   selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveOverAppointments_NotMadeYet()
    {
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        await using Scene scene = await Scene.StartAsync(
            _ => [At("sun", 8, 9, -1, "0"), At("fri", 9, 10, 4, "0"), At("early", 1, 2, -1, "25"), At("late", 8, 9, 4, "25")],
            Options(ScheduleView.TimelineWeek) with
            {
                Resources = static () => Many,
                Date = Signal.Create(Monday.AddDays(-1)),
                Selected = selected,
            }
        );
        scene.App.Pointer.Click(scene.Item("sun"));
        _ = scene.App.PumpAndSettle();
        List<string> seen = [];
        foreach (Key key in new[] { Key.Right, Key.Down, Key.Left, Key.Up, Key.Right })
        {
            string name = scene.Press(key);
            seen.Add($"{name[..name.IndexOf(',')]} {selected.Peek()!.Key}");
            Rect box = scene.App.Tree.WindowBoxOf(scene.App.Tree.MainWindow.Focus.Focused);
            Assert.True(box.X >= Beside && box.X + box.Width <= 760.01f && box.Y >= 48 && box.Y + box.Height <= 400.01f, $"{key}: {box}");
        }

        Assert.Equal(["fri fri", "late late", "early early", "sun sun", "fri fri"], seen);
    }

    /// <summary>
    /// Tab stops at a head of a column, a heading, an appointment, and the slot, once each, and without groups at no heading; the arrows
    /// move over the headings.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a day with the groups Sales and Ops and two appointments, one of them selected; and one with no groups. A
    ///   focusable box before and after each.
    ///
    /// Steps:
    /// - Tab from the box before to the one after; scroll 100 across, focus the heading, and press Down and Up.
    ///
    /// Expected:
    /// - Four stops, the selected appointment one of them; three without groups. Ops, then Sales, with the time where it was.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnceAtEachKind()
    {
        Appointment<string>[] data = [At("one", 7, 8, "a"), At("two", 8, 9, "a")];
        ScheduleOptions<string> options = Options(ScheduleView.TimelineDay) with { Selected = Signal.Create<Appointment<string>?>(data[1]) };
        await using Scene scene = await Scene.StartAsync(_ => data, options with { Resources = static () => People });
        await using Scene flat = await Scene.StartAsync(_ => data, options);
        static List<string> Stops(Scene of)
        {
            _ = of.App.Tree.MainWindow.Focus.Focus(of.Before.Node);
            List<string> stops = [];
            while (stops.Count < 9)
            {
                string name = of.Press(Key.Tab);
                if (of.App.Tree.MainWindow.Focus.Focused == of.After.Node)
                {
                    break;
                }

                stops.Add(name.Split(',')[0].Replace('\u202F', ' '));
            }

            return stops;
        }

        Assert.Equal(["Name", "two", "Sales", "6:00 AM"], Stops(scene));
        Assert.Equal(["Name", "two", "6:00 AM"], Stops(flat));
        Element sales = scene.Group("Sales");
        scene.Wheel(-100, 0);
        float across = scene.Offset.X;
        _ = scene.App.Tree.MainWindow.Focus.Focus(sales.Node);
        Assert.StartsWith("Ops", scene.Press(Key.Down), StringComparison.Ordinal);
        Assert.StartsWith("Ops", scene.Press(Key.Down), StringComparison.Ordinal);
        Assert.StartsWith("Sales", scene.Press(Key.Up), StringComparison.Ordinal);
        Assert.NotEqual(0, across);
        Assert.Equal(across, scene.Offset.X);
    }

    /// <summary>
    /// Alt and Page Down shows the days after and Alt and Page Up those before in every view, and the timeline keeps its place across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule at Monday 2000-01-03, whose slot has the focus.
    ///
    /// Steps:
    /// - In each view, press Alt and Page Down, then Alt and Page Up; scroll a timeline 60 across before.
    ///
    /// Expected:
    /// - The date a day, a week, or a month on, and Monday again; the place across stays.
    /// </remarks>
    /// <param name="view">The view: a day, a week, a week without its weekend, a month, and their timelines.</param>
    /// <param name="after">The date after.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, "2000-01-04")]
    [InlineData(1, "2000-01-10")]
    [InlineData(2, "2000-01-10")]
    [InlineData(3, "2000-02-03")]
    [InlineData(4, "2000-01-04")]
    [InlineData(5, "2000-01-10")]
    [InlineData(6, "2000-01-10")]
    [InlineData(7, "2000-02-03")]
    public async Task AltPage_MovesByThePeriod(int view, string after)
    {
        ScheduleView[] views =
        [
            ScheduleView.Days(1),
            ScheduleView.Week,
            ScheduleView.WorkWeek,
            ScheduleView.Month,
            ScheduleView.TimelineDay,
            ScheduleView.TimelineWeek,
            ScheduleView.TimelineWorkWeek,
            ScheduleView.TimelineMonth,
        ];
        Signal<DateOnly> date = Signal.Create(Monday);
        await using Scene scene = await Scene.StartAsync(_ => [], Options(views[view]) with { Date = date });
        Element slot = Assert.Single(scene.App.FindByRole(SemanticsRole.GridCell));
        _ = scene.App.Tree.MainWindow.Focus.Focus(slot.Node);
        bool timeline = view > 3;
        float across = 0;
        if (timeline)
        {
            // The slot is in view at midnight, which the first key comes to.
            _ = scene.Press(Key.Right);
            across = scene.Offset.X;
        }

        _ = scene.Press(Key.PageDown, KeyModifiers.Alt);
        string next = date.Peek().ToString("yyyy-MM-dd");
        float moved = timeline ? scene.Offset.X : 0;
        _ = scene.Press(Key.PageUp, KeyModifiers.Alt);

        Assert.Equal((after, Monday, across), (next, date.Peek(), moved));
    }

    /// <summary>
    /// A press selects an appointment in all of its rows and gives the focus to the box pressed alone, and the title of one that starts
    /// before the view is at its visible start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment of Ann and Bob from 2:00 to 12:00 in a timeline of a day that opens at 6:00.
    ///
    /// Steps:
    /// - Read where the title is; press Bob's box.
    ///
    /// Expected:
    /// - The title is at the end of the names. Both boxes are selected, and Bob's has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_SelectsEveryBox_AndTheTitleStays()
    {
        await using Scene scene = await Scene.StartAsync(_ => [At("long", 2, 12, "a", "b")], Options(ScheduleView.TimelineDay));
        Element[] boxes = scene.Items("long");
        Rect title = scene.TextOf("long");
        Rect second = scene.App.AccessibilityOf(boxes[1]).Bounds;
        scene.App.Pointer.Click((int)Beside + 200, (int)second.Y + 10);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(Beside, title.X);
        Assert.Equal(boxes[1].Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.All(boxes, box => Assert.NotEqual(0, (int)(scene.App.Tree.Nodes.GetRef(box.Node).Pseudo & PseudoState.Selected)));
    }

    /// <summary>
    /// A title starts with its first letter in view as long as something of its box is, and ends in it, cut where it does not fit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment of 3 hours whose title takes more than half of them, in a timeline of a day that opens at 6:00, where it starts.
    ///
    /// Steps:
    /// - Scroll across by 7, frame by frame, until 20 of the box are in view; then back.
    ///
    /// Expected:
    /// - At every step the title starts at the box's start or the names' end, the later of the two, and ends in the box. It is cut at
    ///   the last step, and whole again at the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scroll_ToTheEndOfABox_CutsItsTitleAtTheEnd()
    {
        const string Name = "Maintenance over night";
        await using Scene scene = await Scene.StartAsync(_ => [At(Name, 6, 9, "a")], Options(ScheduleView.TimelineDay));
        float whole = scene.TextOf(Name).Width;
        float start = scene.Offset.X;
        float cut = 0;
        int[] steps = [.. Enumerable.Range(0, 23), .. Enumerable.Range(0, 23).Reverse()];
        foreach (int step in steps)
        {
            scene.Scroll.ScrollTo(new Vector2(start + (step * 7), 0));
            scene.App.Pump(TimeSpan.Zero);
            Rect title = scene.TextOf(Name);
            float end = Beside + 180 - (step * 7);

            Assert.Equal(Beside, title.X, 0.01f);
            Assert.True(title.X + title.Width <= end, $"The title ends at {title.X + title.Width}, after {end}, at step {step}.");
            cut = step == 22 ? title.Width : cut;
        }

        Assert.InRange(whole, 90, 170);
        Assert.InRange(cut, 1, 26);
        Assert.Equal(whole, scene.TextOf(Name).Width, 0.01f);
    }

    /// <summary>
    /// The button of the appointments over the limit says their number alone where there is no room for the words.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A limit of 1, and three appointments of Ann from 7:00 to 10:00, in a timeline of a day and in one of a month.
    ///
    /// Steps:
    /// - Read the button's text and its name for assistive technology.
    ///
    /// Expected:
    /// - "+2 more" in the 180 of the day, and "+2" in the 40 of the month. Both names have "+2 more".
    /// </remarks>
    /// <param name="month">Whether it is the month.</param>
    /// <param name="text">The text expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, "+2 more")]
    [InlineData(true, "+2")]
    public async Task More_InANarrowBox_SaysTheNumberAlone(bool month, string text)
    {
        Appointment<string>[] data = [At("one", 7, 10, "a"), At("two", 7, 10, "a"), At("three", 7, 10, "a")];
        ScheduleView view = month ? ScheduleView.TimelineMonth : ScheduleView.TimelineDay;
        await using Scene scene = await Scene.StartAsync(_ => data, Options(view) with { TimelineMaxStack = 1 });
        Element button = Assert.Single(scene.App.FindByRole(SemanticsRole.Button), one =>
            scene.App.AccessibilityOf(one).Name!.StartsWith("+2 more", StringComparison.Ordinal)
        );

        Assert.Equal(text, scene.App.Tree.Nodes.GetRef(scene.App.Tree.Nodes.GetRef(button.Node).FirstChild).Text!.Text.ToString());
    }

    /// <summary>
    /// An appointment opens and is deleted from a timeline, whose focus then goes to the next of the row; Enter on the slot asks for
    /// a new one, as a press of it twice does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two appointments of Ann, and an app that records what it opens and deletes what it is asked to.
    ///
    /// Steps:
    /// - Focus the first; press Enter, then Delete; press Enter on the slot.
    ///
    /// Expected:
    /// - The first opens and goes; the second has the focus. The slot opens a new appointment, with no existing one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_Opens_AndDelete_Deletes()
    {
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([
            At("one", 7, 8, "a"),
            At("two", 8, 9, "a"),
        ]);
        List<string?> opened = [];
        ScheduleOptions<string> options = Options(ScheduleView.TimelineDay) with
        {
            OpenEditor = request => opened.Add(request.Existing?.Key),
            Delete = one =>
            {
                data.Set([.. data.Peek().Where(other => other.Key != one.Key)]);
                return null;
            },
        };
        await using Scene scene = await Scene.StartAsync(_ => data.Get(), options);
        scene.App.Pointer.Click(scene.Item("one"));
        _ = scene.Press(Key.Enter);
        string next = scene.Press(Key.Delete);
        _ = scene.App.Tree.MainWindow.Focus.Focus(Assert.Single(scene.App.FindByRole(SemanticsRole.GridCell)).Node);
        _ = scene.Press(Key.Enter);

        Assert.Equal(["one", null], opened);
        Assert.StartsWith("two, ", next, StringComparison.Ordinal);
    }

    /// <summary>
    /// The line of now is over today's time, and in no month and no other day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clock at Saturday 2000-01-01, 0:00; a timeline that opens at 0:00 and tells its parts.
    ///
    /// Steps:
    /// - Show the day; let 3 hours pass; show the day after; show the month.
    ///
    /// Expected:
    /// - The line at the names' end, then 180 on; hidden on the day after; none in the month.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Now_IsOverToday()
    {
        List<Element> lines = [];
        Signal<DateOnly> date = Signal.Create(new DateOnly(2000, 1, 1));
        Signal<ScheduleView> view = Signal.Create(ScheduleView.TimelineDay);
        ScheduleOptions<string> options = Options(ScheduleView.TimelineDay) with { Date = date, View = view, InitialTime = TimeOnly.MinValue };
        var dress = new ScheduleDress(
            (node, part) =>
            {
                if (part == SchedulePart.TimelineNow)
                {
                    lines.Add(node);
                }
            }
        );
        var shown = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(
            () => Show(shown, () => Schedule(static _ => [], options, dress).Width(760).Height(400).FlexShrink(0)),
            todayTimer: true
        );
        Element line = Assert.Single(lines);
        float at = scene.App.Tree.WindowBoxOf(line.Node).X;
        scene.App.Pump(TimeSpan.FromHours(3));
        scene.App.Pump(TimeSpan.Zero);
        float later = scene.App.Tree.WindowBoxOf(line.Node).X;
        date.Set(new DateOnly(2000, 1, 2));
        scene.App.Pump(TimeSpan.Zero);
        bool hidden = scene.App.Tree.Nodes.GetRef(line.Node).Input?.Invisible == true;
        view.Set(ScheduleView.TimelineMonth);
        scene.App.Pump(TimeSpan.Zero);
        shown.Set(false);

        Assert.Equal((Beside, Beside + 180, true), (at, later, hidden));
        _ = Assert.Single(lines);
    }

    /// <summary>
    /// A scroll that makes nothing allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a week of 30 people with an appointment an hour, whose slot and line of now show, and whose titles are cut.
    ///
    /// Steps:
    /// - Scroll 10 both ways, off the hours and the rows; then 1 across, and 1 down, 8 frames each, after as many to warm up.
    ///
    /// Expected:
    /// - No byte is allocated.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scroll_ThatMakesNothing_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(
            _ => [.. Enumerable.Range(0, 30 * 20).Select(static i => At($"Appointment {i}", i % 20, (i % 20) + 1, 0, $"{i / 20}"))],
            Options(ScheduleView.TimelineWeek) with
            {
                Resources = static () => Many,
                Date = Signal.Create(Monday),
            }
        );
        ScrollState scroll = scene.Scroll;
        scene.Wheel(-10, -10);
        long Step(Vector2 by)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            scroll.ScrollTo(scroll.OffsetValue + by);
            scene.App.Pump(TimeSpan.Zero);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        foreach (Vector2 by in new[] { new Vector2(1, 0), new Vector2(0, 1) })
        {
            for (int i = 0; i < 8; i++)
            {
                _ = Step(by);
            }

            Assert.All(Enumerable.Range(0, 8).ToArray(), _ => Assert.Equal(0, Step(by)));
        }
    }

    /// <summary>
    /// A frame of a drag of a column's end that makes no box allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timeline of a week with 30 rows of 20 appointments, scrolled 30 across, half an hour, and 10 down; the end of the head "Name"
    ///   pressed.
    ///
    /// Steps:
    /// - Move the pointer 1 to the right and back, a frame after each, 16 times; then 8 times while the allocations are read.
    ///
    /// Expected:
    /// - The width follows; 0 bytes in each of the last 8.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ThatMakesNothing_AllocatesNothing()
    {
        ScheduleOptions<string> options = Options(ScheduleView.TimelineWeek) with { Resources = static () => Many, Date = Signal.Create(Monday) };
        await using Scene scene = await Scene.StartAsync(
            _ => [.. Enumerable.Range(0, 30 * 20).Select(static i => At($"Appointment {i}", i % 20, (i % 20) + 1, 0, $"{i / 20}"))],
            options
        );
        scene.Wheel(-30, -10);
        Element head = scene.App.FindByRole(SemanticsRole.ColumnHeader).Single(one => scene.App.AccessibilityOf(one).Name == "Name");
        Rect box = scene.App.AccessibilityOf(head).Bounds;
        (int x, int y) = ((int)(box.X + box.Width) - 3, (int)(box.Y + (box.Height / 2)));
        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        float from = options.ResourceNameWidth.Peek();
        List<float> widths = new(32);
        long Step(int i)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            scene.App.Pointer.Move(x + (i % 2), y);
            scene.App.Pump(TimeSpan.Zero);
            long after = GC.GetAllocatedBytesForCurrentThread();
            widths.Add(options.ResourceNameWidth.Peek());
            return after - before;
        }

        for (int i = 1; i <= 16; i++)
        {
            _ = Step(i);
        }

        long[] bytes = [.. Enumerable.Range(1, 8).Select(Step)];

        Assert.Equal([from + 1, from], widths.TakeLast(2).Order().Reverse());
        Assert.All(bytes, static each => Assert.Equal(0, each));
    }

    /// <summary>
    /// The options of a timeline refuse a width that is not above 0 and a limit under 1, and two resources of one key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set the widths to 0, NaN, and infinity, and the limit to 0; show two resources of one key.
    ///
    /// Expected:
    /// - Each throws.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_RefuseWhatHasNoMeaning()
    {
        foreach (float width in new[] { 0, float.NaN, float.PositiveInfinity })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleOptions<string> { TimelineHourWidth = width });
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleOptions<string> { TimelineDayWidth = width });
        }

        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new ScheduleOptions<string> { TimelineMaxStack = 0 });
        ScheduleOptions<string> twice = Options(ScheduleView.TimelineDay) with
        {
            Resources = static () => [new ScheduleResource("a", "Ann"), new ScheduleResource("a", "Bob")],
        };
        Exception? thrown = null;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            thrown = Record.Exception(() => Schedule(static _ => [], twice));
            return Box();
        });
        _ = Assert.IsType<ArgumentException>(thrown);
    }

    private static readonly ScheduleResource[] People =
    [
        new("b", "Bob") { Group = "Sales" },
        new("a", "Ann"),
        new("c", "Cid") { Group = "Ops" },
        new("d", "Dan") { Group = "Sales" },
    ];

    private static readonly ScheduleResource[] Many =
    [
        .. Enumerable
            .Range(0, 30)
            .Select(static i => new ScheduleResource($"{i}", $"P{i}")
            {
                Group =
                    i < 10 ? null
                    : i < 20 ? "A"
                    : "B",
            }),
    ];

    // Ann and Bob, on Monday 2000-01-03.
    private static ScheduleOptions<string> Options(ScheduleView view) =>
        new()
        {
            View = Signal.Create(view),
            Date = Signal.Create(Monday),
            Resources = static () => [new ScheduleResource("a", "Ann"), new ScheduleResource("b", "Bob")],
        };

    private static Appointment<string> At(string key, double from, double to, params string[] resources) => At(key, from, to, 0, resources);

    private static Appointment<string> At(string key, double from, double to, int day, params string[] resources) =>
        ScheduleScene.At(key, from, to, day) with
        {
            Resources = resources,
        };

    private static Appointment<string> AllDay(string key, int from, int to, params string[] resources) =>
        ScheduleScene.AllDay(key, from, to) with
        {
            Resources = resources,
        };

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element after) => (App, Before, After) = (app, before, after);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        // The scroll of the rows.
        public ScrollState Scroll =>
            Descendants(App.Tree.Nodes.GetRef(Before.Node).Parent).Select(node => App.Tree.ScrollStateOf(node)).OfType<ScrollState>().First();

        public Vector2 Offset => Scroll.OffsetValue;

        public static Task<Scene> StartAsync(
            Func<DateRange, IReadOnlyList<Appointment<string>>> appointments,
            ScheduleOptions<string> options,
            Func<float>? width = null
        ) =>
            StartAsync(() =>
            {
                Element schedule = Schedule(appointments, options);
                _ = Effect.Create(() => schedule.Width(width?.Invoke() ?? 760));
                return schedule.Height(400).FlexShrink(0);
            });

        // The schedule at the window's top left, with a focusable box before it and one after it.
        public static async Task<Scene> StartAsync(Func<Element> schedule, bool todayTimer = false)
        {
            Element before = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable().Absolute(left: 0, top: 500);
                    after = Box().Width(20).Height(20).Focusable().Absolute(left: 30, top: 500);
                    return Column(before, schedule(), after);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 2200,
                    Height = 600,
                    TodayTimer = todayTimer,
                }
            );
            if (todayTimer)
            {
                app.Pump(TimeSpan.Zero);
            }
            else
            {
                _ = app.PumpAndSettle();
            }

            return new Scene(app, before, after);
        }

        public string[] Names(SemanticsRole role) => [.. App.FindByRole(role).Select(e => App.AccessibilityOf(e).Name).OfType<string>()];

        public Element[] Items(string title) =>
            [.. App.FindByRole(SemanticsRole.ListItem).Where(e => App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal))];

        public Element Item(string title) => Items(title)[0];

        // The heading of a group.
        public Element Group(string name) =>
            App.FindByRole(SemanticsRole.Group).First(e => App.AccessibilityOf(e).Name?.StartsWith(name + ",", StringComparison.Ordinal) == true);

        public Rect[] Boxes(string title) => [.. Items(title).Select(e => App.AccessibilityOf(e).Bounds)];

        public Rect BoxOf(string title) => Assert.Single(Boxes(title));

        // Where a text is drawn, which may be none of assistive technology's.
        public Rect TextOf(string text) =>
            App.Tree.WindowBoxOf(
                Descendants(App.Tree.Nodes.GetRef(Before.Node).Parent).First(node => App.Tree.Nodes.GetRef(node).Text?.Text.ToString() == text)
            );

        public string Focused() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name ?? string.Empty;

        // The first text of the name of the list the focus is in for assistive technology.
        public string RowOfFocus() => App.AccessibilityTree().Find(App.Tree.MainWindow.Focus.Focused)?.Parent?.Name?.Split(',')[0] ?? string.Empty;

        public string Press(Key key, KeyModifiers with = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, with);
            _ = App.PumpAndSettle();
            return Focused();
        }

        public void Wheel(float x, float y)
        {
            Scroll.ScrollTo(Scroll.OffsetValue - new Vector2(x, y));
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private IEnumerable<Handle<UiNode>> Descendants(Handle<UiNode> node)
        {
            yield return node;
            for (Handle<UiNode> child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                foreach (Handle<UiNode> one in Descendants(child))
                {
                    yield return one;
                }
            }
        }
    }
}
