namespace XylemUI;

/// <summary>
/// How an alignment behaves when what it aligns is larger than its room (CSS Box Alignment §4.4, design §2.13, "The alignment of
/// one child, the lines, and overflow"): the second argument of the six alignment methods, such as
/// <see cref="ElementExtensions.AlignSelf(Element, AlignItems?, OverflowAlignment)"/>.
/// </summary>
public enum OverflowAlignment : byte
{
    /// <summary>
    /// CSS's behavior when no overflow position is written. A child in the flow, and an absolute child on an axis with no inset,
    /// is placed as the alignment says even when it overflows (on an axis with no inset, aligned in the area of its static
    /// position). On an axis with both insets, an absolute child goes toward the alignment but stops where it still fits in its
    /// containing block. On an axis with one inset, the alignment is not read.
    /// </summary>
    Default,

    /// <summary>
    /// CSS's <c>safe</c>: when it overflows, it goes to the start, so that its start is not cut off where scrolling cannot reach.
    /// The room it is compared with is the container for a child in the flow; for an absolute child, the containing block narrowed
    /// by the insets on an axis with both insets, and on an axis with no inset the block made from its static position, which the
    /// edge of the alignment sets and which may be narrower than the containing block; it goes to the start of that room. It does
    /// nothing on an axis with one inset, or along a row's or a column's main axis at a static position. It goes with the
    /// positions <c>Start</c>, <c>End</c>, <c>FlexStart</c>, <c>FlexEnd</c>, and <c>Center</c> only, and of <see cref="AlignItems"/>
    /// with <c>SelfStart</c> and <c>SelfEnd</c>.
    /// </summary>
    Safe,
}
