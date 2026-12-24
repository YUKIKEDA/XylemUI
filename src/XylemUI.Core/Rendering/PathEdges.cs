using System.Numerics;

namespace XylemUI;

/// <summary>
/// A list of the edges of an outline, whose array is used again (design §5.0, "How a path is drawn").
/// </summary>
internal sealed class PathEdges
{
    private Vector4[] _items = [];
    private int _count;

    /// <summary>
    /// Gets the edges: the start of each in X and Y, and its end in Z and W.
    /// </summary>
    internal ReadOnlySpan<Vector4> Items => _items.AsSpan(0, _count);

    /// <summary>
    /// Takes out all the edges.
    /// </summary>
    internal void Clear() => _count = 0;

    /// <summary>
    /// Adds an edge. One without a length adds nothing to an outline and is left out.
    /// </summary>
    /// <param name="from">The start of the edge.</param>
    /// <param name="to">The end of the edge.</param>
    internal void Add(Vector2 from, Vector2 to)
    {
        if (from == to)
        {
            return;
        }

        if (_count == _items.Length)
        {
            Array.Resize(ref _items, Math.Max(64, _count * 2));
        }

        _items[_count++] = new Vector4(from, to.X, to.Y);
    }

    /// <summary>
    /// Writes into the list.
    /// </summary>
    /// <param name="edges">The list.</param>
    internal readonly struct Sink(PathEdges edges) : IEdgeSink
    {
        /// <inheritdoc/>
        public void Add(Vector2 from, Vector2 to) => edges.Add(from, to);
    }
}
