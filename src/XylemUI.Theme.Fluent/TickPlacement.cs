namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where a Fluent slider draws its tick marks (design §13.1, "目盛り", question 5 of PR #1047): the values of WinUI's
/// <c>TickPlacement</c>. A tick frequency of 0 draws none, so there is no value for none.
/// </summary>
public enum TickPlacement
{
    /// <summary>
    /// Across the rail, as gaps of 1 in the window's background, as Fluent v9 draws its steps, the default.
    /// </summary>
    Inline,

    /// <summary>
    /// Above a horizontal slider, left of a vertical one.
    /// </summary>
    TopLeft,

    /// <summary>
    /// Below a horizontal slider, right of a vertical one.
    /// </summary>
    BottomRight,

    /// <summary>
    /// On both sides.
    /// </summary>
    Outside,
}
