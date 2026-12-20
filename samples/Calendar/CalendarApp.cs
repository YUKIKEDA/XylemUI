using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Calendar;

/// <summary>
/// The app of the real-machine check of row B12 (design §13.1, "The date and time group", spike S4): a calendar of each mode in
/// Fluent's look, and a line of text that shows what each holds, so that what a screen reader reads can be compared with what the
/// calendars chose.
/// </summary>
public static class CalendarApp
{
    /// <summary>
    /// Gets the options of the sample's window: its title and size, and the locales it supports, English and Japanese. Without a
    /// supported locale the window formats dates with CLDR's root tables, which name the months M01 to M12 (design §4.11, "表の無い時").
    /// </summary>
    public static WindowOptions Options { get; } = new("Calendar", 980, 760) { SupportedLocales = [CldrLocales.En, CldrLocales.Ja] };

    /// <summary>
    /// Makes the root: the line of the values, a calendar of one day with week numbers, a calendar of a range of two months whose
    /// Sundays are disabled, and a calendar of days apart.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var day = Signal.Create<DateOnly?>(null);
        var range = Signal.Create<DateRange?>(null);
        var days = Signal.Create<IReadOnlySet<DateOnly>>(new HashSet<DateOnly>());

        return Column(
                Elements.Text(
                    (ref text) =>
                    {
                        text.Write($"day: {Show(day.Get())}; range: ");
                        text.Write(range.Get() is { } r ? $"{r.Start:yyyy-MM-dd} to {r.End:yyyy-MM-dd}" : "none");
                        text.Write($"; days: {days.Get().Count}");
                    }
                ),
                Row(Fluent.Calendar(day, new CalendarOptions { ShowWeekNumbers = true }), Fluent.Calendar(days)).Gap(16).AlignItems(AlignItems.Start),
                Fluent.Calendar(range, new CalendarOptions { MonthCount = 2, DayDisabled = static d => d.DayOfWeek == DayOfWeek.Sunday })
            )
            .Padding(16)
            .Gap(16)
            .AlignItems(AlignItems.Start);
    }

    private static string Show(DateOnly? date) =>
        date is { } d ? d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : "none";
}
