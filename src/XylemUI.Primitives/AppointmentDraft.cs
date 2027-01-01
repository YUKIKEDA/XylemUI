using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What an editor of a schedule starts from: an appointment without the key, which the app gives (design §13.1, "予定表").
/// </summary>
/// <param name="Title">The title; empty for a new appointment.</param>
/// <param name="Start">The start.</param>
/// <param name="End">The end, which is not part of it: the day after the last one when it lasts whole days.</param>
/// <param name="AllDay">Whether it lasts whole days.</param>
/// <param name="Category">The category; <see langword="null"/> for none.</param>
public sealed record AppointmentDraft(string Title, DateTime Start, DateTime End, bool AllDay, AppointmentCategory? Category)
{
    /// <summary>
    /// Gets the rule the appointment repeats by, of which it is the first; <see langword="null"/>, the default, for one that does not
    /// repeat.
    /// </summary>
    public RecurrenceRule? Recurrence { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppointmentDraft";
        }

        var text = RecordText.Begin("AppointmentDraft");
        return RecordText.End(text, PrintMembers(text));
    }
}
