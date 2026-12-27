namespace XylemUI.Primitives;

/// <summary>
/// Which of a month's days of one weekday a <see cref="RecurrenceRule"/> falls on, such as the second Monday (design §13.1,
/// "予定表の繰り返し").
/// </summary>
public enum RecurrenceWeek : byte
{
    /// <summary>
    /// The first one of the month.
    /// </summary>
    First,

    /// <summary>
    /// The second one of the month.
    /// </summary>
    Second,

    /// <summary>
    /// The third one of the month.
    /// </summary>
    Third,

    /// <summary>
    /// The fourth one of the month.
    /// </summary>
    Fourth,

    /// <summary>
    /// The last one of the month, which is the fourth or the fifth.
    /// </summary>
    Last,
}
