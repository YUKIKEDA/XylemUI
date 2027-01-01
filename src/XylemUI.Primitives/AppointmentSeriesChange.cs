using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A change of more than one occurrence of a repeating appointment that a schedule asks the app for
/// (<see cref="ScheduleOptions{TKey}.ChangeSeries"/>; design §13.1, "予定表の繰り返し", "アプリに渡す物").
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Occurrence">The occurrence the user changed or deleted, as the app gave it.</param>
/// <param name="Scope">Which occurrences the change applies to: <see cref="RecurrenceScope.Following"/> or
/// <see cref="RecurrenceScope.All"/>.</param>
/// <param name="Before">The first appointment and the rule of the series before the change.</param>
/// <param name="After">The first appointment and the rule after it: of the whole series, or of the new series that starts at the
/// occurrence for <see cref="RecurrenceScope.Following"/>; <see langword="null"/> when they are deleted.</param>
/// <param name="Earlier">For <see cref="RecurrenceScope.Following"/>, the series before the change with a rule that ends before the
/// occurrence, which takes the place of <paramref name="Before"/>; else <see langword="null"/>.</param>
public readonly record struct AppointmentSeriesChange<TKey>(
    Appointment<TKey> Occurrence,
    RecurrenceScope Scope,
    AppointmentDraft Before,
    AppointmentDraft? After,
    AppointmentDraft? Earlier
)
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentSeriesChange";
        }

        var text = RecordText.Begin("AppointmentSeriesChange");
        return RecordText.End(text, PrintMembers(text));
    }
}
