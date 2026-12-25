using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A tree's checks, which of its items can be chosen, what invokes them, and whether the ancestors of the first row stay (design §13.1,
/// "The list and data group", "Tree").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
public sealed record TreeOptions<T, TKey>
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TreeOptions";
        }

        var text = RecordText.Begin("TreeOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the keys of the checked nodes, which the app keeps; <see langword="null"/>, the default, for a tree with no checks. With
    /// it, each row's look gets the node's check, a node the look marks with <see cref="Primitive.TreeCheck"/> is the row's check box,
    /// and Space toggles the focused row's check (Control and Space still select). The tree writes a new set at each toggle,
    /// with the comparer of the set it copies when that is a <see cref="HashSet{T}"/>. While
    /// <see cref="LinkChecks"/> is set, a node that can be chosen (<see cref="IsEnabled"/>) with children read that can is checked
    /// when all of those are, unchecked when none is and none is mixed, and mixed otherwise; its key is in the set when it is checked.
    /// A node that cannot be chosen, and one whose children read all cannot, has its own key's check. A node's children read for the
    /// first time while its key is in the set are added to it, those that can be chosen, under a node that can.
    /// </summary>
    public Signal<IReadOnlySet<TKey>>? Checked { get; init; }

    /// <summary>
    /// Gets a value indicating whether a node's check and its descendants' go together (design §13.1, round 1's question 13): a toggle
    /// sets the node and every node below it that the tree has read and that can be chosen, through nodes that can, and the ancestors
    /// follow; a node that cannot be chosen keeps its check (Ant Design's tree); <see langword="true"/> by default.
    /// Without it, each node's check is its key's in <see cref="Checked"/>, and is never mixed.
    /// </summary>
    public bool LinkChecks { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the ancestors of the row at the start of the viewport stay there, by their levels, while their
    /// descendants scroll under them (design §13.1, round 2's question 10); <see langword="false"/> by default. A press on a row that
    /// stays scrolls to its node.
    /// </summary>
    public bool StickyAncestors { get; init; }

    /// <summary>
    /// Gets whether an item can be chosen; <see langword="null"/>, the default, lets every item be chosen. A row that cannot is
    /// disabled, and the keys pass over it. With linked checks, a change of what the function returns for a node read, when it reads a
    /// signal, works the nodes' checks out again; the set of <see cref="Checked"/> is not written.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets what invokes an item (design §13.1, "Invoking"): as in a list box; <see langword="null"/>, the default, for nothing, when a
    /// double click on a node with children opens or closes it, and Enter goes on to the tree's ancestors.
    /// </summary>
    public Action<TKey>? OnInvoke { get; init; }

    /// <summary>
    /// Gets how the tree makes its rows; <see langword="null"/> for the defaults. The tree sets the options'
    /// <see cref="VirtualOptions.StickyParent"/>, <see cref="VirtualOptions.AccessibleParent"/>,
    /// <see cref="VirtualOptions.AccessibleItem"/>, <see cref="VirtualOptions.AccessiblePlace"/>, and
    /// <see cref="VirtualOptions.AccessibleCount"/> itself, in place of these.
    /// </summary>
    public VirtualOptions? Virtual { get; init; }

    /// <summary>
    /// Gets when the tree's scroll bars show, how thick they are, and what draws them (design §13.1, "The parts that take scroll
    /// bars"); <see langword="null"/> for the defaults, which follow the OS and draw nothing. The tree puts them over its box with
    /// <see cref="Primitive.ScrollBars"/>; a theme passes its own, such as Fluent's.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets a value indicating whether what invokes a node, Enter and a click on its row, toggles its check instead, as a tree select
    /// that chooses many does (design §13.1, "ツリーから選ぶ Select"); it needs <see cref="Checked"/>.
    /// </summary>
    internal bool InvokeToggles { get; init; }

    /// <summary>
    /// Gets a node's check worked out by the tree's owner in place of the tree, from <see cref="Checked"/>: a tree select that shows the
    /// nodes a search keeps links the checks over the whole tree, not over the nodes it shows (design §13.1, "ツリーから選ぶ Select").
    /// It comes with <see cref="ToggleCheck"/>.
    /// </summary>
    internal Func<TKey, CheckState>? CheckOf { get; init; }

    /// <summary>
    /// Gets what toggles a node's check in place of the tree, with <see cref="CheckOf"/>.
    /// </summary>
    internal Action<TKey>? ToggleCheck { get; init; }

    /// <summary>
    /// Gets a value indicating whether the tree's rows take no focus and its keys come from the node that holds it, through the tree's
    /// <c>ActOutside</c>: a tree select whose box takes the search (design §13.1, "ツリーから選ぶ Select"; Issue #1595's decision 14).
    /// </summary>
    internal bool KeysOutside { get; init; }

    /// <summary>
    /// Gets what is called when the row Tab stops at changes, the active row of a tree whose keys come from outside.
    /// </summary>
    internal Action? StopChanged { get; init; }
}
