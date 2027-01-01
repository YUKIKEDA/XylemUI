namespace XylemUI.Primitives;

/// <summary>
/// Which occurrences a change of a repeating appointment applies to (design §13.1, "予定表の繰り返し", "どの回に効くかを選ぶ").
/// </summary>
public enum RecurrenceScope : byte
{
    /// <summary>
    /// The occurrence alone.
    /// </summary>
    This,

    /// <summary>
    /// The occurrence and those after it, which become a series of their own.
    /// </summary>
    Following,

    /// <summary>
    /// Every occurrence of the series.
    /// </summary>
    All,
}
