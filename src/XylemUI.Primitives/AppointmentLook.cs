using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes the content of an appointment sees of it (design §13.1, "予定表"). The schedule places the content in a
/// box that takes the focus, the press, and the pseudo-state <c>Selected</c>, and the content fills that box. An
/// appointment over midnight is shown once a day.
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Appointment">The appointment, written again when the app gives another of the same key.</param>
/// <param name="IsSelected">Whether the appointment is selected.</param>
/// <param name="InAllDayRow">Whether the box is in the row of the all-day appointments, not in the grid of the hours.</param>
/// <param name="ContinuesBefore">Whether the appointment starts before what the box shows of it.</param>
/// <param name="ContinuesAfter">Whether the appointment ends after what the box shows of it.</param>
public readonly record struct AppointmentLook<TKey>(
    IReadOnlySignal<Appointment<TKey>> Appointment,
    IReadOnlySignal<bool> IsSelected,
    bool InAllDayRow,
    IReadOnlySignal<bool> ContinuesBefore,
    IReadOnlySignal<bool> ContinuesAfter
)
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentLook";
        }

        var text = RecordText.Begin("AppointmentLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
