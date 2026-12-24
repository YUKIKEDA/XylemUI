namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where a Fluent timeline item puts its time (design §13.1, "残りの 5 つのテーマだけの部品", D8).
/// </summary>
public enum TimelineTimePosition : byte
{
    /// <summary>
    /// Above the title, after the rail. The default.
    /// </summary>
    Above,

    /// <summary>
    /// On the other side of the rail from the title and the content, the two sides as wide as each other, as MUI's
    /// <c>TimelineOppositeContent</c>.
    /// </summary>
    Opposite,
}
