namespace XylemUI.Primitives;

/// <content>
/// The sentence of a recurrence rule (design §13.1, "予定表の繰り返し", "文").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Writes a recurrence rule as one sentence, such as "Every 2 weeks on Monday, 10 times" (design §13.1, "予定表の繰り返し", "文"):
    /// the text <c>RecurrenceField</c> shows below its fields. A rule the fields cannot show
    /// (<see cref="RecurrenceRule.IsEditable"/> is <see langword="false"/>) has one fixed sentence.
    /// </summary>
    /// <param name="rule">The rule. It names its days: <see cref="RecurrenceRule.DaysOfWeek"/> for a weekly rule, and the day or the
    /// weekday, with the month for a yearly one. A day it leaves to the start is not in the sentence.</param>
    /// <param name="strings">The sentences, from <see cref="PrimitiveStrings.Use"/>.</param>
    /// <param name="locale">The locale of the names of the months and of the end's date.</param>
    /// <returns>The sentence.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The rule's fields do not name one day, as <see cref="RecurrenceRule"/> says.</exception>
    public static string RecurrenceText(RecurrenceRule rule, PrimitiveStrings strings, LocaleData locale)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(locale);
        if (!rule.IsEditable)
        {
            return strings.RecurrenceOtherText;
        }

        rule.CheckFields();
        string text = rule.Frequency switch
        {
            RecurrenceFrequency.Daily => strings.RecurrenceDailyText(rule.Interval),
            RecurrenceFrequency.Weekly => Weekly(rule, strings, locale),
            RecurrenceFrequency.Monthly => Monthly(rule, strings),
            _ => Yearly(rule, strings, locale),
        };

        return rule.End switch
        {
            { Count: { } count } => strings.RecurrenceCountText(text, count),
            { Date: { } date } => strings.RecurrenceUntilText(
                text,
                DateFormatter.FromSkeleton(locale, "yMMMd", use24HourFormat: false).Of(date).ToString()
            ),
            _ => text,
        };
    }

    /// <summary>
    /// Returns the locale's days that are not its weekend.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The days, from Sunday on.</returns>
    internal static DayOfWeek[] WeekdaysOf(LocaleData locale) => [.. Enum.GetValues<DayOfWeek>().Where(day => !IsWeekend(day, locale))];

    /// <summary>
    /// Returns whether the days are exactly the locale's days that are not its weekend.
    /// </summary>
    /// <param name="days">The days.</param>
    /// <param name="locale">The locale.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    internal static bool IsWeekdays(IReadOnlyList<DayOfWeek> days, LocaleData locale)
    {
        for (DayOfWeek day = DayOfWeek.Sunday; day <= DayOfWeek.Saturday; day++)
        {
            if (days.Contains(day) == IsWeekend(day, locale))
            {
                return false;
            }
        }

        return true;
    }

    // A weekly rule: its weekdays, or "every weekday" when they are the locale's days that are not its weekend.
    private static string Weekly(RecurrenceRule rule, PrimitiveStrings strings, LocaleData locale)
    {
        IReadOnlyList<DayOfWeek> days = rule.DaysOfWeek;
        if (days.Count == 0)
        {
            return strings.RecurrenceEveryWeeksText(rule.Interval);
        }

        if (rule.Interval == 1 && IsWeekdays(days, locale))
        {
            return strings.RecurrenceWeekdaysText;
        }

        // The days from the rule's start of the week on, joined from the last, as the strings join a pair and a day before more.
        string joined = string.Empty;
        int written = 0;
        for (int i = 6; i >= 0; i--)
        {
            var day = (DayOfWeek)(((int)rule.WeekStart + i) % 7);
            if (!days.Contains(day))
            {
                continue;
            }

            string name = strings.RecurrenceWeekdayText(DayKey(day));
            joined = written switch
            {
                0 => name,
                1 => strings.RecurrenceDaysPairText(name, joined),
                _ => strings.RecurrenceDaysListText(name, joined),
            };
            written++;
        }

        return strings.RecurrenceWeeklyText(rule.Interval, joined);
    }

    private static string Monthly(RecurrenceRule rule, PrimitiveStrings strings) =>
        (rule.Week, rule.DayOfMonth) switch
        {
            ({ } week, _) => strings.RecurrenceMonthlyWeekText(
                rule.Interval,
                strings.RecurrenceWeekText(WeekKey(week)),
                strings.RecurrenceWeekdayText(DayKey(rule.DaysOfWeek[0]))
            ),
            (_, -1) => strings.RecurrenceMonthlyLastDayText(rule.Interval),
            (_, { } day) => strings.RecurrenceMonthlyDayText(rule.Interval, day),
            _ => strings.RecurrenceEveryMonthsText(rule.Interval),
        };

    private static string Yearly(RecurrenceRule rule, PrimitiveStrings strings, LocaleData locale)
    {
        if (rule.Week is null && rule.DayOfMonth is null)
        {
            return strings.RecurrenceEveryYearsText(rule.Interval);
        }

        // A day of a leap year, so that February 29 has a name.
        var first = new DateOnly(2000, rule.Month ?? 1, 1);
        string month = DateFormatter.FromSkeleton(locale, "MMMM", use24HourFormat: false).Of(first).ToString();
        return (rule.Week, rule.DayOfMonth) switch
        {
            ({ } week, _) => strings.RecurrenceYearlyWeekText(
                rule.Interval,
                strings.RecurrenceWeekText(WeekKey(week)),
                strings.RecurrenceWeekdayText(DayKey(rule.DaysOfWeek[0])),
                month
            ),
            (_, -1) => strings.RecurrenceYearlyLastDayText(rule.Interval, month),
            _ => strings.RecurrenceYearlyDayText(
                rule.Interval,
                DateFormatter
                    .FromSkeleton(locale, "MMMMd", use24HourFormat: false)
                    .Of(first.AddDays(rule.DayOfMonth.GetValueOrDefault() - 1))
                    .ToString()
            ),
        };
    }

    // The case of a weekday in the strings.
    private static string DayKey(DayOfWeek day) =>
        day switch
        {
            DayOfWeek.Sunday => "sunday",
            DayOfWeek.Monday => "monday",
            DayOfWeek.Tuesday => "tuesday",
            DayOfWeek.Wednesday => "wednesday",
            DayOfWeek.Thursday => "thursday",
            DayOfWeek.Friday => "friday",
            _ => "saturday",
        };

    // The case of a week in the strings.
    private static string WeekKey(RecurrenceWeek week) =>
        week switch
        {
            RecurrenceWeek.First => "first",
            RecurrenceWeek.Second => "second",
            RecurrenceWeek.Third => "third",
            RecurrenceWeek.Fourth => "fourth",
            _ => "last",
        };
}
