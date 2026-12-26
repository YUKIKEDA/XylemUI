using System.Numerics;

namespace XylemUI;

/// <summary>
/// Where an image is drawn in its box and which part of it (design §5.0.4, "Display"): CSS's <c>object-fit</c> with
/// <c>object-position</c> 50 % 50 % (CSS Images 3, §5.5), the image's pixels counted as logical pixels. A fit that cuts the image
/// (<see cref="ImageFit.Cover"/>, <see cref="ImageFit.None"/>) draws the part inside the box over the box, so that no clip is needed.
/// The part is kept inside the image: it is found in the box's coordinates and divided by the scale, so the rounding of a float
/// coordinate far from 0 grows by 1 / scale, and an image much larger than its box put it past the image's edge. The renderer fails
/// the invariant for a part past the edge (IM1's Grill, Q21); a large image in a small box at (1,041.56, 3,990.03) gave a part
/// 0.118 pixels past it (PR #756's review).
/// </summary>
internal static class ImageFitting
{
    /// <summary>
    /// Returns the content box of a node inside the bounds its draw function is given: the bounds less the border and the padding.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node, laid out.</param>
    /// <param name="bounds">The bounds.</param>
    /// <returns>The left and top edges, the width, and the height; a width or height of 0 or less holds nothing.</returns>
    public static Vector4 ContentBox(UiTree tree, NodeHandle node, Rect bounds)
    {
        ref LayoutState layout = ref tree.Nodes.GetRef(node).Layout;
        float basis = layout.LastInput.ParentSize.Width;
        Edges padding = EdgeInsets.ResolveOrZero(layout.Style.Padding, float.IsNaN(basis) ? 0 : basis);
        Edges border = layout.Border;
        return new Vector4(
            bounds.X + border.Left + padding.Left,
            bounds.Y + border.Top + padding.Top,
            bounds.Width - border.Left - border.Right - padding.Left - padding.Right,
            bounds.Height - border.Top - border.Bottom - padding.Top - padding.Bottom
        );
    }

    /// <summary>
    /// Returns the rectangle the image is drawn over and the part of the image drawn.
    /// </summary>
    /// <param name="box">The box: left, top, width, and height, in logical pixels.</param>
    /// <param name="width">The image's width, in pixels.</param>
    /// <param name="height">The image's height, in pixels.</param>
    /// <param name="fit">How the image fills the box.</param>
    /// <param name="destination">The rectangle drawn over: left, top, width, and height; no area when nothing is drawn.</param>
    /// <returns>The part of the image drawn, in its pixels: left, top, width, and height.</returns>
    public static Vector4 Place(Vector4 box, int width, int height, ImageFit fit, out Vector4 destination)
    {
        if (fit == ImageFit.Fill)
        {
            destination = box;
            return new Vector4(0, 0, width, height);
        }

        float scale = Scale(fit, box.Z, box.W, width, height).X;

        // The image scaled, centered in the box, then cut to the box: the part of the box it covers, and that part in the image.
        float drawnWidth = width * scale;
        float drawnHeight = height * scale;
        float left = box.X + ((box.Z - drawnWidth) / 2);
        float top = box.Y + ((box.W - drawnHeight) / 2);
        float right = MathF.Min(left + drawnWidth, box.X + box.Z);
        float bottom = MathF.Min(top + drawnHeight, box.Y + box.W);
        float cutLeft = MathF.Max(left, box.X);
        float cutTop = MathF.Max(top, box.Y);
        destination = new Vector4(cutLeft, cutTop, MathF.Max(0, right - cutLeft), MathF.Max(0, bottom - cutTop));
        if (!(scale > 0))
        {
            destination = default;
            return new Vector4(0, 0, width, height);
        }

        float partLeft = Math.Clamp((cutLeft - left) / scale, 0, width);
        float partTop = Math.Clamp((cutTop - top) / scale, 0, height);
        float partRight = Math.Clamp((right - left) / scale, partLeft, width);
        float partBottom = Math.Clamp((bottom - top) / scale, partTop, height);
        return new Vector4(partLeft, partTop, partRight - partLeft, partBottom - partTop);
    }

    /// <summary>
    /// Returns the scales that fit content of a size into a box as a fit asks, on each axis (Avalonia's
    /// <c>MediaExtensions.CalculateScaling</c>, with <see cref="ImageFit.ScaleDown"/> as its <c>Uniform</c> with
    /// <c>StretchDirection.DownOnly</c>). A side of the box that is not a number does not bound the content: the scale of the other
    /// side applies to both, and with neither the scale is 1. Content of size 0 on a side gets the scale 0 there.
    /// </summary>
    /// <param name="fit">How the content fills the box.</param>
    /// <param name="width">The box's width, or <see cref="float.NaN"/> when it is not bounded.</param>
    /// <param name="height">The box's height, or <see cref="float.NaN"/> when it is not bounded.</param>
    /// <param name="contentWidth">The content's width.</param>
    /// <param name="contentHeight">The content's height.</param>
    /// <returns>The horizontal and the vertical scale; equal unless the fit is <see cref="ImageFit.Fill"/>; not numbers for a fit
    /// that is none of the five.</returns>
    public static Vector2 Scale(ImageFit fit, float width, float height, float contentWidth, float contentHeight)
    {
        bool boundedWidth = !float.IsNaN(width);
        bool boundedHeight = !float.IsNaN(height);
        if (fit == ImageFit.None || (!boundedWidth && !boundedHeight))
        {
            return fit is >= ImageFit.Contain and <= ImageFit.None ? Vector2.One : new Vector2(float.NaN);
        }

        float x = contentWidth == 0 ? 0 : width / contentWidth;
        float y = contentHeight == 0 ? 0 : height / contentHeight;
        if (!boundedWidth)
        {
            x = y;
        }
        else if (!boundedHeight)
        {
            y = x;
        }
        else
        {
            switch (fit)
            {
                case ImageFit.Contain or ImageFit.ScaleDown:
                    x = y = MathF.Min(x, y);
                    break;
                case ImageFit.Cover:
                    x = y = MathF.Max(x, y);
                    break;
                case ImageFit.Fill:
                    break;
                default:
                    return new Vector2(float.NaN);
            }
        }

        return fit == ImageFit.ScaleDown ? new Vector2(MathF.Min(1, x), MathF.Min(1, y)) : new Vector2(x, y);
    }
}
