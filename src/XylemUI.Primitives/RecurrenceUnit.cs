namespace XylemUI.Primitives;

/// <summary>
/// The value of <c>FREQ</c> in an <c>RRULE</c> (RFC 5545, section 3.3.10).
/// </summary>
internal enum RecurrenceUnit : byte
{
    /// <summary>
    /// <c>DAILY</c>.
    /// </summary>
    Daily,

    /// <summary>
    /// <c>WEEKLY</c>.
    /// </summary>
    Weekly,

    /// <summary>
    /// <c>MONTHLY</c>.
    /// </summary>
    Monthly,

    /// <summary>
    /// <c>YEARLY</c>.
    /// </summary>
    Yearly,

    /// <summary>
    /// <c>HOURLY</c>.
    /// </summary>
    Hourly,

    /// <summary>
    /// <c>MINUTELY</c>.
    /// </summary>
    Minutely,

    /// <summary>
    /// <c>SECONDLY</c>.
    /// </summary>
    Secondly,
}
