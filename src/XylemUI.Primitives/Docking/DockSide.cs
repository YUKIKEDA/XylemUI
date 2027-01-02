namespace XylemUI.Primitives;

/// <summary>
/// One of the four edges of a dock's window, or a side of a group to split (design §13.1, "ドッキング", answer 2-6 of Issue #2060).
/// </summary>
public enum DockSide : byte
{
    /// <summary>The left edge or side.</summary>
    Left,

    /// <summary>The top edge or side.</summary>
    Top,

    /// <summary>The right edge or side.</summary>
    Right,

    /// <summary>The bottom edge or side.</summary>
    Bottom,
}
