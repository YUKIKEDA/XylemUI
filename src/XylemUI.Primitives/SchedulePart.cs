namespace XylemUI.Primitives;

/// <summary>
/// A node of a schedule that a theme lays its look on (the internal overload of <c>Primitive.Schedule</c>).
/// </summary>
internal enum SchedulePart : byte
{
    /// <summary>The row of the days' heads.</summary>
    Header,

    /// <summary>The head of a day's column.</summary>
    DayHeader,

    /// <summary>The row of the all-day appointments, with its label.</summary>
    AllDayRow,

    /// <summary>The label of the all-day row.</summary>
    AllDayLabel,

    /// <summary>The box that scrolls the hours.</summary>
    Body,

    /// <summary>The box of the days' columns, under the appointments: a look draws the lines of the hours there.</summary>
    Days,

    /// <summary>A day's column.</summary>
    Day,

    /// <summary>The slot, or the day of a month, the keys are on, which takes the focus and lies over the columns.</summary>
    Slot,

    /// <summary>The line of the time it is now, of no height at its time.</summary>
    Now,

    /// <summary>An appointment's box, which takes the focus and the press.</summary>
    Appointment,

    /// <summary>The head of a weekday of a month, or of the numbers of its weeks.</summary>
    Weekday,

    /// <summary>The number of a week of a month.</summary>
    WeekNumber,

    /// <summary>The box of a month's days, seven by six, under the appointments: a look draws the lines between the days there.</summary>
    Month,

    /// <summary>The date over the appointments of a day in the popup that shows all of them.</summary>
    PopupTitle,

    /// <summary>The times next to the target of a drag whose look has no room for them.</summary>
    TargetTimes,

    /// <summary>The handle at an end of an appointment that a touch selected.</summary>
    Handle,

    /// <summary>The times that a drag or the keys chose, in a day or over the days of the all-day row.</summary>
    Range,
}
