namespace XylemUI;

/// <summary>
/// The node that stands in for a part whose function threw, or returned a node that cannot be put in its place (design §2.2.2,
/// "未処理の例外の行き先", question 5): the content and the fallback of <c>Show</c>, a row of <c>For</c> or <c>VirtualFor</c>, a
/// popup's content, and a window's root content. Flutter puts its <c>ErrorWidget</c> there.
/// </summary>
/// <remarks>
/// With <see cref="ErrorReporting.DebugMode"/> on, it is a red box with the exception's type and message, which the accessibility
/// tree reads as text. Otherwise it is a hidden node: it takes no room, draws nothing, and the accessibility tree does not show
/// it.
/// </remarks>
internal static class ErrorNode
{
    // Flutter's debug ErrorWidget: yellow text on red.
    private static readonly Color Background = new(0xFF, 0x00, 0x00, 0xD0);
    private static readonly Color Foreground = new(0xFF, 0xFF, 0x66);

    /// <summary>
    /// Throws when a part's function returned no node, a node of another window than the current one, a node with a parent, or the node the part goes in or
    /// one around it, so that the caller's <c>catch</c> makes the error node.
    /// </summary>
    /// <param name="tree">The tree the part is made in.</param>
    /// <param name="element">What the function returned.</param>
    /// <param name="message">The message of the exception.</param>
    /// <param name="container">The node the part goes in, when the function can be called before that node has a parent: a list's box
    /// (Issue #1167). None checks nothing: a node around the part has a parent by then.</param>
    /// <exception cref="InvalidOperationException">The node cannot be put in the part's place.</exception>
    internal static void Verify(UiTree tree, Element element, string message, NodeHandle container = default)
    {
        if (!element.IsIn(tree.CurrentWindow) || !tree.Nodes.GetRef(element.Node).Parent.IsNone)
        {
            throw new InvalidOperationException(message);
        }

        if (!container.IsNone && tree.WouldCycle(container, element.Node))
        {
            throw new InvalidOperationException("A part cannot be the node it goes in, or a node around that one.");
        }
    }

    /// <summary>
    /// Reports the exception of a part's function with the source <see cref="ExceptionSource.Build"/>, and makes the node that
    /// stands in for the part, owned by the current scope. Call it with the part's window as <see cref="UiWindow.Current"/>.
    /// </summary>
    /// <param name="tree">The tree the part is made in.</param>
    /// <param name="exception">What the function threw, or what <see cref="Verify"/> threw.</param>
    /// <param name="owner">The name of the scope that made the block the part belongs to.</param>
    /// <returns>The node.</returns>
    internal static Element Create(UiTree tree, Exception exception, string? owner)
    {
        ErrorReporting.Report(exception, ExceptionSource.Build, owner);
        if (ErrorReporting.IsDebug)
        {
            return Elements
                .Box(Elements.Text(exception.GetType().FullName + ": " + exception.Message).Foreground(Foreground))
                .Background(Background)
                .Padding(4);
        }

        NodeHandle node = tree.CreateNode(new LayoutStyle { Hidden = true });
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node))
            {
                tree.Remove(node);
            }
        });
        return new Element(tree, node);
    }
}
