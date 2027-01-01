namespace XylemUI.Primitives;

/// <summary>
/// Whether a schedule's app takes appointments that repeat, and so the field of the recurrence in the standard editor (design §13.1,
/// "予定表の繰り返し"). NativeAOT leaves the field out of an app that never sets <see cref="ScheduleOptions{TKey}.ChangeSeries"/>, the
/// only place that makes the class derived from this one.
/// </summary>
internal abstract class ScheduleRepeats
{
    /// <summary>
    /// Makes the field.
    /// </summary>
    /// <param name="look">The theme's.</param>
    /// <param name="value">The rule, written both ways.</param>
    /// <param name="start">The first day of the appointment, written both ways.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The field.</returns>
    public abstract Element Field(ScheduleRepeatLook look, Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions options);
}
