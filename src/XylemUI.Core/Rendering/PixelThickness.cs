namespace XylemUI;

/// <summary>
/// The thickness of borders and straight lines in whole physical pixels (row W3, design §6.1.1): to the nearest pixel, a half to the
/// greater one, as the edges, and never thinner than a pixel. The layout and the draw stage both round by it, so a border's content
/// starts where the border ends.
/// </summary>
internal static class PixelThickness
{
    /// <summary>Returns the pixels a thickness is drawn with.</summary>
    /// <param name="physical">The thickness, in physical pixels.</param>
    /// <returns>The whole number of pixels: 0 for no thickness, and at least 1 for any other.</returns>
    public static float Round(float physical) => physical > 0 ? MathF.Max(1, DisplayList.RoundToPixel(physical)) : 0;

    /// <summary>Returns a thickness in logical pixels that is a whole number of physical ones.</summary>
    /// <param name="thickness">The thickness, in logical pixels.</param>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    /// <returns>The thickness of the pixels <see cref="Round"/> gives, in logical pixels.</returns>
    /// <remarks>
    /// The quotient is rarely exact (2 pixels at 150 %), so an edge after it may fall just under the middle of two pixels; the
    /// tolerance of <see cref="DisplayList.RoundToPixel"/> takes that as the middle.
    /// </remarks>
    public static float Snap(float thickness, float scale) => Round(thickness * scale) / scale;

    /// <summary>Returns the widths of a border with <see cref="Snap(float, float)"/> on each side.</summary>
    /// <param name="border">The widths, in logical pixels.</param>
    /// <param name="scale">The window's scale, from logical to physical pixels.</param>
    /// <returns>The widths, each a whole number of physical pixels.</returns>
    public static Edges Snap(Edges border, float scale) =>
        new(Snap(border.Left, scale), Snap(border.Top, scale), Snap(border.Right, scale), Snap(border.Bottom, scale));
}
