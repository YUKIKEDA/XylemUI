namespace XylemUI.Primitives;

/// <summary>
/// What a calendar shows (design §13.1, "The date and time group", "Calendar"): its title button goes up from the month view to the
/// year view and on to the decade view, and a cell of a view goes down to the view below.
/// </summary>
public enum CalendarView : byte
{
    /// <summary>
    /// The days of a month, six weeks under the names of the weekdays.
    /// </summary>
    Month,

    /// <summary>
    /// The twelve months of a year, four in each of three rows.
    /// </summary>
    Year,

    /// <summary>
    /// The ten years of a decade and the year on each side of it, four in each of three rows.
    /// </summary>
    Decade,
}
