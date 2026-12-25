namespace XylemUI;

/// <summary>
/// Shapes the framework makes from a few values and draws in each frame, such as an ellipse with dashes or a wavy line: those of the
/// frame before are used again, with the lengths and cells computed from them. What a frame did not draw is let go at the start of the
/// next one, and its arrays are used for the new shapes of that frame, so shapes that change in every frame allocate nothing either; the
/// arrays that frame does not use are free after it. A frame is one writing of the display list that draws the shapes, so each list has
/// its own: a popup's list may be written while the window's is drawn as it is.
/// </summary>
/// <typeparam name="TKey">The values a shape is made from.</typeparam>
internal sealed class KeptShapes<TKey>
    where TKey : struct, IEquatable<TKey>
{
    private readonly Dictionary<TKey, (PathGeometry Path, long Frame)> _shapes = [];
    private readonly Stack<PathGeometry> _free = [];
    private long _frame;
    private int _used;

    /// <summary>
    /// Gets the number of the shapes kept, for tests.
    /// </summary>
    internal int Count => _shapes.Count;

    /// <summary>
    /// Starts a frame: lets go the shapes the last one did not draw.
    /// </summary>
    internal void BeginFrame()
    {
        _free.Clear();
        if (_used < _shapes.Count)
        {
            foreach ((TKey key, (PathGeometry path, long frame)) in _shapes)
            {
                if (frame != _frame)
                {
                    _ = _shapes.Remove(key);
                    _free.Push(path);
                }
            }
        }

        _frame++;
        _used = 0;
    }

    /// <summary>
    /// Returns the shape made from a key, and marks it as drawn in this frame.
    /// </summary>
    /// <param name="key">The values the shape is made from.</param>
    /// <param name="path">
    /// The shape; when the result is false, one for the caller to write (<see cref="PathBuilder.BuildInto"/>) and then to
    /// <see cref="Add"/>.
    /// </param>
    /// <returns>Whether the shape was kept.</returns>
    internal bool TryGet(in TKey key, out PathGeometry path)
    {
        if (_shapes.TryGetValue(key, out (PathGeometry Path, long Frame) shape))
        {
            path = shape.Path;
            if (shape.Frame != _frame)
            {
                _shapes[key] = (path, _frame);
                _used++;
            }

            return true;
        }

        path = _free.Count > 0 ? _free.Pop() : new PathGeometry();
        return false;
    }

    /// <summary>
    /// Keeps the shape the caller has written, as drawn in this frame.
    /// </summary>
    /// <param name="key">The values the shape is made from; none is kept for them.</param>
    /// <param name="path">The shape.</param>
    internal void Add(in TKey key, PathGeometry path)
    {
        _shapes.Add(key, (path, _frame));
        _used++;
    }
}
