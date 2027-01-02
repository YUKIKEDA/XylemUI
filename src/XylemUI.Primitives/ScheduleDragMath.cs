using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The part of an appointment that a drag holds (design §13.1, "予定表", "ドラッグ").
/// </summary>
internal enum ScheduleGrip : byte
{
    /// <summary>The middle, which moves the appointment.</summary>
    Whole,

    /// <summary>The start: the top edge in the grid of the hours, the left one of a bar.</summary>
    Start,

    /// <summary>The end: the bottom edge in the grid of the hours, the right one of a bar.</summary>
    End,
}

/// <summary>
/// A place that a drag can point at: a slot of the grid of the hours, or a day of a row of whole days, as a week of a month is.
/// </summary>
/// <param name="Date">The day.</param>
/// <param name="Minute">The minute of the day the slot starts at; -1 for a day of a row of whole days.</param>
internal readonly record struct ScheduleCell(DateOnly Date, int Minute)
{
    /// <summary>
    /// Gets a value indicating whether the cell is a day of a row of whole days.
    /// </summary>
    public bool IsDay => Minute < 0;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleCell";
        }

        var text = RecordText.Begin("ScheduleCell");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The times that a drag gives an appointment, for every view of a schedule (design §13.1, "予定表", "ドラッグ"): the appointment moves by
/// the distance between the cell the press was in and the one the pointer is in, so it keeps the minutes it had past a slot
/// (FullCalendar's <c>EventDragging.ts</c>, <c>computeEventMutation</c>).
/// </summary>
internal static class ScheduleDragMath
{
    private const int DayMinutes = 24 * 60;

    // How far from an edge a press resizes, at most and as a part of the box's length: the middle half always moves.
    private const float EdgeSize = 6;
    private const float EdgePart = 0.25f;

    /// <summary>
    /// Returns what a press on a box holds.
    /// </summary>
    /// <param name="at">Where the press is along the box, from its start edge.</param>
    /// <param name="length">The length of the box.</param>
    /// <param name="hasStart">Whether the box shows the appointment's start.</param>
    /// <param name="hasEnd">Whether the box shows the appointment's end.</param>
    /// <returns>The part held.</returns>
    public static ScheduleGrip GripAt(float at, float length, bool hasStart, bool hasEnd)
    {
        float edge = Math.Min(EdgeSize, length * EdgePart);
        return hasStart && at < edge ? ScheduleGrip.Start
            : hasEnd && at >= length - edge ? ScheduleGrip.End
            : ScheduleGrip.Whole;
    }

    /// <summary>
    /// Returns whether an appointment is shown as a bar over whole days: an all-day one, or one of 24 hours or more.
    /// </summary>
    /// <typeparam name="TKey">The type of the appointment's key.</typeparam>
    /// <param name="appointment">The appointment.</param>
    /// <returns>Whether it is a bar.</returns>
    public static bool IsBar<TKey>(Appointment<TKey> appointment)
        where TKey : notnull => appointment.AllDay || appointment.End - appointment.Start >= TimeSpan.FromDays(1);

    /// <summary>
    /// Returns the appointment that a drag from one cell to another makes.
    /// </summary>
    /// <typeparam name="TKey">The type of the appointment's key.</typeparam>
    /// <param name="before">The appointment before the drag.</param>
    /// <param name="grip">What the drag holds.</param>
    /// <param name="from">The cell of the press.</param>
    /// <param name="to">The cell under the pointer.</param>
    /// <param name="slotMinutes">The minutes of a slot, the shortest an appointment in the grid of the hours becomes.</param>
    /// <returns>The appointment, <paramref name="before"/> itself when its times stay or would leave the calendar.</returns>
    public static Appointment<TKey> Apply<TKey>(Appointment<TKey> before, ScheduleGrip grip, ScheduleCell from, ScheduleCell to, int slotMinutes)
        where TKey : notnull
    {
        long days = to.Date.DayNumber - from.Date.DayNumber;
        long start = before.Start.Ticks;
        long end = before.End.Ticks;
        bool allDay = before.AllDay;
        if (grip != ScheduleGrip.Whole)
        {
            bool bar = from.IsDay;
            long delta = (days * TimeSpan.TicksPerDay) + (bar ? 0 : (Math.Max(to.Minute, 0) - from.Minute) * TimeSpan.TicksPerMinute);
            long least = bar ? TimeSpan.TicksPerDay : slotMinutes * TimeSpan.TicksPerMinute;
            if (allDay)
            {
                (start, end) = (before.Start.Date.Ticks, Math.Max(before.End.Date.Ticks, before.Start.Date.Ticks + TimeSpan.TicksPerDay));
            }

            // One shorter than the least keeps its length when it is made shorter still.
            if (delta == 0)
            {
                return before;
            }

            (start, end) =
                grip == ScheduleGrip.Start
                    ? (Math.Min(start + delta, Math.Max(start, end - least)), end)
                    : (start, Math.Max(end + delta, Math.Min(end, start + least)));
        }
        else if (from.IsDay == to.IsDay)
        {
            long delta = (days * TimeSpan.TicksPerDay) + (from.IsDay ? 0 : (to.Minute - from.Minute) * TimeSpan.TicksPerMinute);
            (start, end) = (start + delta, end + delta);
        }
        else if (to.IsDay)
        {
            // Out of the grid of the hours: the whole day it is dropped on.
            allDay = true;
            start = to.Date.DayNumber * TimeSpan.TicksPerDay;
            end = start + TimeSpan.TicksPerDay;
        }
        else
        {
            // Into the grid of the hours: an all-day one takes an hour (FullCalendar's defaultTimedEventDuration), one of 24 hours or
            // more keeps its length.
            long length = allDay ? TimeSpan.TicksPerHour : end - start;
            allDay = false;
            start = (to.Date.DayNumber * TimeSpan.TicksPerDay) + (to.Minute * TimeSpan.TicksPerMinute);
            end = start + length;
        }

        if (start < 0 || end > DateTime.MaxValue.Ticks || (start == before.Start.Ticks && end == before.End.Ticks && allDay == before.AllDay))
        {
            return before;
        }

        return before with
        {
            Start = new DateTime(start, before.Start.Kind),
            End = new DateTime(end, before.End.Kind),
            AllDay = allDay,
        };
    }

    /// <summary>
    /// Returns the resources of an appointment that a drag takes from one row of a timeline to another (design §13.1,
    /// "予定表のタイムライン", "替わる人"): the one of the row it was held in gives way to the one of the row it is dropped on, in the
    /// same place, and the others stay.
    /// </summary>
    /// <param name="resources">The appointment's resources.</param>
    /// <param name="from">The key of the row the drag held it in; <see langword="null"/> for the row of those given to nobody.</param>
    /// <param name="to">The key of the row it is over; <see langword="null"/> for the row of those given to nobody.</param>
    /// <returns>The resources, <paramref name="resources"/> itself when they stay.</returns>
    public static IReadOnlyList<string> ResourcesAfter(IReadOnlyList<string> resources, string? from, string? to)
    {
        if (from == to || (to is not null && IndexOf(resources, to) >= 0))
        {
            return resources;
        }

        if (to is null)
        {
            var left = new List<string>(resources.Count);
            foreach (string one in resources)
            {
                if (one != from)
                {
                    left.Add(one);
                }
            }

            return left;
        }

        // One in the row of nobody's has no resource the row stands for: the keys it has, which no row stands for, stay, and the new
        // one comes after them.
        int at = from is null ? -1 : IndexOf(resources, from);
        if (at < 0)
        {
            return [.. resources, to];
        }

        var after = new List<string>(resources.Count);
        for (int i = 0; i < resources.Count; i++)
        {
            if (i == at)
            {
                after.Add(to);
            }
            else if (resources[i] != from)
            {
                after.Add(resources[i]);
            }
        }

        return after;
    }

    private static int IndexOf(IReadOnlyList<string> resources, string key)
    {
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources[i] == key)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Returns the times from one cell to another, both included, in whichever order they are.
    /// </summary>
    /// <param name="from">The cell the trace started in.</param>
    /// <param name="to">The cell it is in, of the same kind.</param>
    /// <param name="slotMinutes">The minutes of a slot.</param>
    /// <returns>The times, which end where the calendar does at the latest.</returns>
    public static ScheduleRange RangeOf(ScheduleCell from, ScheduleCell to, int slotMinutes)
    {
        bool forward = (from.Date, from.Minute).CompareTo((to.Date, to.Minute)) <= 0;
        (ScheduleCell first, ScheduleCell last) = forward ? (from, to) : (to, from);
        bool allDay = from.IsDay;
        long start = (first.Date.DayNumber * TimeSpan.TicksPerDay) + (allDay ? 0 : first.Minute * TimeSpan.TicksPerMinute);
        long end = (last.Date.DayNumber * TimeSpan.TicksPerDay) + ((allDay ? DayMinutes : last.Minute + slotMinutes) * TimeSpan.TicksPerMinute);
        return new ScheduleRange(new DateTime(start), new DateTime(Math.Min(end, DateTime.MaxValue.Ticks)), allDay);
    }

    /// <summary>
    /// Returns the cell of a slot from a place in the grid of the hours.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <param name="part">The place down the day, from 0 at midnight to 1 at the next.</param>
    /// <param name="slotMinutes">The minutes of a slot.</param>
    /// <returns>The cell; a place outside the day is in its first or its last slot.</returns>
    public static ScheduleCell SlotAt(DateOnly date, float part, int slotMinutes)
    {
        int slots = DayMinutes / slotMinutes;
        return new ScheduleCell(date, Math.Clamp((int)(part * slots), 0, slots - 1) * slotMinutes);
    }
}
