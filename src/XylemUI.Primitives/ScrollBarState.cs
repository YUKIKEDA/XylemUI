namespace XylemUI.Primitives;

/// <summary>
/// How a scroll bar shows now (design §13.1, "The scroll group"): the part moves between the states on its clock, and a theme draws
/// each (WinUI's <c>NoIndicator</c>, <c>TouchIndicator</c> and <c>MouseIndicator</c>, and the expanded bar).
/// </summary>
public enum ScrollBarState : byte
{
    /// <summary>
    /// A bar that hides is hidden: it takes no pointer, and the theme draws nothing. It stays in the accessibility tree.
    /// </summary>
    Hidden,

    /// <summary>
    /// A bar that hides shows thin, after the position moved or a mouse or a pen moved over the scroll container.
    /// </summary>
    Thin,

    /// <summary>
    /// The bar shows in full: a bar that hides after the pointer was over it for 0.4 seconds, and a bar that does not hide always.
    /// </summary>
    Expanded,
}
