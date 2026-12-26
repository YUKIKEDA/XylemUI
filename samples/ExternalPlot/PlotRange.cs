namespace ExternalPlot;

/// <summary>
/// The part of the plane a plot shows, in the data's units.
/// </summary>
/// <param name="Left">The x at the left edge.</param>
/// <param name="Bottom">The y at the bottom edge.</param>
/// <param name="Width">How much of x is shown.</param>
/// <param name="Height">How much of y is shown.</param>
public readonly record struct PlotRange(double Left, double Bottom, double Width, double Height)
{
    // A picture has 32-bit numbers: past these widths two neighboring pixels would get the same x.
    private const double Narrowest = 0.01;
    private const double Widest = 10_000;

    /// <summary>
    /// Moves the range, as a hand that drags the picture does: the data follows the pointer.
    /// </summary>
    /// <param name="right">How far the picture goes to the right, in widths of the plot.</param>
    /// <param name="down">How far it goes down, in heights of the plot.</param>
    /// <returns>The range.</returns>
    public PlotRange Moved(double right, double down) => this with { Left = Left - (right * Width), Bottom = Bottom + (down * Height) };

    /// <summary>
    /// Shows less or more of the plane, with the data at one point staying where it is.
    /// </summary>
    /// <param name="factor">What the sizes are multiplied by: below 1 to come closer.</param>
    /// <param name="fromLeft">The point's x, from 0 at the left edge to 1 at the right.</param>
    /// <param name="fromTop">The point's y, from 0 at the top edge to 1 at the bottom.</param>
    /// <returns>The range.</returns>
    public PlotRange Zoomed(double factor, double fromLeft, double fromTop)
    {
        factor = Math.Clamp(Width * factor, Narrowest, Widest) / Width;
        return new PlotRange(
            Left + (fromLeft * Width * (1 - factor)),
            Bottom + ((1 - fromTop) * Height * (1 - factor)),
            Width * factor,
            Height * factor
        );
    }
}
