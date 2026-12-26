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
/// <see cref="PaintStyle"/> keeps it as a <see cref="Half"/>, as it keeps <paramref name="Width"/>.</param>
/// <param name="Inset">How far in from the node's border the ring lies on every side, in logical pixels; 0 for just inside it. The
/// ring's corners are the node's inner ones less it. WinUI calls it FocusVisualMargin: a list's row lays its ring 1 in from its edges,
/// so that the ring leaves the row's selection pill seen (Issue #1800). A <see cref="PaintStyle"/> keeps it as a <see cref="Half"/>, in
/// bytes the style held as padding, so no look grows.</param>
public readonly record struct InnerRing(Color Color, float Width, Color? Inside = null, float? InsideWidth = null, float Inset = 0)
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
