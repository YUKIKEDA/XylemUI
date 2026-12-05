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
public readonly record struct InnerRing(Color Color, float Width)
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
