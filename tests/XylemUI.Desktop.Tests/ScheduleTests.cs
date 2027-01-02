using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The schedule (row SC2, design §13.1, "予定表") in a headless window of the "en" locale, whose weeks start on Sunday and whose clock
// starts on Saturday 2000-01-01 at midnight (TestTime.Start): the days of its views, the places of the boxes, the selection, the
// keys, Tab, the names, the line of now, and what the app gives and writes. The schedule is 764 × 500: 64 for the hours' labels and
// 700 for the days, with 48 for an hour. A focusable box comes before it and one after it.
public sealed class ScheduleTests
{
    private static readonly DateOnly Monday = new(2000, 1, 3);

    /// <summary>
    /// Each view shows its days and asks the app for them: the week from the locale's first day or the option's, the week without
    /// the locale's weekend, and a number of days from the date.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule at Wednesday 2000-01-05 that records the ranges it asks for.
    ///
    /// Steps:
    /// - Read the names of the column heads in the week, the week without its weekend, and 3 days; then in a week from Monday.
    ///
    /// Expected:
    /// - Sunday the 2nd to Saturday the 8th; Monday to Friday; Wednesday to Friday; Monday the 3rd to Sunday the 9th. One call for
    ///   each, of the first and the last of those days.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Views_ShowTheirDays()
    {
        Signal<ScheduleView> view = Signal.Create(ScheduleView.Week);
        Signal<DateOnly> date = Signal.Create(new DateOnly(2000, 1, 5));
        List<(int, int)> asked = [];
        IReadOnlyList<Appointment<string>> Ask(DateRange range)
        {
            asked.Add((range.Start.Day, range.End.Day));
            return [];
        }

        await using Scene scene = await Scene.StartAsync(() => Schedule(Ask, new ScheduleOptions<string> { View = view, Date = date }));
        string[] week = scene.Heads();
        view.Set(ScheduleView.WorkWeek);
        string[] work = scene.Heads();
        view.Set(ScheduleView.Days(3));
        string[] three = scene.Heads();
        await using Scene monday = await Scene.StartAsync(() =>
            Schedule(Ask, new ScheduleOptions<string> { Date = date, FirstDayOfWeek = DayOfWeek.Monday })
        );

        Assert.Equal((7, "Sunday, January 2, 2000", "Saturday, January 8, 2000"), (week.Length, week[0], week[^1]));
        Assert.Equal((5, "Monday, January 3, 2000", "Friday, January 7, 2000"), (work.Length, work[0], work[^1]));
        Assert.Equal((3, "Wednesday, January 5, 2000", "Friday, January 7, 2000"), (three.Length, three[0], three[^1]));
        Assert.Equal("Monday, January 3, 2000", monday.Heads()[0]);
        Assert.Equal([(2, 8), (3, 7), (5, 7), (3, 9)], asked);
    }

    /// <summary>
    /// The locale decides the weekend that a week without one leaves out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of the week without its weekend at Wednesday 2000-01-05 in Arabic of Egypt, whose week starts on Saturday and
    ///   whose weekend is Friday and Saturday.
    ///
    /// Steps:
    /// - Read the names of the column heads.
    ///
    /// Expected:
    /// - Sunday the 2nd to Thursday the 6th.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WorkWeek_LeavesOutTheLocalesWeekend()
    {
        LocaleData locale = CldrLocales.ArEG;
        var options = new ScheduleOptions<string> { View = Signal.Create(ScheduleView.WorkWeek), Date = Signal.Create(new DateOnly(2000, 1, 5)) };
        await using Scene scene = await Scene.StartAsync(() => Schedule(static _ => [], options), locale: locale);

        var format = DateFormatter.FromSkeleton(locale, "yMMMMEEEEd", use24HourFormat: false);
        Assert.Equal([.. Enumerable.Range(2, 5).Select(day => format.Of(new DateOnly(2000, 1, day)).ToString())], scene.Heads());
    }

    /// <summary>
    /// A box lies at its times in its day's column, and the ones that overlap share the column; the grid opens at 6:00.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with a, 9:00 to 11:00, and b, 10:00 to 11:30, on that Monday.
    ///
    /// Steps:
    /// - Read the boxes of a and b, and of the column head of Monday.
    ///
    /// Expected:
    /// - Monday's column is 100 wide at 164. a at its left, 50 wide and 96 high; b at 214, 50 wide and 72 high, 48 below a. The time
    ///   9:00 is 3 hours, 144, under the top of the grid of the hours, which is under the head and one line of 24 of the all-day row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Boxes_LieAtTheirTimes()
    {
        await using Scene scene = await Scene.StartAsync([At("a", 9, 11), At("b", 10, 11.5)]);

        Rect head = scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.ColumnHeader)[1]).Bounds;
        Rect a = scene.BoxOf("a");
        Rect b = scene.BoxOf("b");

        Assert.Equal(164, head.X, 0.01f);
        Assert.Equal(100, head.Width, 0.01f);
        Assert.Equal((164f, 50f, 96f), (MathF.Round(a.X, 2), MathF.Round(a.Width, 2), MathF.Round(a.Height, 2)));
        Assert.Equal((214f, 50f, 72f), (MathF.Round(b.X, 2), MathF.Round(b.Width, 2), MathF.Round(b.Height, 2)));
        Assert.Equal(48, b.Y - a.Y, 0.01f);
        Assert.Equal(head.Y + head.Height + 24 + 144, a.Y, 0.01f);
    }

    /// <summary>
    /// The hours open at the time the app gives, scroll under the heads and the all-day row, which stay, and keep their place when
    /// the days move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03, opened at 8:00, with a, 9:00 to 10:00 on that Monday, and b at the same time a week later.
    ///
    /// Steps:
    /// - Read how far a is under the all-day row; turn the wheel by 24 down over the hours and read it again, with the places of the
    ///   heads and of the all-day row before and after; show the week after and read b.
    ///
    /// Expected:
    /// - 48, an hour; 24, with the heads and the all-day row where they were; 24.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Hours_OpenAtTheInitialTime_AndStayWhenTheDaysMove()
    {
        Signal<DateOnly> date = Signal.Create(Monday);
        var options = new ScheduleOptions<string> { Date = date, InitialTime = new TimeOnly(8, 0) };
        await using Scene scene = await Scene.StartAsync([At("a", 9, 10), At("b", 9, 10, day: 7)], options);
        float Head() => scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.ColumnHeader)[0]).Bounds.Y;
        Rect AllDays() => scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.List, "All day")[0]).Bounds;
        float Under(string title) => scene.BoxOf(title).Y - AllDays().Y - AllDays().Height;

        (float opened, float head, float allDay) = (Under("a"), Head(), AllDays().Y);
        scene.Wheel(400, 300, 24);
        _ = scene.App.PumpAndSettle();
        (float scrolled, float headAfter, float allDayAfter) = (Under("a"), Head(), AllDays().Y);
        date.Set(Monday.AddDays(7));
        _ = scene.App.PumpAndSettle();
        float moved = Under("b");

        Assert.Equal(48, opened, 0.01f);
        Assert.Equal(24, scrolled, 0.01f);
        Assert.Equal((head, allDay), (headAfter, allDayAfter));
        Assert.Equal(scrolled, moved, 0.01f);
    }

    /// <summary>
    /// The content an app gives fills the appointment's box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with an appointment a of Monday 9:00 to 11:00, whose content is an empty box.
    ///
    /// Steps:
    /// - Read where the content is drawn.
    ///
    /// Expected:
    /// - It is as wide as the day's column, 100, and as high as two hours, 96.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_FillsItsBox()
    {
        Element content = default;
        await using Scene scene = await Scene.StartAsync([At("a", 9, 11)], At(Monday) with { Appointment = _ => content = Elements.Box() });

        Rect drawn = scene.App.Tree.DrawnRectOf(content.Node);

        Assert.Equal(100, drawn.Width, 0.01f);
        Assert.Equal(96, drawn.Height, 0.01f);
    }

    /// <summary>
    /// The all-day row is always there, one line high at least, and shows five lines; the button under a day opens all of that day's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with no appointment, then with 7 all-day appointments of that Monday.
    ///
    /// Steps:
    /// - Read the height of the row's list in both. Count the row's appointments, press the button, and count the popup's; press the
    ///   popup's last.
    ///
    /// Expected:
    /// - 24, then 144, 5 lines and the button's. 5 in the row; a button "+2 more"; 7 in the popup; the 7th is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllDayRow_ShowsFiveLines_AndOpensTheRest()
    {
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([]);
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        await using Scene scene = await Scene.StartAsync(() => Schedule(_ => data.Get(), At(Monday) with { Selected = selected }));
        float Height() => scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.List, "All day")[0]).Bounds.Height;

        float empty = Height();
        data.Set([.. Enumerable.Range(1, 7).Select(static i => AllDay($"d{i}", 0, 1))]);
        _ = scene.App.PumpAndSettle();
        float full = Height();
        int shown = scene.App.FindByRole(SemanticsRole.ListItem).Count;
        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "+2 more")));
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<Element> all = scene.App.FindByRole(SemanticsRole.ListItem);
        scene.App.Pointer.Click(all.Last(e => scene.App.AccessibilityOf(e).Name!.StartsWith("d7", StringComparison.Ordinal)));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((24f, 144f), (empty, full));
        Assert.Equal((5, 12), (shown, all.Count));
        Assert.Equal("d7", selected.Peek()?.Key);
    }

    /// <summary>
    /// A press on an appointment selects it and focuses it; a press on a free time leaves none selected and moves the slot there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with a, 9:00 to 10:00, on that Monday.
    ///
    /// Steps:
    /// - Click a; read the selection and the focus. Click 60 to the right of a's column and 10 under a's top, in Tuesday's column;
    ///   read them again.
    ///
    /// Expected:
    /// - a, with the focus on a, selected for assistive technology; none, with the focus on 9:00 AM of Tuesday.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_SelectsAnAppointment_OrMovesTheSlot()
    {
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        await using Scene scene = await Scene.StartAsync([At("a", 9, 10)], At(Monday) with { Selected = selected });

        scene.App.Pointer.Click(scene.Box("a"));
        _ = scene.App.PumpAndSettle();
        (string? key, string name) = (selected.Peek()?.Key, scene.Focused());
        bool isSelected = scene.App.AccessibilityOf(scene.Box("a")).States == (SemanticsStates.Selectable | SemanticsStates.Selected);
        Rect a = scene.BoxOf("a");
        scene.App.Pointer.Click((int)(a.X + 160), (int)(a.Y + 10));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("a", true), (key, isSelected));
        Assert.StartsWith("a, 9:00", name, StringComparison.Ordinal);
        Assert.Null(selected.Peek());
        Assert.Equal("9:00\u202fAM, Tuesday, January 4, 2000", scene.Focused());
    }

    /// <summary>
    /// The arrows move the slot by a slot and by a day, Page Up and Page Down by the view's days, and past the days shown the
    /// schedule shows those of the day reached.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Saturday 2000-01-01, the slot at 6:00 of today.
    ///
    /// Steps:
    /// - Focus the slot. Press Down, Right, Page Down, Up, Left, and Page Up; read the focused name after each, and the first head
    ///   after Right.
    ///
    /// Expected:
    /// - 6:30 of the 1st; of the 2nd, with the week from the 2nd; of the 9th; 6:00 of the 9th; of the 8th; of the 1st.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheSlot()
    {
        await using Scene scene = await Scene.StartAsync(() => Schedule<string>(static _ => []));
        _ = scene.App.Focus(scene.Slot());

        Assert.Equal("6:30\u202fAM, Saturday, January 1, 2000", scene.Press(Key.Down));
        Assert.Equal("6:30\u202fAM, Sunday, January 2, 2000", scene.Press(Key.Right));
        Assert.StartsWith("Sunday, January 2", scene.Heads()[0], StringComparison.Ordinal);
        Assert.Equal("6:30\u202fAM, Sunday, January 9, 2000", scene.Press(Key.PageDown));
        Assert.Equal("6:00\u202fAM, Sunday, January 9, 2000", scene.Press(Key.Up));
        Assert.Equal("6:00\u202fAM, Saturday, January 8, 2000", scene.Press(Key.Left));
        Assert.Equal("6:00\u202fAM, Saturday, January 1, 2000", scene.Press(Key.PageUp));
    }

    /// <summary>
    /// In the week without its weekend, the slot goes from Friday to Monday and back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week without its weekend of Friday 2000-01-07; the slot on that Friday, by a press on its column.
    ///
    /// Steps:
    /// - Press Right, then Left.
    ///
    /// Expected:
    /// - Monday the 10th, then Friday the 7th.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_PassOverTheWeekend()
    {
        ScheduleOptions<string> options = At(new DateOnly(2000, 1, 7)) with { View = Signal.Create(ScheduleView.WorkWeek) };
        await using Scene scene = await Scene.StartAsync(() => Schedule(static _ => [], options));
        scene.App.Pointer.Click(750, 300);
        _ = scene.App.PumpAndSettle();

        Assert.Contains("Friday, January 7", scene.Focused(), StringComparison.Ordinal);
        Assert.Contains("Monday, January 10", scene.Press(Key.Right), StringComparison.Ordinal);
        Assert.Contains("Friday, January 7", scene.Press(Key.Left), StringComparison.Ordinal);
    }

    /// <summary>
    /// From an appointment, Up and Down go through its day, the all-day ones first, and Left and Right to the nearest in time of the
    /// next day that has one; the focus selects.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03: that Monday a, 9:00 to 10:00, and b, 14:00 to 15:00; Wednesday c, 8:00 to 9:00, and d, 15:00
    ///   to 16:00; and trip, all day on Monday.
    ///
    /// Steps:
    /// - Focus b. Press Up twice, Up again, Down twice, Right, Up, Left; read the selected key after each.
    ///
    /// Expected:
    /// - a, trip, trip, a, b, d, c, a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveAmongTheAppointments()
    {
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        await using Scene scene = await Scene.StartAsync(
            [At("a", 9, 10), At("b", 14, 15), At("c", 8, 9, day: 2), At("d", 15, 16, day: 2), AllDay("trip", 0, 1)],
            At(Monday) with
            {
                Selected = selected,
            }
        );
        _ = scene.App.Focus(scene.Box("b"));
        _ = scene.App.PumpAndSettle();
        List<string?> seen = [];

        foreach (Key key in new[] { Key.Up, Key.Up, Key.Up, Key.Down, Key.Down, Key.Right, Key.Up, Key.Left })
        {
            _ = scene.Press(key);
            seen.Add(selected.Peek()?.Key);
        }

        Assert.Equal(["a", "trip", "trip", "a", "b", "d", "c", "a"], seen);
    }

    /// <summary>
    /// Page Down from an appointment, whose box goes with its days, puts the focus on the slot of its start in the days after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with a, 9:00 to 10:00, on that Monday, focused.
    ///
    /// Steps:
    /// - Press Page Down.
    ///
    /// Expected:
    /// - The focus on 9:00 AM of Monday 2000-01-10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageDown_FromAnAppointment_KeepsTheFocusInTheSchedule()
    {
        await using Scene scene = await Scene.StartAsync([At("a", 9, 10)]);
        _ = scene.App.Focus(scene.Box("a"));

        Assert.Equal("9:00\u202fAM, Monday, January 10, 2000", scene.Press(Key.PageDown));
    }

    /// <summary>
    /// Alt with Page Down and Page Up shows the days after and before in each view, from the slot and from an appointment, as the keys
    /// without Alt do.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day, three days, the week, and the week without its weekend, each of Monday 2000-01-03 with a, 9:00 to 10:00, on that Monday.
    ///
    /// Steps:
    /// - Focus the slot and press Alt and Page Down, then Alt and Page Up. Focus a and press Alt and Page Down.
    ///
    /// Expected:
    /// - The slot the view's days after the first day shown, then back on it; and on 9:00 AM the view's days after Monday the 3rd.
    /// </remarks>
    /// <param name="view">The view.</param>
    /// <param name="first">The first day shown, which has the slot.</param>
    /// <param name="firstAfter">The first of the days after.</param>
    /// <param name="after">The day the view's days after Monday the 3rd.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("day", "Monday, January 3, 2000", "Tuesday, January 4, 2000", "Tuesday, January 4, 2000")]
    [InlineData("three days", "Monday, January 3, 2000", "Thursday, January 6, 2000", "Thursday, January 6, 2000")]
    [InlineData("week", "Sunday, January 2, 2000", "Sunday, January 9, 2000", "Monday, January 10, 2000")]
    [InlineData("work week", "Monday, January 3, 2000", "Monday, January 10, 2000", "Monday, January 10, 2000")]
    public async Task AltPageKeys_ShowTheDaysAfterAndBefore_InEachView(string view, string first, string firstAfter, string after)
    {
        ScheduleView shown = view switch
        {
            "day" => ScheduleView.Days(1),
            "three days" => ScheduleView.Days(3),
            "week" => ScheduleView.Week,
            _ => ScheduleView.WorkWeek,
        };
        await using Scene scene = await Scene.StartAsync([At("a", 9, 10)], At(Monday) with { View = Signal.Create(shown) });
        _ = scene.App.Focus(scene.Slot());

        Assert.EndsWith(firstAfter, scene.Press(Key.PageDown, KeyModifiers.Alt), StringComparison.Ordinal);
        Assert.EndsWith(first, scene.Press(Key.PageUp, KeyModifiers.Alt), StringComparison.Ordinal);
        _ = scene.App.Focus(scene.Box("a"));
        Assert.Equal($"9:00\u202fAM, {after}", scene.Press(Key.PageDown, KeyModifiers.Alt));
    }

    /// <summary>
    /// Tab stops at one appointment, the selected one or the first, and at the slot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with a, 9:00 to 10:00, and b, 14:00 to 15:00, on that Monday, between two focusable boxes.
    ///
    /// Steps:
    /// - Focus the box before and press Tab three times; set the selection to b, focus the box before, and press Tab.
    ///
    /// Expected:
    /// - a, the slot, the box after; b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsTwice()
    {
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        Appointment<string> b = At("b", 14, 15);
        await using Scene scene = await Scene.StartAsync([At("a", 9, 10), b], At(Monday) with { Selected = selected });
        _ = scene.App.Focus(scene.Before);

        Assert.StartsWith("a, ", scene.Press(Key.Tab), StringComparison.Ordinal);
        _ = scene.Press(Key.Tab);
        Assert.Equal(scene.Slot().Node, scene.App.Tree.MainWindow.Focus.Focused);
        _ = scene.Press(Key.Tab);
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
        selected.Set(b);
        _ = scene.App.Focus(scene.Before);
        Assert.StartsWith("b, ", scene.Press(Key.Tab), StringComparison.Ordinal);
    }

    /// <summary>
    /// Assistive technology reads a grid named by the days, a list for each day named by the date and its count, and each
    /// appointment's title, times, category, and repetition, with its place in its list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03: that Monday "Review", 9:00 to 10:00, of the category Work, that repeats, and
    ///   "Late", 12:00 to 13:00; an empty title from 22:00 on Tuesday to 2:00 on Wednesday; and "Trip", all day from Thursday to Friday.
    ///
    /// Steps:
    /// - Read the grid's name, the names of the lists, the names of the list items, and their places and counts.
    ///
    /// Expected:
    /// - The names below, the night's appointment twice, once a day. Late is the second of two; the others are the first of one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Names_AreReadToAssistiveTechnology()
    {
        Appointment<string> review = At("Review", 9, 10) with { Category = new AppointmentCategory("Work", Color.FromRgb(0x0F6CBD)), Repeats = true };
        Appointment<string> night = At("n", 22, 26, day: 1) with { Title = string.Empty };
        await using Scene scene = await Scene.StartAsync([review, At("Late", 12, 13), night, AllDay("Trip", 3, 5)]);

        string[] Names(SemanticsRole role) => [.. scene.App.FindByRole(role).Select(e => scene.App.AccessibilityOf(e).Name!)];
        string[] lists = Names(SemanticsRole.List);
        string[] items = Names(SemanticsRole.ListItem);

        Assert.Equal("January 2\u2009\u2013\u20098, 2000", Assert.Single(Names(SemanticsRole.Grid)));
        Assert.Equal(["All day", "Sunday, January 2, 2000, No appointments", "Monday, January 3, 2000, 2 appointments"], lists[..3]);
        Assert.Equal(
            [
                "Trip, All day, January 6\u2009\u2013\u20097, 2000",
                "Review, 9:00\u2009\u2013\u200910:00\u202fAM, Monday, January 3, 2000, Work, Repeats",
                "Late, 12:00\u2009\u2013\u20091:00\u202fPM, Monday, January 3, 2000",
                "(No title), January 4, 2000 at 10:00\u202fPM to January 5, 2000 at 2:00\u202fAM",
                "(No title), January 4, 2000 at 10:00\u202fPM to January 5, 2000 at 2:00\u202fAM",
            ],
            items
        );
        Assert.Equal([1, 1, 2, 1, 1], scene.App.FindByRole(SemanticsRole.ListItem).Select(e => scene.App.AccessibilityOf(e).PositionInSet));
        Assert.Equal([1, 0, 2, 1], scene.App.FindByRole(SemanticsRole.List).Take(4).Select(e => scene.App.AccessibilityOf(e).SizeOfSet));
    }

    /// <summary>
    /// The line of now lies at the time in today's column and moves each minute, with no frame between; at midnight today moves on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of 2 days from Saturday 2000-01-01 00:00 with the headless window's today timer on.
    ///
    /// Steps:
    /// - Read whether a frame is asked for, the names of the heads, and the line's place; advance the clock 59 seconds and read
    ///   whether a frame is asked for; pump to 1:00 and read the line's place; pump to the next day's 0:30 and read the heads.
    ///
    /// Expected:
    /// - No frame; the first head today's; the line in the first column. No frame. The line 48 lower. The second head today's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Now_MovesEachMinute()
    {
        Signal<bool> shown = Signal.Create(true);
        Dictionary<SchedulePart, List<Element>> parts = [];
        var dress = new ScheduleDress(
            (node, part) =>
            {
                parts.TryAdd(part, []);
                parts[part].Add(node);
            }
        );
        var options = new ScheduleOptions<string> { View = Signal.Create(ScheduleView.Days(2)) };
        await using Scene scene = await Scene.StartAsync(() => Show(shown, () => Sized(Schedule(static _ => [], options, dress))), todayTimer: true);
        float Line() => scene.App.Tree.DrawnRectOf(parts[SchedulePart.Now][0].Node).Y;

        (bool frame, string first, float start) = (scene.App.FramePending, scene.Heads()[0], Line());
        scene.App.Time.Advance(TimeSpan.FromSeconds(59));
        bool frameBefore = scene.App.FramePending;
        scene.App.Pump(TimeSpan.FromMinutes(60) - TimeSpan.FromSeconds(59));
        float hour = Line();
        scene.App.Pump(TimeSpan.FromHours(23.5));
        string[] next = scene.Heads();
        shown.Set(false);

        Assert.Equal((false, false), (frame, frameBefore));
        Assert.EndsWith("Today", first, StringComparison.Ordinal);
        Assert.Equal(48, hour - start, 0.5f);
        Assert.Equal((false, true), (next[0].EndsWith("Today", StringComparison.Ordinal), next[1].EndsWith("Today", StringComparison.Ordinal)));
        Assert.Equal(0, scene.App.Time.PendingTimers);
    }

    /// <summary>
    /// The line of now is drawn on today alone, and not where the app turns it off; where it is not drawn, the clock waits for the
    /// next midnight and not for the next minute.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The headless window's today timer on, at Saturday 2000-01-01 0:00. Three schedules, one after another: 2 days from today, 2
    ///   days from today with ShowNow false, and 2 days from Monday 2000-01-03.
    ///
    /// Steps:
    /// - Read which columns show the line, and how long the clock waits.
    ///
    /// Expected:
    /// - The first column alone, and a minute; no column, and 24 hours; no column, and 24 hours.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Now_IsOnTodayAlone_AndCanBeOff()
    {
        static async Task<(bool, bool, TimeSpan?)> ReadAsync(ScheduleOptions<string> options)
        {
            List<Element> lines = [];
            var dress = new ScheduleDress(
                (node, part) =>
                {
                    if (part == SchedulePart.Now)
                    {
                        lines.Add(node);
                    }
                }
            );
            Signal<bool> shown = Signal.Create(true);
            options = options with { View = Signal.Create(ScheduleView.Days(2)) };
            await using Scene scene = await Scene.StartAsync(
                () => Show(shown, () => Sized(Schedule(static _ => [], options, dress))),
                todayTimer: true
            );
            Assert.Equal(2, lines.Count);
            bool Drawn(int day) => scene.App.Tree.Nodes.GetRef(lines[day].Node).Input?.Invisible != true;
            (bool, bool, TimeSpan?) read = (Drawn(0), Drawn(1), scene.App.Time.UntilNextTimer());
            shown.Set(false);
            return read;
        }

        Assert.Equal((true, false, TimeSpan.FromMinutes(1)), await ReadAsync(new ScheduleOptions<string>()));
        Assert.Equal((false, false, TimeSpan.FromDays(1)), await ReadAsync(new ScheduleOptions<string> { ShowNow = false }));
        Assert.Equal((false, false, TimeSpan.FromDays(1)), await ReadAsync(At(Monday)));
    }

    /// <summary>
    /// A window that becomes active reads the time again, for the time zone may have moved while it was not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The headless window's today timer on, at Saturday 2000-01-01 0:00 UTC, with a schedule of 2 days; the window's time provider
    ///   then replaced by one on the same clock in a time zone of UTC+5.
    ///
    /// Steps:
    /// - Read the line's place; make the window inactive, then active; read it again.
    ///
    /// Expected:
    /// - 0 and 5 hours down the first day's column.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Now_IsReadAgain_WhenTheWindowBecomesActive()
    {
        Signal<bool> shown = Signal.Create(true);
        List<Element> lines = [];
        var dress = new ScheduleDress(
            (node, part) =>
            {
                if (part == SchedulePart.Now)
                {
                    lines.Add(node);
                }
            }
        );
        var options = new ScheduleOptions<string> { View = Signal.Create(ScheduleView.Days(2)) };
        await using Scene scene = await Scene.StartAsync(() => Show(shown, () => Sized(Schedule(static _ => [], options, dress))), todayTimer: true);
        scene.App.Tree.MainWindow.Time = new ZonedTime(
            scene.App.Time,
            TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(5), "Test", "Test")
        );
        float Hours() => scene.App.Tree.DrawnRectOf(lines[0].Node).Y / 48;

        scene.App.Pump(TimeSpan.Zero);
        float before = Hours();
        scene.App.SetActive(false);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.SetActive(true);
        scene.App.Pump(TimeSpan.Zero);
        float after = Hours();
        shown.Set(false);

        Assert.Equal(5, after - before, 0.01f);
    }

    /// <summary>
    /// On a day the clocks go back, the line of now follows the clock on the wall, over an hour twice, and today moves at the
    /// midnight of that clock; the day has 24 hours as any other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The headless window's today timer on; its clock moved to 2000-03-04 11:00 UTC; the window's time provider replaced by one on
    ///   the same clock in a time zone of UTC+0 whose daylight saving time (+1) runs from February 1 to March 5 00:00, when the
    ///   clocks go back to March 4 23:00. Then a schedule of 2 days is shown, at 12:00 local.
    ///
    /// Steps:
    /// - Read the line's place; pump 11.5 hours (23:30 local, before the clocks go back), 1 hour (23:30 again), and 1 hour (00:30
    ///   local on March 5); read the line's place of the day after each.
    ///
    /// Expected:
    /// - 12, 23.5, 23.5 hours down the first day's column; 0.5 down the second's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Now_FollowsTheClocksGoingBack()
    {
        Signal<bool> shown = Signal.Create(false);
        List<Element> lines = [];
        var dress = new ScheduleDress(
            (node, part) =>
            {
                if (part == SchedulePart.Now)
                {
                    lines.Add(node);
                }
            }
        );
        var options = new ScheduleOptions<string> { View = Signal.Create(ScheduleView.Days(2)) };
        await using Scene scene = await Scene.StartAsync(() => Show(shown, () => Sized(Schedule(static _ => [], options, dress))), todayTimer: true);
        scene.App.Pump(new DateTimeOffset(2000, 3, 4, 11, 0, 0, TimeSpan.Zero) - scene.App.Time.GetUtcNow());
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2000, 1, 1),
            new DateTime(2000, 12, 31),
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 2, 1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 5)
        );
        TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.Zero, "Test", "Test", "Test Daylight", [rule]);
        scene.App.Tree.MainWindow.Time = new ZonedTime(scene.App.Time, zone);
        shown.Set(true);
        scene.App.Pump(TimeSpan.Zero);
        float Hours(int day) => scene.App.Tree.DrawnRectOf(lines[day].Node).Y / 48;

        float noon = Hours(0);
        scene.App.Pump(TimeSpan.FromHours(11.5));
        float before = Hours(0);
        scene.App.Pump(TimeSpan.FromHours(1));
        float again = Hours(0);
        scene.App.Pump(TimeSpan.FromHours(1));
        float next = Hours(1);
        shown.Set(false);

        Assert.Equal(12, noon, 0.01f);
        Assert.Equal(23.5f, before, 0.01f);
        Assert.Equal(23.5f, again, 0.01f);
        Assert.Equal(0.5f, next, 0.01f);
    }

    /// <summary>
    /// Scrolling the hours of a week of 500 appointments allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with 500 appointments of an hour, spread over its days and the hours from 0:00 to 22:00.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: turn the wheel by 48 down or up over the hours,
    ///   by the iteration's number, and settle.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ScrollOfFiveHundred_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync([
            .. Enumerable.Range(0, 500).Select(static i => At($"a{i}", ((i * 7) % 45) / 2.0, (((i * 7) % 45) / 2.0) + 1, (i % 7) - 1)),
        ]);
        void Step(int index)
        {
            scene.Wheel(400, 300, (index & 1) == 0 ? 48 : -48);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// The appointments are asked for again when a signal the function read changes, and a box whose key stays keeps its node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with a, 9:00 to 10:00, from a signal, focused.
    ///
    /// Steps:
    /// - Write a, 11:00 to 12:00, and b, 13:00 to 14:00.
    ///
    /// Expected:
    /// - Two boxes; a's node is the same, still focused, 96 lower.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Data_IsReadAgain()
    {
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([At("a", 9, 10)]);
        await using Scene scene = await Scene.StartAsync(() => Schedule(_ => data.Get(), At(Monday)));
        Element before = scene.Box("a");
        _ = scene.App.Focus(before);
        float top = scene.BoxOf("a").Y;

        data.Set([At("a", 11, 12), At("b", 13, 14)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(2, scene.App.FindByRole(SemanticsRole.ListItem).Count);
        Assert.Equal(before.Node, scene.Box("a").Node);
        Assert.Equal(before.Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(96, scene.BoxOf("a").Y - top, 0.01f);
    }

    /// <summary>
    /// Other days take the boxes of the days before (Issue #2074): each shows its new appointment at its place, under its name and its
    /// title, as another node of the accessibility tree, and Tab stops at the first of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of Monday 2000-01-03 with a, 9:00 to 10:00 on Monday, b, 10:00 to 11:00 on Tuesday, and trip, all day on
    ///   Wednesday; the week after with c, 14:00 to 15:00 on Monday, d, 16:00 to 18:00 on Monday, e, 8:00 to 9:00 on Tuesday, and
    ///   leave, all day on Friday. The accessibility tree is made; b is selected.
    ///
    /// Steps:
    /// - Show the week after. Read the nodes, the ids, the places, the texts, and the selected ones; press Tab from the box before.
    ///   Focus the box before, select b, and show the first week again.
    ///
    /// Expected:
    /// - c has a's node, e b's, and leave trip's, under new ids; d has a node of its own. c is 5 hours under a's place, d twice as high
    ///   as c, leave two days after trip. Each box shows its own title, and none is selected. Tab stops at leave. Then a, b, and trip are at
    ///   their places again, and b is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OtherDays_TakeTheBoxesOfTheDaysBefore()
    {
        Signal<DateOnly> date = Signal.Create(Monday);
        Appointment<string> b = At("b", 10, 11, day: 1);
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(b);
        Appointment<string>[] first = [At("a", 9, 10), b, AllDay("trip", 2, 3)];
        Appointment<string>[] after = [At("c", 14, 15, day: 7), At("d", 16, 18, day: 7), At("e", 8, 9, day: 8), AllDay("leave", 11, 12)];
        var options = new ScheduleOptions<string>
        {
            Date = date,
            FirstDayOfWeek = DayOfWeek.Monday,
            Selected = selected,
        };
        await using Scene scene = await Scene.StartAsync(() => Schedule(range => range.Start < Monday.AddDays(7) ? first : after, options));
        _ = scene.App.AccessibilityTree();
        string[] names = ["a", "b", "trip"];
        Element[] was = [.. names.Select(scene.Box)];
        Rect[] places = [.. names.Select(scene.BoxOf)];
        AccessibilityNodeId[] ids = [.. was.Select(e => scene.App.Tree.MainWindow.Accessibility.Find(e.Node)!.Id)];

        date.Set(Monday.AddDays(7));
        _ = scene.App.PumpAndSettle();

        Element[] now = [scene.Box("c"), scene.Box("e"), scene.Box("leave")];
        Assert.Equal(was.Select(static e => e.Node), now.Select(static e => e.Node));
        Assert.DoesNotContain(scene.Box("d").Node, was.Select(static e => e.Node));
        Assert.Empty(ids.Intersect(now.Select(e => scene.App.Tree.MainWindow.Accessibility.Find(e.Node)!.Id)));
        Assert.Equal(4, scene.App.FindByRole(SemanticsRole.ListItem).Count);
        Assert.Equal(5 * 48, scene.BoxOf("c").Y - places[0].Y, 0.01f);
        Assert.Equal(places[0].X, scene.BoxOf("c").X, 0.01f);
        Assert.Equal(2 * scene.BoxOf("c").Height, scene.BoxOf("d").Height, 0.01f);
        Assert.Equal(2 * places[2].Width, scene.BoxOf("leave").X - places[2].X, 0.01f);
        Assert.Equal(["c", "e", "leave"], now.Select(scene.TextIn));
        Assert.All(now, e => Assert.False(scene.App.AccessibilityOf(e).States.HasFlag(SemanticsStates.Selected)));
        _ = scene.App.Focus(scene.Before);
        Assert.StartsWith("leave, ", scene.Press(Key.Tab), StringComparison.Ordinal);

        _ = scene.App.Focus(scene.Before);
        selected.Set(b);
        date.Set(Monday);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(places, names.Select(scene.BoxOf));
        Assert.True(scene.App.AccessibilityOf(scene.Box("b")).States.HasFlag(SemanticsStates.Selected));
    }

    /// <summary>
    /// A box the user holds, and a box with the app's own look, which may hold what belongs to its appointment, go with their
    /// appointment and are not taken by another.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A week with a, 9:00 to 10:00 on Monday 2000-01-03; the week after with c at the same time of its Monday.
    ///
    /// Steps:
    /// - Show the week after: with a focused; with the pointer down on a; with the app's look, whose count of calls is read.
    ///
    /// Expected:
    /// - c has another node each time, and has neither the focus nor the press; the look is made twice.
    /// </remarks>
    /// <param name="held">What holds the box: the focus, the press, or the app's look.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("focus")]
    [InlineData("press")]
    [InlineData("look")]
    public async Task HeldBoxes_AreNotTaken(string held)
    {
        Signal<DateOnly> date = Signal.Create(Monday);
        int looks = 0;
        var options = new ScheduleOptions<string>
        {
            Date = date,
            Appointment =
                held != "look"
                    ? null
                    : look =>
                    {
                        looks++;
                        return Elements.Text(() => look.Appointment.Get().Title);
                    },
        };
        await using Scene scene = await Scene.StartAsync(() =>
            Schedule(range => range.Start < Monday.AddDays(6) ? [At("a", 9, 10)] : [At("c", 9, 10, day: 7)], options)
        );
        Element a = scene.Box("a");
        if (held == "focus")
        {
            _ = scene.App.Focus(a);
        }
        else if (held == "press")
        {
            Rect box = scene.BoxOf("a");
            scene.App.Pointer.Move((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
            scene.App.Pointer.Down();
        }

        date.Set(Monday.AddDays(7));
        _ = scene.App.PumpAndSettle();

        Element c = scene.Box("c");
        Assert.NotEqual(a.Node, c.Node);
        Assert.NotEqual(c.Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal((PseudoState)0, scene.App.Tree.Nodes.GetRef(c.Node).Pseudo & PseudoState.Pressed);
        Assert.Equal(held == "look" ? 2 : 0, looks);
    }

    /// <summary>
    /// The app's mistakes throw where they are made: two appointments of one key when the schedule is made, and the options' values
    /// out of their range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a schedule of two appointments of one key; set SlotMinutes to 7, HourHeight to 0; ask for 0 and 15 days.
    ///
    /// Expected:
    /// - ArgumentException, and ArgumentOutOfRangeException for the rest.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Mistakes_Throw()
    {
        await using Scene scene = await Scene.StartAsync(() =>
        {
            _ = Assert.Throws<ArgumentException>(() => Schedule(static _ => [At("a", 9, 10), At("a", 9, 10)], At(Monday)));
            return Schedule<string>(static _ => []);
        });

        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new ScheduleOptions<string> { SlotMinutes = 7 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new ScheduleOptions<string> { HourHeight = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ScheduleView.Days(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ScheduleView.Days(15));
    }

    private static ScheduleOptions<string> At(DateOnly date) => new() { Date = Signal.Create(date) };

    // An appointment from an hour to another of a day counted from Monday 2000-01-03, whose title is its key.
    private static Appointment<string> At(string key, double from, double to, int day = 0)
    {
        DateTime midnight = Monday.AddDays(day).ToDateTime(TimeOnly.MinValue);
        return new Appointment<string>(key, key, midnight.AddHours(from), midnight.AddHours(to));
    }

    private static Appointment<string> AllDay(string key, int from, int to) =>
        new(key, key, Monday.AddDays(from).ToDateTime(TimeOnly.MinValue), Monday.AddDays(to).ToDateTime(TimeOnly.MinValue)) { AllDay = true };

    private static Element Sized(Element schedule) => schedule.Width(764).Height(500);

    // The clock of the headless window in another time zone.
    private sealed class ZonedTime(TestTime time, TimeZoneInfo zone) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => zone;

        public override long TimestampFrequency => time.TimestampFrequency;

        public override DateTimeOffset GetUtcNow() => time.GetUtcNow();

        public override long GetTimestamp() => time.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            time.CreateTimer(callback, state, dueTime, period);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element after) => (App, Before, After) = (app, before, after);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        public static Task<Scene> StartAsync(IReadOnlyList<Appointment<string>> appointments, ScheduleOptions<string>? options = null) =>
            StartAsync(() => Schedule(_ => appointments, options ?? At(Monday)));

        public static async Task<Scene> StartAsync(Func<Element> schedule, bool todayTimer = false, LocaleData? locale = null)
        {
            Element before = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Elements.Box().Width(20).Height(20).Focusable();
                    after = Elements.Box().Width(20).Height(20).Focusable();
                    return Column(before, todayTimer ? schedule() : Sized(schedule()), after);
                },
                new HeadlessOptions { SupportedLocales = [locale ?? CldrLocales.En], TodayTimer = todayTimer }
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

        public string[] Heads()
        {
            App.Pump(TimeSpan.Zero);
            return [.. App.FindByRole(SemanticsRole.ColumnHeader).Select(e => App.AccessibilityOf(e).Name!)];
        }

        public Element Slot() => Assert.Single(App.FindByRole(SemanticsRole.GridCell));

        public Element Box(string title) =>
            App.FindByRole(SemanticsRole.ListItem).First(e => App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal));

        public Rect BoxOf(string title) => App.AccessibilityOf(Box(title)).Bounds;

        // The text that a box shows: that of its first text leaf.
        public string? TextIn(Element box)
        {
            Handle<UiNode> node = box.Node;
            while (!node.IsNone && App.Tree.Nodes.GetRef(node).Text is null)
            {
                node = App.Tree.Nodes.GetRef(node).FirstChild;
            }

            return node.IsNone ? null : App.Tree.Nodes.GetRef(node).Text!.Text.ToString();
        }

        public string Focused() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name ?? string.Empty;

        public string Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
            return Focused();
        }

        public void Wheel(int x, int y, float delta) =>
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    new Vector2(0, delta)
                )
            );

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
