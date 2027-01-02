using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The timeline of the Fluent schedule of row SC8 (design §13.1, "予定表のタイムライン", "Fluent の見た目と文言"): its looks in each
// variant, and its names in the bar. The clock starts at Saturday 2000-01-01 00:00 in UTC (TestTime.Start).
public sealed class FluentScheduleTimelineTests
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

    public enum Narrow
    {
        Timeline,
        Day,
        Month,
    }

    private static readonly AppointmentCategory Design = new("Design", Color.FromRgb(0x8764B8));
    private static readonly AppointmentCategory Trip = new("Trip", Color.FromRgb(0x107C10));

    /// <summary>
    /// The bar names the timelines when the app has it show them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule whose bar has the four timelines.
    ///
    /// Steps:
    /// - Read the names of the choice.
    ///
    /// Expected:
    /// - The day's, the week's, the work week's, and the month's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bar_NamesTheTimelines()
    {
        var style = new ScheduleStyle
        {
            Views = [ScheduleView.TimelineDay, ScheduleView.TimelineWeek, ScheduleView.TimelineWorkWeek, ScheduleView.TimelineMonth],
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule<string>(static _ => [], style: style).Width(960).Height(400),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            ["Timeline (day)", "Timeline (week)", "Timeline (work week)", "Timeline (month)"],
            app.FindByRole(SemanticsRole.RadioButton).Select(e => app.AccessibilityOf(e).Name!)
        );
    }

    /// <summary>
    /// A timeline in each variant, of a day and of a month.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a schedule in a window of 960 by 480 at Monday 2000-01-03 of rooms and people in two groups, one of them folded, with
    ///   two columns beside the names: appointments of two categories and of none, one of two rows that is selected, one that repeats,
    ///   one of all day, one that starts before the view, three that overlap, and one given to nobody.
    ///
    /// Steps:
    /// - Show it and settle.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="view">0 for the week, 1 for the day, and 2 for the month.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, 0, "fluent-schedule-timeline-light.png")]
    [InlineData(ThemeVariant.Dark, 0, "fluent-schedule-timeline-dark.png")]
    [InlineData(ThemeVariant.HighContrast, 0, "fluent-schedule-timeline-high-contrast.png")]
    [InlineData(ThemeVariant.Light, 1, "fluent-schedule-timeline-day.png")]
    [InlineData(ThemeVariant.Light, 2, "fluent-schedule-timeline-month.png")]
    public async Task Timeline_EachVariant_MatchesItsGolden(ThemeVariant variant, int view, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Data();
        ScheduleView[] views = [ScheduleView.TimelineWeek, ScheduleView.TimelineDay, ScheduleView.TimelineMonth];
        var options = new ScheduleOptions<string>
        {
            View = Signal.Create(views[view]),
            Date = Signal.Create(new DateOnly(2000, 1, 3)),
            Selected = Signal.Create<Appointment<string>?>(data[0]),
            Resources = static () => Resources,
            ResourceColumns =
            [
                new ScheduleResourceColumn("Seats", static one => one.Group == "Rooms" ? "8" : string.Empty) { Width = Signal.Create(56f) },
                new ScheduleResourceColumn("Floor", static one => one.Key == "blue" ? "2F" : "3F") { Width = Signal.Create(56f) },
            ],
            CollapsedGroups = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Support" }),
            TimelineMaxStack = view == 2 ? 2 : null,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => data, options).Width(960).Height(480),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
                Width = 960,
                Height = 480,
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The times stretched from the slot with Shift and Right, in each variant.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a week's timeline in a window of 960 by 480 at Monday 2000-01-03, of two rooms with no appointment, that makes new ones.
    ///
    /// Steps:
    /// - Focus the slot; press Shift with Right twice; settle.
    ///
    /// Expected:
    /// - The frame matches the golden: the range over three slots of the first room, with its times.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-schedule-timeline-range-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-schedule-timeline-range-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-schedule-timeline-range-high-contrast.png")]
    public async Task Range_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        var options = new ScheduleOptions<string>
        {
            View = Signal.Create(ScheduleView.TimelineWeek),
            Date = Signal.Create(new DateOnly(2000, 1, 3)),
            Resources = static () => [new ScheduleResource("blue", "Blue room"), new ScheduleResource("green", "Green room")],
            Create = static _ => null,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => [], options).Width(960).Height(480),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
                Width = 960,
                Height = 480,
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Tree.MainWindow.Focus.Focus(Assert.Single(app.FindByRole(SemanticsRole.GridCell)).Node);
        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The head of a column whose width the user changes, with the focus from a key and while its end is dragged.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; the timeline of a week of two resources with a column Seats, in a window of 480 by 200.
    ///
    /// Steps:
    /// - Tab to the head of the names and go to Seats with Right; or press the end of Seats and move 30 right.
    ///
    /// Expected:
    /// - The frame matches the golden: a ring in the head, or a line at its end, as a table's.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="isDragged">Whether the end is dragged.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-schedule-timeline-column-focused-light.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-schedule-timeline-column-focused-dark.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-schedule-timeline-column-focused-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-schedule-timeline-column-dragged-light.png")]
    [InlineData(ThemeVariant.Dark, true, "fluent-schedule-timeline-column-dragged-dark.png")]
    [InlineData(ThemeVariant.HighContrast, true, "fluent-schedule-timeline-column-dragged-high-contrast.png")]
    public async Task AColumnsHead_MatchesItsGolden(ThemeVariant variant, bool isDragged, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Data();
        var options = new ScheduleOptions<string>
        {
            View = Signal.Create(ScheduleView.TimelineWeek),
            Date = Signal.Create(new DateOnly(2000, 1, 3)),
            Resources = static () => [new ScheduleResource("blue", "Blue room"), new ScheduleResource("green", "Green room")],
            ResourceNameWidth = Signal.Create(110f),
            ResourceColumns = [new ScheduleResourceColumn("Seats", static _ => "8") { Width = Signal.Create(64f) }],
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => data, options, style: new ScheduleStyle { ShowBar = false }).Width(480).Height(200),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
                Width = 480,
                Height = 200,
            }
        );
        _ = app.PumpAndSettle();
        Element head = app.FindByRole(SemanticsRole.ColumnHeader).Single(one => app.AccessibilityOf(one).Name == "Seats");
        if (isDragged)
        {
            Rect box = app.AccessibilityOf(head).Bounds;
            (int x, int y) = ((int)(box.X + box.Width) - 3, (int)(box.Y + (box.Height / 2)));
            app.Pointer.Move(x, y);
            app.Pointer.Down();
            app.Pointer.Move(x + 30, y);
        }
        else
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.Keyboard.Press(Key.Right);
            Assert.Equal(head.Node, app.Tree.MainWindow.Focus.Focused);
        }

        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// A narrow box drops the sign of a repetition before it cuts its title, shows no part of the mark of a trimmed text, and draws no
    /// title where not one letter fits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment that repeats, of an hour in a timeline of a day whose hours are 18 to 56.5 wide, of a half hour among twelve at
    ///   one time in the hours of a day 250 to 960 wide, or in a month 480 to 960 wide, whose line has its start first. Caption1 is 12,
    ///   so that a letter takes 6, a letter and the mark 24, and the sign 16 more.
    ///
    /// Steps:
    /// - Show each width.
    ///
    /// Expected:
    /// - From 40 for the title and the sign, both show, and the title ends before the sign. From 24, the title alone has all of it.
    ///   Under 24, the title is trimmed at 48, past the end of what is seen, and under 6 it is hidden. The name says that it repeats at
    ///   every width.
    /// </remarks>
    /// <param name="shown">The view.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Narrow.Timeline)]
    [InlineData(Narrow.Day)]
    [InlineData(Narrow.Month)]
    public async Task ANarrowBox_DropsTheSign_ThenCutsTheLetters(Narrow shown)
    {
        bool timeline = shown == Narrow.Timeline;
        float[] steps = shown switch
        {
            Narrow.Timeline => [18, 38.5f, 39.5f, 54.5f, 55.5f, 56.5f],
            Narrow.Day => [250, 420, 480, 540, 600, 660, 720, 780, 840, 900, 960],
            _ => [480, 520, 560, 600, 640, 680, 720, 760, 800, 840, 880, 920, 960],
        };
        const string Name = "Weekly review of the work";
        List<(float Room, bool HasSign, float Title, bool IsHidden)> seen = [];
        foreach (float step in steps)
        {
            IReadOnlyList<Appointment<string>> data =
            [
                .. Enumerable.Range(0, shown == Narrow.Day ? 12 : 1).Select(i => At($"{i}", Name, 3, 9, timeline ? 10 : 9.5) with { Repeats = true }),
            ];
            var options = new ScheduleOptions<string>
            {
                View = Signal.Create(
                    timeline ? ScheduleView.TimelineDay
                    : shown == Narrow.Day ? ScheduleView.Days(1)
                    : ScheduleView.Month
                ),
                Date = Signal.Create(new DateOnly(2000, 1, 3)),
                TimelineHourWidth = timeline ? step : 60,
            };
            await using HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Fluent
                        .Schedule(_ => data, options)
                        .Width(
                            !timeline ? step
                            : step < 30 ? 500
                            : 700
                        )
                        .Height(400)
                        .FlexShrink(0),
                Options(Light) with
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 960,
                }
            );
            _ = app.PumpAndSettle();
            UiTree tree = app.Tree;
            Element item = app.FindByRole(SemanticsRole.ListItem)[0];
            Handle<UiNode>[] texts = [.. TextsOf(tree, item.Node)];
            Handle<UiNode> title = texts.Single(node => tree.Nodes.GetRef(node).Text!.Text.ToString() == Name);
            Rect box = tree.WindowBoxOf(item.Node);
            Rect at = tree.WindowBoxOf(title);

            // At the end are 4 of padding and an edge of 1, and 2 before the next box except in a timeline. The sign is a text too, as is the
            // start in a month.
            seen.Add(
                (box.X + box.Width - (timeline ? 5 : 7) - at.X, texts.Length > (shown == Narrow.Month ? 2 : 1), at.Width, IsHidden(tree, title))
            );
            Assert.Contains("epeats", app.AccessibilityOf(item).Name!, StringComparison.Ordinal);
        }

        Assert.All(seen, one =>
        {
            Assert.Equal(one.Room >= 40, one.HasSign);
            Assert.Equal(one.Room < 6, one.IsHidden);
            if (one.IsHidden)
            {
                return;
            }

            Assert.Equal(
                one.Room >= 40 ? one.Room - 16
                    : one.Room >= 24 ? one.Room
                    : 48,
                one.Title,
                0.05f
            );
        });
        Assert.Contains(seen, static one => one.Room < 6);
        Assert.Contains(seen, static one => one.Room is >= 6 and < 24);
        Assert.Contains(seen, static one => one.Room is >= 24 and < 40);
        Assert.Contains(seen, static one => one.Room >= 40);
    }

    private static bool IsHidden(UiTree tree, Handle<UiNode> node)
    {
        for (; !node.IsNone; node = tree.Nodes.GetRef(node).Parent)
        {
            if (tree.Nodes.GetRef(node).Input?.Invisible == true)
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<Handle<UiNode>> TextsOf(UiTree tree, Handle<UiNode> node)
    {
        if (tree.Nodes.GetRef(node).Text is not null)
        {
            yield return node;
        }

        for (Handle<UiNode> child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            foreach (Handle<UiNode> text in TextsOf(tree, child))
            {
                yield return text;
            }
        }
    }

    private static readonly ScheduleResource[] Resources =
    [
        new("hall", "Hall"),
        new("blue", "Blue room") { Group = "Rooms" },
        new("green", "Green room with a long name") { Group = "Rooms" },
        new("ann", "Ann") { Group = "Support" },
        new("bob", "Bob") { Group = "Support" },
        new("cid", "Cid") { Group = "Sales" },
        new("dan", "Dan") { Group = "Sales" },
    ];

    private static IReadOnlyList<Appointment<string>> Data() =>
        [
            At("review", "Design review", 3, 9, 10.5, "blue", "cid") with
            {
                Category = Design,
            },
            At("night", "Maintenance over the night", 2, 22, 32, "hall"),
            At("stand", "Stand-up", 3, 7, 7.5, "blue") with
            {
                Repeats = true,
            },
            At("talk", "Talk", 3, 8, 11, "blue"),
            At("lunch", string.Empty, 3, 9.5, 12, "blue") with
            {
                Category = Trip,
            },
            At("fair", "Trade fair", 3, 0, 48, "dan") with
            {
                Category = Trip,
                AllDay = true,
            },
            At("call", "Call", 3, 10, 11, "dan"),
            At("first", "First shift", 3, 6, 9, "ann"),
            At("second", "Second shift", 3, 11, 14, "bob"),
            At("nobody", "Who takes this?", 3, 8, 9.5),
        ];

    private static Appointment<string> At(string key, string title, int day, double from, double to, params string[] resources)
    {
        var midnight = new DateTime(2000, 1, day);
        return new Appointment<string>(key, title, midnight.AddHours(from), midnight.AddHours(to)) { Resources = resources };
    }
}
