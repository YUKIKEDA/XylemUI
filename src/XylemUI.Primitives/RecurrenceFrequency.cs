namespace XylemUI.Primitives;

/// <summary>
/// The unit a <see cref="RecurrenceRule"/> repeats in (design §13.1, "予定表の繰り返し").
/// </summary>
public enum RecurrenceFrequency : byte
{
    /// <summary>
    /// Every day, or every so many days.
    /// </summary>
    Daily,

    /// <summary>
    /// Every week, on one day of the week or more.
    /// </summary>
    Weekly,

    /// <summary>
    /// Every month, on a date or on a weekday of a week of the month.
    /// </summary>
    Monthly,

    /// <summary>
    /// Every year, on a date or on a weekday of a week of a month.
    /// </summary>
    Yearly,

    /// <summary>
    /// More often than once a day, such as every hour or at 9:00 and 15:00 every day. Only <see cref="RecurrenceRule.Parse"/> and
    /// <see cref="RecurrenceRule.TryParse"/> make a complete rule of it, which can be written back and has no dates.
    /// </summary>
    Other,
}
