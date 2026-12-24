namespace XylemUI;

/// <summary>
/// A scope that a <see cref="DrawingContext"/> push started (design §5.0, "The API of layers, clips, transforms, and DrawingContext"):
/// <see cref="Dispose"/> ends it, so that <c>using</c> pops what was pushed. It allocates nothing, as Avalonia's <c>PushedState</c>.
/// </summary>
public readonly ref struct DrawingScope
{
    private readonly DisplayList? _list;
    private readonly int _push;

    /// <summary>
    /// Initializes a new instance of the <see cref="DrawingScope"/> struct that pops the last push of <paramref name="list"/>.
    /// </summary>
    /// <param name="list">The display list that was pushed.</param>
    internal DrawingScope(DisplayList list)
    {
        _list = list;
        _push = list.InnermostPush;
    }

    /// <summary>
    /// Ends the scope: pops the group, the clip, or the transform it started. It ends only while its own push is the innermost scope
    /// open, so that a scope ended twice, out of order, or again after a later push at the same depth never pops another scope, of
    /// the draw function or of the frame around it (Issue #1172).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The scope was not returned by a push of a <see cref="DrawingContext"/>, or its push is not the innermost scope open: it was
    /// already ended, or a scope pushed after it is open.
    /// </exception>
    public void Dispose()
    {
        if (_list is null)
        {
            throw new InvalidOperationException("The scope was not returned by a push of a DrawingContext.");
        }

        if (_list.InnermostPush != _push)
        {
            throw new InvalidOperationException("The scope is not the innermost one open: it was ended already, or a later one is open.");
        }

        _list.Pop();
    }
}
