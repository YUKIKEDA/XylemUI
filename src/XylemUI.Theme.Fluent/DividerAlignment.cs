namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where the content of a Fluent divider sits along the line (design §13.1, "区切り線"): Fluent v9's <c>alignContent</c>.
/// </summary>
public enum DividerAlignment
{
    /// <summary>
    /// In the middle, the default.
    /// </summary>
    Center,

    /// <summary>
    /// At the start, after a line of 8.
    /// </summary>
    Start,

    /// <summary>
    /// At the end, before a line of 8.
    /// </summary>
    End,
}
