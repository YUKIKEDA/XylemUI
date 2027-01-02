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

    /// <summary>The first row of a timeline, with the heads of the days and the hours, over the rows as they scroll.</summary>
    TimelineHeader,

    /// <summary>The place of the head of a column beside the time, in a timeline's first row.</summary>
    TimelineColumnHeader,

    /// <summary>The band at the end of such a head that a press drags the column's width from.</summary>
    TimelineColumnGrip,

    /// <summary>The head of a day over a timeline, as wide as the day.</summary>
    TimelineDayHeader,

    /// <summary>The label of an hour over a timeline, as wide as the hour.</summary>
    TimelineHour,

    /// <summary>A row of a timeline, with the resource's names and its appointments.</summary>
    TimelineRow,

    /// <summary>A resource's name or another text beside the time, which stays as the time scrolls: it has a ground of its own.</summary>
    TimelineCell,

    /// <summary>The heading of a group of a timeline, a row that takes the focus.</summary>
    TimelineGroup,

    /// <summary>The place of a group's name, over all the columns beside the time.</summary>
    TimelineGroupName,

    /// <summary>A time that a folded group has an appointment in.</summary>
    TimelineBusy,

    /// <summary>The line of the time it is now in a timeline, of no width at its time.</summary>
    TimelineNow,

    /// <summary>The times that a drag or the keys chose, in a day or over the days of the all-day row.</summary>
    Range,

    /// <summary>The head of a resource's column in a view side by side.</summary>
    ResourceHeader,

    /// <summary>The second line of the head: the texts of the resource's columns.</summary>
    ResourceDetail,

    /// <summary>The head of a group of resources in a view side by side, which folds it.</summary>
    ResourceGroup,

    /// <summary>The bar of the times, or of the whole days, that a folded group has an appointment in, in its columns.</summary>
    ResourceBusy,
}
