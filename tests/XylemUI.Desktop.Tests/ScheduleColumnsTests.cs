using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using Scene = XylemUI.Desktop.Tests.ResourceScene;

namespace XylemUI.Desktop.Tests;

// The schedule with a column for each resource (row SC11, design §13.1, "予定表の列の表示") in a headless window of the "en" locale,
// whose clock starts on Saturday 2000-01-01 at midnight (TestTime.Start). The schedule is 764 wide and 400 high: the hours' labels take
// 64, which leaves the columns 700. A head takes 24 for the days, 24 for the groups where there are any, and 24 for the resources; the
// row of whole days 24 for a line; and an hour 60.
public sealed class ScheduleColumnsTests
{
    private const float Axis = 64;
    private static readonly DateOnly Monday = new(2000, 1, 3);

    /// <summary>
    /// Each view asks for its days and opens at the date's first column and the first time, and another period keeps the place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ann and Bob, and the date Wednesday 2000-01-05.
    ///
    /// Steps:
    /// - Show the day, three days, the week, the week without its weekend, and the week with the resources first; read the days asked
    ///   for and the place; show the period after.
    ///
    /// Expected:
    /// - The days of the views without resources. Across, the days before the date times two columns of 120, and 0 with the resources
    ///   first; 6 hours down. The same place in the period after.
    /// </remarks>
    /// <param name="view">The view: a day, three days, a week, or a week without its weekend.</param>
    /// <param name="order">The order of the columns.</param>
    /// <param name="first">The first day asked for.</param>
    /// <param name="last">The last.</param>
    /// <param name="across">How far across it opens.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, ScheduleResourceLayout.DaysFirst, "2000-01-05", "2000-01-05", 0)]
    [InlineData(1, ScheduleResourceLayout.DaysFirst, "2000-01-05", "2000-01-07", 0)]
    [InlineData(2, ScheduleResourceLayout.DaysFirst, "2000-01-02", "2000-01-08", 720)]
    [InlineData(3, ScheduleResourceLayout.DaysFirst, "2000-01-03", "2000-01-07", 480)]
    [InlineData(2, ScheduleResourceLayout.ResourcesFirst, "2000-01-02", "2000-01-08", 0)]
    public async Task View_ShowsItsDays_FromTheDate(int view, ScheduleResourceLayout order, string first, string last, float across)
    {
        List<DateRange> asked = [];
        ScheduleView[] views = [ScheduleView.ResourceDays(1), ScheduleView.ResourceDays(3), ScheduleView.ResourceWeek, ScheduleView.ResourceWorkWeek];
        Signal<DateOnly> date = Signal.Create(new DateOnly(2000, 1, 5));
        await using Scene scene = await StartAsync(
            range =>
            {
                asked.Add(range);
                return [];
            },
            Options(views[view]) with
            {
                Date = date,
                ResourceLayout = order,
            }
        );
        DateRange range = Assert.Single(asked);
        Vector2 opened = scene.Offset;
        date.Set(date.Peek().AddDays(7));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((first, last), (range.Start.ToString("yyyy-MM-dd"), range.End.ToString("yyyy-MM-dd")));
        Assert.Equal(new Vector2(across, 360), opened);
        Assert.Equal(opened, scene.Offset);
    }

    /// <summary>
    /// The columns fill a view with room for all of them, and have their least width in a narrower one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of five resources, whose columns take 600 at their least, with an appointment of the first.
    ///
    /// Steps:
    /// - Make the schedule 1 narrower than the labels and the columns, and scroll to the end; then 400 wider than them.
    ///
    /// Expected:
    /// - The appointment's box is 118 wide and goes 1 to the left; then it is 198 wide, and nothing scrolls.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_FillTheView()
    {
        Signal<float> width = Signal.Create(Axis + 599);
        ScheduleOptions<string> options = Options(ScheduleView.ResourceDays(1)) with { Resources = static () => Many[..5] };
        await using Scene scene = await Scene.StartAsync(_ => [At("one", 7, 8, "0")], options, () => width.Get());
        Rect narrow = scene.BoxOf("one");
        scene.Wheel(-500, 0);
        float scrolled = scene.Offset.X;
        float moved = scene.BoxOf("one").X;
        width.Set(Axis + 1000);
        _ = scene.App.PumpAndSettle();
        Rect wide = scene.BoxOf("one");

        Assert.Equal((Axis, 1f, Axis - 1), (narrow.X, scrolled, moved));
        Assert.Equal(80, wide.Width - narrow.Width, 0.01f);
        Assert.Equal(0, scene.Offset.X);
    }

    /// <summary>
    /// The columns are in the order of the days or of the resources, an appointment is in each of its resources' columns, and one of
    /// nobody's has a column in every day while there is one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days of Ann and Bob, with an appointment of both on Monday, and one of nobody on Tuesday.
    ///
    /// Steps:
    /// - Read the lists in both orders; take the appointment of nobody away.
    ///
    /// Expected:
    /// - Each day's Unassigned, Ann, and Bob; each of them in both days; then Ann and Bob alone. The appointment of both has two boxes.
    /// </remarks>
    /// <param name="order">The order of the columns.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ScheduleResourceLayout.DaysFirst)]
    [InlineData(ScheduleResourceLayout.ResourcesFirst)]
    public async Task Columns_AreInOrder(ScheduleResourceLayout order)
    {
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([
            At("both", 8, 9, "a", "b"),
            At("none", 8, 9, 1),
        ]);
        await using Scene scene = await StartAsync(_ => data.Get(), Options(ScheduleView.ResourceDays(2)) with { ResourceLayout = order });
        static string Short(string name) => $"{name.Split(", ")[0]} {name.Split(", ")[1][..3]} {name.Split(", ")[^1]}";
        string[] lists = [.. scene.Names(SemanticsRole.List).Select(Short)];
        int boxes = scene.Boxes("both").Length;
        data.Set([data.Peek()[0]]);
        _ = scene.App.PumpAndSettle();
        string[] without = [.. scene.Names(SemanticsRole.List).Select(static name => name.Split(", ")[0])];

        bool days = order == ScheduleResourceLayout.DaysFirst;
        Assert.Equal(
            days
                ?
                [
                    "Unassigned Mon No appointments",
                    "Ann Mon 1 appointment",
                    "Bob Mon 1 appointment",
                    "Unassigned Tue 1 appointment",
                    "Ann Tue No appointments",
                    "Bob Tue No appointments",
                ]
                :
                [
                    "Unassigned Mon No appointments",
                    "Unassigned Tue 1 appointment",
                    "Ann Mon 1 appointment",
                    "Ann Tue No appointments",
                    "Bob Mon 1 appointment",
                    "Bob Tue No appointments",
                ],
            lists
        );
        Assert.Equal(2, boxes);
        Assert.Equal(days ? ["Ann", "Bob", "Ann", "Bob"] : ["Ann", "Ann", "Bob", "Bob"], without);
    }

    /// <summary>
    /// With no resources given, the view is the days' own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No function of resources, and an appointment of somebody and one of nobody.
    ///
    /// Steps:
    /// - Show two days side by side, and the two days alone.
    ///
    /// Expected:
    /// - The same lists, and the same boxes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoResources_ShowsTheDays()
    {
        Appointment<string>[] data = [At("one", 7, 8, "a"), At("two", 8, 9, 1)];
        await using Scene side = await StartAsync(_ => data, Options(ScheduleView.ResourceDays(2)) with { Resources = null });
        await using Scene days = await StartAsync(_ => data, Options(ScheduleView.Days(2)) with { Resources = null });

        Assert.Equal(days.Names(SemanticsRole.List), side.Names(SemanticsRole.List));
        Assert.Equal((days.BoxOf("one"), days.BoxOf("two")), (side.BoxOf("one"), side.BoxOf("two")));
    }

    /// <summary>
    /// The heads go across with their columns, and a day's text stays in view while a part of the day does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A week of Ann and Bob from Sunday 2000-01-02, 240 a day, with an appointment of Bob's on Sunday.
    ///
    /// Steps:
    /// - Read where the heads are; scroll 130 across, and 100 down.
    ///
    /// Expected:
    /// - Bob's head is over his column before and after. Sunday's text is at the columns' start both times, and the heads stay as high.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Heads_GoWithTheirColumns()
    {
        await using Scene scene = await StartAsync(
            _ => [At("one", 9, 10, -1, "b")],
            Options(ScheduleView.ResourceWeek) with
            {
                Date = Signal.Create(Monday.AddDays(-1)),
                DayHeader = static (date, _) => Elements.Text($"D{date.Day}"),
            }
        );
        Rect day = scene.TextOf("D2");
        Rect bob = scene.TextOf("Bob");
        float box = scene.BoxOf("one").X;
        scene.Wheel(-130, -100);

        Assert.Equal((Axis, Axis + 120, Axis + 120), (day.X, bob.X, box));
        Assert.Equal((Axis, day.Y), (scene.TextOf("D2").X, scene.TextOf("D2").Y));
        Assert.Equal((Axis, bob.Y), (scene.TextOf("Bob").X, scene.TextOf("Bob").Y));
        Assert.Equal(Axis - 10, scene.BoxOf("one").X);
    }

    /// <summary>
    /// A head shows the texts of the resource's columns in one line under the name, or what the app makes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ann, with a column of her seats and one that has no text for her.
    ///
    /// Steps:
    /// - Read the head's texts, and the name of her list; give a head of the app's.
    ///
    /// Expected:
    /// - "Seats 8", in the list's name too; the app's text in place of the name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Head_HasTheColumnsTexts()
    {
        ScheduleOptions<string> options = Options(ScheduleView.ResourceDays(1)) with
        {
            ResourceColumns = [new ScheduleResourceColumn("Seats", static _ => "8"), new ScheduleResourceColumn("Floor", static _ => string.Empty)],
        };
        await using Scene scene = await StartAsync(_ => [], options);
        await using Scene own = await StartAsync(_ => [], options with { ResourceHeader = static one => Elements.Text($"<{one.Name}>") });

        Assert.Equal(24, scene.TextOf("Ann").Y);
        Assert.True(scene.TextOf("Seats 8").Y > 24);
        Assert.Equal("Ann, No appointments, Seats 8", scene.Names(SemanticsRole.List)[0]);
        Assert.Equal(24, own.TextOf("<Ann>").Y);
    }

    /// <summary>
    /// The app's head of a resource is made again when what the app gives under the resource's key changes, and only then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of Ann and Bob with the app's heads, which show the name.
    ///
    /// Steps:
    /// - Give Ann another name under her key; give the same two again; put Bob first.
    ///
    /// Expected:
    /// - Ann's head has the new name, and the old one is gone. Bob's was made once, and Ann's twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Head_OfTheApp_FollowsItsResource()
    {
        ScheduleResource bob = new("b", "Bob");
        Signal<IReadOnlyList<ScheduleResource>> people = Signal.Create<IReadOnlyList<ScheduleResource>>([new ScheduleResource("a", "Ann"), bob]);
        List<string> made = [];
        await using Scene scene = await StartAsync(
            _ => [],
            Options(ScheduleView.ResourceDays(1)) with
            {
                Resources = () => people.Get(),
                ResourceHeader = one =>
                {
                    made.Add(one.Name);
                    return Elements.Text($"<{one.Name}>");
                },
            }
        );
        float ann = scene.TextOf("<Ann>").X;
        people.Set([new ScheduleResource("a", "Anna"), bob]);
        _ = scene.App.PumpAndSettle();
        float anna = scene.TextOf("<Anna>").X;
        people.Set([new ScheduleResource("a", "Anna"), new ScheduleResource("b", "Bob")]);
        _ = scene.App.PumpAndSettle();
        people.Set([bob, new ScheduleResource("a", "Anna")]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(ann, anna);
        Assert.True(scene.TextOf("<Bob>").X < scene.TextOf("<Anna>").X);
        Assert.Equal(["Ann", "Bob", "Anna"], made);
    }

    /// <summary>
    /// A group's head folds its columns into one in every day, and opens them, with a press, the keys, and assistive technology.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days of Ann in no group, Bob and Dan in Sales, and Cid in Ops. An appointment of both Bob and Dan, and one of Dan's.
    ///
    /// Steps:
    /// - Read the group's name; press its head; show the timeline; show the columns; press Enter on the head.
    ///
    /// Expected:
    /// - "Sales, 2 columns, 2 appointments". Folded, neither day has a list of Bob or Dan, and the other day's head is folded too. It is
    ///   folded in the timeline. Opened, the lists are back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Group_FoldsInEveryDay()
    {
        Signal<ScheduleView> view = Signal.Create(ScheduleView.ResourceDays(2));
        Signal<IReadOnlySet<string>> folded = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        await using Scene scene = await StartAsync(
            _ => [At("both", 8, 9, "b", "d"), At("one", 10, 11, "d")],
            Options(view.Peek()) with
            {
                View = view,
                Resources = static () => People,
                CollapsedGroups = folded,
                ResourceMinWidth = 80,
            }
        );
        string[] Lists() => [.. scene.Names(SemanticsRole.List).Select(static name => name.Split(", ")[0])];
        string name = scene.App.AccessibilityOf(scene.Group("Sales")).Name!;
        string[] open = Lists();
        scene.App.Pointer.Click(scene.Group("Sales"));
        _ = scene.App.PumpAndSettle();
        string[] closed = Lists();
        bool[] states =
        [
            .. scene
                .App.FindByRole(SemanticsRole.Group)
                .Select(e => scene.App.AccessibilityOf(e))
                .Where(static info => info.Name?.StartsWith("Sales", StringComparison.Ordinal) == true)
                .Select(static info => (info.States & SemanticsStates.Expanded) != 0),
        ];
        view.Set(ScheduleView.TimelineDay);
        _ = scene.App.PumpAndSettle();
        string[] timeline = Lists();
        view.Set(ScheduleView.ResourceDays(2));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Group("Sales").Node);
        _ = scene.Press(Key.Enter);

        Assert.Equal("Sales, 2 columns, 2 appointments", name);
        Assert.Equal(["Ann", "Bob", "Dan", "Cid", "Ann", "Bob", "Dan", "Cid"], open);
        Assert.Equal(["Ann", "Cid", "Ann", "Cid"], closed);
        Assert.Equal([false, false], states);
        Assert.Equal(["Ann", "Cid"], timeline);
        Assert.Equal(open, Lists());
        Assert.Empty(folded.Peek());
    }

    /// <summary>
    /// An appointment of three whole days is a box in each day with the days first, and one bar with the resources first; the line
    /// after the fifth is a button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three days of Ann and Bob, with an appointment of Ann's over all of them; and one day with six of hers.
    ///
    /// Steps:
    /// - Read the boxes in both orders; read the button's name, and press it.
    ///
    /// Expected:
    /// - Three boxes of a column's width; one of three columns. "+1 more", which shows the six.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllDay_IsInItsColumns()
    {
        Appointment<string>[] data = [AllDay("trip", 0, 3, "a")];
        ScheduleOptions<string> options = Options(ScheduleView.ResourceDays(3));
        await using Scene days = await StartAsync(_ => data, options);
        await using Scene people = await StartAsync(_ => data, options with { ResourceLayout = ScheduleResourceLayout.ResourcesFirst });
        await using Scene many = await StartAsync(
            static _ => [.. Enumerable.Range(0, 6).Select(static i => AllDay($"all{i}", 0, 0, "a"))],
            Options(ScheduleView.ResourceDays(1))
        );
        Rect[] apart = days.Boxes("trip");
        Rect bar = people.BoxOf("trip");
        Element more = many
            .App.FindByRole(SemanticsRole.Button)
            .Single(e => many.App.AccessibilityOf(e).Name?.Contains("more", StringComparison.Ordinal) == true);
        int before = Enumerable.Range(0, 6).Sum(i => many.Items($"all{i}").Length);
        many.App.Pointer.Click(more);
        _ = many.App.PumpAndSettle();

        Assert.Equal([Axis, Axis + 240, Axis + 480], apart.Select(static box => box.X));
        Assert.Equal(Axis, bar.X);
        Assert.Equal((360, 120), (bar.Width, apart[0].Width));
        Assert.Equal((5, 11), (before, Enumerable.Range(0, 6).Sum(i => many.Items($"all{i}").Length)));
    }

    /// <summary>
    /// A folded group shows the whole days it has appointments in as one strip over its columns, and its head counts them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three days of Ann, and of Bob and Dan in Sales, which is folded, in columns 120 wide. Bob has an hour on Monday.
    ///
    /// Steps:
    /// - Give Sales no appointment of whole days; one on Monday; two on Monday and one of both on Wednesday; one over Monday and Tuesday.
    ///   Read the strips and the first head's name, with the days first and with the resources first.
    ///
    /// Expected:
    /// - None; Monday's; Monday's and Wednesday's; Monday's and Tuesday's, which are one strip where their columns are next to each
    ///   other. Each is 6 thick in the middle of the row's first line. An appointment of both counts once, and the hour counts too.
    /// </remarks>
    /// <param name="order">The order of the columns.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ScheduleResourceLayout.DaysFirst)]
    [InlineData(ScheduleResourceLayout.ResourcesFirst)]
    public async Task AFoldedGroup_ShowsItsWholeDays(ScheduleResourceLayout order)
    {
        List<Element> strips = [];
        Element row = default;
        var dress = new ScheduleDress(
            (node, part) =>
            {
                if (part == SchedulePart.ResourceBusy)
                {
                    strips.Add(node);
                }
                else if (part == SchedulePart.AllDayRow)
                {
                    row = node;
                }
            }
        );
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([]);
        ScheduleOptions<string> options = Options(ScheduleView.ResourceDays(3)) with
        {
            Resources = static () => [People[1], People[0], People[3]],
            ResourceLayout = order,
            CollapsedGroups = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Sales" }),
        };
        await using Scene scene = await Scene.StartAsync(() => Schedule(_ => data.Get(), options, dress).Width(784).Height(400).FlexShrink(0));
        List<(string, string)> shown = [];
        foreach (
            Appointment<string>[] days in new Appointment<string>[][]
            {
                [],
                [AllDay("trip", 0, 1, "b")],
                [AllDay("trip", 0, 1, "b"), AllDay("camp", 0, 1, "d"), AllDay("fair", 2, 3, "b", "d")],
                [AllDay("trip", 0, 2, "b")],
            }
        )
        {
            data.Set([At("call", 9, 10, "b"), .. days]);
            _ = scene.App.PumpAndSettle();
            float top = scene.App.Tree.WindowBoxOf(row.Node).Y;
            Rect[] boxes =
            [
                .. strips
                    .Where(strip => scene.App.Tree.Nodes.IsAlive(strip.Node))
                    .Select(strip => scene.App.Tree.WindowBoxOf(strip.Node))
                    .Where(static box => box.Width > 6)
                    .OrderBy(static box => box.X),
            ];
            Assert.All(boxes, box => Assert.Equal((top + 9, 6), (box.Y, box.Height)));
            shown.Add(
                (string.Join(" ", boxes.Select(static box => $"{box.X - Axis}+{box.Width}")), scene.App.AccessibilityOf(scene.Group("Sales")).Name!)
            );
        }

        const string Two = "Sales, 2 columns, ";
        Assert.Equal(
            order == ScheduleResourceLayout.DaysFirst
                ?
                [
                    (string.Empty, Two + "1 appointment"),
                    ("120+120", Two + "2 appointments"),
                    ("120+120 600+120", Two + "3 appointments"),
                    ("120+120 360+120", Two + "2 appointments"),
                ]
                :
                [
                    (string.Empty, Two + "1 appointment"),
                    ("360+120", Two + "2 appointments"),
                    ("360+120 600+120", Two + "4 appointments"),
                    ("360+240", Two + "2 appointments"),
                ],
            shown
        );
    }

    /// <summary>
    /// The arrows, the pages, and Alt with them move the slot over the columns, past the folded ones, and it shows with the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of 30 resources at Monday: P0 to P9 in no group, P10 to P19 in A, which is folded, and P20 to P29 in B.
    ///
    /// Steps:
    /// - Press P0's column at 8:00; then the keys.
    ///
    /// Expected:
    /// - Each key's column and time. The 700 show 5 columns whole. The slot's box is in the view each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheSlot()
    {
        await using Scene scene = await StartAsync(
            _ => [],
            Options(ScheduleView.ResourceDays(1)) with
            {
                Resources = static () => Many,
                CollapsedGroups = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "A" }),
            }
        );
        scene.App.Pointer.Click((int)Axis + 10, 96 + 125);
        _ = scene.App.PumpAndSettle();
        List<(string, string)> seen = [(scene.Focused(), scene.RowOfFocus())];
        foreach (
            (Key key, KeyModifiers with) in new[]
            {
                (Key.Down, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Left, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.PageDown, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Left, KeyModifiers.None),
                (Key.PageDown, KeyModifiers.Alt),
                (Key.PageUp, KeyModifiers.Alt),
                (Key.PageUp, KeyModifiers.None),
            }
        )
        {
            string name = scene.Press(key, with);
            seen.Add((name, scene.RowOfFocus()));
            Rect slot = scene.App.Tree.WindowBoxOf(scene.App.Tree.MainWindow.Focus.Focused);
            Assert.True(slot.X >= Axis && slot.X + slot.Width <= 764.01f && slot.Y >= 96 && slot.Y + slot.Height <= 400.01f, $"{key}: {slot}");
        }

        const string Eight = "8:00 AM, Monday, January 3, 2000";
        Assert.Equal(
            [
                (Eight, "P0"),
                ("8:30 AM, Monday, January 3, 2000", "P0"),
                (Eight, "P0"),
                (Eight, "P0"),
                (Eight, "P1"),
                (Eight, "P6"),
                (Eight, "P7"),
                (Eight, "P8"),
                (Eight, "P9"),
                (Eight, "P20"),
                (Eight, "P9"),
                ("8:00 AM, Tuesday, January 4, 2000", "P9"),
                (Eight, "P9"),
                (Eight, "P4"),
            ],
            seen.Select(static one => (one.Item1.Replace('\u202F', ' '), one.Item2))
        );
    }

    /// <summary>
    /// The arrows move from an appointment to the one before and after of its column and to the nearest in time of the next column
    /// that has one, also one that is not made yet.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day of 30 resources: of P0, one at 7:00 and one at 20:00; of P25, one at 1:00 and one at 19:00.
    ///
    /// Steps:
    /// - Press the first, then Down, Right, Up, Left, and Right.
    ///
    /// Expected:
    /// - P0's at 20:00; P25's at 19:00; its first; P0's first; P25's first. Each shows in the view with the focus, and is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveOverAppointments_NotMadeYet()
    {
        Signal<Appointment<string>?> selected = Signal.Create<Appointment<string>?>(null);
        await using Scene scene = await StartAsync(
            _ => [At("early", 7, 8, "0"), At("late", 20, 21, "0"), At("night", 1, 2, "25"), At("dusk", 19, 20, "25")],
            Options(ScheduleView.ResourceDays(1)) with
            {
                Resources = static () => Many,
                Selected = selected,
            }
        );
        scene.App.Pointer.Click(scene.Item("early"));
        _ = scene.App.PumpAndSettle();
        List<string> seen = [];
        foreach (Key key in new[] { Key.Down, Key.Right, Key.Up, Key.Left, Key.Right })
        {
            string name = scene.Press(key);
            seen.Add($"{name[..name.IndexOf(',')]} {selected.Peek()!.Key}");
            Rect box = scene.App.Tree.WindowBoxOf(scene.App.Tree.MainWindow.Focus.Focused);
            Assert.True(box.X >= Axis && box.X + box.Width <= 764.01f && box.Y >= 96 && box.Y + box.Height <= 400.01f, $"{key}: {box}");
        }

        Assert.Equal(["late late", "dusk dusk", "night night", "early early", "night night"], seen);
    }

    /// <summary>
    /// Tab stops at a head of a group, an appointment, and the slot, once each; Left and Right move over the heads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day with the groups Sales and Ops and two appointments, one of them selected. A focusable box before and after.
    ///
    /// Steps:
    /// - Tab from the box before to the one after; focus the head, and press Right twice and Left.
    ///
    /// Expected:
    /// - The head, the selected appointment, and the slot. Ops, Ops, then Sales.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnceAtEachKind()
    {
        Appointment<string>[] data = [At("one", 7, 8, "a"), At("two", 8, 9, "a")];
        await using Scene scene = await StartAsync(
            _ => data,
            Options(ScheduleView.ResourceDays(1)) with
            {
                Resources = static () => People,
                Selected = Signal.Create<Appointment<string>?>(data[1]),
            }
        );
        _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Before.Node);
        List<string> stops = [];
        while (stops.Count < 9)
        {
            string name = scene.Press(Key.Tab);
            if (scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node)
            {
                break;
            }

            stops.Add(name.Split(',')[0].Replace('\u202F', ' '));
        }

        Assert.Equal(["Sales", "two", "6:00 AM"], stops);
        _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Group("Sales").Node);
        Assert.StartsWith("Ops", scene.Press(Key.Right), StringComparison.Ordinal);
        Assert.StartsWith("Ops", scene.Press(Key.Right), StringComparison.Ordinal);
        Assert.StartsWith("Sales", scene.Press(Key.Left), StringComparison.Ordinal);
    }

    /// <summary>
    /// The list the focus comes to is named by the resource, and by the day alone from another day of the same resource.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days of Ann and Bob with the resources first. The slot is in Ann's Monday.
    ///
    /// Steps:
    /// - Press Right, and Right.
    ///
    /// Expected:
    /// - Tuesday, without Ann; then Bob.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnotherDay_IsReadAlone()
    {
        await using Scene scene = await StartAsync(
            _ => [],
            Options(ScheduleView.ResourceDays(2)) with
            {
                ResourceLayout = ScheduleResourceLayout.ResourcesFirst,
            }
        );
        _ = scene.App.Tree.MainWindow.Focus.Focus(Assert.Single(scene.App.FindByRole(SemanticsRole.GridCell)).Node);
        _ = scene.App.PumpAndSettle();
        string ann = scene.RowOfFocus();
        _ = scene.Press(Key.Right);
        string tuesday = scene.RowOfFocus();
        _ = scene.Press(Key.Right);

        Assert.Equal(("Ann", "Tuesday", "Bob"), (ann, tuesday, scene.RowOfFocus()));
    }

    /// <summary>
    /// A press selects an appointment in all of its columns and gives the focus to the box pressed; Enter opens it, and Delete
    /// deletes it and gives the focus to the next of the column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment of Ann and Bob, and a later one of Bob's.
    ///
    /// Steps:
    /// - Press Bob's box of the first; press Enter, then Delete.
    ///
    /// Expected:
    /// - Both boxes are selected, and Bob's has the focus. Ann's list is the first column, of one box, and Bob's the second, of two. The first is opened. The focus goes to Bob's other.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_Selects_AndTheKeysAct()
    {
        Signal<IReadOnlyList<Appointment<string>>> data = Signal.Create<IReadOnlyList<Appointment<string>>>([
            At("one", 7, 8, "a", "b"),
            At("two", 9, 10, "b"),
        ]);
        List<string?> opened = [];
        ScheduleOptions<string> options = Options(ScheduleView.ResourceDays(1)) with
        {
            OpenEditor = request => opened.Add(request.Existing?.Key),
            Delete = one =>
            {
                data.Set([.. data.Peek().Where(other => other.Key != one.Key)]);
                return null;
            },
        };
        await using Scene scene = await StartAsync(_ => data.Get(), options);
        Element bob = scene.Items("one")[1];
        scene.App.Pointer.Click(bob);
        _ = scene.App.PumpAndSettle();
        bool focused = scene.App.Tree.MainWindow.Focus.Focused == bob.Node;
        AccessibilityNodeInfo[] lists = [.. scene.App.FindByRole(SemanticsRole.List).Select(e => scene.App.AccessibilityOf(e))];
        bool[] selected = [.. scene.Items("one").Select(e => (scene.App.AccessibilityOf(e).States & SemanticsStates.Selected) != 0)];
        _ = scene.Press(Key.Enter);
        string next = scene.Press(Key.Delete);

        Assert.True(focused);
        Assert.Equal([true, true], selected);
        Assert.Equal([(1, 1), (2, 2)], lists.Select(static list => (list.PositionInSet, list.SizeOfSet)));
        Assert.Equal(["one"], opened);
        Assert.StartsWith("two, ", next, StringComparison.Ordinal);
    }

    /// <summary>
    /// The line of now is in every column of today, and in no other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The clock at Saturday 2000-01-01, 0:00; two days of Ann and Bob from it.
    ///
    /// Steps:
    /// - Read which lines show.
    ///
    /// Expected:
    /// - Two of four, in the first two columns.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Now_IsInEveryColumnOfToday()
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
        ScheduleOptions<string> options = Options(ScheduleView.ResourceDays(2)) with { Date = Signal.Create(new DateOnly(2000, 1, 1)) };
        var shown = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(
            () => Show(shown, () => Schedule(static _ => [], options, dress).Width(764).Height(400).FlexShrink(0)),
            todayTimer: true
        );
        float[] at =
        [
            .. lines
                .Where(line => scene.App.Tree.Nodes.GetRef(line.Node).Input?.Invisible != true)
                .Select(line => scene.App.Tree.WindowBoxOf(line.Node).X)
                .Order(),
        ];
        int count = lines.Count;
        shown.Set(false);

        Assert.Equal(4, count);
        Assert.Equal([Axis, Axis + 175], at);
    }

    /// <summary>
    /// Only the columns in view and near it are made, and a scroll that makes nothing allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 14 days of 100 resources, with an appointment in each hour of the first 30 resources' Monday.
    ///
    /// Steps:
    /// - Count the lists; scroll 1 across, and 1 down, 8 frames each, after as many to warm up.
    ///
    /// Expected:
    /// - Under 30 lists of 1,400. No byte is allocated.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scroll_ThatMakesNothing_AllocatesNothing()
    {
        ScheduleResource[] hundred = [.. Enumerable.Range(0, 100).Select(static i => new ScheduleResource($"{i}", $"P{i}"))];
        await using Scene scene = await StartAsync(
            _ => [.. Enumerable.Range(0, 30 * 20).Select(static i => At($"Appointment {i}", i % 20, (i % 20) + 1, $"{i / 20}"))],
            Options(ScheduleView.ResourceDays(14)) with
            {
                Resources = () => hundred,
            }
        );
        int made = scene.Names(SemanticsRole.List).Length;
        ScrollState scroll = scene.Scroll;
        scene.Wheel(-10, -10);
        long Step(Vector2 by)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            scroll.ScrollTo(scroll.OffsetValue + by);
            scene.App.Pump(TimeSpan.Zero);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.InRange(made, 6, 29);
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
    /// A scroll across that only takes a column away allocates nothing (design §13.1, "予定表の列の表示").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 100 people side by side for a day, each with 8 appointments.
    ///
    /// Steps:
    /// - Scroll 48 to the right and back, 20 frames each way, twice to warm up; then again, and count the lists around each frame.
    ///
    /// Expected:
    /// - Some frames leave fewer lists than they found; none of these allocates a byte.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scroll_ThatOnlyTakesAColumnAway_AllocatesNothing()
    {
        ScheduleResource[] hundred = [.. Enumerable.Range(0, 100).Select(static i => new ScheduleResource($"{i}", $"P{i}"))];
        await using Scene scene = await StartAsync(
            _ => [.. Enumerable.Range(0, 800).Select(static i => At($"Appointment {i}", 6 + (i % 8), 7 + (i % 8), $"{i / 8}"))],
            Options(ScheduleView.ResourceDays(1)) with
            {
                Resources = () => hundred,
            }
        );
        ScrollState scroll = scene.Scroll;
        var taken = new List<long>();
        for (int i = 0; i < 120; i++)
        {
            int lists = scene.Names(SemanticsRole.List).Length;
            long before = GC.GetAllocatedBytesForCurrentThread();
            scroll.ScrollTo(scroll.OffsetValue + new Vector2(i % 40 < 20 ? 48 : -48, 0));
            scene.App.Pump(TimeSpan.Zero);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (i >= 80 && scene.Names(SemanticsRole.List).Length < lists)
            {
                taken.Add(bytes);
            }
        }

        Assert.NotEmpty(taken);
        Assert.All(taken, static bytes => Assert.Equal(0, bytes));
    }

    /// <summary>
    /// The least width of a column refuses what is not above 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set it to 0, -1, NaN, and infinity.
    ///
    /// Expected:
    /// - Each throws.
    /// </remarks>
    /// <param name="width">The width.</param>
    [UiTheory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void ResourceMinWidth_IsAbove0(float width) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleOptions<string> { ResourceMinWidth = width });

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

    // Ann and Bob, on Monday 2000-01-03, from 6:00 at 60 an hour.
    private static ScheduleOptions<string> Options(ScheduleView view) =>
        new()
        {
            View = Signal.Create(view),
            Date = Signal.Create(Monday),
            InitialTime = new TimeOnly(6, 0),
            HourHeight = 60,
            Resources = static () => [new ScheduleResource("a", "Ann"), new ScheduleResource("b", "Bob")],
        };

    private static Task<Scene> StartAsync(Func<DateRange, IReadOnlyList<Appointment<string>>> appointments, ScheduleOptions<string> options) =>
        Scene.StartAsync(appointments, options, static () => 764);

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
}
