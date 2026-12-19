namespace XylemUI.Primitives;

/// <summary>
/// Joins a page stack to a back button placed outside its pages (design §13.1, "The page stack", question 15), as a navigation
/// view's pane header: the app makes one and gives it to <see cref="PageStackOptions.Link"/> and to
/// <see cref="Primitive.BackButton"/>. The page stack made last of those that live with the link holds it; when that stack is
/// disposed, the one made before it holds it again. While no stack holds it, the button cannot go back.
/// </summary>
public sealed class PageStackLink
{
    // The live stacks made with the link, the last made at the end: one that replaces another (a Show's new part) is made before the
    // other is disposed.
    private readonly List<PageStackHandle> _stacks = [];

    private readonly Signal<PageStackHandle?> _holder = Signal.Create<PageStackHandle?>(null);

    /// <summary>
    /// Gets the page stack that holds the link, or <see langword="null"/>, read in the current computation.
    /// </summary>
    /// <returns>The stack, or <see langword="null"/> while none holds the link.</returns>
    internal PageStackHandle? Holder() => _holder.Get();

    /// <summary>
    /// Makes a page stack the one that holds the link, until <see cref="Release"/>.
    /// </summary>
    /// <param name="stack">The stack.</param>
    internal void Hold(PageStackHandle stack)
    {
        _stacks.Add(stack);
        _holder.Set(stack);
    }

    /// <summary>
    /// Takes a page stack off the link; the stack made last of the others holds it, or none.
    /// </summary>
    /// <param name="stack">The stack, which is disposed.</param>
    internal void Release(PageStackHandle stack)
    {
        _ = _stacks.Remove(stack);
        _holder.Set(_stacks.Count == 0 ? null : _stacks[^1]);
    }
}
