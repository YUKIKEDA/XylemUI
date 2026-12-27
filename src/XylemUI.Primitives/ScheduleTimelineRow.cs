namespace XylemUI.Primitives;

/// <summary>
/// What a row of a schedule's timeline stands for.
/// </summary>
internal enum ScheduleTimelineRowKind
{
    /// <summary>The heads of the days and the hours, over the rows; the layout has none.</summary>
    Header,

    /// <summary>Every appointment, where the app gives no resources.</summary>
    All,

    /// <summary>The appointments given to nobody.</summary>
    Unassigned,

    /// <summary>A resource.</summary>
    Resource,

    /// <summary>The heading of a group.</summary>
    Group,
}

/// <summary>
/// A row of a schedule's timeline (design §13.1, "予定表のタイムライン", "行と左の欄").
/// </summary>
/// <typeparam name="TKey">The type of the appointments' keys.</typeparam>
internal sealed class ScheduleTimelineRow<TKey>
    where TKey : notnull
{
    /// <summary>Gets what the row stands for.</summary>
    public required ScheduleTimelineRowKind Kind { get; init; }

    /// <summary>Gets the resource; <see langword="null"/> for a row of another kind.</summary>
    public ScheduleResource? Resource { get; init; }

    /// <summary>Gets the name of the group of a heading; <see langword="null"/> for a row of another kind.</summary>
    public string? Group { get; init; }

    /// <summary>Gets the index of the heading the row is under; −1 for none.</summary>
    public int Heading { get; init; } = -1;

    /// <summary>Gets how many resources a heading's group has.</summary>
    public int Resources { get; init; }

    /// <summary>Gets a value indicating whether the heading's rows are folded away.</summary>
    public bool IsCollapsed { get; init; }

    /// <summary>Gets how many appointments the row, or the heading's group, has; one in two rows of a group counts once.</summary>
    public int Appointments { get; init; }

    /// <summary>Gets the appointments drawn, the all-day ones first, each kind by its start.</summary>
    public ScheduleTimelineItem<TKey>[] Items { get; init; } = [];

    /// <summary>Gets the appointments over the limit, by their start.</summary>
    public ScheduleTimelineMore<TKey>[] More { get; init; } = [];

    /// <summary>Gets the times that a folded group has an appointment in, joined where they touch.</summary>
    public ScheduleTimelineSpan[] Busy { get; init; } = [];

    /// <summary>Gets how many lines the row is tall, at least 1: those of its appointments, and one for those over the limit.</summary>
    public int Lanes { get; init; } = 1;

    /// <summary>
    /// Returns this row with its group's heading elsewhere, as folding a group before it moves it.
    /// </summary>
    /// <param name="heading">The index of the heading.</param>
    /// <returns>The row, which is this one when the heading is where it was.</returns>
    public ScheduleTimelineRow<TKey> Under(int heading) =>
        heading == Heading
            ? this
            : new ScheduleTimelineRow<TKey>
            {
                Kind = Kind,
                Resource = Resource,
                Heading = heading,
                Appointments = Appointments,
                Items = Items,
                More = More,
                Lanes = Lanes,
            };

    /// <summary>
    /// Returns this heading with its group folded.
    /// </summary>
    /// <param name="busy">The times something of the group is.</param>
    /// <returns>The heading.</returns>
    public ScheduleTimelineRow<TKey> Collapsed(ScheduleTimelineSpan[] busy) =>
        new()
        {
            Kind = Kind,
            Group = Group,
            Resources = Resources,
            IsCollapsed = true,
            Appointments = Appointments,
            Busy = busy,
        };
}
