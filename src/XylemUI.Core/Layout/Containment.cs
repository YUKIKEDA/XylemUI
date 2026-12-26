namespace XylemUI;

/// <summary>
/// The kinds of CSS containment a box can take (<c>contain</c>, CSS Containment Module Level 2, design §3.2, "containment"),
/// combined as flags: <c>Containment.Size | Containment.Layout</c> makes the box a layout boundary that a change inside never
/// passes.
/// </summary>
[Flags]
public enum Containment : byte
{
    /// <summary>No containment, the default.</summary>
    None = 0,

    /// <summary>
    /// Size containment on both axes: the box is measured as if it had no content, so its parent never reads its content. Its
    /// size where the content would decide it is the padding and the border, with the stand-in size of
    /// <see cref="ElementExtensions.ContainIntrinsicSize"/>.
    /// </summary>
    Size = 1,

    /// <summary>
    /// Size containment of the width alone: the width is measured as if the box had no content, and the height is that of the
    /// content laid out in the width.
    /// </summary>
    InlineSize = 2,

    /// <summary>
    /// Layout containment: the box has no baseline for its parent's alignment, and the content that overflows it adds nothing to
    /// the range an ancestor scrolls.
    /// </summary>
    Layout = 4,
}
