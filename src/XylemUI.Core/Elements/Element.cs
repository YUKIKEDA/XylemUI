using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// A node of a window, as the component API hands it around (design §2.13, "The component API"): the window it was in and the node.
/// The functions of <see cref="Elements"/> make one; the methods of <see cref="ElementExtensions"/> set its style and return it.
/// <see langword="default"/> is no node.
/// </summary>
public readonly struct Element : IEquatable<Element>
{
    // The window the node was in when the element was made: it answers for a node that is gone, and its tree is the element's.
    private readonly UiWindow? _window;

    /// <summary>
    /// Initializes a new instance of the <see cref="Element"/> struct.
    /// </summary>
    /// <param name="tree">The tree the node is in.</param>
    /// <param name="node">The node.</param>
    /// <remarks>
    /// It stays a call: inlined wherever an app makes a part, the look at the node made the E2E binary larger (PR 2 of row RP1, Issue #1897).
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal Element(UiTree tree, NodeHandle node)
    {
        _window = tree.Nodes.IsAlive(node) ? tree.WindowOf(node) : tree.CurrentWindow;
        Node = node;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Element"/> struct for a node just made in a window.
    /// </summary>
    /// <param name="window">The window the node is in.</param>
    /// <param name="node">The node.</param>
    internal Element(UiWindow window, NodeHandle node)
    {
        _window = window;
        Node = node;
    }

    /// <summary>
    /// Gets a value indicating whether this is no node.
    /// </summary>
    public bool IsNone => _window is null;

    /// <summary>
    /// Gets the tree the node is in; <see langword="null"/> for no node.
    /// </summary>
    internal UiTree? Tree => _window?.Tree;

    /// <summary>
    /// Gets the window the node is in. An app may hold the element of a node that is gone, as a handler that awaited dispatches an
    /// action from a button that a list has taken away since: that one's window is the one it was made in.
    /// </summary>
    /// <exception cref="InvalidOperationException">This is no node (<see langword="default"/>).</exception>
    internal UiWindow Window
    {
        get
        {
            UiTree tree = TreeOrThrow();
            return tree.Nodes.IsAlive(Node) ? tree.WindowOf(Node) : _window!;
        }
    }

    /// <summary>
    /// Gets the node.
    /// </summary>
    internal NodeHandle Node { get; }

    /// <summary>
    /// Returns whether two elements are the same node of the same tree.
    /// </summary>
    /// <param name="left">One element.</param>
    /// <param name="right">The other.</param>
    /// <returns>Whether they are the same node.</returns>
    public static bool operator ==(Element left, Element right) => left.Equals(right);

    /// <summary>
    /// Returns whether two elements are not the same node of the same tree.
    /// </summary>
    /// <param name="left">One element.</param>
    /// <param name="right">The other.</param>
    /// <returns>Whether they are different nodes.</returns>
    public static bool operator !=(Element left, Element right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(Element other) => ReferenceEquals(Tree, other.Tree) && Node == other.Node;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Element other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Tree, Node);

    /// <summary>
    /// Returns whether this is a node of a window, which a part of the window can take: the scope of an element of another window goes
    /// with that one (design §2.7, "今の窓").
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsIn(UiWindow window) => _window is not null && Window == window;

    /// <summary>
    /// Returns the tree, or throws when this is no node.
    /// </summary>
    /// <returns>The tree the node is in.</returns>
    /// <exception cref="InvalidOperationException">This is no node (<see langword="default"/>).</exception>
    internal UiTree TreeOrThrow()
    {
        if (_window is null)
        {
            ThrowHelper.ThrowElementIsNoNode();
        }

        return _window.Tree;
    }
}
