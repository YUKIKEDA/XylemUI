namespace XylemUI.Primitives;

/// <summary>
/// What is wrong in the parts of a recurrence field (design §13.1, "予定表の繰り返し", "誤り"). While something is, the field's rule stays
/// the last correct one.
/// </summary>
public enum RecurrenceProblem : byte
{
    /// <summary>
    /// A number or the end's date is empty.
    /// </summary>
    Empty,

    /// <summary>
    /// A number is not a whole number from 1, or the end's text is not a date the field takes.
    /// </summary>
    OutOfRange,

    /// <summary>
    /// No weekday is chosen.
    /// </summary>
    NoDays,

    /// <summary>
    /// No date fits the rule, such as February 30.
    /// </summary>
    NoDate,

    /// <summary>
    /// The end is before the rule's first date.
    /// </summary>
    EndBeforeStart,
}
