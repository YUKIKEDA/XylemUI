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
                new ScheduleResourceColumn("Seats", static one => one.Group == "Rooms" ? "8" : string.Empty) { Width = 56 },
                new ScheduleResourceColumn("Floor", static one => one.Key == "blue" ? "2F" : "3F") { Width = 56 },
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
