using System.Numerics;

namespace XylemUI;

/// <summary>
/// Counts how often the edges of an outline turn around a point, and whether the point is on one of them (design §5.0, "The API of
/// paths").
/// </summary>
/// <param name="point">The point.</param>
internal struct PathWinding(Vector2 point)
{
    private int _turns;
    private bool _isOnEdge;

    /// <summary>
    /// Returns whether the point is inside the outline or on one of its edges, once the outline is closed.
    /// </summary>
    /// <param name="fillRule">Which turns are inside.</param>
    /// <returns><see langword="true"/> when the point is inside.</returns>
    public readonly bool IsInside(FillRule fillRule) => _isOnEdge || (fillRule == FillRule.EvenOdd ? (_turns & 1) != 0 : _turns != 0);

    /// <summary>
    /// Takes an edge.
    /// </summary>
    /// <param name="from">The start of the edge.</param>
    /// <param name="to">The end of the edge.</param>
    public void Add(Vector2 from, Vector2 to)
    {
        bool isFromAbove = from.Y <= point.Y;
        if (isFromAbove == to.Y <= point.Y)
        {
            // No crossing of the point's height, but a flat edge or the lower end of one may lie on the point.
            if (from.Y == point.Y && to.Y == point.Y)
            {
                _isOnEdge |= MathF.Min(from.X, to.X) <= point.X && point.X <= MathF.Max(from.X, to.X);
            }
            else
            {
                _isOnEdge |= from == point || to == point;
            }

            return;
        }

        // In double, so that a point near a long line falls on its right side.
        double x = (double)to.X - from.X;
        double y = (double)to.Y - from.Y;
        double side = (x * ((double)point.Y - from.Y)) - (((double)point.X - from.X) * y);
        if (side == 0)
        {
            _isOnEdge = true;
        }
        else if (isFromAbove)
        {
            _turns += side < 0 ? 1 : 0;
        }
        else
        {
            _turns -= side > 0 ? 1 : 0;
        }
    }
}
