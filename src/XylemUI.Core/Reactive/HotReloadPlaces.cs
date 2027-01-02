using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// What a hot reload's rebuild puts back that is no signal (design §2.13, "フォーカス、キャレット、スクロール", row H1c): the node with the
/// focus, the scroll positions, and the state of the nodes that keep their own (a text field's caret and selection). Before the
/// rebuild each is found by its place in the window's tree: the child's order under its parent, and a row of a list by its item's
/// key. After the rebuild a node at the same place takes the value back when it is of the same kind: it can take the focus, it
/// scrolls, or it keeps state of the same type. A part added before shifts the places after it, so their values are not put back,
/// as Flutter matches a widget at the same place by its type and key (<c>Widget.canUpdate</c>).
/// </summary>
/// <remarks>
/// Only under <see cref="KeptSignals.IsActive"/>, or, for the rows, while the developer tools run: the callers test it, so NativeAOT leaves
/// this class out.
/// </remarks>
internal static class HotReloadPlaces
{
    // The rows a table has at least before it drops those that are gone, so that a list that is scrolled looks for them seldom.
    private const int FewRows = 1024;

    // The rows' nodes of each tree with their items' keys, and the nodes that keep their own state; a node that is gone is dropped
    // when a rebuild reads them, and a row's also when the table has twice the rows it kept.
    private static readonly ConditionalWeakTable<UiTree, RowTable> Rows = [];
    private static readonly ConditionalWeakTable<UiTree, Dictionary<NodeHandle, IKeptNodeState>> States = [];

    /// <summary>
    /// Records that a node is the root of a list's row, with its item's key and the copy of the items it is in (a ring).
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The row's node.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="copy">The copy of the items; 0 outside a ring.</param>
    internal static void MarkRow(UiTree tree, NodeHandle node, object key, int copy)
    {
        RowTable rows = Rows.GetOrCreateValue(tree);
        if (rows.Count >= rows.Full)
        {
            Drop(tree, rows);
            rows.Full = Math.Max(FewRows, rows.Count * 2);
        }

        rows[node] = new Row(key, copy);
    }

    /// <summary>
    /// Gets a value indicating whether the lists record their rows: a hot reload or the developer tools look for them.
    /// </summary>
    internal static bool KeepsRows => KeptSignals.IsActive || CreationPlaces.IsActive;

    /// <summary>
    /// Returns the item of a node that is a list's row.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <returns>The item, or <see langword="null"/> when the node is no row.</returns>
    internal static Row? RowOf(UiTree tree, NodeHandle node) =>
        Rows.TryGetValue(tree, out RowTable? rows) && rows.TryGetValue(node, out Row row) ? row : null;

    /// <summary>
    /// Records a node's own state, which a rebuild saves and gives to the node at the same place, when it keeps state of the same type.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <param name="state">The state.</param>
    internal static void Keep(UiTree tree, NodeHandle node, IKeptNodeState state) => States.GetOrCreateValue(tree)[node] = state;

    /// <summary>
    /// Reads what a window's tree puts back after its rebuild, under the root's node.
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    /// <param name="root">The root's node, under which the places are read.</param>
    /// <returns>The values with their places.</returns>
    internal static Saved Save(UiTree tree, NodeHandle root)
    {
        Dictionary<NodeHandle, Row> rows = Rows.GetOrCreateValue(tree);
        Drop(tree, rows);
        var saved = new Saved();
        NodeHandle focused = tree.WindowOfPart(root).Focus.Focused;
        if (!focused.IsNone && tree.Nodes.IsAlive(focused) && tree.IsInSubtree(focused, root))
        {
            saved.Focus = PlaceOf(tree, rows, root, focused);
        }

        var pending = new Stack<NodeHandle>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            NodeHandle node = pending.Pop();
            if (tree.ScrollStateOf(node) is { } scroll && scroll.OffsetValue != Vector2.Zero)
            {
                saved.Scrolls.Add((PlaceOf(tree, rows, root, node), scroll.OffsetValue));
            }

            for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                pending.Push(child);
            }
        }

        if (States.TryGetValue(tree, out Dictionary<NodeHandle, IKeptNodeState>? states))
        {
            Drop(tree, states);
            foreach ((NodeHandle node, IKeptNodeState state) in states)
            {
                if (tree.IsInSubtree(node, root) && state.Save() is { } value)
                {
                    saved.States.Add((PlaceOf(tree, rows, root, node), state.GetType(), value));
                }
            }
        }

        return saved;
    }

    /// <summary>
    /// Puts the scroll positions back at their places under the rebuilt root's node, before the frame that makes the rows of a
    /// virtualized list at them: the focus and the caret of a row that was scrolled to are put back after that frame. A place that
    /// has no node, or a node that does not scroll, is left as the rebuild made it.
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    /// <param name="root">The rebuilt root's node.</param>
    /// <param name="saved">What <see cref="Save"/> read before the rebuild.</param>
    internal static void RestoreScrolls(UiTree tree, NodeHandle root, Saved saved)
    {
        Dictionary<NodeHandle, Row> rows = Rows.GetOrCreateValue(tree);
        foreach ((Step[] place, Vector2 offset) in saved.Scrolls)
        {
            if (Find(tree, rows, root, place) is { IsNone: false } node && tree.ScrollStateOf(node) is { } scroll)
            {
                scroll.MoveTo(offset, ScrollSource.App);
            }
        }
    }

    /// <summary>
    /// Puts the focus and the nodes' own state back at their places under the rebuilt root's node, after the frame that followed
    /// <see cref="RestoreScrolls"/>. The caller runs a frame after it, in which a focus or a caret brings its node into view, and puts
    /// the scroll positions back again after that frame. A place that has no node, or a node of another kind, is left as the rebuild
    /// made it.
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    /// <param name="root">The rebuilt root's node.</param>
    /// <param name="saved">What <see cref="Save"/> read before the rebuild.</param>
    internal static void RestoreFocusAndStates(UiTree tree, NodeHandle root, Saved saved)
    {
        Dictionary<NodeHandle, Row> rows = Rows.GetOrCreateValue(tree);
        if (saved.Focus is { } focus && Find(tree, rows, root, focus) is { IsNone: false } focused && tree.WindowOfPart(root).Focus.CanFocus(focused))
        {
            _ = tree.WindowOfPart(root).Focus.Focus(focused);
        }

        if (States.TryGetValue(tree, out Dictionary<NodeHandle, IKeptNodeState>? states))
        {
            foreach ((Step[] place, Type type, object value) in saved.States)
            {
                if (
                    Find(tree, rows, root, place) is { IsNone: false } node
                    && states.TryGetValue(node, out IKeptNodeState? state)
                    && state.GetType() == type
                )
                {
                    state.Restore(value);
                }
            }
        }
    }

    // The steps from the root's node down to the node: a row's node by its item's key, any other node by its order under its parent.
    private static Step[] PlaceOf(UiTree tree, Dictionary<NodeHandle, Row> rows, NodeHandle root, NodeHandle node)
    {
        var steps = new List<Step>();
        for (NodeHandle at = node; at != root; at = tree.Nodes.GetRef(at).Parent)
        {
            if (rows.TryGetValue(at, out Row row))
            {
                steps.Add(new Step(-1, row));
                continue;
            }

            int index = 0;
            NodeHandle parent = tree.Nodes.GetRef(at).Parent;
            for (NodeHandle child = tree.Nodes.GetRef(parent).FirstChild; child != at; child = tree.Nodes.GetRef(child).NextSibling)
            {
                index++;
            }

            steps.Add(new Step(index, default));
        }

        steps.Reverse();
        return [.. steps];
    }

    private static NodeHandle Find(UiTree tree, Dictionary<NodeHandle, Row> rows, NodeHandle root, Step[] place)
    {
        NodeHandle at = root;
        foreach (Step step in place)
        {
            NodeHandle child = tree.Nodes.GetRef(at).FirstChild;
            for (int index = 0; !child.IsNone; index++, child = tree.Nodes.GetRef(child).NextSibling)
            {
                if (step.Index < 0 ? rows.TryGetValue(child, out Row row) && row.Equals(step.Row) : index == step.Index)
                {
                    break;
                }
            }

            if (child.IsNone)
            {
                return default;
            }

            at = child;
        }

        return at;
    }

    private static void Drop<T>(UiTree tree, Dictionary<NodeHandle, T> nodes)
    {
        List<NodeHandle>? gone = null;
        foreach (NodeHandle node in nodes.Keys)
        {
            if (!tree.Nodes.IsAlive(node))
            {
                (gone ??= []).Add(node);
            }
        }

        if (gone is not null)
        {
            foreach (NodeHandle node in gone)
            {
                _ = nodes.Remove(node);
            }
        }
    }

    /// <summary>
    /// What a window's tree puts back after its rebuild.
    /// </summary>
    internal sealed class Saved
    {
        /// <summary>
        /// Gets or sets the place of the node with the focus; <see langword="null"/> when the window's root has none.
        /// </summary>
        public Step[]? Focus { get; set; }

        /// <summary>
        /// Gets the places of the nodes that are scrolled, with their positions.
        /// </summary>
        public List<(Step[] Place, Vector2 Offset)> Scrolls { get; } = [];

        /// <summary>
        /// Gets the places of the nodes that keep their own state, with the state's type and the saved value.
        /// </summary>
        public List<(Step[] Place, Type Type, object Value)> States { get; } = [];
    }

    // The rows of a tree, and how many there may be before those that are gone are dropped.
    private sealed class RowTable : Dictionary<NodeHandle, Row>
    {
        public int Full { get; set; } = FewRows;
    }

    /// <summary>
    /// A step of a place: the order under the parent, or, with an index below 0, a row's item.
    /// </summary>
    /// <param name="Index">The order under the parent; -1 for a row.</param>
    /// <param name="Row">The row's item.</param>
    internal readonly record struct Step(int Index, Row Row)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Step";
            }

            var text = RecordText.Begin("Step");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    /// <summary>
    /// A row's item: its key and the copy of the items it is in.
    /// </summary>
    /// <param name="Key">The item's key.</param>
    /// <param name="Copy">The copy of the items; 0 outside a ring.</param>
    internal readonly record struct Row(object? Key, int Copy)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Row";
            }

            var text = RecordText.Begin("Row");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}

/// <summary>
/// State that a node keeps of its own, outside signals, which a hot reload's rebuild gives to the node at the same place (design
/// §2.13, "フォーカス、キャレット、スクロール"): a text field's caret and selection.
/// </summary>
internal interface IKeptNodeState
{
    /// <summary>
    /// Reads the state, before a rebuild.
    /// </summary>
    /// <returns>The value; <see langword="null"/> when there is nothing to put back.</returns>
    object? Save();

    /// <summary>
    /// Takes a value that <see cref="Save"/> of a state of the same type read, after a rebuild; a value that does not fit now (a
    /// selection past the end of the text) is cut to fit.
    /// </summary>
    /// <param name="value">The value.</param>
    void Restore(object value);
}
