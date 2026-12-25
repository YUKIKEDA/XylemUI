namespace XylemUI.Primitives;

/// <summary>
/// The places of the appointments of a schedule in the six weeks of a month (design §13.1, "予定表", "月の格子"): one band a week for
/// one of whole days or over midnight, one line for one within a day, each in the first line of its days that is free, the bands
/// first. How many of the lines show is another step (<see cref="Fit"/>), which the height of a row decides.
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
internal sealed class ScheduleMonthLayout<TKey>
    where TKey : notnull
{
    private const int WeekDays = 7;

    private ScheduleMonthLayout(IReadOnlyList<DateOnly> dates, ScheduleSegment<TKey>[][] days) => (Dates, Days) = (dates, days);

    /// <summary>
    /// Gets the days shown, in their order.
    /// </summary>
    public IReadOnlyList<DateOnly> Dates { get; }

    /// <summary>
    /// Gets what covers each day, by its line. A band is in each of its days; its <see cref="ScheduleSegment{TKey}.End"/> is 0, and a
    /// line's is above 0.
    /// </summary>
    public ScheduleSegment<TKey>[][] Days { get; }

    /// <summary>
    /// Places the appointments.
    /// </summary>
    /// <param name="appointments">The appointments; one outside the days is left out.</param>
    /// <param name="dates">The days shown: whole weeks, one after another.</param>
    /// <returns>The places.</returns>
    /// <exception cref="ArgumentException">Two appointments have one key, or one ends before it starts.</exception>
    public static ScheduleMonthLayout<TKey> Create(IReadOnlyList<Appointment<TKey>> appointments, IReadOnlyList<DateOnly> dates)
    {
        var keys = new HashSet<TKey>(appointments.Count);
        var segments = new List<ScheduleSegment<TKey>>(appointments.Count);
        foreach (Appointment<TKey> appointment in appointments)
        {
            ScheduleLayout<TKey>.Check(appointment, keys);
            AddWeeks(segments, appointment, dates);
        }

        // The lines of each day: what is in them, null while they are free. The bands go first, so that a band is in the same line
        // through its days and above the lines of one day.
        var lines = new List<ScheduleSegment<TKey>?>[dates.Count];
        for (int day = 0; day < lines.Length; day++)
        {
            lines[day] = [];
        }

        ScheduleSegment<TKey>[] ordered = ScheduleLayout<TKey>.InOrder(segments);
        Stack(lines, ordered, bands: true);
        Stack(lines, ordered, bands: false);
        return new ScheduleMonthLayout<TKey>(dates, [.. lines.Select(static day => day.OfType<ScheduleSegment<TKey>>().ToArray())]);
    }

    /// <summary>
    /// Returns what shows where a day has room for a number of lines: everything where it fits, else all but the last line, which says
    /// how many are left out. A band shows whole or not at all in a week.
    /// </summary>
    /// <param name="lines">The lines a day has room for; 0, before the first layout, shows nothing.</param>
    /// <returns>What shows.</returns>
    public ScheduleMonthFit<TKey> Fit(int lines)
    {
        var starts = new ScheduleSegment<TKey>[Days.Length][];
        int[] hidden = new int[Days.Length];
        for (int day = 0; day < Days.Length; day++)
        {
            var shown = new List<ScheduleSegment<TKey>>();
            foreach (ScheduleSegment<TKey> segment in Days[day])
            {
                if (!Shows(segment, lines))
                {
                    hidden[day] += lines > 0 ? 1 : 0;
                }
                else if (segment.Day == day)
                {
                    shown.Add(segment);
                }
            }

            starts[day] = [.. shown];
        }

        return new ScheduleMonthFit<TKey>(lines, starts, hidden);
    }

    // The last line is free only where none of the days covered has more lines than fit.
    private bool Shows(in ScheduleSegment<TKey> segment, int lines)
    {
        if (segment.Lane != lines - 1)
        {
            return segment.Lane < lines;
        }

        for (int day = segment.Day; day < segment.Day + segment.Days; day++)
        {
            if (Days[day][^1].Lane >= lines)
            {
                return false;
            }
        }

        return true;
    }

    // An appointment's parts, one for each week it touches.
    private static void AddWeeks(List<ScheduleSegment<TKey>> segments, Appointment<TKey> appointment, IReadOnlyList<DateOnly> dates)
    {
        (DateOnly first, DateOnly last) = ScheduleLayout<TKey>.DaysOf(appointment);
        int start = first.DayNumber - dates[0].DayNumber;
        int end = last.DayNumber - dates[0].DayNumber;
        if (start == end && !appointment.AllDay)
        {
            if (start >= 0 && start < dates.Count)
            {
                float minute = (float)appointment.Start.TimeOfDay.TotalMinutes;
                float until = minute + Math.Max(1, (float)(appointment.End - appointment.Start).TotalMinutes);
                segments.Add(new ScheduleSegment<TKey>(appointment, start, 1, minute, until, 0, 1, false, false));
            }

            return;
        }

        int final = Math.Min(end, dates.Count - 1);
        for (int day = Math.Max(start, 0); day <= final; day += WeekDays - (day % WeekDays))
        {
            int stop = Math.Min(final, day + WeekDays - 1 - (day % WeekDays));
            segments.Add(new ScheduleSegment<TKey>(appointment, day, stop - day + 1, 0, 0, 0, 1, start < day, end > stop));
        }
    }

    private static void Stack(List<ScheduleSegment<TKey>?>[] lines, ScheduleSegment<TKey>[] segments, bool bands)
    {
        foreach (ScheduleSegment<TKey> segment in segments)
        {
            if (segment.End > 0 == bands)
            {
                continue;
            }

            Span<List<ScheduleSegment<TKey>?>> days = lines.AsSpan(segment.Day, segment.Days);
            int lane = 0;
            while (IsTaken(days, lane))
            {
                lane++;
            }

            foreach (List<ScheduleSegment<TKey>?> day in days)
            {
                while (day.Count <= lane)
                {
                    day.Add(null);
                }

                day[lane] = segment with { Lane = lane };
            }
        }
    }

    private static bool IsTaken(ReadOnlySpan<List<ScheduleSegment<TKey>?>> days, int lane)
    {
        foreach (List<ScheduleSegment<TKey>?> day in days)
        {
            if (lane < day.Count && day[lane] is not null)
            {
                return true;
            }
        }

        return false;
    }
}
