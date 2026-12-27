using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The month of the schedule (row SC3, design §13.1, "予定表", "月の格子") in a headless window of the "en" locale, whose weeks start on
// Sunday and whose clock starts on Saturday 2000-01-01 at midnight (TestTime.Start): the days, the bands and lines, the number of the
// others in the frame a size changes in, the popup, the keys, Tab, the names, and the frames that allocate nothing. January 2000 shows
// 1999-12-26 to 2000-02-05. The schedule is 700 wide, 100 a day; a day's number takes 24 and a line 20. A focusable box comes before
// it and one after it.
public sealed class ScheduleMonthTests
{
    private static readonly DateOnly January = new(2000, 1, 5);

    /// <summary>
    /// The month asks the app once for its six weeks, under the names of the weekdays, and the grid is named by the month; another
    /// view asks for its own days alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of the month of 2000-01-05 that records the ranges it asks for.
    ///
    /// Steps:
    /// - Read the heads and the grid's name; show the month from Monday, in another window; show the week, then the month again.
    ///
    /// Expected:
    /// - Sunday to Saturday, and January 2000; from Monday to Sunday. The ranges 12-26 to 02-05 (12-27 to 02-06 from Monday), 01-02 to
    ///   01-08, and 12-26 to 02-05 again, once each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Month_ShowsSixWeeks()
    {
        List<string> asked = [];
        IReadOnlyList<Appointment<string>> Ask(DateRange range)
        {
            asked.Add($"{range.Start:MM-dd} {range.End:MM-dd}");
            return [];
        }

        ScheduleOptions<string> options = Month();
        await using Scene scene = await Scene.StartAsync(() => Schedule(Ask, options));
        string[] heads = scene.Names(SemanticsRole.ColumnHeader);
        string grid = Assert.Single(scene.Names(SemanticsRole.Grid));
        await using Scene monday = await Scene.StartAsync(() => Schedule(Ask, Month() with { FirstDayOfWeek = DayOfWeek.Monday }));
        string[] fromMonday = monday.Names(SemanticsRole.ColumnHeader);
        options.View!.Set(ScheduleView.Week);
        _ = scene.App.PumpAndSettle();
        options.View.Set(ScheduleView.Month);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((7, "Sunday", "Saturday", "January 2000"), (heads.Length, heads[0], heads[^1], grid));
        Assert.Equal(("Monday", "Sunday"), (fromMonday[0], fromMonday[^1]));
        Assert.Equal(["12-26 02-05", "12-27 02-06", "01-02 01-08", "12-26 02-05"], asked);
    }

    /// <summary>
    /// A band goes over its days, one for each week, and a line lies under it; each day is a sixth of the height, whatever it holds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The weeks 720 high, 120 each. A trip, all day from Thursday the 6th to Monday the 10th, and a line on Friday the 7th.
    ///
    /// Steps:
    /// - Read the boxes.
    ///
    /// Expected:
    /// - The trip at 400 and 300 wide in the second week, 24 under the week's top; and at 0 and 200 wide a week, 120, below. The line at
    ///   500, 100 wide and 20 high, 20 under the trip.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bands_GoOverTheirDays()
    {
        await using Scene scene = await Scene.StartAsync([AllDay("trip", 6, 11), At("line", 7, 9, 10)], 720);

        float top = scene.Top();
        Rect[] trip = [.. scene.Boxes("trip").Select(static r => Rounded(r))];
        Rect line = Rounded(Assert.Single(scene.Boxes("line")));

        Assert.Equal([new Rect(400, MathF.Round(top + 144), 300, 20), new Rect(0, MathF.Round(top + 264), 200, 20)], trip);
        Assert.Equal(new Rect(500, MathF.Round(top + 164), 100, 20), line);
    }

    /// <summary>
    /// The number of the appointments a day has no line for is right in the very frame that gives the days another height, and a
    /// height that leaves room for as many lines as before counts nothing again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five appointments on Wednesday the 5th. A schedule whose weeks are 6 × 104 high, room for 4 lines of 20 under the number.
    ///
    /// Steps:
    /// - Read what shows; in one frame each, make a week 84, 64, 44, 123.9, and 124 high, and read again.
    ///
    /// Expected:
    /// - 3 and 2 more; 2 and 3 more; 1 and 4 more, also at 44, since a day has two lines at least; 3 and 2 more; all 5. Each height
    ///   presents one frame, and the frame after it draws nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task More_IsRightInTheFrameOfTheNewHeight()
    {
        Signal<float> week = Signal.Create(104f);
        await using Scene scene = await Scene.StartAsync([.. Enumerable.Range(9, 5).Select(static hour => At($"h{hour}", 5, hour, hour + 1))], () =>
            week.Get() * 6
        );
        List<(int, string?, int)> seen = [];
        void Read(int presents) =>
            seen.Add((scene.Names(SemanticsRole.ListItem).Length, scene.Names(SemanticsRole.Button).SingleOrDefault()?[..7], presents));

        Read(0);
        foreach (float height in new[] { 84f, 64f, 44f, 123.9f, 124f })
        {
            week.Set(height);
            int before = scene.App.Frames.PresentCount;
            scene.App.Pump(TimeSpan.Zero);
            Read(scene.App.Frames.PresentCount - before);
            _ = scene.App.PumpAndSettle();
            Assert.Equal(before + 1, scene.App.Frames.PresentCount);
        }

        Assert.Equal([(3, "+2 more", 0), (2, "+3 more", 1), (1, "+4 more", 1), (1, "+4 more", 1), (3, "+2 more", 1), (5, null, 1)], seen);
    }

    /// <summary>
    /// A month where nothing gives it a height has the least height of its weeks: two lines a day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of a month with five appointments on Wednesday the 5th, with no height, in a column with none.
    ///
    /// Steps:
    /// - Read the height of the day the keys are on, a sixth of the weeks, and what shows.
    ///
    /// Expected:
    /// - 64: the number's 24 and two lines of 20. One appointment, and 4 more.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithoutAHeight_ADayHasTwoLines()
    {
        Appointment<string>[] data = [.. Enumerable.Range(9, 5).Select(static hour => At($"h{hour}", 5, hour, hour + 1))];
        await using Scene scene = await Scene.StartAsync(() => Schedule(_ => data, Month()));

        Assert.Equal(64, scene.App.AccessibilityOf(scene.Day()).Bounds.Height, 0.01);
        Assert.Single(scene.Names(SemanticsRole.ListItem));
        Assert.StartsWith("+4 more", Assert.Single(scene.Names(SemanticsRole.Button)), StringComparison.Ordinal);
    }

    /// <summary>
    /// The button of a day opens all of its appointments, which a press, or Tab and Enter, selects.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four appointments and a band on Wednesday the 5th, in weeks with room for 2 lines.
    ///
    /// Steps:
    /// - Press the button; read the popup's list and items. Press the last item; then Tab and Enter from the first item.
    ///
    /// Expected:
    /// - The list is named by the day, with the band first and the four in the order of their starts. The last is selected, then the
    ///   second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task More_OpensTheWholeDay()
    {
        ScheduleOptions<string> options = Month() with { Selected = Signal.Create<Appointment<string>?>(null) };
        IReadOnlyList<Appointment<string>> data =
        [
            AllDay("trip", 5, 6),
            .. Enumerable.Range(9, 4).Select(static hour => At($"h{hour}", 5, hour, hour + 1)),
        ];
        await using Scene scene = await Scene.StartAsync(data, 6 * 64, options);

        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Button)));
        _ = scene.App.PumpAndSettle();
        Element list = Assert.Single(scene.App.FindByRole(SemanticsRole.List, "Wednesday, January 5, 2000"));
        float under = scene.App.AccessibilityOf(list).Bounds.Y;
        Element[] items = [.. scene.App.FindByRole(SemanticsRole.ListItem).Where(e => scene.App.AccessibilityOf(e).Bounds.X >= 0).TakeLast(5)];
        string[] names = [.. items.Select(e => scene.App.AccessibilityOf(e).Name!.Split(',')[0])];
        scene.App.Pointer.Click(items[^1]);
        _ = scene.App.PumpAndSettle();
        string? pressed = options.Selected!.Peek()?.Key;
        _ = scene.App.Focus(items[0]);
        _ = scene.Press(Key.Tab);
        _ = scene.Press(Key.Enter);

        Assert.True(under > 0);
        Assert.Equal(["trip", "h9", "h10", "h11", "h12"], names);
        Assert.Equal(("h12", "h9"), (pressed, options.Selected.Peek()?.Key));
    }

    /// <summary>
    /// The arrows move the day by a day and by a week, and past the weeks shown the schedule shows the month of the day reached; Page
    /// Up and Page Down move by a month, to its last day when it is shorter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The month of today, 2000-01-01, and today's day.
    ///
    /// Steps:
    /// - Focus the day. Press Left, Up, Right, and Down; then Down four times and Page Down from the 29th; then Page Up.
    ///
    /// Expected:
    /// - December 31; 24, in December 1999; 25; January 1, still in December's weeks; January 29, in January; February 29; January 29.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheDay()
    {
        await using Scene scene = await Scene.StartAsync([], 600, Month(new DateOnly(2000, 1, 1)));
        _ = scene.App.Focus(scene.Day());
        string Grid() => Assert.Single(scene.Names(SemanticsRole.Grid));

        Assert.Equal("Friday, December 31, 1999, No appointments", scene.Press(Key.Left));
        Assert.Equal("January 2000", Grid());
        Assert.StartsWith("Friday, December 24, 1999", scene.Press(Key.Up), StringComparison.Ordinal);
        Assert.Equal("December 1999", Grid());
        Assert.StartsWith("Saturday, December 25, 1999", scene.Press(Key.Right), StringComparison.Ordinal);
        Assert.Equal("Saturday, January 1, 2000, Today, No appointments", scene.Press(Key.Down));
        Assert.Equal("December 1999", Grid());
        for (int i = 0; i < 3; i++)
        {
            _ = scene.Press(Key.Down);
        }

        Assert.StartsWith("Saturday, January 29", scene.Press(Key.Down), StringComparison.Ordinal);
        Assert.Equal("January 2000", Grid());
        Assert.StartsWith("Tuesday, February 29", scene.Press(Key.PageDown), StringComparison.Ordinal);
        Assert.Equal("February 2000", Grid());
        Assert.StartsWith("Saturday, January 29", scene.Press(Key.PageUp), StringComparison.Ordinal);
    }

    /// <summary>
    /// From an appointment, Up and Down go through its day and end at the button of the others; Left and Right go to the nearest of
    /// the next day that has any, over the end of a week. The focus selects.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Weeks with room for 3 lines. On Friday the 7th: a band, a at 9:00, b at 11:00, and c at 14:00; on Sunday the 9th: d at 8:00
    ///   and e at 16:00.
    ///
    /// Steps:
    /// - Focus a. Press Up twice, Down three times, Right, Left; then Enter.
    ///
    /// Expected:
    /// - The band twice; a; the button of 2 more, twice; e, the latest; a, the nearest to e's time. Enter opens nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveAmongTheAppointments()
    {
        await using Scene scene = await Scene.StartAsync(
            [AllDay("band", 7, 8), At("a", 7, 9, 10), At("b", 7, 11, 12), At("c", 7, 14, 15), At("d", 9, 8, 9), At("e", 9, 16, 17)],
            6 * 84
        );
        _ = scene.App.Focus(scene.Item("a"));
        List<string> seen = [];
        foreach (Key key in new[] { Key.Up, Key.Up, Key.Down, Key.Down, Key.Down, Key.Right, Key.Left })
        {
            seen.Add(scene.Press(key).Split(',')[0]);
        }

        Assert.Equal(["band", "band", "a", "+2 more", "+2 more", "e", "a"], seen);
    }

    /// <summary>
    /// Tab never stops at the button of a day: Down from the last appointment shown reaches it, Enter opens it, Escape brings the
    /// focus back to it, and Tab goes on from it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four appointments on Wednesday the 5th, in weeks too low for a line, which have two.
    ///
    /// Steps:
    /// - Tab into the schedule, Tab on twice, and Shift+Tab three times; Tab, Down, Enter, Escape, Tab, and Shift+Tab.
    ///
    /// Expected:
    /// - h9, the day, the box after, and back over the day and h9 to the box before. h9, the button, whose name has the day, h9 in the
    ///   popup, the button, the day, and h9.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task More_OpensWithEnter()
    {
        await using Scene scene = await Scene.StartAsync(
            [.. Enumerable.Range(9, 4).Select(static hour => At($"h{hour}", 5, hour, hour + 1))],
            6 * 44
        );
        _ = scene.App.Focus(scene.Before);

        const string More = "+3 more, Wednesday, January 5, 2000";
        string Step(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            string name = scene.Focused();
            return name == More ? "more"
                : name.StartsWith("h9, ", StringComparison.Ordinal) ? "h9"
                : scene.App.Tree.MainWindow.Focus.Focused == scene.Day().Node ? "day"
                : name;
        }

        Assert.Equal(["h9", "day", string.Empty], [Step(Key.Tab), Step(Key.Tab), Step(Key.Tab)]);
        Assert.Equal(
            ["day", "h9", string.Empty],
            [Step(Key.Tab, KeyModifiers.Shift), Step(Key.Tab, KeyModifiers.Shift), Step(Key.Tab, KeyModifiers.Shift)]
        );
        Assert.Equal(
            ["h9", "more", "h9", "more", "day", "h9"],
            [Step(Key.Tab), Step(Key.Down), Step(Key.Enter), Step(Key.Escape), Step(Key.Tab), Step(Key.Tab, KeyModifiers.Shift)]
        );
    }

    /// <summary>
    /// Tab stops at one appointment and at the day, also after the month and the data change; at the day alone without appointments.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on the 5th, b on the 6th of January, and c on February the 9th.
    ///
    /// Steps:
    /// - Tab through the schedule from the box before it; select b, and Tab again; show February, and Tab again; show March.
    ///
    /// Expected:
    /// - a, the day, the box after; b; c; the day.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsTwice()
    {
        ScheduleOptions<string> options = Month() with { Selected = Signal.Create<Appointment<string>?>(null) };
        Appointment<string> b = At("b", 6, 9, 10);
        await using Scene scene = await Scene.StartAsync([At("a", 5, 9, 10), b, At("c", 40, 9, 10)], 600, options);
        string First()
        {
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Focus(scene.Before);
            return scene.Press(Key.Tab);
        }

        Assert.StartsWith("a, ", First(), StringComparison.Ordinal);
        _ = scene.Press(Key.Tab);
        Assert.Equal(scene.Day().Node, scene.App.Tree.MainWindow.Focus.Focused);
        _ = scene.Press(Key.Tab);
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
        options.Selected!.Set(b);
        Assert.StartsWith("b, ", First(), StringComparison.Ordinal);
        options.Date!.Set(new DateOnly(2000, 2, 9));
        Assert.StartsWith("c, ", First(), StringComparison.Ordinal);
        options.Date.Set(new DateOnly(2000, 3, 20));
        Assert.Contains("March", First(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Page Down from an appointment, whose box goes with its month, puts the focus on the same day of the month after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Wednesday 2000-01-05, focused.
    ///
    /// Steps:
    /// - Press Page Down.
    ///
    /// Expected:
    /// - The focus on Saturday 2000-02-05.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageDown_FromAnAppointment_KeepsTheFocusInTheSchedule()
    {
        await using Scene scene = await Scene.StartAsync([At("a", 5, 9, 10)], 600);
        _ = scene.App.Focus(scene.Item("a"));

        Assert.StartsWith("Saturday, February 5, 2000", scene.Press(Key.PageDown), StringComparison.Ordinal);
    }

    /// <summary>
    /// A press on an appointment selects it; a press on a free place of a day moves the day there, stays in the month, and leaves no
    /// appointment selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Wednesday the 5th; weeks 100 high.
    ///
    /// Steps:
    /// - Press a. Press the last day shown, near its bottom right corner.
    ///
    /// Expected:
    /// - a. Then none; Saturday, February 5; the grid still of January.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_SelectsAnAppointment_OrMovesTheDay()
    {
        ScheduleOptions<string> options = Month() with { Selected = Signal.Create<Appointment<string>?>(null) };
        await using Scene scene = await Scene.StartAsync([At("a", 5, 9, 10)], 600, options);

        scene.App.Pointer.Click(scene.Item("a"));
        _ = scene.App.PumpAndSettle();
        string? key = options.Selected!.Peek()?.Key;
        scene.App.Pointer.Click(690, (int)scene.Top() + 590);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", null), (key, options.Selected.Peek()?.Key));
        Assert.Equal("Saturday, February 5, 2000, No appointments", scene.Focused());
        Assert.Equal("January 2000", Assert.Single(scene.Names(SemanticsRole.Grid)));
    }

    /// <summary>
    /// The days that follow the month are those of the day chosen in it: by a press or the keys, by an appointment, or outside the
    /// month. Without a choice, or once another date was shown after it, the date shown stays. The app is asked for the days of the
    /// new view alone, once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The month of Wednesday 2000-01-05, and a on the 26th; weeks 100 high.
    ///
    /// Steps:
    /// - For each case: choose, and show the week, or one day.
    ///
    /// Expected:
    /// - No choice: the week of January 2. A press on the 20th: the week of the 16th, and the 20th alone. The day keys to the 12th:
    ///   the week of the 9th. A press on a: the week of the 23rd. A press on February 2: the week of January 30, and back in the
    ///   month, February. A press on the 20th and then another date of the app: the week of that date.
    /// </remarks>
    /// <param name="choice">What is chosen.</param>
    /// <param name="days">How many days the view after the month shows; 7 for the week.</param>
    /// <param name="first">The first day shown, in days from 2000-01-01.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("none", 7, 1)]
    [InlineData("press", 7, 15)]
    [InlineData("press", 1, 19)]
    [InlineData("keys", 7, 8)]
    [InlineData("appointment", 7, 22)]
    [InlineData("outside", 7, 29)]
    [InlineData("date after", 7, 8)]
    public async Task DaysAfterTheMonth_AreOfTheChosenDay(string choice, int days, int first)
    {
        ScheduleOptions<string> options = Month(new DateOnly(2000, 1, 5));
        List<DateRange> asked = [];
        Element schedule = default;
        var dress = new ScheduleDress(
            static (node, part) =>
            {
                if (part == SchedulePart.Weekday)
                {
                    _ = node.Height(20);
                }
            }
        );
        await using Scene scene = await Scene.StartAsync(() =>
            schedule = Schedule(
                    range =>
                    {
                        asked.Add(range);
                        return (IReadOnlyList<Appointment<string>>)[At("a", 26, 9, 10)];
                    },
                    options,
                    dress
                )
                .Height(620)
        );
        int top = (int)scene.Top();
        switch (choice)
        {
            case "press":
            case "date after":
                scene.App.Pointer.Click(450, top + 390);
                break;
            case "keys":
                scene.App.Pointer.Click(350, top + 190);
                _ = scene.Press(Key.Down);
                break;
            case "appointment":
                scene.App.Pointer.Click(scene.Item("a"));
                break;
            case "outside":
                scene.App.Pointer.Click(350, top + 590);
                break;
            default:
                break;
        }

        _ = scene.App.PumpAndSettle();
        if (choice == "date after")
        {
            options.Date!.Set(new DateOnly(2000, 1, 12));
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal(new DateOnly(1999, 12, 26), Assert.Single(asked).Start);
        asked.Clear();
        options.View!.Set(days == 7 ? ScheduleView.Week : ScheduleView.Days(days));
        _ = scene.App.PumpAndSettle();

        DateOnly from = new DateOnly(2000, 1, 1).AddDays(first);
        Assert.Equal([new DateRange(from, from.AddDays(days - 1))], asked);

        options.View.Set(ScheduleView.Month);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(
            choice == "outside" ? "February 2000" : "January 2000",
            scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Grid))).Name
        );
    }

    /// <summary>
    /// An appointment has its place among all of its day, those without a line included, in the day and in its popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A band of January 4 to 6, and on the 5th a, b, c, and d; weeks with room for three lines.
    ///
    /// Steps:
    /// - Read the places; open the popup of the 5th, and read those in it.
    ///
    /// Expected:
    /// - The band is first of its one, and a the second of the five of the 5th; in the popup, 1 to 5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Places_CountTheWholeDay()
    {
        await using Scene scene = await Scene.StartAsync(
            [AllDay("band", 4, 7), At("a", 5, 9, 10), At("b", 5, 10, 11), At("c", 5, 11, 12), At("d", 5, 12, 13)],
            6 * 84
        );
        int?[] Places() => [.. scene.App.FindByRole(SemanticsRole.ListItem).Select(e => (int?)scene.App.AccessibilityOf(e).PositionInSet)];

        Assert.Equal([1, 2], Places());
        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Button)));
        _ = scene.App.PumpAndSettle();

        Assert.Equal([1, 2, 1, 2, 3, 4, 5], Places());
        Element popup = scene.App.FindByRole(SemanticsRole.List)[^1];
        Assert.Equal("Wednesday, January 5, 2000", scene.App.AccessibilityOf(popup).Name);
        Assert.Equal(5, scene.App.AccessibilityOf(popup).SizeOfSet);
    }

    /// <summary>
    /// A band cut by a full day is one appointment: read once in its week, in the first day it shows on, with its place in that day,
    /// and one stop of the keys, which keep the day they are on; its popup has it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Bands of January 2 to 8, "week", and 3 to 7, "trip", and a line on the 5th, in weeks with room for two lines.
    ///
    /// Steps:
    /// - Read the items and their places; from the trip, press Right six times. Open the popup of the 5th, and read those in it.
    ///
    /// Expected:
    /// - The week, 1, and the trip, 2. The week on the 4th, the button of the 5th, the week on the 6th, the trip on the 7th, the week on
    ///   the 8th, twice, since no day after it has any. In the popup 1 to 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CutBand_IsOneAppointment()
    {
        await using Scene scene = await Scene.StartAsync([AllDay("week", 2, 9), AllDay("trip", 3, 8), At("line", 5, 9, 10)], 6 * 64);
        (string, int?)[] Items() =>
            [
                .. scene
                    .App.FindByRole(SemanticsRole.ListItem)
                    .Select(e => (scene.App.AccessibilityOf(e).Name![..4], (int?)scene.App.AccessibilityOf(e).PositionInSet)),
            ];

        Assert.Equal([("week", 1), ("trip", 2)], Items());
        _ = scene.App.Focus(scene.Item("trip"));
        string[] reached = [.. Enumerable.Range(0, 6).Select(_ => scene.Press(Key.Right)[..4])];
        Assert.Equal(["week", "+2 m", "week", "trip", "week", "week"], reached);

        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Button)));
        _ = scene.App.PumpAndSettle();
        Assert.Equal([("week", 1), ("trip", 2), ("week", 1), ("trip", 2), ("line", 3)], Items());
    }

    /// <summary>
    /// A press on a later part of a cut band selects the appointment, shows it on both parts, puts the focus on the first, and chooses
    /// the day pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The month of <see cref="CutBand_IsOneAppointment"/>, whose app draws an appointment as a box that notes whether it is selected.
    ///
    /// Steps:
    /// - Press the second line of the 6th; then show the view of one day.
    ///
    /// Expected:
    /// - The trip has the focus, and both of its parts are selected; the day shown is the 6th.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CutBand_PressedOnALaterPart_IsSelectedOnTheDayPressed()
    {
        List<AppointmentLook<string>> trips = [];
        ScheduleOptions<string> options = Month() with
        {
            Appointment = look =>
            {
                if (look.Appointment.Get().Key == "trip")
                {
                    trips.Add(look);
                }

                return Elements.Box();
            },
        };
        await using Scene scene = await Scene.StartAsync([AllDay("week", 2, 9), AllDay("trip", 3, 8), At("line", 5, 9, 10)], 6 * 64, options);

        Assert.Equal([(false, true), (true, false)], trips.Select(static look => (look.ContinuesBefore.Get(), look.ContinuesAfter.Get())));
        scene.App.Pointer.Click(450, (int)scene.Top() + 64 + 24 + 30);
        _ = scene.App.PumpAndSettle();
        Assert.StartsWith("trip", scene.Focused(), StringComparison.Ordinal);
        Assert.All(trips, static look => Assert.True(look.IsSelected.Get()));

        options.View!.Set(ScheduleView.Days(1));
        _ = scene.App.PumpAndSettle();
        Assert.Equal("Thursday, January 6, 2000", scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Grid))).Name);
    }

    /// <summary>
    /// A day is a list named by its date, whether it is today, and how many appointments cover it, a band in each of its days.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A band of January 1 and 2, and a line on the 1st, today.
    ///
    /// Steps:
    /// - Read the names of the lists, of the items, and of the day the keys are on; and which nodes are live.
    ///
    /// Expected:
    /// - 42 lists; the 1st "Today, 2 appointments", the 2nd "1 appointment". The band is an item of the 1st and, in the week after,
    ///   of the 2nd. The day has the name of its list. No node is a live region.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Names_AreReadToAssistiveTechnology()
    {
        await using Scene scene = await Scene.StartAsync([AllDay("trip", 1, 3), At("line", 1, 9, 10)], 600);

        string[] lists = scene.Names(SemanticsRole.List);
        Assert.Equal(42, lists.Length);
        Assert.Equal("Friday, December 31, 1999, No appointments", lists[5]);
        Assert.Equal("Saturday, January 1, 2000, Today, 2 appointments", lists[6]);
        Assert.Equal("Sunday, January 2, 2000, 1 appointment", lists[7]);
        Assert.Equal(
            [
                "trip, All day, January 1\u2009\u2013\u20092, 2000",
                "line, 9:00\u2009\u2013\u200910:00\u202fAM, Saturday, January 1, 2000",
                "trip, All day, January 1\u2009\u2013\u20092, 2000",
            ],
            scene.Names(SemanticsRole.ListItem)
        );
        Assert.Equal(lists[6], scene.App.AccessibilityOf(scene.Day()).Name);
    }

    /// <summary>
    /// The numbers of the weeks show where the app asks for them, counted as the locale counts them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The month of January 2000 in en, whose week 1 holds January 1, and in en-GB, whose weeks start on Monday and whose week 1 is
    ///   the first with four days of the year; the latter from Sunday.
    ///
    /// Steps:
    /// - Read the names of the row heads and of the first column head.
    ///
    /// Expected:
    /// - Weeks 1 to 6; weeks 52, 1, 2, 3, 4, 5, of the Mondays from 1999-12-27. "Week" first. None without the option.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WeekNumbers_AreTheLocales()
    {
        await using Scene us = await Scene.StartAsync([], 600, Month() with { ShowWeekNumbers = true });
        await using Scene gb = await Scene.StartAsync(
            () => Schedule(static _ => [], Month() with { ShowWeekNumbers = true, FirstDayOfWeek = DayOfWeek.Sunday }),
            CldrLocales.EnGB
        );
        await using Scene none = await Scene.StartAsync([], 600);

        Assert.Equal(["1", "2", "3", "4", "5", "6"], us.Names(SemanticsRole.RowHeader));
        Assert.Equal(["52", "1", "2", "3", "4", "5"], gb.Names(SemanticsRole.RowHeader));
        Assert.Equal((8, "Week"), (us.Names(SemanticsRole.ColumnHeader).Length, us.Names(SemanticsRole.ColumnHeader)[0]));
        Assert.Empty(none.Names(SemanticsRole.RowHeader));
    }

    /// <summary>
    /// The first and the last month there are show, and the keys stay in them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The months of 0001-01-01 and of 9999-12-31.
    ///
    /// Steps:
    /// - Press Page Up and Left in the first, and Page Down and Right in the last.
    ///
    /// Expected:
    /// - January 1, 1, and December 31, 9999 have the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstAndLastMonth_KeepTheKeys()
    {
        await using Scene first = await Scene.StartAsync([], 600, Month(DateOnly.MinValue));
        await using Scene last = await Scene.StartAsync([], 600, Month(DateOnly.MaxValue));
        first.App.Pointer.Click(5, (int)first.Top() + 5);
        last.App.Pointer.Click(690, (int)last.Top() + 590);
        _ = first.Press(Key.PageUp);
        _ = last.Press(Key.PageDown);

        Assert.Contains("January 1, 1,", first.Press(Key.Left), StringComparison.Ordinal);
        Assert.Contains("December 31, 9999", last.Press(Key.Right), StringComparison.Ordinal);
    }

    /// <summary>
    /// Data the app gives again keeps the element and the focus of an appointment that stays, and one that is no longer of a whole day
    /// is made again as a line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a, a line, and b, all day, on the 5th; a has the focus. The looks given are recorded.
    ///
    /// Steps:
    /// - Give a at another time, and b from 9:00 to 10:00.
    ///
    /// Expected:
    /// - a has the same element and the focus. Three looks, all in the month: a line, a band, and a line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Data_IsReadAgain()
    {
        List<(bool InMonth, bool Band)> looks = [];
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([At("a", 5, 9, 10), AllDay("b", 5, 6)]);
        ScheduleOptions<string> options = Month() with
        {
            Appointment = look =>
            {
                looks.Add((look.InMonth, look.InAllDayRow));
                return Elements.Box();
            },
        };
        await using Scene scene = await Scene.StartAsync(() => Schedule(_ => data.Get(), options).Height(600));
        Element a = scene.Item("a");
        _ = scene.App.Focus(a);
        looks.Sort();

        data.Set([At("a", 5, 14, 15), At("b", 5, 9, 10)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((a.Node, a.Node), (scene.Item("a").Node, scene.App.Tree.MainWindow.Focus.Focused));
        Assert.Equal([(true, false), (true, true), (true, false)], looks);
    }

    /// <summary>
    /// A second press and Enter ask the app to open an appointment, a later part of its band included, or a new one of the whole day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A trip, all day from Thursday the 6th to Monday the 10th, whose band goes on in a second week. The app has an editor.
    ///
    /// Steps:
    /// - Press the trip's later part once, then twice; press Enter on the trip.
    /// - Press the free place of the 5th once, then twice; press Enter.
    ///
    /// Expected:
    /// - The trip twice, then a new appointment of the whole 5th twice. A single press opens nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EnterAndSecondPress_Open()
    {
        List<AppointmentRequest<string>> asked = [];
        Appointment<string> trip = AllDay("trip", 6, 11);
        await using Scene scene = await Scene.StartAsync([trip], 720, Month() with { OpenEditor = asked.Add });
        int top = (int)scene.Top();

        PressTwice(scene, 50, top + 240 + 34, asked);
        _ = scene.App.Focus(scene.Item("trip"));
        _ = scene.Press(Key.Enter);
        PressTwice(scene, 350, top + 120 + 80, asked);
        _ = scene.Press(Key.Enter);

        var existing = new AppointmentRequest<string>(trip, new AppointmentDraft("trip", trip.Start, trip.End, true, null));
        Appointment<string> day = AllDay(string.Empty, 5, 6);
        var created = new AppointmentRequest<string>(null, new AppointmentDraft(string.Empty, day.Start, day.End, true, null));
        Assert.Equal([existing, existing, created, created], asked);
    }

    /// <summary>
    /// A second press and Enter on an appointment in the popup of "+N more" select it, ask the app to open it, and close the popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four appointments on Wednesday the 5th, from 9:00 on, in weeks with room for 2 lines, so that three have no line. The app has
    ///   an editor.
    ///
    /// Steps:
    /// - Press the button "+3 more"; press the popup's last appointment twice.
    /// - Press the button again; press Enter on the popup's third appointment.
    ///
    /// Expected:
    /// - The first press selects the last one, asks for nothing, and leaves the popup open; the second asks for it and closes the
    ///   popup. Enter selects the third, asks for it, and closes the popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task More_OpensAnAppointmentOfThePopup()
    {
        List<AppointmentRequest<string>> asked = [];
        ScheduleOptions<string> options = Month() with { OpenEditor = asked.Add, Selected = Signal.Create<Appointment<string>?>(null) };
        Appointment<string>[] data = [.. Enumerable.Range(9, 4).Select(static hour => At($"h{hour}", 5, hour, hour + 1))];
        await using Scene scene = await Scene.StartAsync(data, 6 * 64, options);
        const string Day = "Wednesday, January 5, 2000";
        bool IsOpen() => scene.App.FindByRole(SemanticsRole.List, Day).Count > 0;
        Element[] OpenPopup()
        {
            scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Button)));
            _ = scene.App.PumpAndSettle();
            Assert.True(IsOpen());
            return [.. scene.App.FindByRole(SemanticsRole.ListItem).TakeLast(4)];
        }

        Element last = OpenPopup()[3];
        scene.App.Pointer.Click(last);
        _ = scene.App.PumpAndSettle();
        (int first, string? selected, bool open) = (asked.Count, options.Selected!.Peek()?.Key, IsOpen());
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        bool afterPresses = IsOpen();
        _ = scene.App.Focus(OpenPopup()[2]);
        _ = scene.Press(Key.Enter);

        Assert.Equal((0, "h12", true), (first, selected, open));
        Assert.Equal((false, false), (afterPresses, IsOpen()));
        Assert.Equal("h11", options.Selected.Peek()?.Key);
        Assert.Equal([data[3], data[2]], asked.Select(static request => request.Existing));
    }

    /// <summary>
    /// Delete asks the app to delete the appointment that has the focus, and the focus goes to the next one shown of the day, then to
    /// the day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a, b, and c on the 5th, one after the other, in weeks with room for all.
    ///
    /// Steps:
    /// - Focus b, then press Delete three times.
    ///
    /// Expected:
    /// - b, c, and a are deleted; the focus is on c, on a, then on the day.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Delete_MovesTheFocusOn()
    {
        List<string> deleted = [];
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([
            At("a", 5, 9, 10),
            At("b", 5, 10, 11),
            At("c", 5, 11, 12),
        ]);
        ScheduleOptions<string> options = Month() with
        {
            Delete = one =>
            {
                deleted.Add(one.Key);
                data.Set([.. data.Peek().Where(other => other.Key != one.Key)]);
                return null;
            },
        };
        await using Scene scene = await Scene.StartAsync(() => Schedule(_ => data.Get(), options).Height(740));
        _ = scene.App.Focus(scene.Item("b"));
        string[] names = [.. Enumerable.Range(0, 3).Select(_ => scene.Press(Key.Delete)[..2])];

        Assert.Equal(["b", "c", "a"], deleted);
        Assert.Equal(["c,", "a,"], names[..2]);
        Assert.Equal(scene.Day().Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A drag in the month moves nothing and traces nothing, and the app is asked for its appointments no more than it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on the 5th; the app takes changes and has an editor, and counts the ranges it is asked for.
    ///
    /// Steps:
    /// - Drag a to the next week, then drag over free places.
    ///
    /// Expected:
    /// - No change and no request; one range asked for.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ChangesNothing()
    {
        int asked = 0;
        int calls = 0;
        ScheduleOptions<string> options = Month() with
        {
            Change = _ =>
            {
                calls++;
                return null;
            },
            OpenEditor = _ => calls++,
        };
        await using Scene scene = await Scene.StartAsync(() =>
            Schedule(
                    _ =>
                    {
                        asked++;
                        return [At("a", 5, 9, 10)];
                    },
                    options
                )
                .Height(740)
        );
        Rect a = scene.Boxes("a").Single();
        foreach (int y in new[] { (int)a.Y + 5, (int)a.Y + 60 })
        {
            scene.App.Pointer.Move((int)a.X + 20, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move((int)a.X + 90, y + 40);
            scene.App.Pointer.Move((int)a.X + 150, y + 120);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal((0, 1), (calls, asked));
        Assert.Equal(a, scene.Boxes("a").Single());
    }

    /// <summary>
    /// A month of 500 appointments makes the elements it shows alone, and a frame that only draws it allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 500 appointments over the 42 days, 11 or 12 a day, in weeks with room for 3 lines; the box before it, which a
    ///   transform moves. 40 frames warm it up.
    ///
    /// Steps:
    /// - Count the items and the buttons; move the box and draw a frame, 1,000 times.
    ///
    /// Expected:
    /// - 84 items, 2 a day, and 42 buttons. No byte.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DrawingFiveHundred_AllocatesNothing()
    {
        IReadOnlyList<Appointment<string>> data = [.. Enumerable.Range(0, 500).Select(static i => At($"a{i}", (i % 42) - 5, i / 42, (i / 42) + 1))];
        await using Scene scene = await Scene.StartAsync(data, 6 * 84);
        int items = scene.Names(SemanticsRole.ListItem).Length;
        int buttons = scene.Names(SemanticsRole.Button).Length;
        void Step(int index)
        {
            _ = scene.Before.Transform(Matrix3x2.CreateTranslation(index & 1, 0));
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        int before = scene.App.Frames.PresentCount;
        PerformanceAssert.DoesNotAllocate(1_000, Step);
        Assert.True(scene.App.Frames.PresentCount >= before + 1_000);
        Assert.Equal((84, 42), (items, buttons));
    }

    // The first press opens nothing; the second of the two does.
    private static void PressTwice(Scene scene, int x, int y, List<AppointmentRequest<string>> asked)
    {
        int before = asked.Count;
        scene.App.Pointer.Click(x, y);
        Assert.Equal(before, asked.Count);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
    }

    private static ScheduleOptions<string> Month(DateOnly? date = null) =>
        new() { View = Signal.Create(ScheduleView.Month), Date = Signal.Create(date ?? January) };

    // An appointment from an hour to another of a day of January 2000, whose title is its key.
    private static Appointment<string> At(string key, int day, double from, double to)
    {
        DateTime midnight = new DateTime(1999, 12, 31).AddDays(day);
        return new Appointment<string>(key, key, midnight.AddHours(from), midnight.AddHours(to));
    }

    private static Appointment<string> AllDay(string key, int from, int to) => At(key, from, 0, (to - from) * 24) with { AllDay = true };

    private static Rect Rounded(Rect rect) => new(MathF.Round(rect.X), MathF.Round(rect.Y), MathF.Round(rect.Width), MathF.Round(rect.Height));

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element after) => (App, Before, After) = (app, before, after);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        // The weeks as high as given, under the heads of the weekdays.
        public static Task<Scene> StartAsync(IReadOnlyList<Appointment<string>> appointments, float weeks, ScheduleOptions<string>? options = null) =>
            StartAsync(appointments, () => weeks, options);

        public static Task<Scene> StartAsync(
            IReadOnlyList<Appointment<string>> appointments,
            Func<float> weeks,
            ScheduleOptions<string>? options = null
        ) =>
            StartAsync(() =>
            {
                Element schedule = default;
                var dress = new ScheduleDress(
                    (node, part) =>
                    {
                        if (part == SchedulePart.Weekday)
                        {
                            _ = node.Height(20);
                        }
                    }
                );
                schedule = Schedule(_ => appointments, options ?? Month(), dress);
                _ = Effect.Create(() => schedule.Height(20 + weeks()));
                return schedule;
            });

        public static async Task<Scene> StartAsync(Func<Element> schedule, LocaleData? locale = null)
        {
            Element before = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Elements.Box().Width(20).Height(20).Focusable();
                    after = Elements.Box().Width(20).Height(20).Focusable();
                    return Column(before, schedule().Width(700), after);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 700,
                    Height = 900,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, after);
        }

        public string[] Names(SemanticsRole role) => [.. App.FindByRole(role).Select(e => App.AccessibilityOf(e).Name!)];

        public Element Day() => Assert.Single(App.FindByRole(SemanticsRole.GridCell));

        // The top of the first week.
        public float Top()
        {
            Rect head = App.AccessibilityOf(App.FindByRole(SemanticsRole.ColumnHeader)[0]).Bounds;
            return head.Y + head.Height;
        }

        public Element Item(string title) => Items(title).First();

        public IEnumerable<Rect> Boxes(string title) => Items(title).Select(e => App.AccessibilityOf(e).Bounds);

        public string Focused() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name ?? string.Empty;

        public string Press(Key key)
        {
            _ = App.Keyboard.Press(key);
            _ = App.PumpAndSettle();
            return Focused();
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private IEnumerable<Element> Items(string title) =>
            App.FindByRole(SemanticsRole.ListItem).Where(e => App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal));
    }
}
