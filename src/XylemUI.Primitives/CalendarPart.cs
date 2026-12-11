namespace XylemUI.Primitives;

/// <summary>
/// A node of a calendar that a theme lays its look on (the internal overloads of <see cref="Primitive.Calendar(CalendarOptions?)"/>).
/// </summary>
internal enum CalendarPart : byte
{
    /// <summary>A day's cell, which takes the focus and the press.</summary>
    Day,

    /// <summary>A month's or a year's cell of the year and the decade view.</summary>
    Period,

    /// <summary>The head of a weekday's column.</summary>
    Weekday,

    /// <summary>The head of a week's row, or the head of their column.</summary>
    WeekNumber,

    /// <summary>The name of a month above its grid, when more than one month shows.</summary>
    MonthHeading,

    /// <summary>The grid of the year and the decade view.</summary>
    PeriodGrid,
}
