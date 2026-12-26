using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A change of an appointment that a schedule asks the app for (design §13.1, "予定表", "ドラッグ"): the same appointment before and after
/// it.
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Before">The appointment as the app gave it.</param>
/// <param name="After">The appointment with its new times, of the same key.</param>
public readonly record struct AppointmentChange<TKey>(Appointment<TKey> Before, Appointment<TKey> After)
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentChange";
        }

        var text = RecordText.Begin("AppointmentChange");
        return RecordText.End(text, PrintMembers(text));
    }
}
