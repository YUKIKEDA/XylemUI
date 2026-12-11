namespace XylemUI.Primitives;

/// <summary>
/// A button of a calendar's head (design §13.1, "The date and time group", "Calendar"), which
/// <see cref="CalendarOptions.Button"/> gives its look.
/// </summary>
public enum CalendarButton : byte
{
    /// <summary>
    /// Shows the month, the year, or the decade before.
    /// </summary>
    Previous,

    /// <summary>
    /// Shows the month, the year, or the decade after.
    /// </summary>
    Next,

    /// <summary>
    /// Shows the period and goes up to the view above.
    /// </summary>
    Title,
}
