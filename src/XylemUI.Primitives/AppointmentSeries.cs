using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The series an occurrence of a repeating appointment is of, which the app gives a schedule
/// (<see cref="ScheduleOptions{TKey}.Series"/>; design §13.1, "予定表の繰り返し").
/// </summary>
/// <param name="First">The first appointment of the series with its rule (<see cref="AppointmentDraft.Recurrence"/>): what the rule
/// repeats, not the values of an occurrence that was changed alone. Without a rule, the appointment is taken as one that does not
/// repeat.</param>
/// <param name="Occurrence">The date the rule gives the occurrence, which stays the same when the occurrence is moved alone.</param>
public sealed record AppointmentSeries(AppointmentDraft First, DateOnly Occurrence)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentSeries";
        }

        var text = RecordText.Begin("AppointmentSeries");
        return RecordText.End(text, PrintMembers(text));
    }
}
