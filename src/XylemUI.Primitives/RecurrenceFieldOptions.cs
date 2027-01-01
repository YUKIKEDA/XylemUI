using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The settings of a recurrence field
/// (<see cref="Primitive.RecurrenceField(Signal{RecurrenceRule?}, Signal{DateOnly}, RecurrenceFieldOptions?)"/>; design §13.1,
/// "予定表の繰り返し", "決まりを入れる欄").
/// </summary>
public sealed record RecurrenceFieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "RecurrenceFieldOptions";
        }

        var text = RecordText.Begin("RecurrenceFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the day the weeks start with: the order of the weekdays, and the <see cref="RecurrenceRule.WeekStart"/> of a rule whose
    /// kind the user chooses; <see langword="null"/>, the default, for the locale's.
    /// </summary>
    public DayOfWeek? FirstDayOfWeek { get; init; }

    /// <summary>
    /// Gets the signal the field writes what is wrong to, <see langword="null"/> while nothing is. While something is, the rule stays
    /// the last correct one, so an app that saves the rule asks this first.
    /// </summary>
    public Signal<RecurrenceProblem?>? Problem { get; init; }

    /// <summary>
    /// Gets the parts the field is made of, for an app with a look of its own; <see langword="null"/>, the default, for the parts of
    /// the function that makes the field: the primitives' own, or the theme's.
    /// </summary>
    public RecurrenceFieldParts? Parts { get; init; }
}
