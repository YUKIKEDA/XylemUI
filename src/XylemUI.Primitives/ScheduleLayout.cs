namespace XylemUI.Primitives;

/// <summary>
/// The places of the appointments of a schedule in the days it shows (design §13.1, "予定表", "日と週の格子"): the ones of whole days and of
/// 24 hours or more in rows of their own, and the others in the grid of the hours, the ones that overlap side by side in equal widths.
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
internal sealed class ScheduleLayout<TKey>
    where TKey : notnull
{
    private const int DayMinutes = 24 * 60;

    private ScheduleLayout(IReadOnlyList<DateOnly> dates, ScheduleSegment<TKey>[] allDay, int allDayRows, ScheduleSegment<TKey>[][] timed) =>
        (Dates, AllDay, AllDayRows, Timed) = (dates, allDay, allDayRows, timed);

    /// <summary>
    /// Gets the days shown, in their order.
    /// </summary>
    public IReadOnlyList<DateOnly> Dates { get; }

    /// <summary>
    /// Gets the boxes of the all-day row, by their first day.
    /// </summary>
    public ScheduleSegment<TKey>[] AllDay { get; }

    /// <summary>
    /// Gets how many rows the boxes of the all-day row take.
    /// </summary>
    public int AllDayRows { get; }

    /// <summary>
    /// Gets each day's boxes in the grid of the hours, by their start.
    /// </summary>
    public ScheduleSegment<TKey>[][] Timed { get; }

    /// <summary>
    /// Places the appointments.
    /// </summary>
    /// <param name="appointments">The appointments; one outside the days is left out.</param>
    /// <param name="dates">The days shown, in their order, at least one.</param>
    /// <param name="leastMinutes">The least minutes a box covers, so that a short appointment can be read and pressed.</param>
    /// <returns>The places.</returns>
    /// <exception cref="ArgumentException">Two appointments have one key, or one ends before it starts.</exception>
    public static ScheduleLayout<TKey> Create(IReadOnlyList<Appointment<TKey>> appointments, IReadOnlyList<DateOnly> dates, int leastMinutes)
    {
        var keys = new HashSet<TKey>(appointments.Count);
        foreach (Appointment<TKey> appointment in appointments)
        {
            Check(appointment, keys);
        }

        return Place(appointments, dates, leastMinutes, splitsBars: false);
    }

    /// <summary>
    /// Places appointments that <see cref="Check"/> has seen.
    /// </summary>
    /// <param name="appointments">The appointments; one outside the days is left out.</param>
    /// <param name="dates">The days shown, in their order, at least one.</param>
    /// <param name="leastMinutes">The least minutes a box covers.</param>
    /// <param name="splitsBars">Whether an appointment of whole days has a box in each of them, as where the days are not side by
    /// side.</param>
    /// <returns>The places.</returns>
    internal static ScheduleLayout<TKey> Place(
        IReadOnlyList<Appointment<TKey>> appointments,
        IReadOnlyList<DateOnly> dates,
        int leastMinutes,
        bool splitsBars
    )
    {
        var allDay = new List<ScheduleSegment<TKey>>();
        var timed = new List<ScheduleSegment<TKey>>[dates.Count];
        for (int day = 0; day < timed.Length; day++)
        {
            timed[day] = [];
        }

        foreach (Appointment<TKey> appointment in appointments)
        {
            if (ScheduleDragMath.IsBar(appointment))
            {
                if (TryPlaceDays(appointment, dates, out ScheduleSegment<TKey> bar))
                {
                    AddBar(allDay, bar, splitsBars);
                }

                continue;
            }

            for (int day = 0; day < timed.Length; day++)
            {
                if (TryPlaceHours(appointment, dates[day], day, leastMinutes, out ScheduleSegment<TKey> part))
                {
                    timed[day].Add(part);
                }
            }
        }

        var columns = new ScheduleSegment<TKey>[timed.Length][];
        for (int day = 0; day < timed.Length; day++)
        {
            columns[day] = InOrder(timed[day]);
            ShareColumns(columns[day]);
        }

        ScheduleSegment<TKey>[] rows = InOrder(allDay);
        return new ScheduleLayout<TKey>(dates, rows, StackRows(rows), columns);
    }

    /// <summary>
    /// Returns the places of a folded group, which has no boxes: its appointments take no line of their own.
    /// </summary>
    /// <param name="dates">The days shown.</param>
    /// <param name="allDay">The parts of whole days, by their first day.</param>
    /// <param name="timed">Each day's parts of the hours, by their start.</param>
    /// <returns>The places.</returns>
    internal static ScheduleLayout<TKey> Folded(IReadOnlyList<DateOnly> dates, ScheduleSegment<TKey>[] allDay, ScheduleSegment<TKey>[][] timed) =>
        new(dates, allDay, 0, timed);

    /// <summary>
    /// Returns the first and the last day an appointment covers; one that ends at midnight does not cover the day that starts then.
    /// </summary>
    /// <param name="appointment">The appointment.</param>
    /// <returns>The days.</returns>
    internal static (DateOnly First, DateOnly Last) DaysOf(Appointment<TKey> appointment)
    {
        var first = DateOnly.FromDateTime(appointment.Start);
        var last = DateOnly.FromDateTime(appointment.End);
        return (first, last > first && (appointment.AllDay || appointment.End.TimeOfDay == TimeSpan.Zero) ? last.AddDays(-1) : last);
    }

    /// <summary>
    /// Throws when an appointment has the key of one before it, or ends before it starts.
    /// </summary>
    /// <param name="appointment">The appointment.</param>
    /// <param name="keys">The keys of those before it, which takes its key.</param>
    /// <exception cref="ArgumentException">It does.</exception>
    internal static void Check(Appointment<TKey> appointment, HashSet<TKey> keys)
    {
        if (!keys.Add(appointment.Key))
        {
            throw new ArgumentException($"Two appointments of a schedule have the key {appointment.Key}.");
        }

        bool ends = appointment.AllDay ? appointment.End.Date >= appointment.Start.Date : appointment.End >= appointment.Start;
        if (!ends)
        {
            throw new ArgumentException($"The appointment of the key {appointment.Key} ends before it starts.");
        }
    }

    /// <summary>
    /// Returns the box of an appointment of whole days, from the first day shown that it covers to the last, in the first line.
    /// </summary>
    /// <param name="appointment">The appointment.</param>
    /// <param name="dates">The days shown.</param>
    /// <param name="segment">The box.</param>
    /// <returns>Whether it covers a day shown.</returns>
    public static bool TryPlaceDays(Appointment<TKey> appointment, IReadOnlyList<DateOnly> dates, out ScheduleSegment<TKey> segment)
    {
        (DateOnly from, DateOnly last) = DaysOf(appointment);
        int first = -1;
        int end = -1;
        for (int day = 0; day < dates.Count; day++)
        {
            if (dates[day] >= from && dates[day] <= last)
            {
                first = first < 0 ? day : first;
                end = day;
            }
        }

        if (first < 0)
        {
            segment = default;
            return false;
        }

        segment = new ScheduleSegment<TKey>(appointment, first, end - first + 1, 0, 0, 0, 1, from < dates[first], last > dates[end]);
        return true;
    }

    /// <summary>
    /// Returns the box of the part of an appointment in one day, in a column of its own.
    /// </summary>
    /// <param name="appointment">The appointment.</param>
    /// <param name="date">The day.</param>
    /// <param name="day">The day's index among the days shown.</param>
    /// <param name="least">The least minutes a box covers.</param>
    /// <param name="segment">The box.</param>
    /// <returns>Whether the appointment has a part in the day.</returns>
    public static bool TryPlaceHours(Appointment<TKey> appointment, DateOnly date, int day, int least, out ScheduleSegment<TKey> segment)
    {
        // Counted from the day's midnight and not to the next one, which the last day of DateTime does not have.
        DateTime midnight = date.ToDateTime(TimeOnly.MinValue);
        double start = (appointment.Start - midnight).TotalMinutes;
        double end = (appointment.End - midnight).TotalMinutes;
        bool isPoint = start == end;
        if (start >= DayMinutes || (isPoint ? start < 0 : end <= 0))
        {
            segment = default;
            return false;
        }

        float from = (float)Math.Max(start, 0);
        float to = (float)Math.Min(Math.Max(end, from + least), DayMinutes);
        from = Math.Max(0, Math.Min(from, to - least));
        segment = new ScheduleSegment<TKey>(appointment, day, 1, from, to, 0, 1, start < 0, end > DayMinutes);
        return true;
    }

    /// <summary>
    /// Returns the boxes in the order they take their places: the earlier start first, then the longer, then the app's order.
    /// </summary>
    /// <param name="segments">The boxes.</param>
    /// <returns>The boxes in order.</returns>
    internal static ScheduleSegment<TKey>[] InOrder(List<ScheduleSegment<TKey>> segments)
    {
        ScheduleSegment<TKey>[] ordered = [.. segments];
        Order(ordered, static (x, y) => InOrder(x, y));
        return ordered;
    }

    /// <summary>
    /// Puts boxes that have no line yet in an order, in their own place; those that are equal in it stay in the order they have.
    /// </summary>
    /// <param name="segments">The boxes.</param>
    /// <param name="order">The order.</param>
    internal static void Order(Span<ScheduleSegment<TKey>> segments, Comparison<ScheduleSegment<TKey>> order)
    {
        // The line keeps the order they have until they get one, as the sort is not stable.
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = segments[i] with { Lane = i };
        }

        segments.Sort(order);
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = segments[i] with { Lane = 0 };
        }
    }

    /// <summary>
    /// Compares two boxes by the order they take their places, and two that are equal in it by their line.
    /// </summary>
    /// <param name="x">A box.</param>
    /// <param name="y">Another box.</param>
    /// <returns>Less than 0 where <paramref name="x"/> is first.</returns>
    internal static int InOrder(in ScheduleSegment<TKey> x, in ScheduleSegment<TKey> y)
    {
        int order = x.Day.CompareTo(y.Day);
        order = order != 0 ? order : x.Start.CompareTo(y.Start);
        order = order != 0 ? order : y.Days.CompareTo(x.Days);
        order = order != 0 ? order : y.End.CompareTo(x.End);
        return order != 0 ? order : x.Lane.CompareTo(y.Lane);
    }

    /// <summary>
    /// Returns the part of a bar in one of its days, where the days are not side by side.
    /// </summary>
    /// <param name="bar">The bar.</param>
    /// <param name="day">The index of the day.</param>
    /// <returns>The part.</returns>
    internal static ScheduleSegment<TKey> PartIn(in ScheduleSegment<TKey> bar, int day) =>
        bar with
        {
            Day = day,
            Days = 1,
            ContinuesBefore = bar.ContinuesBefore || day > bar.Day,
            ContinuesAfter = bar.ContinuesAfter || day < bar.Day + bar.Days - 1,
        };

    // Adds the box of an appointment of whole days, or one for each day it covers.
    private static void AddBar(List<ScheduleSegment<TKey>> allDay, in ScheduleSegment<TKey> bar, bool splits)
    {
        if (!splits)
        {
            allDay.Add(bar);
            return;
        }

        for (int i = 0; i < bar.Days; i++)
        {
            allDay.Add(PartIn(bar, bar.Day + i));
        }
    }

    // Puts each box in the first column that is free at its start, and gives the boxes that overlap in a chain the columns the
    // chain needs: the most that overlap at one time.
    private static void ShareColumns(ScheduleSegment<TKey>[] segments)
    {
        var ends = new List<float>();
        int first = 0;
        float chainEnd = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            ScheduleSegment<TKey> segment = segments[i];
            if (segment.Start >= chainEnd)
            {
                Share(segments, first, i, ends.Count);
                ends.Clear();
                first = i;
            }

            int lane = ends.FindIndex(end => end <= segment.Start);
            if (lane < 0)
            {
                lane = ends.Count;
                ends.Add(segment.End);
            }

            ends[lane] = segment.End;
            segments[i] = segment with { Lane = lane };
            chainEnd = Math.Max(chainEnd, segment.End);
        }

        Share(segments, first, segments.Length, ends.Count);
    }

    private static void Share(ScheduleSegment<TKey>[] segments, int first, int end, int lanes)
    {
        for (int i = first; i < end; i++)
        {
            segments[i] = segments[i] with { Lanes = lanes };
        }
    }

    // Puts each box of the all-day row in the first row that is free from its first day on; returns how many rows there are.
    private static int StackRows(ScheduleSegment<TKey>[] segments)
    {
        var ends = new List<int>();
        for (int i = 0; i < segments.Length; i++)
        {
            ScheduleSegment<TKey> segment = segments[i];
            int row = ends.FindIndex(end => end <= segment.Day);
            if (row < 0)
            {
                row = ends.Count;
                ends.Add(0);
            }

            ends[row] = segment.Day + segment.Days;
            segments[i] = segment with { Lane = row };
        }

        return ends.Count;
    }
}
