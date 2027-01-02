using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A person, a room, or another thing whose appointments a schedule's timeline shows in a row of its own (design §13.1,
/// "予定表のタイムライン").
/// </summary>
/// <param name="Key">The key that <see cref="Appointment{TKey}.Resources"/> names it by. Each resource of a schedule has its own.</param>
/// <param name="Name">The name, which the row shows and assistive technology reads.</param>
public sealed record ScheduleResource(string Key, string Name)
{
    /// <summary>
    /// Gets the name of the group whose heading the row is under; <see langword="null"/>, the default, for a row in no group, which
    /// is above the groups.
    /// </summary>
    public string? Group { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleResource";
        }

        var text = RecordText.Begin("ScheduleResource");
        return RecordText.End(text, PrintMembers(text));
    }
}
