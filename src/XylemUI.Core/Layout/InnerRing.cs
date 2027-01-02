using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A ring a pseudo-state draws just inside a node's border, over the node's children, without changing the layout (design §13.1,
/// "The two remaining parts of focus-visible"): the ring of 1 that Fluent's focus indicator lays inside the border in the border's
/// color, which the web draws as an inset box shadow. It goes over the children so that parts that fill the node, as a split
/// button's parts fill it, do not hide it.
/// </summary>
/// <param name="Color">The color of the ring.</param>
/// <param name="Width">The width of the ring, in logical pixels; a width of 0 or less draws nothing. A <see cref="PaintStyle"/> keeps it
/// as a <see cref="Half"/>, which holds a whole or half pixel exactly.</param>
/// <param name="Inside">The color of a second ring just inside the first; <see langword="null"/> for none. Two colors keep the ring
/// seen on a face of either (design §13.1, "ハイコントラストのフォーカス": high contrast's focus indicator on a face of Highlight and
/// on one of HighlightText).</param>
/// <param name="InsideWidth">The width of the second ring, in logical pixels; <see langword="null"/> for <paramref name="Width"/>. Fluent's
/// circular tab draws its outer ring 2 wide and its inner one 1 wide (design §13.1, "円の形のタブの内側の輪"). A
/// <see cref="PaintStyle"/> keeps it as a <see cref="Half"/>, as it keeps <paramref name="Width"/>, and keeps none as a NaN: a style given
/// a width of NaN throws <see cref="ArgumentOutOfRangeException"/>.</param>
/// <param name="Inset">How far in from the node's border the ring lies, in logical pixels, on every side that
/// <paramref name="InsetLeft"/> and <paramref name="InsetRight"/> do not give; 0 for just inside it. Each of the ring's corners is the
/// node's inner one less the smaller inset of its two sides. WinUI calls it FocusVisualMargin: a list's row lays its ring 1 in from its
/// edges, so that the ring leaves the row's selection pill seen (Issue #1800). A <see cref="PaintStyle"/> keeps each inset as a byte
/// of quarter pixels, in bytes the style held as padding, so no look grows: an inset is from 0 to 63.5 in steps of 0.25, and a
/// style given any other throws <see cref="ArgumentOutOfRangeException"/>.</param>
/// <param name="InsetLeft">How far in from the node's left border the ring lies; <see langword="null"/> for
/// <paramref name="Inset"/>. A column view's row lays its ring 9 in at the left and 3 at the right, with its column's padding.</param>
/// <param name="InsetRight">How far in from the node's right border the ring lies; <see langword="null"/> for
/// <paramref name="Inset"/>.</param>
public readonly record struct InnerRing(
    Color Color,
    float Width,
    Color? Inside = null,
    float? InsideWidth = null,
    float Inset = 0,
    float? InsetLeft = null,
    float? InsetRight = null
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InnerRing";
        }

        var text = RecordText.Begin("InnerRing");
        return RecordText.End(text, PrintMembers(text));
    }
}
