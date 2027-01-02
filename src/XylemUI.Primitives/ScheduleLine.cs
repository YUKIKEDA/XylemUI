namespace XylemUI.Primitives;

/// <summary>
/// What the columns of a schedule stand for in each of its days: a resource, the appointments given to nobody, or a folded group
/// (design §13.1, "予定表の列の表示").
/// </summary>
/// <typeparam name="TKey">The type of the appointments' keys.</typeparam>
internal sealed class ScheduleLine<TKey>
    where TKey : notnull
{
    /// <summary>Gets the resource; <see langword="null"/> for a folded group and for the appointments given to nobody.</summary>
    public ScheduleResource? Resource { get; init; }

    /// <summary>Gets the name of the group it is in, or that it stands for; <see langword="null"/> for none.</summary>
    public string? Group { get; init; }

    /// <summary>Gets how many resources a folded group has; 0 for a line that is not one.</summary>
    public int Folded { get; init; }

    /// <summary>Gets the places of its appointments; those of a folded group have no box.</summary>
    public required ScheduleLayout<TKey> Places { get; init; }

    /// <summary>Gets, for each day, the minutes that a folded group has an appointment of the hours in, joined where they touch.</summary>
    public (float Start, float End)[][] Busy { get; init; } = [];

    /// <summary>Gets the days that a folded group has an appointment of whole days in, joined where they touch.</summary>
    public (int First, int Count)[] BusyDays { get; init; } = [];

    /// <summary>Gets a value indicating whether the line is that of the appointments given to nobody.</summary>
    public bool IsUnassigned => Resource is null && Folded == 0;

    /// <summary>
    /// Returns how many appointments the line has in a day, those of whole days too; one of two members of a folded group counts once.
    /// </summary>
    /// <param name="day">The index of the day.</param>
    /// <returns>The number.</returns>
    public int CountOf(int day)
    {
        int count = Places.Timed[day].Length;
        foreach (ScheduleSegment<TKey> bar in Places.AllDay)
        {
            count += day >= bar.Day && day < bar.Day + bar.Days ? 1 : 0;
        }

        return count;
    }
}
