namespace XylemUI.Primitives;

/// <summary>
/// The changes of a series that a change of one of its occurrences stands for (design §13.1, "予定表の繰り返し", "アプリに渡す物" and
/// "ドラッグでほかの日へ動かした時").
/// </summary>
internal static class AppointmentSeriesMath
{
    /// <summary>
    /// Returns whether the series can be split at the occurrence: its rule has dates, and the occurrence is not the first one.
    /// </summary>
    /// <param name="series">The series, with a rule.</param>
    /// <returns>Whether it can.</returns>
    public static bool CanSplit(AppointmentSeries series) =>
        series.First.Recurrence is { HasDates: true } rule && rule.FirstDate(DateOf(series.First.Start)) is { } first && series.Occurrence > first;

    /// <summary>
    /// Returns how many days the change of an occurrence moves those of its series by.
    /// </summary>
    /// <typeparam name="TKey">The type of the appointment's key.</typeparam>
    /// <param name="series">The series.</param>
    /// <param name="before">The occurrence before the change.</param>
    /// <param name="after">The occurrence after it.</param>
    /// <returns>The days, below 0 for days before.</returns>
    public static int DaysMoved<TKey>(AppointmentSeries series, Appointment<TKey> before, Appointment<TKey> after)
        where TKey : notnull => DaysBetween(series.First.Start, Move(series.First, before, after).Start);

    /// <summary>
    /// Returns the change of a series that the change of one of its occurrences stands for.
    /// </summary>
    /// <typeparam name="TKey">The type of the appointment's key.</typeparam>
    /// <param name="series">The series, with a rule. One that the recurrence field cannot show keeps its days: a change that moves them
    /// is not asked for.</param>
    /// <param name="scope">The occurrences the change applies to: the following ones or all.</param>
    /// <param name="before">The occurrence before the change.</param>
    /// <param name="after">The occurrence after it; <see langword="null"/> when it is deleted.</param>
    /// <returns>The change.</returns>
    /// <exception cref="ArgumentException">The occurrence's date is none of the rule's after the first, for the following ones.</exception>
    public static AppointmentSeriesChange<TKey> Change<TKey>(
        AppointmentSeries series,
        RecurrenceScope scope,
        Appointment<TKey> before,
        Appointment<TKey>? after
    )
        where TKey : notnull
    {
        AppointmentDraft first = series.First;
        RecurrenceRule rule = first.Recurrence!;
        if (scope == RecurrenceScope.All)
        {
            return new(before, scope, first, after is null ? null : Moved(first, rule, series.Occurrence, before, after), null);
        }

        DateOnly start = DateOf(first.Start);
        (RecurrenceRule earlier, RecurrenceRule later) = rule.Split(start, series.Occurrence);
        TimeSpan days = TimeSpan.FromDays(series.Occurrence.DayNumber - start.DayNumber);
        AppointmentDraft next = first with { Start = Add(first.Start, days), End = Add(first.End, days) };
        return new(
            before,
            scope,
            first,
            after is null ? null : Moved(next, later, series.Occurrence, before, after),
            first with
            {
                Recurrence = earlier,
            }
        );
    }

    // The first appointment and its rule, moved as an occurrence was.
    private static AppointmentDraft Moved<TKey>(
        AppointmentDraft first,
        RecurrenceRule rule,
        DateOnly occurrence,
        Appointment<TKey> before,
        Appointment<TKey> after
    )
        where TKey : notnull
    {
        // A drag to another row of a timeline changes the resources of the occurrences it stands for, as it changes their times.
        AppointmentDraft moved = Move(first, before, after) with
        {
            Resources = before.Resources.SequenceEqual(after.Resources) ? first.Resources : after.Resources,
        };
        int days = DaysBetween(first.Start, moved.Start);
        if (days == 0)
        {
            return moved with { Recurrence = rule };
        }

        if (rule.Frequency is RecurrenceFrequency.Daily or RecurrenceFrequency.Weekly)
        {
            return moved with { Recurrence = Shift(rule, days) };
        }

        // A month's days and weekdays lie differently in each month, so the rule is made again from the new date of the occurrence.
        DateOnly start = DateOf(first.Start);
        DateOnly from = rule.FirstDate(start) ?? start;
        DateOnly held = AddDays(occurrence, days);
        RecurrenceRule renewed = At(rule, held);
        bool yearly = rule.Frequency == RecurrenceFrequency.Yearly;
        int months = yearly ? ((from.Year + held.Year - occurrence.Year) * 12) + held.Month - 1 : MonthOf(from) + MonthOf(held) - MonthOf(occurrence);
        months = Math.Clamp(months, MonthOf(DateOnly.MinValue), MonthOf(DateOnly.MaxValue));
        DateOnly date = Last(renewed, new DateOnly(months / 12, (months % 12) + 1, 1), 1) ?? held;
        if (rule.End.Date is { } end)
        {
            renewed = renewed with { End = EndOf(rule, from, renewed, date, end) };
        }

        var by = TimeSpan.FromDays(date.DayNumber - DateOf(moved.Start).DayNumber);
        return moved with { Start = Add(moved.Start, by), End = Add(moved.End, by), Recurrence = renewed };
    }

    // The times of the first appointment after the change of an occurrence: the differences of its start and its length are added to
    // them, so that one changed alone before moves the others only by what the user did now. A change between whole days and hours has
    // no such differences, and gives the occurrence's own time and length.
    private static AppointmentDraft Move<TKey>(AppointmentDraft first, Appointment<TKey> before, Appointment<TKey> after)
        where TKey : notnull
    {
        (DateTime firstStart, DateTime firstEnd) = (first.Start, first.End);
        if (first.AllDay)
        {
            (firstStart, firstEnd) = (firstStart.Date, firstEnd.Date);
        }

        if (before.AllDay != after.AllDay)
        {
            DateTime day = Add(firstStart.Date, after.Start.Date - before.Start.Date);
            TimeSpan own = after.End - after.Start;
            DateTime at = Add(day, after.AllDay ? TimeSpan.Zero : after.Start.TimeOfDay);
            return first with { Start = at, End = Add(at, own), AllDay = after.AllDay };
        }

        TimeSpan length = firstEnd - firstStart;
        TimeSpan longer = after.End - after.Start - (before.End - before.Start);
        if (longer != TimeSpan.Zero)
        {
            // One shorter than what the user took off gets the length the occurrence has now.
            length = length + longer > TimeSpan.Zero ? length + longer : after.End - after.Start;
        }

        DateTime start = Add(firstStart, after.Start - before.Start);
        return first with { Start = start, End = Add(start, length) };
    }

    // A rule of days or weeks whose every date is some days later.
    private static RecurrenceRule Shift(RecurrenceRule rule, int days)
    {
        if (rule.DaysOfWeek.Count > 0)
        {
            rule = rule with { DaysOfWeek = [.. rule.DaysOfWeek.Select(day => Shift(day, days))] };
        }

        if (rule is { Frequency: RecurrenceFrequency.Weekly, Interval: > 1 })
        {
            // Else a weekday that goes over the start of a week would leave or enter the weeks that the rule skips.
            rule = rule with { WeekStart = Shift(rule.WeekStart, days) };
        }

        return rule.End.Date is { } end ? rule with { End = RecurrenceEnd.On(AddDays(end, days)) } : rule;
    }

    private static DayOfWeek Shift(DayOfWeek day, int days) => (DayOfWeek)(((((int)day + days) % 7) + 7) % 7);

    // A rule of months or years on another date: the same kind of day, by its number or by its weekday.
    private static RecurrenceRule At(RecurrenceRule rule, DateOnly date)
    {
        int length = DateTime.DaysInMonth(date.Year, date.Month);
        int? month = rule.Frequency == RecurrenceFrequency.Yearly ? date.Month : null;
        if (rule.Week is not { } week)
        {
            return rule with { DayOfMonth = rule.DayOfMonth == -1 && date.Day == length ? -1 : date.Day, Month = month };
        }

        // The fifth one of a month is its last.
        bool last = date.Day > 28 || (week == RecurrenceWeek.Last && date.Day > length - 7);
        return rule with { Week = last ? RecurrenceWeek.Last : (RecurrenceWeek)((date.Day - 1) / 7), DaysOfWeek = [date.DayOfWeek], Month = month };
    }

    // The end of a rule made again, with as many dates as before: the end it had, where that gives them.
    private static RecurrenceEnd EndOf(RecurrenceRule rule, DateOnly start, RecurrenceRule renewed, DateOnly date, DateOnly end)
    {
        int count = CountOf(rule, start, end);
        return count == 0 || CountOf(renewed, date, end) == count ? RecurrenceEnd.On(end) : RecurrenceEnd.On(Last(renewed, date, count) ?? end);
    }

    private static int CountOf(RecurrenceRule rule, DateOnly start, DateOnly end) =>
        end < start ? 0 : (rule with { End = RecurrenceEnd.Never }).GetDates(start, new DateRange(start, end)).Count;

    // The date of a rule's last time when it has some number of them.
    private static DateOnly? Last(RecurrenceRule rule, DateOnly start, int count)
    {
        IReadOnlyList<DateOnly> dates = (rule with { End = RecurrenceEnd.After(count) }).GetDates(start, new DateRange(start, DateOnly.MaxValue));
        return dates.Count == 0 ? null : dates[^1];
    }

    private static int MonthOf(DateOnly date) => (date.Year * 12) + date.Month - 1;

    private static DateOnly DateOf(DateTime time) => DateOnly.FromDateTime(time);

    private static int DaysBetween(DateTime from, DateTime to) => DateOf(to).DayNumber - DateOf(from).DayNumber;

    // Sums that stay in the calendar.
    private static DateOnly AddDays(DateOnly date, int days) => Primitive.ScheduleDate(date, days);

    private static DateTime Add(DateTime time, TimeSpan by) =>
        new(Math.Clamp(time.Ticks + by.Ticks, DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks), time.Kind);
}
