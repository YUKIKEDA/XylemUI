using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a schedule asks an editor for (design §13.1, "予定表", "入力の画面"): a new appointment, or a change of one.
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Existing">The appointment to change; <see langword="null"/> for a new one.</param>
/// <param name="Draft">What the editor starts from: the times traced for a new appointment, else what the appointment has.</param>
public readonly record struct AppointmentRequest<TKey>(Appointment<TKey>? Existing, AppointmentDraft Draft)
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentRequest";
        }

        var text = RecordText.Begin("AppointmentRequest");
        return RecordText.End(text, PrintMembers(text));
    }
}
