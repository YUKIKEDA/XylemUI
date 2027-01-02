namespace XylemUI;

/// <summary>
/// The clips of a node and its subtree (design §5.0): the rounded rectangle cut out of them (row R11), and the path they are cut to
/// (row R5), given as it is or written for the size of the node's border box. Only a node with either has one.
/// </summary>
internal sealed class NodeClips
{
    private ClipShape? _shape;
    private FillRule _fillRule;
    private PathBuilder? _builder;
    private PathGeometry? _written;
    private int _version;

    // The size the shape was asked for last, whether or not it threw: it is asked again when the size changes.
    private Size? _askedFor;

    /// <summary>
    /// Gets or sets the rounded rectangle cut out; <see langword="null"/> for none.
    /// </summary>
    public NodeClipOut? CutOut { get; internal set; }

    /// <summary>
    /// Gets the path the node is cut to, from the top left of its border box; <see langword="null"/> for none. Under
    /// <see cref="HasShape"/> it is the one written last, which <see cref="Update"/> brings to the node's size.
    /// </summary>
    public PathGeometry? Path { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the path follows the size of the node.
    /// </summary>
    public bool HasShape => _shape is not null;

    /// <summary>
    /// Gets a value indicating whether the node is cut to a path, or to a shape not written yet.
    /// </summary>
    public bool IsCutToPath => Path is not null || _shape is not null;

    /// <summary>
    /// Sets the path, in place of the path or the shape there.
    /// </summary>
    /// <param name="path">The path; <see langword="null"/> for none.</param>
    /// <returns>Whether anything changed: another path, or one written again since.</returns>
    public bool SetPath(PathGeometry? path)
    {
        if (_shape is null && ReferenceEquals(Path, path) && (path is null || path.Version == _version))
        {
            return false;
        }

        _shape = null;
        _askedFor = null;
        Path = path;
        _version = path?.Version ?? 0;
        return true;
    }

    /// <summary>
    /// Sets the function that writes the path for the node's size, in place of the path or the function there.
    /// </summary>
    /// <param name="shape">The function.</param>
    /// <param name="fillRule">Which points are inside the path.</param>
    /// <returns>Whether anything changed.</returns>
    public bool SetShape(ClipShape shape, FillRule fillRule)
    {
        if (_shape == shape && _fillRule == fillRule)
        {
            return false;
        }

        // Another function's path stays until the new one has written its own; a path of the app's does not.
        Path = _shape is null ? null : Path;
        _shape = shape;
        _fillRule = fillRule;
        _askedFor = null;
        return true;
    }

    /// <summary>
    /// Writes the path again when the node's size changed. When the function throws, the path it wrote before stays, and none is there
    /// before the first.
    /// </summary>
    /// <param name="size">The size of the node's border box.</param>
    /// <returns>Whether the function was called.</returns>
    public bool Update(Size size)
    {
        if (_shape is not { } shape || _askedFor == size)
        {
            return false;
        }

        _askedFor = size;
        PathBuilder builder = _builder ??= new PathBuilder();
        builder.Reset();
        shape(builder, size);
        PathGeometry written = _written ??= new PathGeometry();
        builder.BuildInto(written, _fillRule);
        Path = written;
        return true;
    }
}
