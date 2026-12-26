using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// Whether a node's own size styles take part in its layout (Taffy's <c>SizingMode</c>).
/// </summary>
internal enum SizingMode : byte
{
    /// <summary>The node's width, height, and minimum and maximum sizes apply.</summary>
    InherentSize,

    /// <summary>
    /// The node's size styles are ignored: a flex container asks for the content's size when it sizes an item (its flex base
    /// size and its automatic minimum size, CSS Flexbox §9.2 and §4.5).
    /// </summary>
    ContentSize,

    /// <summary>
    /// The height of the node's content, for a content keyword in its minimum or maximum height (design §3.2, Issue #1820): the
    /// node's size styles are ignored, as for <see cref="ContentSize"/>. A known height is the node's own height in its parent, and
    /// only the basis of its content's percentages and the cross size of a single-line row's line (CSS Flexbox §9.4, step 8); the
    /// result's height is the content's, clamped by neither that height nor the node's minimum and maximum heights. A column's
    /// items keep their hypothetical main sizes, and a wrapping column breaks its lines at its maximum height only. Only a block
    /// and a flex container read the known height; another node is measured as for <see cref="ContentSize"/> with no height.
    /// </summary>
    ContentHeight,
}

/// <summary>
/// Which axes of a node's size a measuring run needs (Taffy's <c>RequestedAxis</c>).
/// </summary>
internal enum RequestedAxis : byte
{
    /// <summary>Both axes.</summary>
    Both,

    /// <summary>The width only; the height of the result means nothing.</summary>
    Horizontal,

    /// <summary>The height only; the width of the result means nothing.</summary>
    Vertical,
}

/// <summary>
/// What a parent gives a child to lay out or measure (design §3.2, Taffy's <c>LayoutInput</c>). The run mode (lay out or only
/// measure) is the separate <c>commit</c> argument of the layout engine.
/// </summary>
/// <param name="KnownDimensions">The border-box sizes the parent decided, or NaN where the child decides.</param>
/// <param name="KnownWidthIsDefinite">
/// The known width is definite for percentages of the children; <see langword="false"/> when the parent derived it from the
/// child's own content. Means nothing when the width is not known.
/// </param>
/// <param name="KnownHeightIsDefinite">The same, for the height.</param>
/// <param name="ParentSize">The size percentages resolve against: the parent's content box, NaN on an indefinite axis.</param>
/// <param name="Available">The space for the child's border box on each axis, its margins already taken off.</param>
/// <param name="SizingMode">Whether the child's own size styles apply.</param>
/// <param name="Axis">The axes a measuring run needs.</param>
/// <param name="KnownHeightIsContentSize">
/// The known height is the one the child's own content gave, as for an absolutely positioned box of automatic height: the child
/// takes it as its size, but a wrapping column does not break its lines at it (CSS Flexbox §9.3, Issue #1333). A height the
/// parent imposes, as a flex item's flexed one, is not: the child's lines break at it even when it is not definite (Blink's
/// fixed block size, Issue #1782). Means nothing when the height is not known.
/// </param>
internal readonly record struct LayoutInput(
    OptionalSize KnownDimensions,
    bool KnownWidthIsDefinite,
    bool KnownHeightIsDefinite,
    OptionalSize ParentSize,
    AvailableSize Available,
    SizingMode SizingMode,
    RequestedAxis Axis,
    bool KnownHeightIsContentSize = false
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LayoutInput";
        }

        var text = RecordText.Begin("LayoutInput");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns the input of a node the parent decides fully: both sizes known and definite, the same size as the parent size and
    /// the available space (a window's root).
    /// </summary>
    /// <param name="size">The size of the node's border box.</param>
    /// <returns>The input that lays the node out at <paramref name="size"/>.</returns>
    public static LayoutInput Exact(Size size) =>
        new(
            new OptionalSize(size.Width, size.Height),
            KnownWidthIsDefinite: true,
            KnownHeightIsDefinite: true,
            new OptionalSize(size.Width, size.Height),
            new AvailableSize(AvailableSpace.Definite(size.Width), AvailableSpace.Definite(size.Height)),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );

    /// <summary>
    /// Gets a value indicating whether the parent decided both sides: the node is a computed boundary unless the parent also
    /// read its content (design §2.4.1).
    /// </summary>
    public bool IsExact => KnownDimensions.IsComplete;
}
