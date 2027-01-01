using System.Numerics;

namespace XylemUI;

internal static partial class LayoutEngine
{
    // What a viewbox gives its child: no size, no parent size to resolve a percentage against, and max-content space on both axes
    // (Avalonia measures the child with an infinite size, Viewbox.cs 132; Flutter's RenderFittedBox lays it out with no constraint,
    // rendering/proxy_box.dart 2922). The input is the same whatever the viewbox's size, so a viewbox that changes size finds the
    // child's last layout in its cache and does not lay the child out again (design §13.1, Viewbox).
    private static readonly LayoutInput ViewboxChildInput = new(
        OptionalSize.None,
        KnownWidthIsDefinite: false,
        KnownHeightIsDefinite: false,
        OptionalSize.None,
        new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MaxContent),
        SizingMode.InherentSize,
        RequestedAxis.Both
    );

    /// <summary>
    /// Measures a viewbox's content, as the measure function of its node: the child's max-content size times the scale that fits
    /// it into the content box's known size, or into the space given where a side is not known (Avalonia's <c>Stretch.CalculateSize</c>
    /// on the child's desired size, MediaExtensions.cs 108 to 115). A side bounded by neither is not scaled by itself: it takes the
    /// other side's scale, or 1. A min-content or max-content space bounds nothing, so the content's intrinsic sizes are the child's.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="child">The viewbox's child.</param>
    /// <param name="fit">How the child fills the viewbox.</param>
    /// <param name="known">The content box's known size.</param>
    /// <param name="available">The space for the content box.</param>
    /// <returns>The content's size, with no baseline.</returns>
    internal static MeasureResult MeasureViewbox(UiTree tree, NodeHandle child, ImageFit fit, OptionalSize known, AvailableSize available)
    {
        Size natural = LayoutChild(tree, child, in ViewboxChildInput, commit: false);
        float width = Maybe.Or(known.Width, available.Width.ToOption());
        float height = Maybe.Or(known.Height, available.Height.ToOption());
        Vector2 scale = ImageFitting.Scale(fit, width, height, natural.Width, natural.Height);
        return MeasureResult.Of(natural.Width * scale.X, natural.Height * scale.Y);
    }

    // Lays a committed viewbox's child out at its max-content size, centers it in the viewbox's content box, and scales it about its
    // center to fit the content box, as ImageFitting places an image (design §13.1, Viewbox). The scale is the child's transform,
    // which only the viewbox's own wrapper node holds, so that an app's transform of the content stays its own (Avalonia's Viewbox
    // puts its scale on an inner ViewboxContainer for the same reason, Viewbox.cs 44 to 49). A transform written here is drawn in the
    // same frame and marks no layout; an equal one changes nothing.
    private static void PlaceViewboxChild(UiTree tree, in LayoutStyle style, ImageFit fit, NodeHandle child, Size size, float parentWidth)
    {
        Edges paddingBorder = PaddingBorder(tree, in style, parentWidth);
        float width = Math.Max(0, size.Width - paddingBorder.Horizontal);
        float height = Math.Max(0, size.Height - paddingBorder.Vertical);
        Size natural = LayoutChild(tree, child, in ViewboxChildInput, commit: true);
        Place(tree, child, paddingBorder.Left + ((width - natural.Width) * 0.5f), paddingBorder.Top + ((height - natural.Height) * 0.5f));
        Vector2 scale = ImageFitting.Scale(fit, width, height, natural.Width, natural.Height);
        tree.SetTransform(child, Matrix3x2.CreateScale(scale));
    }
}
