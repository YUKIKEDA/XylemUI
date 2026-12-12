namespace XylemUI.Primitives;

/// <summary>
/// The text of an error a date or time field finds (design §13.1, "The date and time group", "誤り"), which it reports to the form
/// field around it.
/// </summary>
internal static class DateInputText
{
    /// <summary>
    /// Writes the text of an error in the window's strings. A date out of the range and the range's two ends are written with a
    /// year of four digits, so that a year typed short (26 for 2026) shows as read (design §13.1, PR #1003's question 23).
    /// </summary>
    /// <param name="problem">The error.</param>
    /// <param name="strings">The strings of the window's locale.</param>
    /// <param name="fourDigits">The locale's short date that writes a year with four digits.</param>
    /// <param name="min">The first date the field takes.</param>
    /// <param name="max">The last date the field takes.</param>
    /// <returns>The text.</returns>
    internal static string Of(DateInputProblem problem, PrimitiveStrings strings, DateFormatter fourDigits, DateOnly min, DateOnly max) =>
        problem.Kind switch
        {
            DateInputError.Unreadable => strings.InvalidDateFormatLabel,
            DateInputError.EndBeforeStart => strings.InvalidDateRangeLabel,
            DateInputError.Empty => strings.FieldRequiredError,
            DateInputError.DisabledDay => strings.DateDisabledError,
            _ => strings.DateOutOfRangeError(
                fourDigits.Of(problem.Date ?? min).ToString(),
                fourDigits.Of(min).ToString(),
                fourDigits.Of(max).ToString()
            ),
        };
}
