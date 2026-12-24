using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Calendar;

/// <summary>
/// The app of the real-machine check of row B12 (design §13.1, "The date and time group", spike S4): a calendar of each mode in
/// Fluent's look, and a line of text that shows what each holds, so that what a screen reader reads can be compared with what the
/// calendars chose; under them, a date picker and a time picker of rolling columns in form fields named Date and Time, so that a screen
/// reader's reading of the date picker's button, whose value is the date, can be heard; and a segmented field of a date and a time,
/// after a text of its pattern's characters between the date and the time with an ordinary space (U+0020), the field's own with a
/// no-break space (U+00A0, Issue #1538), so that a screen reader's reading of the two can be compared.
/// </summary>
public static class CalendarApp
{
    /// <summary>
    /// Gets the options of the sample's window: its title and size, and the locales it supports, English and Japanese. Without a
    /// supported locale the window formats dates with CLDR's root tables, which name the months M01 to M12 (design §4.11, "表の無い時").
    /// </summary>
    public static WindowOptions Options { get; } = new("Calendar", 980, 900) { SupportedLocales = [CldrLocales.En, CldrLocales.Ja] };

    /// <summary>
    /// Makes the root: the line of the values, a calendar of one day with week numbers, a calendar of a range of two months whose
    /// Sundays are disabled, a calendar of days apart, a date picker of 2000-01-05, a time picker of 13:05 in 24 hours, and
    /// the text between a date and a time before a segmented field of 2000-01-05 13:05 in 24 hours.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var day = Signal.Create<DateOnly?>(null);
        var range = Signal.Create<DateRange?>(null);
        var days = Signal.Create<IReadOnlySet<DateOnly>>(new HashSet<DateOnly>());
        var moment = Signal.Create<DateTime?>(Moment);
        var date = Signal.Create<DateOnly?>(DateOnly.FromDateTime(Moment));
        var time = Signal.Create<TimeOnly?>(TimeOnly.FromDateTime(Moment));
        IReadOnlySignal<LocaleData> locale = Localization.Data.Use();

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
                Fluent.Calendar(range, new CalendarOptions { MonthCount = 2, DayDisabled = static d => d.DayOfWeek == DayOfWeek.Sunday }),
                Row(
                        Fluent.Field(Elements.Text("Date"), () => Fluent.DatePicker(date)),
                        Fluent.Field(Elements.Text("Time"), () => Fluent.TimePicker(time, new TimePickerOptions { Use24HourFormat = true })),
                        Elements.Text((ref text) => text.Write(Between(locale.Get()))),
                        Fluent.DateTimeField(moment, new DateTimeFieldOptions { Use24HourFormat = true })
                    )
                    .Gap(16)
                    .AlignItems(AlignItems.End)
            )
            .Padding(16)
            .Gap(16)
            .AlignItems(AlignItems.Start);
    }

    // The value of the segmented field, whose date and time the pickers before it hold.
    private static readonly DateTime Moment = new(2000, 1, 5, 13, 5, 0);

    // The locale's pattern of a date and a time in 24 hours between the date and the time: ", " in en and " " in ja, with U+0020.
    private static string Between(LocaleData locale)
    {
        string all = DateFormatter.FromSkeletons(locale, "yMd", "jm", true).Format(Moment);
        int date = DateFormatter.FromSkeleton(locale, "yMd", false).Format(Moment).Length;
        int time = DateFormatter.FromSkeleton(locale, "jm", true).Format(Moment).Length;
        return all[date..^time];
    }

    private static string Show(DateOnly? date) =>
        date is { } d ? d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : "none";
}
