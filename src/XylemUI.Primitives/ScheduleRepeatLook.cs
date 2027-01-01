namespace XylemUI.Primitives;

/// <summary>
/// A theme's recurrence field in the standard editor of a schedule. It is a virtual method and not a delegate, so that NativeAOT
/// leaves the field out of an app where no appointment repeats (<see cref="ScheduleRepeats"/>).
/// </summary>
internal abstract class ScheduleRepeatLook
{
    /// <summary>
    /// Makes the field.
    /// </summary>
    /// <param name="value">The rule, written both ways.</param>
    /// <param name="start">The first day of the appointment, written both ways.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The field.</returns>
    public abstract Element Field(Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions options);
}
