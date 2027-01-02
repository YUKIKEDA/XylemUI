namespace XylemUI.Primitives;

/// <summary>
/// The time from left to right in a schedule's timeline (design §13.1, "予定表のタイムライン", "表示と時間の幅"): the days shown one
/// after the other, in minutes from the start of the first. A day that is not shown has no width, so that an appointment over a
/// weekend left out is one band.
/// </summary>
internal sealed class ScheduleTimelineAxis
{
    private const int DayMinutes = 24 * 60;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduleTimelineAxis"/> class.
    /// </summary>
    /// <param name="dates">The days shown, in their order, at least one.</param>
    /// <param name="wholeDays">Whether every appointment is drawn over the whole days it covers, as in a month.</param>
    /// <param name="leastMinutes">The least minutes a box covers where it is not drawn over whole days, so that a short appointment
    /// can be read and pressed.</param>
    public ScheduleTimelineAxis(IReadOnlyList<DateOnly> dates, bool wholeDays, int leastMinutes) =>
        (Dates, WholeDays, LeastMinutes) = (dates, wholeDays, leastMinutes);

    /// <summary>
    /// Gets the days shown, in their order.
    /// </summary>
    public IReadOnlyList<DateOnly> Dates { get; }

    /// <summary>
    /// Gets a value indicating whether every appointment is drawn over the whole days it covers.
    /// </summary>
    public bool WholeDays { get; }

    /// <summary>
    /// Gets the least minutes a box covers where it is not drawn over whole days.
    /// </summary>
    public int LeastMinutes { get; }

    /// <summary>
    /// Gets the minutes of all the days shown.
    /// </summary>
    public float Length => Dates.Count * DayMinutes;

    /// <summary>
    /// Returns the width of a day: all the days fill the view, unless a day would be narrower than the least.
    /// </summary>
    /// <param name="view">The width the days have on the screen, beside the columns that stay.</param>
    /// <param name="least">The least width of a day.</param>
    /// <returns>The width.</returns>
    public float DayWidth(float view, float least) => Math.Max(least, view / Dates.Count);

    /// <summary>
    /// Returns where an appointment is on the axis.
    /// </summary>
    /// <typeparam name="TKey">The type of the appointments' keys.</typeparam>
    /// <param name="appointment">The appointment, which does not end before it starts.</param>
    /// <param name="span">The place, in minutes from the start of the first day shown.</param>
    /// <returns><see langword="false"/> when no day shown has a part of it.</returns>
    public bool TryPlace<TKey>(Appointment<TKey> appointment, out ScheduleTimelineSpan span)
        where TKey : notnull
    {
        span = default;
        if (appointment.AllDay || WholeDays)
        {
            (DateOnly from, DateOnly last) = ScheduleLayout<TKey>.DaysOf(appointment);
            int first = IndexFrom(from);
            int end = last == DateOnly.MaxValue ? Dates.Count : IndexFrom(last.AddDays(1));
            if (first >= end)
            {
                return false;
            }

            span = new ScheduleTimelineSpan(first * DayMinutes, end * DayMinutes, from < Dates[first], last > Dates[end - 1]);
            return true;
        }

        (float start, bool startShown) = At(appointment.Start);
        (float stop, bool stopShown) = At(appointment.End);
        bool isPoint = appointment.Start == appointment.End;
        if (isPoint ? !startShown : stop <= start)
        {
            return false;
        }

        // The end is on a day shown when it is the midnight after one, which starts a day that may not be shown.
        bool endsShown = stopShown || (appointment.End.TimeOfDay == TimeSpan.Zero && IsShown(DateOnly.FromDateTime(appointment.End).AddDays(-1)));
        float to = Math.Min(Math.Max(stop, start + LeastMinutes), Length);
        start = Math.Max(0, Math.Min(start, to - LeastMinutes));
        span = new ScheduleTimelineSpan(start, to, !startShown, !endsShown);
        return true;
    }

    // Where a time is, and whether its day is shown; a time of a day not shown is at the start of the next day that is.
    private (float Minute, bool IsShown) At(DateTime time)
    {
        var date = DateOnly.FromDateTime(time);
        int day = IndexFrom(date);
        bool shown = day < Dates.Count && Dates[day] == date;
        return ((day * DayMinutes) + (shown ? (float)time.TimeOfDay.TotalMinutes : 0), shown);
    }

    private bool IsShown(DateOnly date)
    {
        int day = IndexFrom(date);
        return day < Dates.Count && Dates[day] == date;
    }

    // The index of the first day shown that is not before a date; the number of days when there is none.
    private int IndexFrom(DateOnly date)
    {
        int day = 0;
        while (day < Dates.Count && Dates[day] < date)
        {
            day++;
        }

        return day;
    }
}
