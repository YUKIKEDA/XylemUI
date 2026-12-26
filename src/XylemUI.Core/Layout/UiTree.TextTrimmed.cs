namespace XylemUI;

/// <content>
/// Whether the text leaves of a subtree were trimmed (design §4.13, "Whether it was trimmed"): the tree counts the leaves whose last
/// committed lines were, and writes the trimmed states again only after a change that can change them.
/// </content>
internal sealed partial class UiTree
{
    private readonly Dictionary<NodeHandle, TextTrimmedState> _textTrimmedStates = [];

    // The leaves whose last committed lines were trimmed, whether a change since the last write can change a state's value, and
    // whether a state was left unwritten while its node was not laid out.
    private int _trimmedLeaves;
    private bool _trimmedChanged;
    private bool _trimmedPending;

    /// <summary>
    /// Gets the number of text leaves whose last committed lines were trimmed: tests check that a freed leaf takes itself out.
    /// </summary>
    internal int TrimmedLeaves => _trimmedLeaves;

    /// <summary>
    /// Gets the number of nodes the trimmed states were computed from (design §4.13, "How it is computed"): tests check that a frame
    /// with no change walks none.
    /// </summary>
    internal long TrimmedNodesWalked { get; private set; }

    /// <summary>
    /// Attaches a trimmed state to a node, in place of the one it had; a state attached to another node is moved here (design
    /// §4.13). A node already laid out writes the state here, since no layout pass may run to write it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="state">The state.</param>
    internal void SetTextTrimmedState(NodeHandle node, TextTrimmedState state)
    {
        UiThread.VerifyAccess();
        _ = Nodes.GetRef(node);
        if (state.Tree is { } previousTree && previousTree.Nodes.IsAlive(state.Node))
        {
            _ = previousTree._textTrimmedStates.Remove(state.Node);
            if (KeptSignals.IsActive && (previousTree != this || state.Node != node))
            {
                NodeHandle from = state.Node;
                HotReloadKeys.NoteMove(() =>
                {
                    if (previousTree.Nodes.IsAlive(from))
                    {
                        previousTree.SetTextTrimmedState(from, state);
                    }
                });
            }
        }

        if (_textTrimmedStates.Remove(node, out TextTrimmedState? replaced) && replaced != state)
        {
            replaced.Detach();
        }

        _textTrimmedStates[node] = state;
        state.Attach(this, node);
        if (Nodes.GetRef(node).Layout.WasLaidOut)
        {
            ReactiveRuntime.EnterBatch();
            try
            {
                state.Publish(HasTrimmedLeaf(node));
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }
        else
        {
            state.Pending = true;
            _trimmedPending = true;
        }
    }

    /// <summary>
    /// Notes that a text leaf's committed lines became trimmed or stopped being (design §4.13, cause 1).
    /// </summary>
    /// <param name="trimmed">Whether they are trimmed now.</param>
    internal void NoteLeafTrimmed(bool trimmed)
    {
        _trimmedLeaves += trimmed ? 1 : -1;
        _trimmedChanged = true;
    }

    /// <summary>
    /// Notes that children were put in or taken out, or that a node was hidden or shown: while a leaf is trimmed, a state's subtree
    /// may hold it now or no longer (design §4.13, cause 3). With no trimmed leaf, nothing is noted.
    /// </summary>
    internal void NoteTrimmedSubtreeChanged()
    {
        if (_trimmedLeaves > 0)
        {
            _trimmedChanged = true;
        }
    }

    // A node freed: its leaf's trimmed lines no longer count (cause 2), and its state is detached, keeping its value.
    private void FreeTrimmed(NodeHandle node, TextLeaf? leaf)
    {
        if (leaf is { IsTrimmed: true })
        {
            leaf.IsTrimmed = false;
            NoteLeafTrimmed(false);
        }

        if (_textTrimmedStates.Count > 0 && _textTrimmedStates.Remove(node, out TextTrimmedState? state))
        {
            state.Detach();
        }
    }

    // Whether the trimmed states have something to write after a layout pass (PublishLayoutValues).
    private bool TrimmedToPublish => _textTrimmedStates.Count > 0 && (_trimmedChanged || _trimmedPending);

    // Writes each state again after a change, from its subtree; a state whose node is not laid out keeps its value and is written
    // when its node is (design §4.13, "How it is computed").
    private void PublishTrimmed()
    {
        bool changed = _trimmedChanged;
        _trimmedChanged = false;
        _trimmedPending = false;
        foreach (KeyValuePair<NodeHandle, TextTrimmedState> pair in _textTrimmedStates)
        {
            TextTrimmedState state = pair.Value;
            if (!changed && !state.Pending)
            {
                continue;
            }

            if (Nodes.IsAlive(pair.Key) && Nodes.GetRef(pair.Key).Layout.WasLaidOut)
            {
                state.Pending = false;
                state.Publish(HasTrimmedLeaf(pair.Key));
            }
            else
            {
                state.Pending = true;
                _trimmedPending = true;
            }
        }
    }

    // Whether a text leaf of a subtree was trimmed, the hidden nodes and their subtrees left out.
    private bool HasTrimmedLeaf(NodeHandle node)
    {
        TrimmedNodesWalked++;
        ref readonly UiNode n = ref Nodes.GetRef(node);
        if (n.Layout.Style.Hidden)
        {
            return false;
        }

        if (n.Text is { IsTrimmed: true })
        {
            return true;
        }

        for (NodeHandle child = n.FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
        {
            if (HasTrimmedLeaf(child))
            {
                return true;
            }
        }

        return false;
    }
}
