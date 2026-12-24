using System.Numerics;

namespace XylemUI;

/// <summary>
/// Counts how often the edges of an outline turn around a point (design §5.0, "The API of paths").
/// </summary>
/// <param name="point">The point.</param>
internal struct PathWinding(Vector2 point) : IEdgeSink
{
    /// <summary>
    /// Gets the number of turns of the edges so far; it means something once the outline is closed.
    /// </summary>
    public int Turns { get; private set; }

    /// <summary>
    /// Returns what an edge adds to the turns around a point: 1 or −1 when it crosses the point's height at the point or left of it, and
    /// 0 when it does not. A closed shape so contains its top and left edges, and not its bottom and right ones.
    /// </summary>
    /// <param name="from">The start of the edge.</param>
    /// <param name="to">The end of the edge.</param>
    /// <param name="point">The point.</param>
    /// <returns>1, 0, or −1.</returns>
    public static int Crossing(Vector2 from, Vector2 to, Vector2 point)
    {
        bool isFromAbove = from.Y <= point.Y;
        if (isFromAbove == to.Y <= point.Y)
        {
            return 0;
        }

        // In double, so that a point near a long line falls on its right side.
        double x = (double)to.X - from.X;
        double y = (double)to.Y - from.Y;
        double side = (x * ((double)point.Y - from.Y)) - (((double)point.X - from.X) * y);
        return isFromAbove ? (side <= 0 ? 1 : 0) : (side >= 0 ? -1 : 0);
    }

    /// <inheritdoc/>
    public void Add(Vector2 from, Vector2 to) => Turns += Crossing(from, to, point);
}
