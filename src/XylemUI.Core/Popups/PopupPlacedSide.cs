namespace XylemUI;

/// <summary>
/// The side of a popup that faces its anchor, where the popup was placed after the flips and the slides (design §7.3, "The side it
/// was placed on"): a popup placed below its anchor has its top side toward it.
/// </summary>
public enum PopupSide : byte
{
    /// <summary>
    /// No one side: a popup outside its anchor on both axes (corner to corner), on neither (centered on it, over it, filling the
    /// window), one whose box overlaps the anchor's after the slides, and one not placed yet. A tail is not drawn.
    /// </summary>
    None,

    /// <summary>
    /// The top side: the popup is below its anchor.
    /// </summary>
    Top,

    /// <summary>
    /// The bottom side: the popup is above its anchor.
    /// </summary>
    Bottom,

    /// <summary>
    /// The left side: the popup is to the right of its anchor.
    /// </summary>
    Left,

    /// <summary>
    /// The right side: the popup is to the left of its anchor.
    /// </summary>
    Right,
}

/// <summary>
/// Reads where a popup was placed against its anchor, for its content to draw with (design §7.3, "The side it was placed on"): a
/// teaching tip's tail. The content takes it with <see cref="Read"/> while it is made, and a draw function reads <see cref="Side"/>
/// and <see cref="AnchorAt"/> in each frame; the placement writes them before the frame is drawn, so that a popup flipped to the
/// other side draws its new side in the same frame. Use it on the UI thread.
/// </summary>
public sealed class PopupPlacedSide
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PopupPlacedSide"/> class, for one popup.
    /// </summary>
    internal PopupPlacedSide() { }

    /// <summary>
    /// Gets the side of the popup that faces its anchor; <see cref="PopupSide.None"/> until the popup is first placed in an opening.
    /// </summary>
    public PopupSide Side { get; private set; }

    /// <summary>
    /// Gets where the center of the anchor falls along <see cref="Side"/>, in logical pixels from the start of the popup's frame:
    /// its left edge for <see cref="PopupSide.Top"/> and <see cref="PopupSide.Bottom"/>, its top edge for <see cref="PopupSide.Left"/>
    /// and <see cref="PopupSide.Right"/>. It is not clamped, so that after a slide it may be below 0 or past the side's length; the
    /// one who draws clamps it. It is 0 while <see cref="Side"/> is <see cref="PopupSide.None"/>.
    /// </summary>
    public float AnchorAt { get; private set; }

    /// <summary>
    /// Returns the reader of the popup whose content is being made: one for each popup, the same each time it opens.
    /// </summary>
    /// <returns>The reader.</returns>
    /// <exception cref="InvalidOperationException">It is called outside the making of a popup's content.</exception>
    public static PopupPlacedSide Read() =>
        PopupBlock.Building?.PlacedSide
        ?? throw new InvalidOperationException("PopupPlacedSide.Read must be called while a popup's content is made.");

    /// <summary>
    /// Writes the side and the place along it.
    /// </summary>
    /// <param name="side">The side.</param>
    /// <param name="anchorAt">The place of the anchor's center along it.</param>
    /// <returns>Whether either changed.</returns>
    internal bool Write(PopupSide side, float anchorAt)
    {
        if (side == Side && anchorAt == AnchorAt)
        {
            return false;
        }

        Side = side;
        AnchorAt = anchorAt;
        return true;
    }
}
