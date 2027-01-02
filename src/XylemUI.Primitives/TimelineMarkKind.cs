namespace XylemUI.Primitives;

/// <summary>
/// What a part of a row of a schedule's timeline stands for.
/// </summary>
internal enum TimelineMarkKind
{
    /// <summary>An appointment.</summary>
    Appointment,

    /// <summary>The button of the appointments over the limit.</summary>
    More,

    /// <summary>A time that a folded group has an appointment in.</summary>
    Busy,
}
