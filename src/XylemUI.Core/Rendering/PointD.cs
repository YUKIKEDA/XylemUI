namespace XylemUI;

/// <summary>
/// A point or a vector in double precision: the combination of shapes computes crossings in it (design §5.0, "Combining and transforming
/// paths").
/// </summary>
/// <param name="x">The horizontal part.</param>
/// <param name="y">The vertical part.</param>
internal readonly struct PointD(double x, double y)
{
    /// <summary>
    /// Gets the horizontal part.
    /// </summary>
    public double X { get; } = x;

    /// <summary>
    /// Gets the vertical part.
    /// </summary>
    public double Y { get; } = y;

    /// <summary>
    /// Gets the length of the vector.
    /// </summary>
    public double Length => Math.Sqrt((X * X) + (Y * Y));

    /// <summary>
    /// Adds two vectors.
    /// </summary>
    /// <param name="a">The first.</param>
    /// <param name="b">The second.</param>
    /// <returns>The sum.</returns>
    public static PointD operator +(PointD a, PointD b) => new(a.X + b.X, a.Y + b.Y);

    /// <summary>
    /// Takes one vector from another.
    /// </summary>
    /// <param name="a">The first.</param>
    /// <param name="b">The one to take away.</param>
    /// <returns>The difference.</returns>
    public static PointD operator -(PointD a, PointD b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>
    /// Scales a vector.
    /// </summary>
    /// <param name="a">The vector.</param>
    /// <param name="scale">The scale.</param>
    /// <returns>The scaled vector.</returns>
    public static PointD operator *(PointD a, double scale) => new(a.X * scale, a.Y * scale);

    /// <summary>
    /// Returns the point at a share of the way from one point to another.
    /// </summary>
    /// <param name="a">The point at 0.</param>
    /// <param name="b">The point at 1.</param>
    /// <param name="t">The share.</param>
    /// <returns>The point.</returns>
    public static PointD Lerp(PointD a, PointD b, double t) => a + ((b - a) * t);
}
