using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The month of the Fluent schedule of row SC3 (design §13.1, "予定表", "Fluent の見た目"): its bar, and its looks in each variant. The
// clock starts at Saturday 2000-01-01 00:00 in UTC (TestTime.Start), and the locale is "en".
public sealed class FluentScheduleMonthTests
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

    /// <summary>
    /// The bar's choice has the month, its heading names the month, and its buttons move by a month, to its last day where it is
    /// shorter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule of the week of 2000-01-31, with the app's signals of the view and the date.
    ///
    /// Steps:
    /// - Choose Month; press the button of the days after, twice that of the days before, then Today.
    ///
    /// Expected:
    /// - January 2000; February 2000, on the 29th; January; December 1999, on the 29th; January 2000, on the 1st.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bar_ShowsTheMonth_AndMovesByIt()
    {
        Signal<ScheduleView> view = Signal.Create(ScheduleView.Week);
        Signal<DateOnly> date = Signal.Create(new DateOnly(2000, 1, 31));
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(static _ => [], new ScheduleOptions<string> { View = view, Date = date }).Width(800).Height(600),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        List<(string, DateOnly)> seen = [];
        void Press(SemanticsRole role, string name)
        {
            app.Pointer.Click(Assert.Single(app.FindByRole(role, name)));
            _ = app.PumpAndSettle();
            string heading = app.FindByRole(SemanticsRole.Text)
                .Select(e => app.AccessibilityOf(e).Name!)
                .First(static text => text.Contains(" 2000", StringComparison.Ordinal) || text.Contains(" 1999", StringComparison.Ordinal));
            seen.Add((heading, date.Peek()));
        }

        Press(SemanticsRole.RadioButton, "Month");
        Press(SemanticsRole.Button, "Next");
        Press(SemanticsRole.Button, "Previous");
        Press(SemanticsRole.Button, "Previous");
        Press(SemanticsRole.Button, "Today");

        Assert.Equal(ScheduleView.Month, view.Peek());
        Assert.Equal(
            [
                ("January 2000", new DateOnly(2000, 1, 31)),
                ("February 2000", new DateOnly(2000, 2, 29)),
                ("January 2000", new DateOnly(2000, 1, 29)),
                ("December 1999", new DateOnly(1999, 12, 29)),
                ("January 2000", new DateOnly(2000, 1, 1)),
            ],
            seen
        );

        // The tooltips of the buttons pressed.
        app.Pointer.Move(0, 0);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A month in each variant, and the popup of a day beside the numbers of the weeks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a schedule in a window of 960 by 640 at Wednesday 2000-01-05: lines of three categories and of none, one that
    ///   repeats, one without a title, bands over one week and over two, one over midnight, one cut by a
    ///   full Wednesday, and days with more than fit.
    ///
    /// Steps:
    /// - Select the design review; settle. In the last case, show the numbers of the weeks and open the day with the most.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="popup">Whether a day's popup is open.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-schedule-month-light.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-schedule-month-dark.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-schedule-month-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-schedule-month-popup.png")]
    public async Task Month_EachVariant_MatchesItsGolden(ThemeVariant variant, bool popup, string golden)
    {
        IReadOnlyList<Appointment<string>> data = Data();
        var options = new ScheduleOptions<string>
        {
            View = Signal.Create(ScheduleView.Month),
            Date = Signal.Create(new DateOnly(2000, 1, 5)),
            Selected = Signal.Create<Appointment<string>?>(data[0]),
            ShowWeekNumbers = popup,
        };
        Signal<bool> shown = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Elements.Show(shown, () => Fluent.Schedule(_ => data, options).Width(960).Height(640)),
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
        _ = app.PumpAndSettle();
        if (popup)
        {
            app.Pointer.Click(
                app.FindByRole(SemanticsRole.Button).Single(e => app.AccessibilityOf(e).Name!.Contains("January 14", StringComparison.Ordinal))
            );
            _ = app.PumpAndSettle();
        }

        await app.MatchesGoldenAsync(golden);
    }

    private static IReadOnlyList<Appointment<string>> Data()
    {
        var work = new AppointmentCategory("Work", Color.FromRgb(0x0F6CBD));
        var home = new AppointmentCategory("Home", Color.FromRgb(0x107C10));
        var travel = new AppointmentCategory("Travel", Color.FromRgb(0xCA5010));
        static Appointment<string> At(string title, int day, double from, double to, AppointmentCategory? category = null)
        {
            DateTime midnight = new DateTime(1999, 12, 31).AddDays(day);
            return new Appointment<string>($"{title} {day}", title, midnight.AddHours(from), midnight.AddHours(to)) { Category = category };
        }

        static Appointment<string> AllDay(string title, int from, int to, AppointmentCategory? category = null) =>
            At(title, from, 0, (to - from) * 24, category) with
            {
                AllDay = true,
            };

        return
        [
            At("Design review", 5, 9, 11, work),
            At("Lunch", 5, 12, 13),
            .. Enumerable.Range(0, 5).Select(week => At("Weekly plan", 3 + (week * 7), 9, 10, work) with { Repeats = true }),
            At("Dentist", 4, 14, 15.25, home),
            At("Night train", 19, 22, 30, travel),
            At(string.Empty, 21, 16, 17, home),
            At("A title that is longer than the day is wide", 26, 8, 12),
            AllDay("Conference in Kyoto", 6, 9, travel),
            AllDay("Holidays", 13, 18, home),
            AllDay("Release", 14, 15, work),
            .. Enumerable.Range(0, 4).Select(static i => At($"Task {i + 1}", 14, 9 + i, 10 + i)),
            AllDay("New year", 1, 2),
            AllDay("Office move", 23, 27, home),
            AllDay("Audit", 24, 27),
            AllDay("Trade fair", 25, 29, travel),
            At("Invoice", 33, 9, 10, work),
        ];
    }
}
