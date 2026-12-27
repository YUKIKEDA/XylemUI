using System.Runtime.CompilerServices;

namespace XylemUI.TestSupport;

/// <summary>
/// Holds the nodes AccessKit would hold for an accessibility tree, and takes each update by AccessKit's rules
/// (<c>accesskit_consumer/src/tree.rs</c>, <c>State::update</c>, accesskit-v0.25.1), which end the process when an update breaks them:
/// a child whose node was never sent, a node under no parent, one node under two parents, or a focus outside the tree. Here they throw.
/// Its buffers are used again, so that a test of the steady state's allocations runs with it.
/// </summary>
internal sealed class AccessibilityConsumer : IAccessibilityBridge
{
    private readonly AccessibilityTree _tree;

    // The nodes held, those of the update being taken, and those no longer used.
    private readonly Dictionary<ulong, Held> _nodes = [];
    private readonly Dictionary<ulong, Held> _update = [];
    private readonly Stack<Held> _free = [];

    // The children the update names, and the nodes it leaves under no parent.
    private readonly HashSet<ulong> _children = [];
    private readonly HashSet<ulong> _unreachable = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessibilityConsumer"/> class with no node: the first update is the whole tree.
    /// </summary>
    /// <param name="tree">The tree, started.</param>
    public AccessibilityConsumer(AccessibilityTree tree) => _tree = tree;

    /// <summary>
    /// Gets the number of the nodes AccessKit would hold.
    /// </summary>
    public int Count => _nodes.Count;

    private ulong FocusId => (_tree.FocusNode() ?? _tree.MainWindow.Root!).Id.Value;

    /// <summary>
    /// Gives the headless apps of the test project's tests a consumer.
    /// </summary>
    [ModuleInitializer]
    public static void Install() =>
        HeadlessApp.MakeBridge = static tree =>
        {
            var consumer = new AccessibilityConsumer(tree);
            consumer.TakeWhole();
            return consumer;
        };

    /// <summary>
    /// Takes the whole tree, as the first question of assistive technology gives it, or an update after one that failed.
    /// </summary>
    public void TakeWhole()
    {
        AddTree(_tree.MainWindow.Root!);
        Take(FocusId);
    }

    /// <summary>
    /// Takes an update.
    /// </summary>
    /// <param name="sent">The id of each node sent, and the ids of its children.</param>
    /// <param name="focus">The id of the node that has the focus.</param>
    public void Take(IEnumerable<(ulong Id, ulong[] Children)> sent, ulong focus)
    {
        foreach ((ulong id, ulong[] children) in sent)
        {
            Add(id).AddRange(children);
        }

        Take(focus);
    }

    /// <inheritdoc/>
    public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes)
    {
        // As Win32Accessibility: each node as it is now, and none for a node taken away.
        foreach (AccessibilityChange change in changes)
        {
            if (change.Kind != AccessibilityChangeKind.Removed && !_update.ContainsKey(change.Id.Value) && _tree.Find(change.Id) is { } node)
            {
                Add(node);
            }
        }

        Take(FocusId);
    }

    private void AddTree(AccessibilityNode node)
    {
        Add(node);
        for (int i = 0; i < node.SentCount; i++)
        {
            AddTree(node.SentAt(i));
        }
    }

    private void Add(AccessibilityNode node)
    {
        List<ulong> children = Add(node.Id.Value);
        for (int i = 0; i < node.SentCount; i++)
        {
            children.Add(node.SentAt(i).Id.Value);
        }
    }

    private List<ulong> Add(ulong id)
    {
        if (!_nodes.TryGetValue(id, out Held? node))
        {
            node = _free.TryPop(out Held? used) ? used : new Held();
            node.Children.Clear();
        }

        node.Next.Clear();
        _update.Add(id, node);
        return node.Next;
    }

    // Takes the nodes added since the last update.
    private void Take(ulong focus)
    {
        ulong root = _tree.MainWindow.Root!.Id.Value;
        _children.Clear();
        _unreachable.Clear();
        foreach (Held node in _update.Values)
        {
            foreach (ulong child in node.Next)
            {
                Check(_children.Add(child), child, "is a child twice in one update");
                Check(_nodes.ContainsKey(child) || _update.ContainsKey(child), child, "is a child, but its node was never sent");
            }
        }

        foreach ((ulong id, Held node) in _update)
        {
            Check(id == root || _nodes.ContainsKey(id) || _children.Contains(id), id, "is sent, but is no node's child");
            foreach (ulong child in node.Children)
            {
                if (!_children.Contains(child))
                {
                    _ = _unreachable.Add(child);
                }
            }

            (node.Children, node.Next) = (node.Next, node.Children);
            _nodes[id] = node;
        }

        _update.Clear();
        foreach (ulong gone in _unreachable)
        {
            Remove(gone);
        }

        Check(_nodes.ContainsKey(focus), focus, "has the focus, but is not in the tree");
    }

    private void Remove(ulong id)
    {
        Check(_nodes.Remove(id, out Held? node), id, "is taken away twice");
        foreach (ulong child in node!.Children)
        {
            if (!_children.Contains(child))
            {
                Remove(child);
            }
        }

        _free.Push(node);
    }

    private void Check(bool holds, ulong id, string problem)
    {
        if (!holds)
        {
            AccessibilityNode? node = _tree.Find(new AccessibilityNodeId(id));
            throw new InvalidOperationException(
                $"AccessKit would end the process: node #{id} ({node?.Role} \"{node?.Name}\", {node?.TextPart}) {problem}."
            );
        }
    }

    // A node's children, and those an update gives it: the two lists change places at each, so that neither grows in the steady state.
    private sealed class Held
    {
        public List<ulong> Children { get; set; } = [];

        public List<ulong> Next { get; set; } = [];
    }
}
