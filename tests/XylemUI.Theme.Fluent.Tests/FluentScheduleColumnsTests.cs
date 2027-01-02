using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The columns of resources of the Fluent schedule of row SC11 (design §13.1, "予定表の列の表示"): their looks in each variant, and
// their names in the bar. The clock starts at Saturday 2000-01-01 00:00 in UTC (TestTime.Start).
public sealed class FluentScheduleColumnsTests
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
    /// The bar names the views side by side when the app has it show them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule whose bar has a day, three days, the work week, and the week side by side.
    ///
    /// Steps:
    /// - Read the names of the choice.
    ///
    /// Expected:
    /// - Each has its own.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bar_NamesTheViews()
    {
        var style = new ScheduleStyle
        {
            Views = [ScheduleView.ResourceDays(1), ScheduleView.ResourceDays(3), ScheduleView.ResourceWorkWeek, ScheduleView.ResourceWeek],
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
            ["Side by side (day)", "Side by side (3 days)", "Side by side (work week)", "Side by side (week)"],
            app.FindByRole(SemanticsRole.RadioButton).Select(e => app.AccessibilityOf(e).Name!)
        );
    }

    /// <summary>
    /// The columns in each variant, of a day and of two days in both orders.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a schedule in a window of 960 by 560 at Saturday 2000-01-01, which is today, of rooms and people in groups, one of them
    ///   folded, with two columns of texts: appointments of two categories and of none, one of two columns that is selected, one that
    ///   repeats, one of two whole days, another of the folded group's, three that overlap, and one given to nobody.
    ///
    /// Steps:
    /// - Show it and settle.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="days">How many days.</param>
    /// <param name="order">The order of the columns.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, 1, ScheduleResourceLayout.DaysFirst, "fluent-schedule-columns-light.png")]
    [InlineData(ThemeVariant.Dark, 1, ScheduleResourceLayout.DaysFirst, "fluent-schedule-columns-dark.png")]
    [InlineData(ThemeVariant.HighContrast, 1, ScheduleResourceLayout.DaysFirst, "fluent-schedule-columns-high-contrast.png")]
    [InlineData(ThemeVariant.Light, 2, ScheduleResourceLayout.DaysFirst, "fluent-schedule-columns-days-first.png")]
    [InlineData(ThemeVariant.Light, 2, ScheduleResourceLayout.ResourcesFirst, "fluent-schedule-columns-resources-first.png")]
    public async Task Columns_EachVariant_MatchesItsGolden(ThemeVariant variant, int days, ScheduleResourceLayout order, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Data();
        var options = new ScheduleOptions<string>
        {
            View = Signal.Create(ScheduleView.ResourceDays(days)),
            Date = Signal.Create(new DateOnly(2000, 1, 1)),
            InitialTime = new TimeOnly(7, 30),
            Selected = Signal.Create<Appointment<string>?>(data[0]),
            Resources = static () => Resources,
            ResourceLayout = order,
            ResourceColumns =
            [
                new ScheduleResourceColumn("Seats", static one => one.Group == "Rooms" ? "8" : string.Empty),
                new ScheduleResourceColumn("Floor", static one => one.Key == "blue" ? "2F" : "3F"),
            ],
            CollapsedGroups = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Support" }),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => data, options).Width(960).Height(560),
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
                Height = 560,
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
    ];

    private static IReadOnlyList<Appointment<string>> Data() =>
        [
            At("review", "Design review", 9, 10.5, "blue", "cid") with
            {
                Category = Design,
            },
            At("stand", "Stand-up", 8, 8.5, "hall") with
            {
                Repeats = true,
            },
            At("talk", "Talk", 8, 11, "blue"),
            At("lunch", string.Empty, 9.5, 12, "blue") with
            {
                Category = Trip,
            },
            At("fair", "Trade fair", 0, 48, "green") with
            {
                Category = Trip,
                AllDay = true,
            },
            At("call", "Call", 11, 12, "cid"),
            At("first", "First shift", 8, 10, "ann"),
            At("second", "Second shift", 11, 13, "bob"),
            At("course", "Course", 0, 48, "ann") with
            {
                AllDay = true,
            },
            At("nobody", "Who takes this?", 8, 9.5),
        ];

    private static Appointment<string> At(string key, string title, double from, double to, params string[] resources)
    {
        var midnight = new DateTime(2000, 1, 1);
        return new Appointment<string>(key, title, midnight.AddHours(from), midnight.AddHours(to)) { Resources = resources };
    }
}
