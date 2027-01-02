namespace XylemUI.Primitives;

/// <summary>
/// The recurrence field of the standard editor, for a schedule whose app takes appointments that repeat.
/// </summary>
internal sealed class ScheduleSeriesRepeats : ScheduleRepeats
{
    private ScheduleSeriesRepeats() { }

    /// <summary>
    /// Gets the one there is: it holds nothing, and options with the same values are equal.
    /// </summary>
    public static ScheduleSeriesRepeats Instance { get; } = new();

    /// <inheritdoc/>
    public override Element Field(ScheduleRepeatLook look, Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions options) =>
        look.Field(value, start, options);
}
