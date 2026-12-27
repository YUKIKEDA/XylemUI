namespace XylemUI;

/// <summary>
/// A value of a node's layout or look that the developer tools can try (design §12.6, "動いているアプリの値を変えて試す"): how it is written as
/// text, which is how a method of the element chain takes it, and how the text goes to the node.
/// </summary>
/// <param name="name">The name: the method's of the chain.</param>
internal abstract class StyleValue(string name)
{
    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Returns the app's value: what its code wrote last, also while another is tried.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <returns>The value, or <see langword="null"/> when the app gave none.</returns>
    public abstract string? AppValueOf(UiTree tree, NodeHandle node);

    /// <summary>
    /// Shows a value in place of the app's.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <param name="text">The value.</param>
    /// <returns>The value as the tools write it.</returns>
    /// <exception cref="DevToolsException">The text is no such value, or the node takes none; nothing was written.</exception>
    public abstract string Try(UiTree tree, NodeHandle node, string text);

    /// <summary>
    /// Shows the app's value again.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <returns>Whether a value was tried.</returns>
    public abstract bool Undo(UiTree tree, NodeHandle node);

    /// <summary>
    /// Returns the call of the chain that writes a value.
    /// </summary>
    /// <param name="text">The value, as <see cref="Try"/> returned it.</param>
    /// <returns>The code.</returns>
    public abstract string CodeOf(string text);
}
