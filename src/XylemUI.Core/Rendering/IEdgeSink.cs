using System.Numerics;

namespace XylemUI;

/// <summary>
/// Takes the edges of a shape's outline, one after another in no order: together they close (design §5.0, "The API of paths"). A
/// struct implements it, so that the calls are direct.
/// </summary>
internal interface IEdgeSink
{
    /// <summary>
    /// Takes an edge. The outline turns around the points on one side of its edges.
    /// </summary>
    /// <param name="from">The start of the edge.</param>
    /// <param name="to">The end of the edge.</param>
    void Add(Vector2 from, Vector2 to);
}
