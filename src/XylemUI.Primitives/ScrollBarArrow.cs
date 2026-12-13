namespace XylemUI.Primitives;

/// <summary>
/// Which arrow of a scroll bar an element is made for (design §13.1, "The scroll group").
/// </summary>
public enum ScrollBarArrow : byte
{
    /// <summary>
    /// The arrow at the bar's start, the top or the left, which moves the position back.
    /// </summary>
    Start,

    /// <summary>
    /// The arrow at the bar's end, the bottom or the right, which moves the position on.
    /// </summary>
    End,
}
