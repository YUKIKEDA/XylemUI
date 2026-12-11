namespace XylemUI.Primitives;

/// <summary>
/// What is wrong with the date a date field read (design §13.1, "The date and time group", "誤り", PR #1003's question 27): the
/// kind of a <see cref="DateInputProblem"/>.
/// </summary>
public enum DateInputError : byte
{
    /// <summary>
    /// The text is not a date in the locale's short form; the text stays as typed.
    /// </summary>
    Unreadable,

    /// <summary>
    /// The date read is before the least date or after the greatest one; it is not moved into the range.
    /// </summary>
    OutOfRange,

    /// <summary>
    /// The date read is a day the options disable, or a range read holds one.
    /// </summary>
    DisabledDay,

    /// <summary>
    /// The field is empty and a date is required.
    /// </summary>
    Empty,

    /// <summary>
    /// The end of a range read is before its start (PR #1003's question 12); the two are not swapped.
    /// </summary>
    EndBeforeStart,
}
