namespace XylemUI.Primitives;

/// <summary>
/// When a scroll bar shows (design §13.1, "The scroll group", zed's <c>ShowScrollbar</c>). With any value, a bar whose axis cannot
/// scroll (its largest position is 0) is not shown and is not in the accessibility tree.
/// </summary>
public enum ScrollBarVisibility : byte
{
    /// <summary>
    /// Follows the OS's setting: hides as <see cref="AutoHide"/> while the OS hides the scroll bars (Windows'
    /// <c>UISettings.AutoHideScrollBars</c>), and shows as <see cref="Always"/> otherwise. The default.
    /// </summary>
    System,

    /// <summary>
    /// Lies over the content, takes no room, and shows thin while the position moves or a mouse or a pen moves over the scroll
    /// container; it hides after 2 seconds of neither.
    /// </summary>
    AutoHide,

    /// <summary>
    /// Always shows, expanded; on an axis whose overflow is <see cref="Overflow.Scroll"/>, the scroll container keeps room for it
    /// whether or not the content overflows.
    /// </summary>
    Always,

    /// <summary>
    /// Never shows; the scroll container still scrolls with the wheel, the keys, and touch.
    /// </summary>
    Never,
}
