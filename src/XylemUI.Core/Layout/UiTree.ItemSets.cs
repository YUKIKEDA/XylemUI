namespace XylemUI;

/// <content>
/// The sets whose items a part counts: a menu, a radio group (design §4.4.1, "Level, place, and count"). A change of the nodes that
/// show is told to the nearest set above it alone, so that a list that scrolls beside them costs the sets nothing but the walk up from
/// the row put in or taken out; a tree with no set does not walk.
/// </content>
internal sealed partial class UiTree
{
    // The number of the last change in each set, by the set's node; null until the first. The numbers go up over all the sets.
    private Dictionary<NodeHandle, Signal<int>>? _itemSets;
    private int _itemChanges;

    /// <summary>
    /// Reads the number of the last change of which nodes show in a set and in what order, so that the reading computation runs again after
    /// the next one. A change in a set inside it is that set's own. Freeing the node forgets the set.
    /// </summary>
    /// <param name="set">The set's node.</param>
    internal void TrackItems(NodeHandle set)
    {
        _itemSets ??= [];
        if (!_itemSets.TryGetValue(set, out Signal<int>? changes))
        {
            changes = Signal.Create(0);
            _itemSets.Add(set, changes);
            InputOf(set).IsItemSet = true;
        }

        _ = changes.Get();
    }

    // Tells the nearest set, from a node up, that a node below it was put in, taken out, hidden, shown, or left out of the
    // accessibility tree. The readers may run here: the links are whole again when it is called. The walk reads a mark of each node, not
    // the table: each of the rows a list puts in walks up to the root.
    private void ItemsChanged(NodeHandle from)
    {
        if (_itemSets is not { Count: > 0 } sets)
        {
            return;
        }

        for (NodeHandle at = from; !at.IsNone; at = Nodes.GetRef(at).Parent)
        {
            if (Nodes.GetRef(at).Input is { IsItemSet: true })
            {
                _itemChanges = unchecked(_itemChanges + 1);
                sets[at].Set(_itemChanges);
                return;
            }
        }
    }
}
