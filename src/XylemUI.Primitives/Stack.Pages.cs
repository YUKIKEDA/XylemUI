using System.Numerics;
using System.Runtime.CompilerServices;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// The children of a stack as a tab overview sees them (design §13.1, "タブの一覧"): which were made, and showing one at a time for
/// its picture while its scope stays paused.
/// </summary>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
internal interface IStackPages<TKey>
    where TKey : notnull
{
    /// <summary>
    /// Gets the stack's box, whose size the pictures take their ratio from.
    /// </summary>
    NodeHandle Box { get; }

    /// <summary>
    /// Gets a value indicating whether one child gives way to another with a motion, or a swipe moves two of them: none of them is
    /// still.
    /// </summary>
    bool IsMoving { get; }

    /// <summary>
    /// Gets the key of the child shown.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether a child is shown.</returns>
    bool TryGetShown(out TKey key);

    /// <summary>
    /// Returns whether the child of a key was made: its key was selected once, or a swipe showed it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether it was made.</returns>
    bool HasPage(TKey key);

    /// <summary>
    /// Shows or hides the child of a key in the layout alone: its scope, the focus, and the child shown stay as they are.
    /// </summary>
    /// <param name="key">The key of a child that was made.</param>
    /// <param name="inLayout">Whether the layout takes it.</param>
    void SetInLayout(TKey key, bool inLayout);

    /// <summary>
    /// Gives the focus to the child shown, as a set of tabs does when its tab is selected: the node in it that had the focus last,
    /// else its first node that can take the focus.
    /// </summary>
    void FocusShown();
}

/// <summary>
/// The stacks of a window by the signal of the key they show, for a tab overview to find the one its tabs' content is in (design
/// §13.1, "タブの一覧"; question 1 of the overview, https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7934101357).
/// </summary>
internal sealed class StackPages
{
    private static readonly ConditionalWeakTable<UiTree, StackPages> Tables = [];

    private readonly Dictionary<NodeHandle, (object Selected, object Stack)> _stacks = [];

    private StackPages() { }

    /// <summary>
    /// Takes in a stack until the current scope ends.
    /// </summary>
    /// <param name="tree">The stack's tree.</param>
    /// <param name="box">The stack's box.</param>
    /// <param name="selected">The signal of the key it shows.</param>
    /// <param name="stack">The stack.</param>
    public static void Add(UiTree tree, NodeHandle box, object selected, object stack)
    {
        StackPages table = Tables.GetValue(tree, static _ => new StackPages());
        table._stacks[box] = (selected, stack);
        Scope.OnCleanup(() => _ = table._stacks.Remove(box));
    }

    /// <summary>
    /// Finds the first stack in the tree's order below a node that shows the key of a signal and that no node up to that one hides
    /// (question 8 of the overview, https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7934141903).
    /// </summary>
    /// <typeparam name="TKey">The type of the key.</typeparam>
    /// <param name="tree">The tree.</param>
    /// <param name="root">The node; whether it is hidden itself does not matter.</param>
    /// <param name="selected">The signal.</param>
    /// <returns>The stack, or <see langword="null"/> when there is none.</returns>
    public static IStackPages<TKey>? Find<TKey>(UiTree tree, NodeHandle root, object selected)
        where TKey : notnull
    {
        if (!Tables.TryGetValue(tree, out StackPages? table))
        {
            return null;
        }

        IStackPages<TKey>? found = null;
        foreach (KeyValuePair<NodeHandle, (object Selected, object Stack)> pair in table._stacks)
        {
            if (
                ReferenceEquals(pair.Value.Selected, selected)
                && pair.Value.Stack is IStackPages<TKey> stack
                && IsShownBelow(tree, pair.Key, root)
                && (found is null || IsBefore(tree, pair.Key, found.Box))
            )
            {
                found = stack;
            }
        }

        return found;
    }

    private static bool IsShownBelow(UiTree tree, NodeHandle node, NodeHandle root)
    {
        if (!tree.Nodes.IsAlive(node))
        {
            return false;
        }

        for (NodeHandle at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (at == root)
            {
                return true;
            }

            if (tree.Nodes.GetRef(at).HidesSubtree)
            {
                return false;
            }
        }

        return false;
    }

    // Whether a node comes before another in the tree's order, both below one node.
    private static bool IsBefore(UiTree tree, NodeHandle node, NodeHandle other)
    {
        int depth = DepthOf(tree, node);
        int otherDepth = DepthOf(tree, other);
        NodeHandle a = node;
        NodeHandle b = other;
        for (int i = depth; i > otherDepth; i--)
        {
            a = tree.Nodes.GetRef(a).Parent;
        }

        for (int i = otherDepth; i > depth; i--)
        {
            b = tree.Nodes.GetRef(b).Parent;
        }

        // One holds the other: the outer one comes first.
        if (a == b)
        {
            return depth < otherDepth;
        }

        while (tree.Nodes.GetRef(a).Parent != tree.Nodes.GetRef(b).Parent)
        {
            (a, b) = (tree.Nodes.GetRef(a).Parent, tree.Nodes.GetRef(b).Parent);
        }

        for (NodeHandle at = tree.Nodes.GetRef(a).NextSibling; !at.IsNone; at = tree.Nodes.GetRef(at).NextSibling)
        {
            if (at == b)
            {
                return true;
            }
        }

        return false;
    }

    private static int DepthOf(UiTree tree, NodeHandle node)
    {
        int depth = 0;
        for (NodeHandle at = tree.Nodes.GetRef(node).Parent; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            depth++;
        }

        return depth;
    }
}

/// <content>
/// The stack as a tab overview sees it (design §13.1, "タブの一覧").
/// </content>
public static partial class Primitive
{
    /// <content>
    /// The children shown one at a time for their pictures.
    /// </content>
    internal sealed partial class StackState<T, TKey> : IStackPages<TKey>
    {
        /// <inheritdoc/>
        public NodeHandle Box => Element.Node;

        /// <inheritdoc/>
        public bool IsMoving => _leaving is not null || _swiper is { Active: true };

        /// <inheritdoc/>
        public bool TryGetShown(out TKey key)
        {
            key = _shown is { } shown ? shown.Key : default!;
            return _shown is not null;
        }

        /// <inheritdoc/>
        public bool HasPage(TKey key) => _children.ContainsKey(key);

        /// <inheritdoc/>
        public void SetInLayout(TKey key, bool inLayout)
        {
            Child child = _children[key];

            // A child that left with a motion is wholly out; one that enters again starts from nothing whatever its presence is.
            if (inLayout && _presence is not null && child != _shown)
            {
                _tree.SetPresence(child.Panel, 1, _motion, Vector2.One);
            }

            SetHidden(child.Panel, hidden: !inLayout);
        }

        /// <inheritdoc/>
        public void FocusShown()
        {
            if (_shown is { } shown)
            {
                _focusOnShow = true;
                TakeFocus(shown);
            }
        }
    }
}
