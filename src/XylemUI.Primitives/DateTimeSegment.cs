namespace XylemUI.Primitives;

/// <summary>
/// What a segment of a segmented date and time field holds (design §13.1, "The date and time group", "区切られた欄"): a field of the
/// locale's pattern, which the look of the segment receives.
/// </summary>
public enum DateTimeSegment : byte
{
    /// <summary>
    /// The year.
    /// </summary>
    Year,

    /// <summary>
    /// The month, as a number.
    /// </summary>
    Month,

    /// <summary>
    /// The day of the month.
    /// </summary>
    Day,

    /// <summary>
    /// The am or pm of a time of 12 hours.
    /// </summary>
    DayPeriod,

    /// <summary>
    /// The hour, of 12 or of 24.
    /// </summary>
    Hour,

    /// <summary>
    /// The minutes.
    /// </summary>
    Minute,

    /// <summary>
    /// The seconds.
    /// </summary>
    Second,
}
