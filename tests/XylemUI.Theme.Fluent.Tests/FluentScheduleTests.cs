using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent schedule of row SC2 (design §13.1, "予定表", "Fluent の見た目"): its bar, and its looks in each variant. The clock starts
// at Saturday 2000-01-01 00:00 in UTC (TestTime.Start), and the locale is "en".
public sealed class FluentScheduleTests
{
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    private static readonly DateOnly Monday = new(2000, 1, 3);

    /// <summary>
    /// The bar's buttons move the days by the view and back to today, its heading names the days, and its choice sets the view and
    /// follows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of the week of Monday 2000-01-03, with the app's signals of the view and the date.
    ///
    /// Steps:
    /// - Press the button of the days after, choose Day, press the button of the days after, then Today; write the week without its
    ///   weekend to the view.
    ///
    /// Expected:
    /// - The heading January 2 to 8, then 9 to 15, then January 10, January 11, and January 1; Work week chosen.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bar_MovesTheDays_AndChoosesTheView()
    {
        Signal<ScheduleView> view = Signal.Create(ScheduleView.Week);
        Signal<DateOnly> date = Signal.Create(Monday);
        var options = new ScheduleOptions<string> { View = view, Date = date };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(static _ => [], options).Width(800).Height(500),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        List<string> headings = [];
        void Read()
        {
            _ = app.PumpAndSettle();
            headings.Add(
                app.FindByRole(SemanticsRole.Text)
                    .Select(e => app.AccessibilityOf(e).Name!)
                    .First(static name => name.StartsWith("January", StringComparison.Ordinal))
            );
        }

        void Press(SemanticsRole role, string name) => app.Pointer.Click(Assert.Single(app.FindByRole(role, name)));

        Read();
        Press(SemanticsRole.Button, "Next");
        Read();
        Press(SemanticsRole.RadioButton, "Day");
        Read();
        Press(SemanticsRole.Button, "Next");
        Read();
        Press(SemanticsRole.Button, "Today");
        Read();
        view.Set(ScheduleView.WorkWeek);
        _ = app.PumpAndSettle();

        Assert.Equal(
            ["January 2\u2009\u2013\u20098, 2000", "January 9\u2009\u2013\u200915, 2000", "January 10, 2000", "January 11, 2000", "January 1, 2000"],
            headings
        );
        Assert.True((app.AccessibilityOf(app.FindByRole(SemanticsRole.RadioButton, "Work week")[0]).States & SemanticsStates.Checked) != 0);

        // The tooltips of the buttons pressed.
        app.Pointer.Move(0, 0);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A schedule whose parent has no height is as tall as its 24 hours with the rows above them, as a list box is as tall as its
    /// rows, and one in a column with a height takes what that leaves and scrolls (design §13.1, "予定表").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of the primitives or of the theme with hours of 48, as the one element of a column in a window of 960 by 640; the
    ///   column as tall as its content, or as the window.
    /// - The schedule as it is made, or with <c>FlexGrow(1).FlexBasis(0)</c>.
    ///
    /// Steps:
    /// - Settle; read the heights of the schedule's box and of the scroller of its hours.
    ///
    /// Expected:
    /// - Without a height: the hours are 1,152 tall, and the schedule taller than that.
    /// - In the window's height: the schedule is 640 tall, and the hours less than that and more than 400.
    /// </remarks>
    /// <param name="themed">Whether the schedule is the theme's.</param>
    /// <param name="bounded">Whether the column has the window's height.</param>
    /// <param name="grows">Whether the schedule grows from 0.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task Height_IsTheHours_WhereNoneIsGiven(bool themed, bool bounded, bool grows)
    {
        Element schedule = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                schedule = themed ? Fluent.Schedule<string>(static _ => []) : Primitive.Schedule<string>(static _ => []);
                if (grows)
                {
                    schedule = schedule.FlexGrow(1).FlexBasis(0);
                }

                Element column = Elements.Column(schedule);
                return bounded ? column.HeightFraction(1) : column;
            },
            Options(Light) with
            {
                Width = 960,
                Height = 640,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();

        float height = app.Tree.Nodes.GetRef(schedule.Node).Layout.Rect.Height;
        float hours = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer))).Bounds.Height;

        if (bounded)
        {
            Assert.Equal(640, height, 0.01);
            Assert.InRange(hours, 400, 600);
        }
        else
        {
            Assert.Equal(1152, hours, 0.01);
            Assert.True(height > hours, $"The schedule is {height} tall.");
        }
    }

    /// <summary>
    /// The lines of the hours and of their halves take a whole number of pixels, the same wherever the hours lie (design §6.1.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of the theme with hours of 48, as tall as its hours.
    ///
    /// Steps:
    /// - Run the draw function of the box of the hours into a display list at the scale, on a box whose top goes from 0 to 1.75 in steps
    ///   of a quarter.
    ///
    /// Expected:
    /// - 48 rectangles each time, of 1 pixel at 125 % and of 2 at 150 %.
    /// </remarks>
    /// <param name="scale">The screen's scale.</param>
    /// <param name="pixels">The lines' pixels.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1.25f, 1)]
    [InlineData(1.5f, 2)]
    public async Task HourLines_AreWholePixelsThick(float scale, int pixels)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Elements.Column(Fluent.Schedule<string>(static _ => [])),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        List<DrawFunc> hours = [];
        NodeHandle root = app.FindByRole(SemanticsRole.Grid)[0].Node;
        while (!app.Tree.Nodes.GetRef(root).Parent.IsNone)
        {
            root = app.Tree.Nodes.GetRef(root).Parent;
        }

        Find(root);

        // The first is the box around the days; those in it draw the time now.
        DrawFunc draw = hours[0];

        for (float top = 0; top < 2; top += 0.25f)
        {
            var list = new DisplayList();
            list.Reset(scale);
            draw(new DrawingContext(list, default), new Rect(0, top, 700, 1152));
            DisplayListReader reader = list.GetReader();
            int lines = 0;
            for (; reader.TryNext(out CommandTag tag); lines++)
            {
                Assert.Equal(CommandTag.FillRect, tag);
                Assert.Equal(pixels, reader.ReadFillRect().Height);
            }

            Assert.Equal(48, lines);
        }

        void Find(NodeHandle node)
        {
            if (app.Tree.Nodes.GetRef(node).Visual?.Draw is { } lines && app.Tree.Nodes.GetRef(node).Layout.Rect.Height > 1000)
            {
                hours.Add(lines);
            }

            for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                Find(child);
            }
        }
    }

    /// <summary>
    /// The sample's schedule fills its window, and its hours scroll in what the bar, the heads, and the all-day row leave: the
    /// NVDA tests walk them there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The root function of samples/Schedule in a window of 960 by 640.
    ///
    /// Steps:
    /// - Settle; read the box of the schedule's scroller and that of the appointment at 9:00.
    ///
    /// Expected:
    /// - The scroller is more than 400 tall and ends at the window's bottom; the appointment is within it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_ShowsItsHours()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => global::Schedule.ScheduleApp.Root(),
            Options(Light) with
            {
                Width = 960,
                Height = 640,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();

        Rect hours = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer))).Bounds;
        Rect review = app.FindByRole(SemanticsRole.ListItem)
            .Select(e => app.AccessibilityOf(e))
            .Single(static info => info.Name!.StartsWith("Review", StringComparison.Ordinal))
            .Bounds;

        Assert.True(hours.Height > 400, $"The hours are {hours.Height} tall.");
        Assert.Equal(640, hours.Y + hours.Height, 0.01);
        Assert.InRange(review.Y, hours.Y, hours.Y + hours.Height - review.Height);
    }

    /// <summary>
    /// The sample's timeline of the week is walked as the NVDA test walks it: a change of the sample's appointments shows here first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule in a window of 960 x 640.
    ///
    /// Steps:
    /// - Tab four times, to the choice of the view; Right twice, to the timeline; Tab twice; Right; Down; Tab.
    ///
    /// Expected:
    /// - The head of the names; Review, the first appointment that shows; Dentist; Lunch; the slot at 6:00 of Sunday.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_TheTimelineIsWalkedWithTheKeys()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => global::Schedule.ScheduleApp.Root(),
            Options(Light) with
            {
                Width = 960,
                Height = 640,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        List<string> names = [];
        foreach (Key key in new[] { Key.Tab, Key.Tab, Key.Tab, Key.Tab, Key.Right, Key.Right, Key.Tab, Key.Tab, Key.Right, Key.Down, Key.Tab })
        {
            app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            names.Add(app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused)).Name!.Split(',')[0].Replace('\u202F', ' '));
        }

        Assert.Equal(["Timeline (week)", "Name", "Review", "Dentist", "Lunch", "6:00 AM"], names.Skip(5));
    }

    /// <summary>
    /// The sample's week side by side is walked as the NVDA test walks it: a change of the sample's appointments shows here first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Schedule in a window of 960 x 640.
    ///
    /// Steps:
    /// - Tab four times, to the choice of the view; Right three times, to the columns; Tab; Right four times; Tab.
    ///
    /// Expected:
    /// - Design and Club of nobody's; Dentist, the nearest of Room 1's Monday; Offsite in Room 1; Lunch in Room 2; the slot. The list
    ///   the focus is in has the room when it is another, and the day alone when it is not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_TheColumnsAreWalkedWithTheKeys()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => global::Schedule.ScheduleApp.Root(),
            Options(Light) with
            {
                Width = 960,
                Height = 640,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        List<(string, string?)> names = [];
        foreach (
            Key key in new[]
            {
                Key.Tab,
                Key.Tab,
                Key.Tab,
                Key.Tab,
                Key.Right,
                Key.Right,
                Key.Right,
                Key.Tab,
                Key.Right,
                Key.Right,
                Key.Right,
                Key.Right,
                Key.Tab,
            }
        )
        {
            app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
            string name = app.AccessibilityOf(new Element(app.Tree, focused)).Name!.Split(',')[0].Replace('\u202F', ' ');
            names.Add((name, app.AccessibilityTree().Find(focused)?.Parent?.Name));
        }

        Assert.Equal("Side by side (week)", names[6].Item1);
        Assert.Equal(
            [
                ("Design", "Unassigned, Tuesday, January 4, 2000, 1 appointment"),
                ("Club", "Thursday, January 6, 2000, 1 appointment"),
                ("Dentist", "Room 1, Monday, January 3, 2000, 2 appointments, Seats 8"),
                ("Offsite", "Friday, January 7, 2000, 1 appointment"),
                ("Lunch", "Room 2, Tuesday, January 4, 2000, 1 appointment, Seats 20"),
            ],
            names[7..12]
        );
        Assert.Equal("6:00 AM", names[12].Item1);
    }

    /// <summary>
    /// The sample's Club, on two days of each month, opens with the day of its start as text, for its times and as whole days: the NVDA
    /// test walks to both with these keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The root function of samples/Schedule: Club at 16:00 on the 6th and the 20th of each month, from Thursday 2000-01-06.
    ///
    /// Steps:
    /// - Tab five times, to Review; Right twice; Enter; Down and Enter, for all, the second of two choices on the first of a series; Tab twice.
    /// - Shift+Tab, to the switch; Space; Shift+Tab, to the title; Enter, to save. Enter; Down and Enter, for all.
    ///
    /// Expected:
    /// - The focus is on the hour of the start, whose group is described by the 6th.
    /// - Once saved, the focus is on Club of the 6th, now of all day, the first of one.
    /// - The editor is open again with no hour, and the group of the start is described by the 6th.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_ShowsTheDayThatARuleHolds()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => global::Schedule.ScheduleApp.Root(),
            Options(Light) with
            {
                Width = 960,
                Height = 640,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        Key[] keys = [.. Enumerable.Repeat(Key.Tab, 5), Key.Right, Key.Right, Key.Enter, Key.Down, Key.Enter, Key.Tab, Key.Tab];
        foreach (Key key in keys)
        {
            app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(app.FindByRole(SemanticsRole.SpinButton, "Hour")[0].Node, app.Tree.MainWindow.Focus.Focused);
        Assert.Equal("1/6/2000", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Group, "Start Date"))).Description);

        Press(Key.Tab, KeyModifiers.Shift);
        Press(Key.Space);
        Press(Key.Tab, KeyModifiers.Shift);
        Press(Key.Enter);
        Assert.Empty(app.FindByRole(SemanticsRole.Group, "Start Date"));
        AccessibilityNodeInfo saved = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));
        Assert.Equal(("Club, All day, January 6, 2000, Home, Repeats", 1), (saved.Name, saved.PositionInSet));
        Assert.Equal(1, app.AccessibilityOf(app.FindByRole(SemanticsRole.List, "All day")[0]).SizeOfSet);
        Press(Key.Enter);
        Press(Key.Down);
        Press(Key.Enter);

        Assert.Empty(app.FindByRole(SemanticsRole.SpinButton, "Hour"));
        Assert.Equal("1/6/2000", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Group, "Start Date"))).Description);

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// The sample keeps the occurrence that was changed alone when all the others move to another hour, as the docs recommend.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The root function of samples/Schedule: Review every Monday from 1999-12-27 at 9:00, but on 2000-01-10 at 14:00; the week of
    ///   2000-01-02.
    ///
    /// Steps:
    /// - Drag Review an hour down, choose all, and confirm; show the next week and the one after it.
    ///
    /// Expected:
    /// - Review from 10:00 in the first week, from 2:00 PM in the second, and from 10:00 in the third.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_KeepsTheOccurrenceChangedAlone()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => global::Schedule.ScheduleApp.Root(),
            Options(Light) with
            {
                Width = 960,
                Height = 640,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(Review());

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Move(x, y + 48);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        app.Keyboard.Press(Key.Down);
        app.Keyboard.Press(Key.Down);
        app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        var names = new List<string> { app.AccessibilityOf(Review()).Name! };
        for (int week = 0; week < 2; week++)
        {
            app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "Next")[0]);
            _ = app.PumpAndSettle();
            names.Add(app.AccessibilityOf(Review()).Name!);
        }

        Assert.Equal(
            [
                "Review, 10:00\u2009–\u200911:00\u202fAM, Monday, January 3, 2000, Work, Repeats",
                "Review, 2:00\u2009–\u20093:00\u202fPM, Monday, January 10, 2000, Work, Repeats",
                "Review, 10:00\u2009–\u200911:00\u202fAM, Monday, January 17, 2000, Work, Repeats",
            ],
            names
        );

        Element Review() =>
            app.FindByRole(SemanticsRole.ListItem).Single(item => app.AccessibilityOf(item).Name!.StartsWith("Review, ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The one live region of a schedule is the heading of its bar, which has no node below it, and a change of the days reads it
    /// alone: Narrator reads every node under a live one, so a live grid was read with all it holds (Issue #1933). Without the bar
    /// nothing is live.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of the week of Monday 2000-01-03 with two appointments on that day and one of the whole day, and as many a week
    ///   later; once with its bar, and once without.
    ///
    /// Steps:
    /// - List the nodes that are live, by a setting of their own or one from the nodes above, with the number of their children;
    ///   move the date a week on, then show one day, then the month, and
    ///   list them after each.
    ///
    /// Expected:
    /// - With the bar, one text without children each time: January 2 to 8, January 9 to 15, January 10, and January;
    ///   without it, none. The
    ///   grid is named by the days all the same.
    /// </remarks>
    /// <param name="bar">Whether the bar shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LiveNodes_AreTheHeadingAlone(bool bar)
    {
        Signal<ScheduleView> view = Signal.Create(ScheduleView.Week);
        Signal<DateOnly> date = Signal.Create(Monday);
        var options = new ScheduleOptions<string> { View = view, Date = date };
        Appointment<string>[] appointments =
        [
            .. new[] { Monday, Monday.AddDays(7) }.SelectMany(static day =>
                new Appointment<string>[]
                {
                    new($"a{day.Day}", "Review", day.ToDateTime(new TimeOnly(9, 0)), day.ToDateTime(new TimeOnly(10, 0))),
                    new($"b{day.Day}", "Dentist", day.ToDateTime(new TimeOnly(14, 0)), day.ToDateTime(new TimeOnly(15, 0))),
                    new($"c{day.Day}", "Fair", day.ToDateTime(TimeOnly.MinValue), day.AddDays(1).ToDateTime(TimeOnly.MinValue)) { AllDay = true },
                }
            ),
        ];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => appointments, options, new ScheduleStyle { ShowBar = bar }).Width(800).Height(800),
            Options(Light) with
            {
                Height = 800,
                SupportedLocales = [CldrLocales.En],
            }
        );
        List<(SemanticsRole, string?, int)> live = [];
        List<string?> grids = [];
        void Read(int items = 3)
        {
            _ = app.PumpAndSettle();
            AddLive(app.AccessibilityTree().Root!, SemanticsLive.Off, live);
            grids.Add(app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Grid))).Name);
            Assert.Equal(items, app.FindByRole(SemanticsRole.ListItem).Count);
        }

        Read();
        date.Set(Monday.AddDays(7));
        Read();
        view.Set(ScheduleView.Days(1));
        Read();
        view.Set(ScheduleView.Month);
        Read(items: 6);

        string[] weeks = ["January 2\u2009\u2013\u20098, 2000", "January 9\u2009\u2013\u200915, 2000"];
        (SemanticsRole, string?, int)[] headings =
        [
            .. weeks.Append("January 10, 2000").Append("January 2000").Select(static name => (SemanticsRole.Text, (string?)name, 0)),
        ];
        Assert.Equal(bar ? headings : [], live);
        Assert.Equal([.. weeks, "Monday, January 10, 2000", "January 2000"], grids);

        static void AddLive(AccessibilityNode node, SemanticsLive above, List<(SemanticsRole, string?, int)> live)
        {
            SemanticsLive setting = node.Live == SemanticsLive.Inherit ? above : node.Live;
            if (setting != SemanticsLive.Off)
            {
                live.Add((node.Role, node.Name, node.Children.Count));
            }

            foreach (AccessibilityNode child in node.Children)
            {
                AddLive(child, setting, live);
            }
        }
    }

    /// <summary>
    /// Without the bar, the schedule alone shows; with one view, the bar has no choice.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two schedules: one whose style shows no bar, one whose style has the week alone.
    ///
    /// Steps:
    /// - Count the buttons and the radio buttons of each.
    ///
    /// Expected:
    /// - No button; three buttons and no radio button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Style_ShowsNoBar_OrNoChoice()
    {
        static async Task<(int Buttons, int Radios)> Count(ScheduleStyle style)
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(
                () => Fluent.Schedule<string>(static _ => [], style: style).Width(800).Height(500),
                Options(Light) with
                {
                    SupportedLocales = [CldrLocales.En],
                }
            );
            _ = app.PumpAndSettle();
            return (app.FindByRole(SemanticsRole.Button).Count, app.FindByRole(SemanticsRole.RadioButton).Count);
        }

        Assert.Equal((0, 0), await Count(new ScheduleStyle { ShowBar = false }));
        Assert.Equal((3, 0), await Count(new ScheduleStyle { Views = [ScheduleView.Week] }));
    }

    /// <summary>
    /// A week in each variant.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a schedule in a window of 960 by 640 at Wednesday 2000-01-05 10:20: appointments of three categories and of none, two
    ///   that overlap, one that repeats, a short one, one over midnight, and all-day ones of which one is of three days and one day
    ///   has more than five.
    ///
    /// Steps:
    /// - Select the review of Wednesday; settle.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-schedule-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-schedule-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-schedule-high-contrast.png")]
    public async Task Schedule_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Week();
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        Signal<bool> shown = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Elements.Show(shown, () => Fluent.Schedule(_ => data, new ScheduleOptions<string> { Selected = selected }).Width(960).Height(640)),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 960,
                Height = 640,
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
            }
        );
        app.Time.Advance(new DateTimeOffset(2000, 1, 5, 10, 20, 0, TimeSpan.Zero) - app.Time.GetUtcNow());
        shown.Set(true);
        selected.Set(data[0]);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// A week that takes the boxes of another one looks like a week made anew (Issue #2074).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; the schedule of <see cref="Schedule_EachVariant_MatchesItsGolden"/>, light, at the week after, whose appointments have
    ///   other titles, times an hour later, other categories, and repeat where those of the golden's week do not.
    ///
    /// Steps:
    /// - Show the golden's week, and select the review of Wednesday; settle.
    ///
    /// Expected:
    /// - The frame matches the golden of the week made anew.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OtherWeek_InTheBoxesOfTheOneBefore_MatchesTheGolden()
    {
        IReadOnlyList<Appointment<string>> data = Week();
        AppointmentCategory?[] categories = [.. data.Select(static item => item.Category)];
        Appointment<string>[] others =
        [
            .. data.Select(
                (item, i) =>
                    new Appointment<string>(
                        "other " + item.Key,
                        "Another appointment " + i,
                        item.Start.AddDays(7).AddHours(item.AllDay ? 0 : 1),
                        item.End.AddDays(7).AddHours(item.AllDay ? 0 : 1)
                    )
                    {
                        AllDay = item.AllDay,
                        Repeats = !item.Repeats,
                        Category = categories[(i + 1) % categories.Length],
                    }
            ),
        ];
        var shownFirst = new DateOnly(2000, 1, 12);
        Signal<DateOnly> date = Signal.Create(shownFirst);
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        Signal<bool> shown = Signal.Create(false);
        var options = new ScheduleOptions<string> { Date = date, Selected = selected };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements.Show(shown, () => Fluent.Schedule(range => range.Start < Monday.AddDays(6) ? data : others, options).Width(960).Height(640)),
            Options(Light) with
            {
                Width = 960,
                Height = 640,
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
            }
        );
        app.Time.Advance(new DateTimeOffset(2000, 1, 5, 10, 20, 0, TimeSpan.Zero) - app.Time.GetUtcNow());
        shown.Set(true);
        selected.Set(others[0]);
        _ = app.PumpAndSettle();
        Element before = Assert.Single(app.FindByRole(SemanticsRole.ListItem), item =>
            app.AccessibilityOf(item).Name!.StartsWith("Another appointment 2,", StringComparison.Ordinal)
        );

        date.Set(shownFirst.AddDays(-7));
        selected.Set(data[0]);
        _ = app.PumpAndSettle();

        Assert.Contains(app.FindByRole(SemanticsRole.ListItem), item => item.Node == before.Node);
        await app.MatchesGoldenAsync("fluent-schedule-light.png");
    }

    /// <summary>
    /// The target of a drag in each variant, the target the app refuses, and the handles a long press leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; the schedule of <see cref="Schedule_EachVariant_MatchesItsGolden"/> with a change function.
    ///
    /// Steps:
    /// - Drag Tuesday's stand-up of 9:00, half an hour long, to Thursday 11:00; the second time the app refuses the place.
    /// - For the handles, touch Wednesday's lunch for 500 ms and lift.
    ///
    /// Expected:
    /// - The frame matches the golden: the stand-up is faint in its place, and its target floats on Thursday with its times under it.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="refuses">Whether the app refuses the place.</param>
    /// <param name="touches">Whether a finger presses the lunch instead.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, false, "fluent-schedule-drag-light.png")]
    [InlineData(ThemeVariant.Dark, false, false, "fluent-schedule-drag-dark.png")]
    [InlineData(ThemeVariant.HighContrast, false, false, "fluent-schedule-drag-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, false, "fluent-schedule-drag-refused.png")]
    [InlineData(ThemeVariant.Light, false, true, "fluent-schedule-handles.png")]
    public async Task Drag_MatchesItsGolden(ThemeVariant variant, bool refuses, bool touches, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Week();
        var options = new ScheduleOptions<string>
        {
            Date = Signal.Create(new DateOnly(2000, 1, 5)),
            ShowNow = false,
            Change = static _ => null,
            CanChange = _ => !refuses,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => data, options).Width(960).Height(640),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 960,
                Height = 640,
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        string title = touches ? "Lunch, " : "Stand-up, ";
        Element box = app.FindByRole(SemanticsRole.ListItem).First(e => app.AccessibilityOf(e).Name!.StartsWith(title, StringComparison.Ordinal));
        (int x, int y) = app.CenterOf(box);
        if (touches)
        {
            Touch(PointerInputKind.Down, PointerButtons.Left);
            app.Pump(TimeSpan.FromMilliseconds(500));
            Touch(PointerInputKind.Up, PointerButtons.None);
        }
        else
        {
            app.Pointer.Move(x, y);
            app.Pointer.Down();
            app.Pointer.Move(x + 256, y + 96);
        }

        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync(golden);

        void Touch(PointerInputKind kind, PointerButtons buttons) =>
            app.Input.Handle(
                new PointerInput(kind, x, y, PointerButton.Left, buttons, KeyModifiers.None, 1, app.Time.Elapsed, PointerType.Touch, PointerId: 1)
            );
    }

    /// <summary>
    /// The times traced over the free hours in each variant, and the days traced over the all-day row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; the schedule of <see cref="Schedule_EachVariant_MatchesItsGolden"/> with a function that opens an editor.
    ///
    /// Steps:
    /// - Press on Thursday at 9:15 and trace to 11:45, without a release; for the row, press on Monday and trace to Tuesday.
    ///
    /// Expected:
    /// - The frame matches the golden: a frame on Thursday from 9:00 to 12:00 with its times, through which the hours' lines show, but
    ///   for a high contrast. For the row, a frame over Monday and Tuesday.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="allDay">Whether the trace is in the all-day row.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-schedule-range-light.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-schedule-range-dark.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-schedule-range-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-schedule-range-all-day.png")]
    public async Task Range_MatchesItsGolden(ThemeVariant variant, bool allDay, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Week();
        var options = new ScheduleOptions<string>
        {
            Date = Signal.Create(new DateOnly(2000, 1, 5)),
            ShowNow = false,
            OpenEditor = static _ => { },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => data, options).Width(960).Height(640),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 960,
                Height = 640,
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        (int fromX, int fromY, int toX, int toY) = allDay ? (256, 180, 384, 180) : (640, 399, 640, 519);
        app.Pointer.Move(fromX, fromY);
        app.Pointer.Down();
        app.Pointer.Move(toX, toY);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The question which occurrences a drag applies to in each variant, and for a rule whose days stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; the schedule of <see cref="Schedule_EachVariant_MatchesItsGolden"/>, whose weekly plan repeats on Mondays from the week
    ///   before, or on the 3rd and the 5th of each month from 1999-12-03.
    ///
    /// Steps:
    /// - Drag Monday's weekly plan of 9:00 to Tuesday 11:00, and release.
    ///
    /// Expected:
    /// - The frame matches the golden: the dialog with its title, the three choices, and its buttons, over the schedule with the target
    ///   where it was dropped. For the days that stay, the message and two disabled choices.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="fixedDays">Whether the rule's days stay.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-schedule-scope-light.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-schedule-scope-dark.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-schedule-scope-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-schedule-scope-fixed-days.png")]
    public async Task Scope_MatchesItsGolden(ThemeVariant variant, bool fixedDays, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Week();
        DateTime first = (fixedDays ? new DateOnly(1999, 12, 3) : Monday.AddDays(-7)).ToDateTime(new TimeOnly(9, 0));
        var plan = new AppointmentDraft("Weekly plan", first, first.AddHours(1), AllDay: false, null)
        {
            Recurrence = RecurrenceRule.Parse(fixedDays ? "FREQ=MONTHLY;BYMONTHDAY=3,5" : "FREQ=WEEKLY;BYDAY=MO"),
        };
        var options = new ScheduleOptions<string>
        {
            Date = Signal.Create(new DateOnly(2000, 1, 5)),
            ShowNow = false,
            Change = static _ => null,
            Series = one => one.Key == "Weekly plan" ? new AppointmentSeries(plan, Monday) : null,
            ChangeSeries = static _ => null,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => data, options).Width(960).Height(640),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 960,
                Height = 640,
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(
            app.FindByRole(SemanticsRole.ListItem).First(e => app.AccessibilityOf(e).Name!.StartsWith("Weekly plan, ", StringComparison.Ordinal))
        );

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Move(x + 128, y + 96);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static IReadOnlyList<Appointment<string>> Week()
    {
        var work = new AppointmentCategory("Work", Color.FromRgb(0x0F6CBD));
        var home = new AppointmentCategory("Home", Color.FromRgb(0x107C10));
        var travel = new AppointmentCategory("Travel", Color.FromRgb(0xCA5010));
        static Appointment<string> At(string title, int day, double from, double to, AppointmentCategory? category = null)
        {
            DateTime midnight = Monday.AddDays(day).ToDateTime(TimeOnly.MinValue);
            return new Appointment<string>(title, title, midnight.AddHours(from), midnight.AddHours(to)) { Category = category };
        }

        static Appointment<string> AllDay(string title, int from, int to, AppointmentCategory? category = null) =>
            At(title, from, 0, (to - from) * 24, category) with
            {
                AllDay = true,
            };

        return
        [
            At("Design review", 2, 9, 11, work),
            At("Call with Aiko", 2, 10, 11.5, home),
            At("Lunch", 2, 12, 13),
            At("Weekly plan", 0, 9, 10, work) with
            {
                Repeats = true,
            },
            At("Stand-up", 1, 9, 9.5, work) with
            {
                Repeats = true,
            },
            At("Dentist", 1, 14, 15.25, home),
            At("Night train", 3, 17.5, 30, travel),
            At("Writing", 4, 8, 12),
            AllDay("Conference in Kyoto", 2, 5, travel),
            AllDay("Release", 0, 1, work),
            .. Enumerable.Range(1, 6).Select(static i => AllDay($"Task {i}", 4, 5)),
        ];
    }
}
