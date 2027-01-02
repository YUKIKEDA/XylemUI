using System.Runtime.CompilerServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

// The layout of a vertical text leaf (design §4.16, "行"). Its caches keep the lines in their own coordinates: a width along a line,
// downwards, and a height across the lines, from the side they stack from. Only what goes out of the leaf is turned: the measured
// size, and the places of the inline objects.
internal static partial class LayoutEngine
{
    /// <summary>
    /// Returns where the left edge of a part of a vertical line is, from the content box's left.
    /// </summary>
    /// <param name="leaf">The text leaf, vertical.</param>
    /// <param name="contentWidth">The width of the content box.</param>
    /// <param name="lineTop">Where the line starts across the lines, from the side they stack from.</param>
    /// <param name="lineHeight">How wide the line is on the screen.</param>
    /// <param name="offset">How far the part is from the line's right side, which its sideways glyphs have their top at.</param>
    /// <param name="across">How wide the part is on the screen.</param>
    /// <returns>The part's left edge.</returns>
    internal static float VerticalLeft(TextLeaf leaf, float contentWidth, float lineTop, float lineHeight, float offset, float across)
    {
        float right = leaf.WritingMode == WritingMode.VerticalRl ? contentWidth - lineTop : lineTop + lineHeight;
        return right - offset - across;
    }

    // The size of a vertical leaf's lines, which break at the height the input gives. It has no baseline: one of a line that runs down
    // does not align with those of horizontal boxes.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MeasureResult MeasureVerticalText(TextContext context, TextLeaf leaf, OptionalSize known, AvailableSize available, bool commit)
    {
        MeasureResult lines = MeasureText(
            context,
            leaf,
            new OptionalSize(known.Height, known.Width),
            new AvailableSize(available.Height, available.Width),
            commit
        );
        return new MeasureResult(new Size(lines.Size.Height, lines.Size.Width), float.NaN);
    }

    // The metrics of a vertical line's font, whose middle is on the line's center (CSS Writing Modes 4 §4.2, the central baseline).
    private static LineMetrics Centered(in LineMetrics metrics)
    {
        float half = (metrics.Ascent + metrics.Descent) / 2;
        return metrics with { Ascent = half, Descent = half };
    }

    // The room an inline object of a vertical text takes: its height along the line, and its width across it. Its middle is its
    // baseline, as CSS makes one for a box without the baseline asked for (CSS Writing Modes 4 §4.3, the central baseline).
    private static InlineBox VerticalRoom(Size size, in Edges margin)
    {
        float across = size.Width + margin.Horizontal;
        return new InlineBox(size.Height + margin.Vertical, across, across / 2);
    }

    // Places an inline object's box, given in the coordinates of its line, on the screen.
    private static void PlaceVerticalInline(
        UiTree tree,
        NodeHandle handle,
        NodeHandle child,
        TextLeaf leaf,
        in InlineBox box,
        float parentWidth,
        in Edges paddingBorder,
        float contentWidth,
        in Rect line,
        float offset
    )
    {
        float left = VerticalLeft(leaf, contentWidth, line.Y, line.Height, offset, box.Height);
        var turned = new InlineBox(box.Height, box.Width, float.NaN);
        PlaceInline(tree, handle, child, in turned, parentWidth, paddingBorder.Left + left, paddingBorder.Top + line.X);
    }
}
