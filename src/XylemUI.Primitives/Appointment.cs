using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// An appointment that a schedule shows (design §13.1, "予定表"). Its times are the wall-clock times to show, with no time zone: the
/// app turns a time of another zone into them, and their <see cref="DateTime.Kind"/> is not read. The end is not part of the
/// appointment, so one that ends at 11:00 does not overlap one that starts then.
/// </summary>
/// <typeparam name="TKey">The type of the key.</typeparam>
/// <param name="Key">The key that ties the appointment to the app's data. Each time of a repeating appointment has its own.</param>
/// <param name="Title">The title, which may be empty.</param>
/// <param name="Start">The start.</param>
/// <param name="End">The end, at or after <paramref name="Start"/>: the day after the last one for an all-day appointment.</param>
public sealed record Appointment<TKey>(TKey Key, string Title, DateTime Start, DateTime End)
    where TKey : notnull
{
    /// <summary>
    /// Gets a value indicating whether the appointment lasts whole days: only the dates of its start and its end are read then.
    /// </summary>
    public bool AllDay { get; init; }

    /// <summary>
    /// Gets the category, whose color the look shows; <see langword="null"/>, the default, for none.
    /// </summary>
    public AppointmentCategory? Category { get; init; }

    /// <summary>
    /// Gets a value indicating whether the appointment is one time of a repeating one, which the look marks. The rule of the
    /// repetition stays with the app.
    /// </summary>
    public bool Repeats { get; init; }

    /// <summary>
    /// Gets the <see cref="ScheduleResource.Key"/> of each resource whose row a timeline shows the appointment in; none, the default,
    /// shows it in the row of the appointments given to nobody. The other views do not read it.
    /// </summary>
    public IReadOnlyList<string> Resources { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the schedule leaves the appointment as it is: a drag neither moves it nor changes its length,
    /// and the Delete key does not delete it.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "Appointment";
        }

        var text = RecordText.Begin("Appointment");
        return RecordText.End(text, PrintMembers(text));
    }
}
