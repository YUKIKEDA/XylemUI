namespace XylemUI.Primitives;

/// <summary>
/// The appointments of a schedule in the six weeks of a month (design §13.1, "予定表", "月の格子"): one band a week for one of whole
/// days or over midnight, one line for one within a day, in the order they take the lines of their days, the bands first. The height
/// of a day decides which of them show, and where (<see cref="Fit"/>).
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
internal sealed class ScheduleMonthLayout<TKey>
    where TKey : notnull
{
    private const int WeekDays = 7;

    // The bands, then the lines of one day, each kind in its order.
    private readonly ScheduleSegment<TKey>[] _ordered;

    private ScheduleMonthLayout(IReadOnlyList<DateOnly> dates, ScheduleSegment<TKey>[] ordered)
    {
        (Dates, _ordered, Counts) = (dates, ordered, new int[dates.Count]);
        foreach (ScheduleSegment<TKey> segment in ordered)
        {
            for (int day = segment.Day; day < segment.Day + segment.Days; day++)
            {
                Counts[day]++;
            }
        }
    }

    /// <summary>
    /// Gets the days shown, in their order.
    /// </summary>
    public IReadOnlyList<DateOnly> Dates { get; }

    /// <summary>
    /// Gets how many appointments cover each day.
    /// </summary>
    public int[] Counts { get; }

    /// <summary>
    /// Cuts the appointments at the weeks and puts them in their order.
    /// </summary>
    /// <param name="appointments">The appointments; one outside the days is left out.</param>
    /// <param name="dates">The days shown: whole weeks, one after another.</param>
    /// <returns>The appointments of the weeks.</returns>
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

        return new ScheduleMonthLayout<TKey>(dates, [.. ScheduleLayout<TKey>.InOrder(segments).OrderBy(static one => one.End > 0)]);
    }

    /// <summary>
    /// Returns the appointment of a key, or <see langword="null"/> when none of the days shown has it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The appointment.</returns>
    public Appointment<TKey>? Find(TKey key)
    {
        foreach (ScheduleSegment<TKey> segment in _ordered)
        {
            if (EqualityComparer<TKey>.Default.Equals(segment.Appointment.Key, key))
            {
                return segment.Appointment;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns what shows where a day has room for a number of lines: everything where it fits, else all but the last line, which says
    /// how many are left out. A band that has no line on some of its days shows in parts, on the days where it has one.
    /// </summary>
    /// <param name="lines">The lines a day has room for; 0, before the first layout, shows nothing.</param>
    /// <returns>What shows.</returns>
    public ScheduleMonthFit<TKey> Fit(int lines)
    {
        var starts = new List<ScheduleSegment<TKey>>[Dates.Count];
        var days = new List<ScheduleSegment<TKey>>[Dates.Count];
        for (int day = 0; day < days.Length; day++)
        {
            (starts[day], days[day]) = ([], []);
        }

        int[] hidden = new int[days.Length];
        var taken = new bool[days.Length, lines];
        foreach (ScheduleSegment<TKey> segment in _ordered)
        {
            int end = segment.Day + segment.Days;
            bool follows = false;
            int last = 0;
            for (int day = segment.Day; day < end; )
            {
                (int lane, int length) = LongestRun(taken, lines, day, end, last);
                if (length == 0)
                {
                    // After every line, so in the order of the bands and the lines.
                    days[day].Add(segment with { Lane = lines });
                    hidden[day] += lines > 0 ? 1 : 0;
                    day++;
                    continue;
                }

                starts[day]
                    .Add(
                        segment with
                        {
                            Day = day,
                            Days = length,
                            Lane = lane,
                            ContinuesBefore = segment.ContinuesBefore || day > segment.Day,
                            ContinuesAfter = segment.ContinuesAfter || day + length < end,
                            FollowsPart = follows,
                        }
                    );
                (follows, last) = (true, lane);
                for (int stop = day + length; day < stop; day++)
                {
                    taken[day, lane] = true;
                    days[day].Add(segment with { Lane = lane });
                }
            }
        }

        return new ScheduleMonthFit<TKey>([.. starts.Select(ByLane)], [.. days.Select(ByLane)], hidden);
    }

    private static ScheduleSegment<TKey>[] ByLane(List<ScheduleSegment<TKey>> segments) => [.. segments.OrderBy(static segment => segment.Lane)];

    // The line that is free for the most days from a day on: the one of the band's last part where it is as long as any, so that the
    // parts lie in one row, else the first. Its length is 0 where the day has none. A day with more appointments than lines keeps its
    // last line for their number.
    private (int Lane, int Length) LongestRun(bool[,] taken, int lines, int from, int end, int last)
    {
        (int lane, int length) = (0, 0);
        for (int i = -1; i < lines && from + length < end; i++)
        {
            int at = i < 0 ? last : i;
            int day = from;
            while (day < end && at < (Counts[day] > lines ? lines - 1 : lines) && !taken[day, at])
            {
                day++;
            }

            if (day - from > length)
            {
                (lane, length) = (at, day - from);
            }
        }

        return (lane, length);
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
}
