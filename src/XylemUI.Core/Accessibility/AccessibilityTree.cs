using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace XylemUI;

/// <summary>
/// What the accessibility tree hands the Platform after an update (design §6): the nodes it made, changed, or took away. The
/// Platform reads the nodes, and the node that holds the focus, from the tree and never changes them (Invariant 10). A change of
/// the focus changes the Focused state of the node that had it or of the node that takes it, so it comes with the nodes; when
/// neither has a node, the window's node has the focus before and after.
/// </summary>
internal interface IAccessibilityBridge
{
    /// <summary>
    /// Takes the nodes an update made, changed, or took away, in the order of the update: a parent before the children it made.
    /// </summary>
    /// <param name="changes">The nodes and what became of each.</param>
    void NodesChanged(ReadOnlySpan<AccessibilityChange> changes);
}

/// <summary>
/// The accessibility tree of a UI tree (design §4.4.1, "The shape of P02g"): a node for each node of the UI tree that has a role,
/// under the nearest ancestor that has one, made when assistive technology first asks for it. Until then nothing is made and the
/// marks are not kept, so a window nobody reads pays for one test of <see cref="IsActive"/>. After it, a change of a node of the UI
/// tree marks it, and the stage after the layout pass (<see cref="Update"/>) makes again only the nodes the marks reach: the node
/// a mark is on, and the nearest node above it with the part of its children that the marked node's subtree gives.
/// </summary>
/// <param name="window">The window whose nodes it makes.</param>
internal sealed class AccessibilityTree(UiWindow window)
{
    // What FirstChildIn gives for a subtree that holds none of the owner's children.
    private const int NoneBelow = -2;

    private readonly UiTree _tree = window.Tree;
    private readonly Dictionary<NodeHandle, AccessibilityNode> _nodes = [];
    private readonly Dictionary<ulong, AccessibilityNode> _byId = [];

    // The nodes taken out of the tree while their nodes of the UI tree live on, hidden (design §4.4.1, "A hidden node"): each is made
    // again in its place when its node is shown, under a new id, and is dropped when its node is freed (ForgetHidden).
    private readonly Dictionary<NodeHandle, AccessibilityNode> _hidden = [];
    private readonly HashSet<NodeHandle> _marked = [];
    private readonly HashSet<NodeHandle> _markedChildren = [];
    private readonly HashSet<NodeHandle> _markedSelf = [];

    // The nodes of the UI tree whose node the next update makes under a new id (Renew).
    private readonly List<NodeHandle> _renewed = [];
    private readonly List<AccessibilityNode> _work = [];

    // The nodes whose names join their children's (AccessibilityNode.JoinsNames) that the update in progress wrote, or one of whose
    // children it wrote: their names are joined once the children are written (JoinNames).
    private readonly List<AccessibilityNode> _joins = [];

    // The parts of their children that the nodes of the work take again (row Q23): each a node of the UI tree, listed from the last
    // one of its owner (AccessibilityNode.PartHead) back. A node made again whole (AccessibilityNode.QueuedWhole) takes none.
    private readonly List<Part> _parts = [];
    private readonly List<AccessibilityNode> _partOld = [];
    private readonly List<NodeHandle> _partNew = [];
    private readonly HashSet<NodeHandle> _partKeep = [];
    private readonly HashSet<NodeHandle> _partStarts = [];
    private readonly List<AccessibilityNode> _partMade = [];
    private readonly List<AccessibilityChange> _changes = [];
    private readonly List<NodeHandle> _popupRoots = [];

    // The window's buttons that stay while a modal popup hides the window's content, as the tree was brought up to date last.
    private readonly List<KeptNode> _kept = [];

    private readonly List<NodeHandle> _found = [];

    // The children a Make or a Refresh found, copied out of _found, which each Make below it collects into again; and the children
    // a Refresh keeps. Both are kept across updates, so that a row swap allocates only the nodes it makes (Issue #1124).
    private readonly ScratchStack<NodeHandle> _children = new();
    private readonly HashSet<NodeHandle> _keep = [];
    private readonly StringBuilder _name = new();

    // A name built with a range's prefix before it (Write): the prefix is appended first, so that the name is not moved in _name.
    private readonly StringBuilder _prefixed = new();
    private readonly StringBuilder _description = new();
    private readonly StringBuilder _value = new();
    private readonly List<AccessibilityNodeId> _ids = [];

    // The nodes that hold a relation, by the node it names (design §4.4.1, "Relations"): kept while the tree is made, so that a change
    // of the node named makes the holder's node again. A list whose last holder is forgotten goes back to the pool (_listPool), so that
    // an active descendant that moves from one row to another allocates nothing (Issue #1535).
    private readonly Dictionary<NodeHandle, List<NodeHandle>> _holders = [];
    private readonly List<NodeHandle> _relationWork = [];
    private readonly HashSet<NodeHandle> _relationQueued = [];
    private readonly HashSet<NodeHandle> _relationDone = [];

    // The targets below each ancestor of a target, made once in an update that has node marks (QueueHoldersAround); and the empty
    // lists this map, the map of holders, and the map of the nodes each owner names give back, which they take again.
    private readonly Dictionary<NodeHandle, List<NodeHandle>> _below = [];
    private readonly Stack<List<NodeHandle>> _listPool = new();

    // What reads the signals of the active descendants and of the draw functions of nodes, for the nodes in the tree.
    private readonly Dictionary<NodeHandle, AccessibilityWatch> _descendantWatches = [];
    private readonly Dictionary<NodeHandle, AccessibilityWatch> _childWatches = [];

    // What a draw function of nodes is handed, and the nodes made again from it.
    private readonly AccessibleChildren _drawn = new();
    private readonly Dictionary<int, AccessibilityNode> _keyed = [];
    private readonly List<AccessibilityNode?> _made = [];
    private readonly HashSet<int> _keys = [];

    // The nodes of a list that nests its rows (design §4.4.1, "A flattened tree"): for each list's box, the nodes written for items
    // with no row, by the item's number; and the scratch of the lists being updated, by depth: a row made may hold another such list.
    private readonly Dictionary<NodeHandle, Dictionary<int, AccessibilityNode>> _outlineItems = [];
    private readonly List<OutlineScratch> _outlineScratch = [];
    private int _outlineDepth;
    private static readonly AccessibilityInfo NoItemInfo = new();

    // The nodes an owner holds in place of the node above them (AccessibleOwner; design §13.1, "列をまたぐ a11y の入れ子", question 46):
    // for each node owned, what reads its owner's signal and the owner read; for each owner read, the nodes it names, in the order they
    // were noted; and the nodes owned whose signal changed since the last update.
    private readonly Dictionary<NodeHandle, Owned> _owned = [];
    private readonly Dictionary<NodeHandle, List<NodeHandle>> _ownedBy = [];
    private readonly HashSet<NodeHandle> _ownersChanged = [];

    // The nodes of the UI tree at or above a node owned or an owner, and the window's root: which owner takes which node, and where the
    // nodes owned are, change only with a mark on one of these. Made again by the update that follows a change of them
    // (_ownedNearValid).
    private readonly HashSet<NodeHandle> _ownedNear = [];

    // The nodes an update took from one node's children and that may go under another's, with no parent until then: a node that changes
    // its owner, or is in a content that moved, keeps its id, whichever of the two parents the update reaches first.
    private readonly List<AccessibilityNode> _moving = [];
    private readonly List<AccessibilityNode> _outlineLists = [];

    // Whether a movable content was placed since the last update (design §2.7, "移せる中身").
    private bool _contentPlaced;

    private Action<NodeHandle>? _ownerChanged;

    // Whether a node named an owner once: the node of one that is freed stays with its owner's until the next update.
    private bool _hadOwned;

    private bool _ownedNearValid;

    // Whether a part taken again met a node owned, which makes its owner whole (RefreshPart).
    private bool _partMetOwned;

    // Whether the map of the targets below each ancestor holds, for each node, at least the targets below it now: false until it is
    // made, and from when the set of targets changes or a node that is or holds a target is put under a parent (Attached).
    private bool _belowValid;
    private Action? _runBuild;
    private AccessibleChildrenFunc? _building;
    private Rect _buildBounds;
    private ulong _nextId = 1;
    private int _stamp;

    // The root of the top modal popup when the tree was brought up to date last; none for none.
    private NodeHandle _topModal;

    // Whether a modal popup is open, or was at the update before: a node that moves then may be marked hidden, or no longer.
    private bool _marksMoved;

    /// <summary>
    /// Gets a value indicating whether the tree was made: assistive technology asked for it.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets the node of the window, the root; <see langword="null"/> before the tree is made.
    /// </summary>
    public AccessibilityNode? Root { get; private set; }

    /// <summary>
    /// Gets how many of the window's node's children are the window's own content; the open popups' come after them (design §4.4.1,
    /// "Behind a modal popup").
    /// </summary>
    public int ContentCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a modal popup hides the window's own content from assistive technology.
    /// </summary>
    public bool HidesContent => !_topModal.IsNone;

    /// <summary>
    /// Gets the window's minimize, maximize, and close buttons that stay while a modal popup hides the content they are in: the
    /// Platform puts them right under the window's node. Empty while <see cref="HidesContent"/> is false.
    /// </summary>
    public ReadOnlySpan<KeptNode> KeptButtons => CollectionsMarshal.AsSpan(_kept);

    /// <summary>
    /// Gets or sets the Platform that takes the changes.
    /// </summary>
    public IAccessibilityBridge? Bridge { get; set; }

    /// <summary>
    /// Gets the number of nodes the last update made again, for the tests.
    /// </summary>
    internal int LastRefreshed { get; private set; }

    /// <summary>
    /// Gets the number of nodes the last update made again whole, all their children taken again, for the tests (row Q23).
    /// </summary>
    internal int LastMadeWhole { get; private set; }

    /// <summary>
    /// Gets the number of parts of their children that the nodes of the last update took again, for the tests (row Q23): a part
    /// whose start is below another part's start of the same node is taken with it, and not counted.
    /// </summary>
    internal int LastPartsTaken { get; private set; }

    /// <summary>
    /// Gets the number of parts of their children that the last update queued, for the tests (row Q23): a node already to be made
    /// again whole queues no part.
    /// </summary>
    internal int LastPartsQueued { get; private set; }

    /// <summary>
    /// Gets the number of nodes the last update wrote again because a relation of theirs names a node it reached, changed or not,
    /// for the measurements.
    /// </summary>
    internal int LastHoldersWritten { get; private set; }

    /// <summary>
    /// Gets the number of updates that read which owner takes each node owned, for the tests: a change away from the nodes owned and
    /// their owners reads none.
    /// </summary>
    internal int OwnersRead { get; private set; }

    /// <summary>
    /// Gets the number of children taken from the buffer that Make and Refresh copy the children they find into, for the tests: 0
    /// whenever no update and no making of the tree is running, since each Make and Refresh gives back what it took.
    /// </summary>
    internal int ChildrenScratchTaken => _children.Top;

    /// <summary>
    /// Gets the number of nodes of the UI tree marked or asked to be made again (Renew) since the last update, for the tests.
    /// </summary>
    internal int MarkedCount => _marked.Count + _markedChildren.Count + _markedSelf.Count + _renewed.Count;

    /// <summary>
    /// Gets the number of times the map of the targets below each ancestor was made, for the tests.
    /// </summary>
    internal int TargetMapsMade { get; private set; }

    /// <summary>
    /// Makes the whole tree, when assistive technology first asks for it, and hands the Platform every node.
    /// </summary>
    public void Start()
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;
        _stamp++;
        foreach (KeyValuePair<NodeHandle, AccessibilityRelations> held in _tree.AccessibilityRelationHolders)
        {
            IndexRelations(held.Key, held.Value);
        }

        foreach (KeyValuePair<NodeHandle, IReadOnlySignal<Element>> owned in _tree.AccessibleOwners)
        {
            NoteOwned(owned.Key, owned.Value);
        }

        SnapshotPopupRoots();
        ReadHolders();
        Root = Make(window.Root, parent: null);
        SyncOwnedRows();
        PlaceOwned();
        JoinNames();
        RefreshHolders();
        JoinLater();
        CountContent();
        SyncKept();
        Send();
    }

    /// <summary>
    /// Ends the tree, which is not used again: no signal knows of what read it for the tree.
    /// </summary>
    internal void Stop()
    {
        foreach (AccessibilityWatch watch in _descendantWatches.Values)
        {
            watch.Stop();
        }

        foreach (AccessibilityWatch watch in _childWatches.Values)
        {
            watch.Stop();
        }

        foreach (Owned owned in _owned.Values)
        {
            owned.Watch.Stop();
        }

        _descendantWatches.Clear();
        _childWatches.Clear();
        _owned.Clear();
        IsActive = false;
    }

    /// <summary>
    /// Notes that a node holds a relation to another, once the tree is made: a change of the other makes the holder's node again.
    /// </summary>
    /// <param name="holder">The node that holds the relation.</param>
    /// <param name="target">The node it names.</param>
    public void NoteRelation(NodeHandle holder, NodeHandle target)
    {
        if (!_holders.TryGetValue(target, out List<NodeHandle>? holders))
        {
            holders = _listPool.Count > 0 ? _listPool.Pop() : [];
            _holders[target] = holders;
            _belowValid = false;
        }

        if (!holders.Contains(holder))
        {
            holders.Add(holder);
        }
    }

    /// <summary>
    /// Forgets the relations of a node that is removed, once the tree is made.
    /// </summary>
    /// <param name="holder">The node.</param>
    /// <param name="relations">Its relations.</param>
    public void ForgetRelations(NodeHandle holder, AccessibilityRelations relations)
    {
        Forget(holder, relations.LabelledBy);
        Forget(holder, relations.DescribedBy);
        Forget(holder, relations.Controls);
        Forget(holder, relations.ErrorMessage);
        Forget(holder, relations.NotedActive);
        StopWatch(_descendantWatches, holder);
    }

    /// <summary>
    /// Forgets that a node holds a relation to another, once the tree is made, unless another of its relations still names it: an
    /// error message replaced, or an active descendant moved on.
    /// </summary>
    /// <param name="holder">The node that holds the relation.</param>
    /// <param name="relations">Its relations, as they are now.</param>
    /// <param name="target">The node the relation named.</param>
    public void ForgetRelation(NodeHandle holder, AccessibilityRelations relations, NodeHandle target)
    {
        if (!relations.Names(target))
        {
            Forget(holder, target);
        }
    }

    /// <summary>
    /// Forgets a node that is removed as a node relations name, once the tree is made: the nodes that name it are marked, so that the
    /// next update hands it on no more, and nothing is kept for it.
    /// </summary>
    /// <param name="target">The node.</param>
    public void ForgetTarget(NodeHandle target)
    {
        if (_holders.Remove(target, out List<NodeHandle>? holders))
        {
            _belowValid = false;
            foreach (NodeHandle holder in holders)
            {
                MarkSelf(holder);
            }

            holders.Clear();
            _listPool.Push(holders);
        }
    }

    /// <summary>
    /// Gets the number of nodes kept for nodes of the UI tree that are hidden, for the tests and for the UI tree, which tells the tree
    /// of a freed node only when it keeps some.
    /// </summary>
    internal int HiddenCount => _hidden.Count;

    /// <summary>
    /// Drops the node kept for a node of the UI tree that is freed while it is hidden.
    /// </summary>
    /// <param name="node">The node.</param>
    public void ForgetHidden(NodeHandle node) => _ = _hidden.Remove(node);

    /// <summary>
    /// Stops the watches of a node of the UI tree that is freed, so that no signal keeps them though no update comes to take its node
    /// away.
    /// </summary>
    /// <param name="node">The node.</param>
    public void ForgetWatches(NodeHandle node)
    {
        StopWatch(_childWatches, node);
        StopWatch(_descendantWatches, node);
    }

    /// <summary>
    /// Notes the signal of a node's owner (<see cref="ElementExtensions.AccessibleOwner"/>), once the tree is made, in place of the one
    /// noted before: a watch reads it, and once the tree has its root, the nodes the owner before and the owner now hold, and the node
    /// above the node owned, take their children again.
    /// </summary>
    /// <param name="node">The node owned.</param>
    /// <param name="owner">The signal of its owner.</param>
    public void NoteOwned(NodeHandle node, IReadOnlySignal<Element> owner)
    {
        NodeHandle before = default;
        if (_owned.Remove(node, out Owned? replaced))
        {
            replaced.Watch.Stop();
            before = replaced.Read;
            Disown(node, before);
        }

        var owned = new Owned(owner);
        owned.Watch = new AccessibilityWatch(_tree, node, owned.ReadOwner(_tree), _ownerChanged ??= OwnerChanged);
        _owned[node] = owned;
        _hadOwned = true;
        _ownedNearValid = false;
        owned.Watch.Track();
        Own(node, owned.Read);
        if (Root is not null)
        {
            MarkOwnership(node, before, owned.Read);
        }
    }

    /// <summary>
    /// Forgets a node of the UI tree that is freed, as a node owned and as an owner, once the tree is made: the nodes it owned go back
    /// under the nodes above them at the next update.
    /// </summary>
    /// <param name="node">The node.</param>
    public void ForgetOwnership(NodeHandle node)
    {
        if (_owned.Remove(node, out Owned? owned))
        {
            owned.Watch.Stop();
            Disown(node, owned.Read);
            _ = _ownersChanged.Remove(node);
            _ownedNearValid = false;

            // The node goes from the children of its owner's node, which the change of the UI tree does not mark.
            if (_tree.Nodes.IsAlive(owned.Holder))
            {
                MarkChildren(owned.Holder);
                MarkClipping(owned.Holder);
            }
        }

        if (_ownedBy.Remove(node, out List<NodeHandle>? nodes))
        {
            _ownedNearValid = false;
            MarkClipping(node);
            foreach (NodeHandle held in nodes)
            {
                MarkAbove(held);
            }

            nodes.Clear();
            _listPool.Push(nodes);
        }
    }

    /// <summary>
    /// Gets the number of nodes owned that the tree keeps a watch of the owner for, for the tests.
    /// </summary>
    internal int OwnedCount => _owned.Count;

    /// <summary>
    /// Gets the number of nodes relations name that the tree keeps the holders of, for the tests.
    /// </summary>
    internal int RelationTargetCount => _holders.Count;

    /// <summary>
    /// Gets the number of empty lists the maps of holders, of targets below, and of the nodes each owner names gave back and have not
    /// taken again, for the tests.
    /// </summary>
    internal int PooledListCount => _listPool.Count;

    /// <summary>
    /// Gets the number of watches of active descendants and of draw functions the tree keeps, for the tests.
    /// </summary>
    internal int WatchCount => _descendantWatches.Count + _childWatches.Count;

    /// <summary>
    /// Carries out assistive technology's Increment on a node (design §4.4.1, "Actions other than a click"): its handler, unless it is
    /// disabled or read-only (its state, or a role whose value AccessKit shows read-only).
    /// </summary>
    /// <param name="node">The node.</param>
    public void Increment(AccessibilityNode node) => RangeHandlersOf(node)?.Increment?.Invoke();

    /// <summary>
    /// Carries out assistive technology's Decrement on a node: its handler, unless it is disabled or read-only.
    /// </summary>
    /// <param name="node">The node.</param>
    public void Decrement(AccessibilityNode node) => RangeHandlersOf(node)?.Decrement?.Invoke();

    /// <summary>
    /// Carries out a number assistive technology sets on a node that has a range (design §4.4.1, "Setting a number"): NaN is dropped,
    /// and another is brought into the range. The node's handler of a number takes it; with none, a larger number than the value
    /// calls the handler of Increment once, a smaller one that of Decrement once, and the same calls neither. A disabled or read-only
    /// node takes nothing: one whose state is read-only, or whose role AccessKit shows read-only (a meter, a scroll bar).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="value">The number.</param>
    public void SetRangeValue(AccessibilityNode node, double value)
    {
        if (double.IsNaN(value) || node.Range is not { } range || RangeHandlersOf(node) is not { } handlers)
        {
            return;
        }

        double clamped = Math.Max(range.Minimum, Math.Min(range.Maximum, value));
        if (handlers.SetRangeValue is { } set)
        {
            set(clamped);
        }
        else if (clamped > range.Value)
        {
            handlers.Increment?.Invoke();
        }
        else if (clamped < range.Value)
        {
            handlers.Decrement?.Invoke();
        }
    }

    /// <summary>
    /// Carries out assistive technology's Expand or Collapse on a node (design §4.4.1, "Opening and closing"): a popup's anchor opens or
    /// closes its popup; another node's handler is called, unless it is disabled. A node with neither drops it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="open">Whether to open it.</param>
    public void SetExpanded(AccessibilityNode node, bool open)
    {
        if (node.ChildKey is not null || !_tree.Nodes.IsAlive(node.Node) || _tree.SetPopupOpen(node.Node, open))
        {
            return;
        }

        AccessibilityHandlers? handlers = HandlersOf(node);
        (open ? handlers?.Expand : handlers?.Collapse)?.Invoke();
    }

    /// <summary>
    /// Carries out assistive technology's ScrollUp, ScrollDown, ScrollLeft, or ScrollRight on a node (design §4.4.1, "The shape of
    /// AX4"): its handler takes the unit; else a scroll container moves by an item (a line of 50) or a page (0.8 of the viewport), up
    /// and left toward the start. A disabled node and a drawn node take nothing.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="line">The direction, as the step of a line: <see cref="ScrollStep.LineUp"/>, down, left, or right.</param>
    /// <param name="unit">How far to move.</param>
    /// <param name="input">The window's input, which moves a scroll container; <see langword="null"/> before the window has one.</param>
    public void Scroll(AccessibilityNode node, ScrollStep line, SemanticsScrollUnit unit, WindowInput? input)
    {
        if (!TakesScroll(node))
        {
            return;
        }

        AccessibilityHandlers? own = _tree.AccessibilityHandlersOf(node.Node);
        Action<SemanticsScrollUnit>? handler = line switch
        {
            ScrollStep.LineUp => own?.ScrollUp,
            ScrollStep.LineDown => own?.ScrollDown,
            ScrollStep.LineLeft => own?.ScrollLeft,
            _ => own?.ScrollRight,
        };
        if (handler is not null)
        {
            handler(unit);
            return;
        }

        if (unit == SemanticsScrollUnit.Page)
        {
            line = line switch
            {
                ScrollStep.LineUp => ScrollStep.PageUp,
                ScrollStep.LineDown => ScrollStep.PageDown,
                ScrollStep.LineLeft => ScrollStep.PageLeft,
                _ => ScrollStep.PageRight,
            };
        }

        _ = input?.ScrollByStep(node.Node, line);
    }

    /// <summary>
    /// Carries out assistive technology's SetScrollOffset on a node (design §4.4.1, "The shape of AX4"): NaN is dropped; the node's
    /// handler takes the position; else a scroll container jumps there, kept in its range. A disabled node and a drawn node take
    /// nothing.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="offset">The position, in logical pixels.</param>
    /// <param name="input">The window's input, which moves a scroll container; <see langword="null"/> before the window has one.</param>
    public void SetScrollOffset(AccessibilityNode node, Vector2 offset, WindowInput? input)
    {
        if (float.IsNaN(offset.X) || float.IsNaN(offset.Y) || !TakesScroll(node))
        {
            return;
        }

        if (_tree.AccessibilityHandlersOf(node.Node)?.SetScrollOffset is { } handler)
        {
            handler(offset);
            return;
        }

        _ = input?.ScrollTo(node.Node, offset);
    }

    // Whether a node takes a scrolling request: not a drawn node, a node gone, or a node whose recorded state is disabled, the rule of
    // the other actions (HandlersOf).
    private bool TakesScroll(AccessibilityNode node) =>
        node.ChildKey is null && _tree.Nodes.IsAlive(node.Node) && (node.States & AccessibilityStates.Disabled) == 0;

    /// <summary>
    /// Marks a node of the UI tree whose change may change the accessibility tree: the update makes its node again, and takes again
    /// the part of the children of the nearest node above that its subtree gives (design §4.4.1, "How it changes"). Its callers mark
    /// only once the tree is made (<see cref="UiWindow.AccessibilityActive"/>), so that a window nobody reads keeps no marks.
    /// </summary>
    /// <param name="node">The node.</param>
    public void Mark(NodeHandle node)
    {
        if (_marked.Add(node))
        {
            window.NoteWork();
        }
    }

    /// <summary>
    /// Marks a node of the UI tree whose change may change its own node of the accessibility tree alone: a state, a value, or a scroll
    /// position, which neither makes nor takes away a node. The update makes that node again, and does not take again a part of its
    /// parent's children; a node of the UI tree with no node of its own changes nothing. Its callers mark only once the tree is made.
    /// </summary>
    /// <param name="node">The node.</param>
    public void MarkSelf(NodeHandle node)
    {
        if (_markedSelf.Add(node))
        {
            window.NoteWork();
        }
    }

    /// <summary>
    /// Marks a node of the UI tree that is drawn in another place with no layout: its own node, whose descendants' boxes count from
    /// it, or, for a node with none, the nodes its subtree gives. Its callers mark only once the tree is made.
    /// </summary>
    /// <param name="node">The node.</param>
    public void MarkMoved(NodeHandle node)
    {
        if (_nodes.ContainsKey(node))
        {
            MarkSelf(node);
        }
        else
        {
            Mark(node);
        }
    }

    /// <summary>
    /// Marks a node of the UI tree whose list of children changed: a child put under it or taken out, or a virtualized list's rows
    /// made, dropped, or laid out. The children's nodes are the children of the nearest node at or above it, which the update makes
    /// again; whether the node itself has a node does not depend on its children, so the node above that one is not made again (row
    /// AX3). A change that may also make or take away the node's own node marks it with <see cref="Mark"/>. Its callers mark only
    /// once the tree is made.
    /// </summary>
    /// <param name="node">The node.</param>
    public void MarkChildren(NodeHandle node)
    {
        if (_markedChildren.Add(node))
        {
            window.NoteWork();
        }
    }

    /// <summary>
    /// Asks that the next update make a node's node again under a new id, with its subtree, in the same place among its parent's
    /// children: the node stands for another thing now, as a calendar's cell that shows another day (design §4.4.1, "How it changes").
    /// Assistive technology then reads the change as a node that went away and another that came, not as a rename of the one it
    /// knows. A node with no node of its own, or one in a list that nests its rows, keeps its node. Its callers ask only once the tree
    /// is made.
    /// </summary>
    /// <param name="node">The node.</param>
    public void Renew(NodeHandle node)
    {
        _renewed.Add(node);
        window.NoteWork();
    }

    /// <summary>
    /// Notes that a node was put under a parent, once the tree is made: when the node is one that relations name, or holds one below
    /// it, the map of the targets below each ancestor is made again at its next use. Taking a node out needs nothing: the map then
    /// holds a target below a node it left, which only queues the target's holders for nothing, until the map is made again. The nodes
    /// around those owned are found again in the same way.
    /// </summary>
    /// <param name="child">The node put under a parent.</param>
    public void Attached(NodeHandle child)
    {
        if (_belowValid && (_holders.ContainsKey(child) || _below.ContainsKey(child)))
        {
            _belowValid = false;
        }

        // A box that holds an owner may be put into the tree after the nodes it owns named it: only the box's new parent is marked.
        if (_ownedNearValid && _ownedNear.Contains(child))
        {
            _ownedNearValid = false;
        }
    }

    /// <summary>
    /// Notes that a movable content was put in a place, once the tree is made: the next update keeps the ids of its nodes. The callers
    /// mark the children of both places.
    /// </summary>
    public void ContentPlaced() => _contentPlaced = true;

    /// <summary>
    /// Returns the node of the accessibility tree that stands for a node of the UI tree, or <see langword="null"/>.
    /// </summary>
    /// <param name="node">The node of the UI tree.</param>
    /// <returns>The node.</returns>
    public AccessibilityNode? Find(NodeHandle node) => _nodes.GetValueOrDefault(node);

    /// <summary>
    /// Returns the node that holds the focus for assistive technology: the focused node's, else its nearest ancestor's that has one,
    /// so that the focus is never on no node; <see langword="null"/> when nothing above has one (design §4.4.1, "Excluded nodes"). A
    /// focus inside an excluded node is a fault of the tree, which a Debug build reports.
    /// </summary>
    /// <returns>The node, or <see langword="null"/>.</returns>
    public AccessibilityNode? FocusNode()
    {
        NodeHandle focused = window.Focus.Focused;
        if (!_tree.Nodes.IsAlive(focused))
        {
            return null;
        }

#if DEBUG
        for (NodeHandle at = focused; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (IsExcluded(at))
            {
                Invariant.Fail(
                    "The focus is inside a node left out of the accessibility tree (AccessibilityInfo.Excluded); a decorative node holds nothing that takes the focus."
                );
            }
        }
#endif

        // The focused link of a leaf whose links take the focus holds it, not the leaf's text (design §13.1, "読み上げのフォーカス").
        int link = window.Focus.FocusedLink;
        if (link >= 0 && Find(focused) is { } text && link < text.Links.Count)
        {
            return text.Links[link];
        }

        for (NodeHandle at = focused; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (Find(at) is { } node)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the node of an id, or <see langword="null"/> when it went away.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns>The node.</returns>
    public AccessibilityNode? Find(AccessibilityNodeId id) => _byId.GetValueOrDefault(id.Value);

    /// <summary>
    /// The stage after the layout pass (design §2.10): makes again the nodes the marks reach, from the top down, and hands the
    /// Platform what changed. A frame with no mark and no popup opened or closed does nothing.
    /// </summary>
    public void Update()
    {
        if (!IsActive || Root is null)
        {
            return;
        }

        bool modalChanged = window.Popups.TopModalRoot != _topModal;
        if (modalChanged || PopupRootsChanged())
        {
            SnapshotPopupRoots();
            _ = _marked.Add(window.Root);
        }

        _marksMoved = modalChanged || HidesContent;
        if (_ownersChanged.Count > 0)
        {
            ReadOwners();
        }

        if (_marked.Count == 0 && _markedChildren.Count == 0 && _markedSelf.Count == 0 && _renewed.Count == 0)
        {
            return;
        }

        // The nodes owned are read, and placed after the work, only when a mark may change them: their number costs nothing else.
        bool ownedReached = _owned.Count > 0 && OwnedReached();
        if (ownedReached)
        {
            ReadHolders();
        }

        _stamp++;
        RenewNodes();
        foreach (NodeHandle node in _marked)
        {
            if (!_tree.Nodes.IsAlive(node))
            {
                continue;
            }

            // The node's own node is made again; the node above takes again only the part of its children that the node's subtree
            // gives (row Q23): the rest of its children cannot change with this node.
            NodeHandle parent = _tree.Nodes.GetRef(node).Parent;
            if (_nodes.TryGetValue(node, out AccessibilityNode? own))
            {
                AddWork(own);
                if (!parent.IsNone)
                {
                    AddPart(Owner(parent), node);
                }

                // The node may be below an owner's node, not the one above it in the UI tree, or may have been until now. A node in an
                // outline is placed by its list, which the part above makes again whole.
                if (_owned.Count > 0 && own is { InOutline: false, Parent: { } holder } && _tree.Nodes.IsAlive(holder.Node))
                {
                    AddWork(holder);
                }
            }
            else
            {
                AddPart(Owner(node), node);
            }

            // A node a relation names may have no node of its own, and give its leaves' text: a change below it, or a change above it
            // that hides or shows it, renames the holder. Only a tree with relations looks.
            if (_holders.Count > 0)
            {
                QueueHoldersAround(node);
            }
        }

        // A change of a list of children makes again the node that holds the children's nodes, not the one above it: the work is the
        // node's flattened children, whatever the size of the tree around it.
        foreach (NodeHandle parent in _markedChildren)
        {
            if (!_tree.Nodes.IsAlive(parent))
            {
                continue;
            }

            AddWork(Owner(parent));
            if (_holders.Count > 0)
            {
                QueueHoldersAround(parent);
            }
        }

        foreach (NodeHandle node in _markedSelf)
        {
            if (_tree.Nodes.IsAlive(node) && _nodes.TryGetValue(node, out AccessibilityNode? own))
            {
                AddWork(own);

                // The boxes of the items below a row are counted from its scroll position, and its list writes them.
                if (own.OutlineCount > own.OwnOutlineCount && _tree.Nodes.GetRef(node).Layout.Style.IsScrollContainer && IsNestedRow(node))
                {
                    AddWork(Owner(_tree.Nodes.GetRef(node).Parent));
                }
            }
        }

        _marked.Clear();
        _markedChildren.Clear();
        _markedSelf.Clear();
        _work.Sort(static (a, b) => a.Depth.CompareTo(b.Depth));
        LastRefreshed = 0;
        LastMadeWhole = 0;
        LastPartsTaken = 0;
        LastHoldersWritten = 0;
        foreach (AccessibilityNode node in _work)
        {
            if (_byId.ContainsKey(node.Id.Value))
            {
                if (node.QueuedWhole)
                {
                    Refresh(node);
                    LastMadeWhole++;
                }
                else
                {
                    RefreshParts(node);
                }

                LastRefreshed++;
            }
        }

        if (ownedReached)
        {
            SyncOwnedRows();
        }

        // A node taken from another that no node took leaves the tree. Its own may be added as it goes (LetGo), so by index.
        for (int i = 0; i < _moving.Count; i++)
        {
            AccessibilityNode node = _moving[i];
            if (node.Parent is null && _byId.ContainsKey(node.Id.Value))
            {
                RemoveTree(node);
            }
        }

        _moving.Clear();
        _contentPlaced = false;
        if (ownedReached)
        {
            PlaceOwned();
        }

        foreach (AccessibilityNode node in _work)
        {
            node.QueuedWhole = false;
            node.PartHead = -1;
        }

        _work.Clear();
        LastPartsQueued = _parts.Count;
        _parts.Clear();
        JoinNames();
        RefreshHolders();
        JoinLater();
        if (modalChanged)
        {
            Changed(Root);
        }

        if (Root.Stamp == _stamp)
        {
            CountContent();
        }

        // The window's content is hidden as one, a popup by itself or by what in it is operated (HidesItself).
        for (int i = ContentCount; modalChanged && i < Root.Children.Count; i++)
        {
            Changed(Root.Children[i]);
            ChangedOperated(Root.Children[i]);
        }

        if (HidesContent || _kept.Count > 0)
        {
            SyncKept();
        }

        Send();
    }

    // Joins the names of the children of each node queued in _joins into its name, with the node's separator, leaving out the
    // children with no name (design §4.4.1, "A row's name"): after the work, so that every child the update made or wrote has its
    // name. The name is joined in _name and copied into the node's buffer when it differs, so that a name joined makes no string (design
    // §4.4.1, "The buffer of a name"). A node renamed queues the holders of its relations before they are written (RefreshHolders), as
    // Write does.
    private void JoinNames()
    {
        foreach (AccessibilityNode node in CollectionsMarshal.AsSpan(_joins))
        {
            node.JoinQueued = false;
            if (!node.JoinsNames || !_byId.ContainsKey(node.Id.Value) || _tree.AccessibilityNameSeparatorOf(node.Node) is not { } separator)
            {
                continue;
            }

            _name.Clear();
            foreach (AccessibilityNode child in CollectionsMarshal.AsSpan(node.Children))
            {
                ReadOnlySpan<char> part = child.NameText;
                if (part.Length > 0)
                {
                    if (_name.Length > 0)
                    {
                        _ = _name.Append(separator);
                    }

                    _ = _name.Append(part);
                }
            }

            if (_name.Length == 0 ? !node.HasName : node.HasNameOf(_name))
            {
                continue;
            }

            if (_name.Length == 0)
            {
                node.Name = null;
            }
            else
            {
                node.SetName(_name);
            }

            QueueHolders(node.Node);
            Changed(node);
        }

        _joins.Clear();
    }

    // A holder that RefreshHolders wrote may be a child of a node whose name joins its children's: that node is written again in the
    // next update, as a holder renamed again after its turn is (RefreshHolders), so that a cycle of names ends.
    private void JoinLater()
    {
        foreach (AccessibilityNode node in CollectionsMarshal.AsSpan(_joins))
        {
            node.JoinQueued = false;
            MarkSelf(node.Node);
        }

        _joins.Clear();
    }

    // Queues a node whose name joins its children's to be joined once in this update.
    private void QueueJoin(AccessibilityNode node)
    {
        if (!node.JoinQueued)
        {
            node.JoinQueued = true;
            _joins.Add(node);
        }
    }

    // Makes the nodes asked for by Renew again under new ids, each in its place among its parent's children, before the marks are
    // read: a mark of the same node then finds the new node, which is written already, and the old one is not in the work. A node
    // asked for twice is made once: the second time, the node found was made in this update.
    private void RenewNodes()
    {
        foreach (NodeHandle handle in CollectionsMarshal.AsSpan(_renewed))
        {
            if (
                !_tree.Nodes.IsAlive(handle)
                || !_nodes.TryGetValue(handle, out AccessibilityNode? old)
                || old.InOutline
                || old.Parent is not { } parent
                || old.Stamp == _stamp
            )
            {
                continue;
            }

            int at = IndexOf(parent.Children, old);
            if (at < 0)
            {
                continue;
            }

            RemoveTree(old);
            parent.Children[at] = Make(handle, parent);
            Changed(parent);
        }

        _renewed.Clear();
    }

    // The nearest node of the tree at or above a node of the UI tree: the window's at the latest.
    // A node owned (AccessibleOwner) is under its owner's node.
    private AccessibilityNode Owner(NodeHandle node)
    {
        for (NodeHandle current = node; !current.IsNone; )
        {
            if (_nodes.TryGetValue(current, out AccessibilityNode? found))
            {
                return found;
            }

            NodeHandle owner = OwnerOf(current);
            current = owner.IsNone ? _tree.Nodes.GetRef(current).Parent : owner;
        }

        return Root!;
    }

    // Queues a node to be made again whole: its values, all its children, and their boxes.
    private void AddWork(AccessibilityNode node)
    {
        if (node.QueuedWhole)
        {
            return;
        }

        Enqueue(node);
        node.QueuedWhole = true;
    }

    // Queues the part of a node's children that a node of the UI tree below it gives (design §4.4.1, "How it changes", row Q23). A
    // node whose name folds its content's text, or whose role has no children, is made again whole: its name walks the content anyway.
    // A node made again whole takes no part.
    private void AddPart(AccessibilityNode owner, NodeHandle start)
    {
        if (owner.QueuedWhole)
        {
            return;
        }

        if (TakesNameFromContent(owner.Role, owner.States) || HasNoChildren(owner.Role, owner.States))
        {
            AddWork(owner);
            return;
        }

        Enqueue(owner);
        _parts.Add(new Part(start, owner.PartHead));
        owner.PartHead = _parts.Count - 1;
    }

    // Adds a node to the work once: a node in it is made whole or takes a part.
    private void Enqueue(AccessibilityNode node)
    {
        if (!node.QueuedWhole && node.PartHead < 0)
        {
            node.Depth = DepthOf(node);
            _work.Add(node);
        }
    }

    private static int DepthOf(AccessibilityNode node)
    {
        int depth = 0;
        for (AccessibilityNode? current = node.Parent; current is not null; current = current.Parent)
        {
            depth++;
        }

        return depth;
    }

    // Makes a node and its subtree, records each as added. A row of a list that nests its rows is made in its parent's outline, and
    // its box is written by the list's update (SyncOutline).
    private AccessibilityNode Make(NodeHandle handle, AccessibilityNode? parent, bool outline = false)
    {
        var id = new AccessibilityNodeId(_nextId++);
        AccessibilityNode node;
        if (_hidden.Count > 0 && _hidden.Remove(handle, out AccessibilityNode? kept))
        {
            kept.Renew(id);
            node = kept;
            node.Parent = parent;
            node.InOutline = outline;
            if (node.TextRuns is { } runs)
            {
                RenewTextRuns(runs);
            }
        }
        else
        {
            node = new AccessibilityNode(id, handle) { Parent = parent, InOutline = outline };
        }

        _nodes[handle] = node;
        _byId[node.Id.Value] = node;
        _ = Write(node);
        node.Stamp = _stamp;
        _changes.Add(new AccessibilityChange(node.Id, AccessibilityChangeKind.Added));
        _found.Clear();
        Collect(node);
        int top = _children.Top;
        try
        {
            Span<NodeHandle> children = _children.Push(_found.Count);
            CollectionsMarshal.AsSpan(_found).CopyTo(children);
            foreach (NodeHandle child in children)
            {
                // A node owned that was under the node above it until its owner's node was made comes over with its subtree, and so does
                // a node of a content that moved here.
                node.Children.Add(
                    KeepsMoved && _nodes.TryGetValue(child, out AccessibilityNode? existing) ? Adopt(existing, node) : Make(child, node)
                );
            }
        }
        finally
        {
            _children.PopTo(top);
        }

        _ = SyncLinks(node);
        _ = SyncSynthetic(node);
        _ = SyncOutline(node);
        _ = SyncActive(node);
        QueueHolders(handle);
        return node;
    }

    // Writes a node again, its children's list, and its children's boxes; records each node that changed.
    private void Refresh(AccessibilityNode node) => RefreshAll(node, Write(node));

    // Refresh after the node's values were written: changed tells whether one changed.
    private void RefreshAll(AccessibilityNode node, bool changed)
    {
        _found.Clear();
        Collect(node);
        if (!SameChildren(node))
        {
            // The children found are copied above the ones a Make below this one takes, since each Make collects into _found again.
            int top = _children.Top;
            try
            {
                Span<NodeHandle> found = _children.Push(_found.Count);
                CollectionsMarshal.AsSpan(_found).CopyTo(found);
                foreach (NodeHandle child in found)
                {
                    _ = _keep.Add(child);
                }

                foreach (AccessibilityNode old in CollectionsMarshal.AsSpan(node.Children))
                {
                    if (_keep.Contains(old.Node))
                    {
                        continue;
                    }

                    if (KeepsMoved && MayMove(old.Node))
                    {
                        LetGo(old);
                    }
                    else
                    {
                        RemoveTree(old);
                    }
                }

                node.Children.Clear();
                foreach (NodeHandle child in found)
                {
                    if (_nodes.TryGetValue(child, out AccessibilityNode? existing))
                    {
                        // A row may go from its parent item's outline to the same node's children, which own it now.
                        if (existing.Parent != node || existing.InOutline)
                        {
                            AccessibilityNode? from = existing.Parent;
                            Detach(existing);
                            if (from is { } previous)
                            {
                                Changed(previous);
                                if (previous.JoinsNames)
                                {
                                    QueueJoin(previous);
                                }
                            }

                            existing.Parent = node;
                            Moved(existing);
                        }

                        node.Children.Add(existing);
                    }
                    else
                    {
                        node.Children.Add(Make(child, node));
                    }
                }
            }
            finally
            {
                _keep.Clear();
                _children.PopTo(top);
            }

            changed = true;
        }

        foreach (AccessibilityNode child in node.Children)
        {
            _ = SetBounds(child);
        }

        if (SyncLinks(node))
        {
            changed = true;
        }

        if (SyncSynthetic(node))
        {
            changed = true;
        }

        if (SyncOutline(node))
        {
            changed = true;
        }

        if (SyncActive(node))
        {
            changed = true;
        }

        if (changed)
        {
            Changed(node);
        }
    }

    // Writes a node again and takes again the parts of its children its marks reach (design §4.4.1, "How it changes", row Q23): for
    // each part, the children that the part's subtree gave before and gives now. The same children get their boxes again; others
    // replace them in the list, in their place. A part that cannot be placed (a node of it under another node, a list that nests its
    // rows, a popup's content) makes the node again whole. A part whose start is below another part's start is taken with that
    // part: a resize marks every node whose box moved, and each of the boxes with no role on one path would walk its subtree again.
    private void RefreshParts(AccessibilityNode owner)
    {
        bool changed = Write(owner);
        _partStarts.Clear();
        for (int i = owner.PartHead; i >= 0; i = _parts[i].Previous)
        {
            _ = _partStarts.Add(_parts[i].Start);
        }

        for (int i = owner.PartHead; i >= 0; i = _parts[i].Previous)
        {
            if (_partStarts.Count > 1 && BelowAnotherPart(owner, _parts[i].Start))
            {
                continue;
            }

            LastPartsTaken++;
            switch (RefreshPart(owner, _parts[i].Start))
            {
                case PartResult.Changed:
                    changed = true;
                    break;
                case PartResult.Whole:
                    RefreshAll(owner, changed);
                    LastMadeWhole++;
                    return;
                default:
                    break;
            }
        }

        if (changed)
        {
            Changed(owner);
        }
    }

    // Whether a part's start is below the start of another part of the owner, which takes its subtree, and so this one, again: what
    // the walk up from this start checks below that start (a hidden or excluded box, a node on the way, a role) is in that subtree,
    // which the other part collects; a list's rows have a node above them, so none of their checks is on the way between the two.
    private bool BelowAnotherPart(AccessibilityNode owner, NodeHandle start)
    {
        for (NodeHandle at = _tree.Nodes.GetRef(start).Parent; !at.IsNone && at != owner.Node; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (_partStarts.Contains(at))
            {
                return true;
            }
        }

        return false;
    }

    private PartResult RefreshPart(AccessibilityNode owner, NodeHandle start)
    {
        // The part is the start's subtree. No node on the way up to the owner's node has a role or a node: the owner was the nearest
        // node when the mark was read, and a node that took a role or came out of a hidden or excluded box since was marked itself,
        // so its part holds this one (BelowAnotherPart). On the way, whatever CollectBelow skips leaves the part empty.
        // A node owned on the way, or in the part, puts the part under another node: the owner is made whole.
        bool shown = true;
        _partMetOwned = false;
        for (NodeHandle at = start; ; )
        {
            ref UiNode n = ref _tree.Nodes.GetRef(at);
            if (n.HidesSubtree || IsExcluded(at))
            {
                shown = false;
            }

            NodeHandle parent = n.Parent;
            if (parent.IsNone || (_owned.Count > 0 && _owned.ContainsKey(at)))
            {
                return PartResult.Whole;
            }

            if (_tree.VirtualHostOf(parent) is { } rows)
            {
                if (rows.HasOutline)
                {
                    return PartResult.Whole;
                }

                if (!ShowsRow(rows, at))
                {
                    shown = false;
                }
            }

            if (parent == owner.Node)
            {
                break;
            }

            at = parent;
        }

        // The children the part gives now, as Collect finds them.
        _found.Clear();
        if (shown)
        {
            if (RoleOf(start, folding: false) != SemanticsRole.None)
            {
                _found.Add(start);
            }
            else
            {
                CollectBelow(start, folding: false);
            }
        }

        // The children it gave: the nodes below the start, down to the first node on each path. When they are the children it gives
        // now, the owner's list shows it without the walk.
        _partOld.Clear();
        if (!OldAreFound(owner, start))
        {
            FindOld(start);
        }

        if (_partMetOwned)
        {
            return PartResult.Whole;
        }

        if (SamePart())
        {
            foreach (AccessibilityNode child in _partOld)
            {
                _ = SetBounds(child);
            }

            return PartResult.Same;
        }

        return SplicePart(owner, start) ? PartResult.Changed : PartResult.Whole;
    }

    // Whether the children a part gave are those it gives now, read from the owner's list, and if so adds them to the old part: the
    // nodes found stand side by side in the list, and the children on both sides of them are outside the top's subtree. The old
    // children stand side by side too, so they are these. A walk of the subtree (FindOld) answers otherwise: it cost as much as the
    // walk that finds the children now, and a relayout that moves 100 rows was a third longer than making the owner whole (PR #1265's
    // review).
    private bool OldAreFound(AccessibilityNode owner, NodeHandle top)
    {
        if (_found.Count == 0 || !_nodes.TryGetValue(_found[0], out AccessibilityNode? first))
        {
            return false;
        }

        ReadOnlySpan<AccessibilityNode> children = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(owner.Children);
        int at = IndexOf(owner.Children, first);
        int end = at + _found.Count;
        if (at < 0 || end > children.Length)
        {
            return false;
        }

        for (int i = 1; i < _found.Count; i++)
        {
            if (children[at + i].Node != _found[i])
            {
                return false;
            }
        }

        if (
            (at > 0 && MayBeBelow(children[at - 1].Node, top, owner.Node))
            || (end < children.Length && MayBeBelow(children[end].Node, top, owner.Node))
        )
        {
            return false;
        }

        for (int i = at; i < end; i++)
        {
            _partOld.Add(children[i]);
        }

        return true;
    }

    // Whether a node of the UI tree is in the subtree of a node below the owner's, or may be: a node made for no node of the UI tree
    // may be anywhere. A child of the owner whose node of the UI tree is gone is not read here: taking it out marked the children of
    // its parent, whose nearest node is the owner (the nodes between have none), and so the owner is made whole and takes no part.
    private bool MayBeBelow(NodeHandle node, NodeHandle top, NodeHandle owner)
    {
        if (node.IsNone)
        {
            return true;
        }

        for (NodeHandle at = node; !at.IsNone && at != owner; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (at == top)
            {
                return true;
            }
        }

        return false;
    }

    // Adds the first node on each path below a node of the UI tree, the node's own included, in preorder; past hidden and excluded
    // subtrees too, whose nodes go in this update. The way up from the top met no other node, so these are the owner's children.
    private void FindOld(NodeHandle at)
    {
        if (_owned.Count > 0 && _owned.ContainsKey(at))
        {
            _partMetOwned = true;
            return;
        }

        if (_nodes.TryGetValue(at, out AccessibilityNode? node))
        {
            _partOld.Add(node);
            return;
        }

        for (NodeHandle child = _tree.Nodes.GetRef(at).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            FindOld(child);
        }
    }

    private bool SamePart()
    {
        if (_partOld.Count != _found.Count)
        {
            return false;
        }

        for (int i = 0; i < _found.Count; i++)
        {
            if (_partOld[i].Node != _found[i])
            {
                return false;
            }
        }

        return true;
    }

    // Replaces the part's children in the owner's list: the nodes kept stay, the others go, the new ones are made. False, with
    // nothing changed, when the part cannot be placed.
    private bool SplicePart(AccessibilityNode owner, NodeHandle top)
    {
        // The old nodes stand side by side in the owner's list, as Collect found them in preorder.
        int at = _partOld.Count > 0 ? IndexOf(owner.Children, _partOld[0]) : InsertionIndex(owner, top);
        if (at < 0)
        {
            return false;
        }

        _partNew.Clear();
        _partNew.AddRange(_found);
        owner.Children.RemoveRange(at, _partOld.Count);
        _partKeep.Clear();
        foreach (NodeHandle handle in _partNew)
        {
            _ = _partKeep.Add(handle);
        }

        foreach (AccessibilityNode old in _partOld)
        {
            if (!_partKeep.Contains(old.Node))
            {
                RemoveTree(old);
            }
        }

        _partMade.Clear();
        foreach (NodeHandle handle in _partNew)
        {
            if (_nodes.TryGetValue(handle, out AccessibilityNode? kept))
            {
                _ = SetBounds(kept);
                _partMade.Add(kept);
            }
            else
            {
                _partMade.Add(Make(handle, owner));
            }
        }

        owner.Children.InsertRange(at, _partMade);
        _partMade.Clear();
        return true;
    }

    // Where the children of a part that gave none go: before the owner's first child after the part's subtree in preorder (one that
    // goes later in this update, in a subtree hidden or excluded, leaves the order the same); at the end when there is none. -1 when
    // it cannot be placed: the window's list with popups open, whose children come after the tree's.
    private int InsertionIndex(AccessibilityNode owner, NodeHandle top)
    {
        NodeHandle at = top;
        while (true)
        {
            while (_tree.Nodes.GetRef(at).NextSibling.IsNone)
            {
                at = _tree.Nodes.GetRef(at).Parent;
                if (at == owner.Node)
                {
                    return owner.Node == window.Root && _popupRoots.Count > 0 ? -1 : owner.Children.Count;
                }

                if (at.IsNone)
                {
                    return -1;
                }
            }

            at = _tree.Nodes.GetRef(at).NextSibling;
            int found = FirstChildIn(owner, at);
            if (found != NoneBelow)
            {
                return found;
            }
        }
    }

    // The index of the owner's first child at or below a node of the UI tree, NoneBelow when there is none, -1 when the first node
    // found is not the owner's child.
    private int FirstChildIn(AccessibilityNode owner, NodeHandle at)
    {
        if (_nodes.TryGetValue(at, out AccessibilityNode? node))
        {
            return IndexOf(owner.Children, node);
        }

        for (NodeHandle child = _tree.Nodes.GetRef(at).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            int found = FirstChildIn(owner, child);
            if (found != NoneBelow)
            {
                return found;
            }
        }

        return NoneBelow;
    }

    private static int IndexOf(List<AccessibilityNode> list, AccessibilityNode node)
    {
        ReadOnlySpan<AccessibilityNode> items = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
        for (int i = 0; i < items.Length; i++)
        {
            if (ReferenceEquals(items[i], node))
            {
                return i;
            }
        }

        return -1;
    }

    // Makes again the nodes whose relations name a node that was made, went away, or was renamed in this update, once each; a holder
    // renamed again after its turn is marked for the next update, so that a cycle of names ends.
    private void RefreshHolders()
    {
        if (_relationWork.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _relationWork.Count; i++)
        {
            NodeHandle holder = _relationWork[i];
            _ = _relationQueued.Remove(holder);
            if (!_tree.Nodes.IsAlive(holder))
            {
                continue;
            }

            if (!_relationDone.Add(holder))
            {
                MarkSelf(holder);
                continue;
            }

            if (_nodes.TryGetValue(holder, out AccessibilityNode? node))
            {
                LastHoldersWritten++;
                if (Write(node) | SyncActive(node))
                {
                    Changed(node);
                }
            }
        }

        _relationWork.Clear();
        _relationQueued.Clear();
        _relationDone.Clear();
    }

    // Queues the nodes whose relations name a node, once each, to be made again after the nodes the marks reach.
    private void QueueHolders(NodeHandle target)
    {
        if (_holders.Count > 0 && _holders.TryGetValue(target, out List<NodeHandle>? holders))
        {
            foreach (NodeHandle holder in holders)
            {
                if (_relationQueued.Add(holder))
                {
                    _relationWork.Add(holder);
                }
            }
        }
    }

    // Queues the holders of the targets at, above, or below a marked node of the UI tree: one walk up from it, probing the reverse table
    // at each node (a target at or above it, whose text the change may change), then one probe of the map of the targets below each of
    // their ancestors (targets below it, which the change may hide or show). The map is kept across updates and made again only when
    // the set of targets changed, or a node that is or holds a target was put under a parent, since it was made (Attached): an update
    // with no such change costs O(marks × depth) probes plus the holders queued, whatever the number of targets; one after such a
    // change adds O(targets × depth) once. A virtualized list's row swap whose rows hold no target keeps the map (row AX3).
    private void QueueHoldersAround(NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            QueueHolders(at);
        }

        if (!_belowValid)
        {
            MapTargetsBelow();
        }

        if (_below.TryGetValue(node, out List<NodeHandle>? targets))
        {
            foreach (NodeHandle target in targets)
            {
                QueueHolders(target);
            }
        }
    }

    // The targets below each node that is an ancestor of one: a walk up from each target. The lists of the last map go back to a pool,
    // so that making the map again allocates nothing once warm.
    private void MapTargetsBelow()
    {
        _belowValid = true;
        TargetMapsMade++;
        foreach (List<NodeHandle> old in _below.Values)
        {
            old.Clear();
            _listPool.Push(old);
        }

        _below.Clear();
        foreach (KeyValuePair<NodeHandle, List<NodeHandle>> held in _holders)
        {
            NodeHandle target = held.Key;
            if (!_tree.Nodes.IsAlive(target))
            {
                continue;
            }

            for (NodeHandle at = _tree.Nodes.GetRef(target).Parent; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
            {
                if (!_below.TryGetValue(at, out List<NodeHandle>? below))
                {
                    below = _listPool.Count > 0 ? _listPool.Pop() : [];
                    _below[at] = below;
                }

                below.Add(target);
            }
        }
    }

    private void IndexRelations(NodeHandle holder, AccessibilityRelations relations)
    {
        Index(holder, relations.LabelledBy);
        Index(holder, relations.DescribedBy);
        Index(holder, relations.Controls);
        if (!relations.ErrorMessage.IsNone)
        {
            NoteRelation(holder, relations.ErrorMessage);
        }
    }

    private void Index(NodeHandle holder, List<NodeHandle>? targets)
    {
        if (targets is not null)
        {
            foreach (NodeHandle target in targets)
            {
                NoteRelation(holder, target);
            }
        }
    }

    private void Forget(NodeHandle holder, List<NodeHandle>? targets)
    {
        if (targets is not null)
        {
            foreach (NodeHandle target in targets)
            {
                Forget(holder, target);
            }
        }
    }

    private void Forget(NodeHandle holder, NodeHandle target)
    {
        if (_holders.TryGetValue(target, out List<NodeHandle>? holders) && holders.Remove(holder) && holders.Count == 0)
        {
            _ = _holders.Remove(target);
            _listPool.Push(holders);
            _belowValid = false;
        }
    }

    private static void StopWatch(Dictionary<NodeHandle, AccessibilityWatch> watches, NodeHandle node)
    {
        if (watches.Count > 0 && watches.Remove(node, out AccessibilityWatch? watch))
        {
            watch.Stop();
        }
    }

    // Records a node as updated once in an update; a node made in this update is recorded as added already.
    private void Changed(AccessibilityNode node)
    {
        if (node.Stamp != _stamp)
        {
            node.Stamp = _stamp;
            _changes.Add(new AccessibilityChange(node.Id, AccessibilityChangeKind.Updated));
        }
    }

    // Records a node put under another (AccessibleOwner), with what is operated below it while a modal popup is open or has just
    // closed: the popup the node is in now decides whether they are marked hidden (HidesItself).
    private void Moved(AccessibilityNode node)
    {
        Changed(node);
        if (_marksMoved)
        {
            ChangedOperated(node);
        }
    }

    private void RemoveTree(AccessibilityNode node)
    {
        foreach (AccessibilityNode child in node.Children)
        {
            // A node an owner held goes to another owner, or back, in this update. A content may have moved out of what goes away, and
            // its new place may be read later in this update.
            if ((_contentPlaced || (_owned.Count > 0 && _owned.ContainsKey(child.Node))) && MayMove(child.Node))
            {
                LetGo(child);
            }
            else
            {
                RemoveTree(child);
            }
        }

        foreach (AccessibilityNode link in node.Links)
        {
            _ = _byId.Remove(link.Id.Value);
            _changes.Add(new AccessibilityChange(link.Id, AccessibilityChangeKind.Removed));
        }

        if (node.SyntheticCount > 0)
        {
            foreach (AccessibilityNode drawn in node.Synthetic)
            {
                RemoveSynthetic(drawn);
            }
        }

        // One whose node another window took is made in that window's tree.
        bool keeps =
            !node.InOutline
            && _tree.Nodes.IsAlive(node.Node)
            && _tree.WindowOf(node.Node) == window
            && _nodes.TryGetValue(node.Node, out AccessibilityNode? own)
            && own == node;
        if (node.TextRuns is { } runs)
        {
            RemoveTextRuns(runs);

            // A node kept while hidden keeps its runs, whose nodes are named again when it is shown (RenewTextRuns).
            if (!keeps)
            {
                node.TextRuns = null;
            }
        }

        if (node.OutlineCount > 0)
        {
            // The items below a row an owner held are the list's still, which places them again. Those of the node's own list go with it.
            bool held = node is { InOutline: false, ChildKey: null };
            for (int i = 0; i < node.Outline.Count; i++)
            {
                AccessibilityNode item = node.Outline[i];
                if (held && i >= node.OwnOutlineCount)
                {
                    LetGo(item);
                }
                else
                {
                    RemoveTree(item);
                }
            }

            _ = node.EndOutline(own: false, 0);
            _ = node.EndOutline(own: true, 0);
        }

        if (_nodes.TryGetValue(node.Node, out AccessibilityNode? same) && same == node)
        {
            // The nodes an owner held go back under the nodes above them at the next update, unless its node is made again.
            if (_ownedBy.Count > 0 && _ownedBy.TryGetValue(node.Node, out List<NodeHandle>? held))
            {
                foreach (NodeHandle owned in held)
                {
                    MarkAbove(owned);
                }
            }

            _ = _nodes.Remove(node.Node);
            if (_outlineItems.ContainsKey(node.Node))
            {
                ClearOwnedRows(node.Node);
                _ = _outlineItems.Remove(node.Node);
            }

            StopWatch(_childWatches, node.Node);
            StopWatch(_descendantWatches, node.Node);
            QueueHolders(node.Node);
            if (keeps)
            {
                _hidden[node.Node] = node;
            }
        }

        // A node written for an item gives its number back to the list, and is not found for the item again.
        if (
            node is { InOutline: true, ChildKey: int id }
            && _outlineItems.TryGetValue(node.Node, out Dictionary<int, AccessibilityNode>? items)
            && items.Remove(id)
        )
        {
            _tree.VirtualHostOf(node.Node)?.ReleaseOutlineId(id);
        }

        _ = _byId.Remove(node.Id.Value);
        _changes.Add(new AccessibilityChange(node.Id, AccessibilityChangeKind.Removed));
    }

    // Leaves a node with no parent until the end of the update, for another node to take. Its caller takes it out of the list it is in.
    // A node written for an item is in an outline wherever it goes, and gives its number back when none takes it.
    private void LetGo(AccessibilityNode node)
    {
        node.Parent = null;
        node.InOutline = node.ChildKey is not null;
        _moving.Add(node);
    }

    private bool SameChildren(AccessibilityNode node)
    {
        if (node.Children.Count != _found.Count)
        {
            return false;
        }

        for (int i = 0; i < _found.Count; i++)
        {
            if (node.Children[i].Node != _found[i])
            {
                return false;
            }
        }

        return true;
    }

    // Writes the values of a node from its node of the UI tree; returns whether one changed.
    private bool Write(AccessibilityNode node)
    {
        NodeHandle handle = node.Node;
        bool folding = node.Parent is not null && TakesNameFromContent(node.Parent.Role, node.Parent.States);
        SemanticsRole role = RoleOf(handle, folding);

        // The app's and the part's information are read once each: the name reads them apart (NameOf).
        AccessibilityInfo? part = _tree.PartAccessibilityOf(handle);
        AccessibilityInfo? app = _tree.AppAccessibilityOf(handle);
        AccessibilityInfo? info = app is null ? part : app.Over(part);
        AccessibilityRelations? relations = _tree.AccessibilityRelationsOf(handle);

        // A name built from text (built) is in text, _name or _prefixed, and goes to the node's buffer; one given is a string (design
        // §4.4.1, "The buffer of a name").
        string? name = NameOf(handle, app, part, role, relations, out bool built, out bool folded);
        StringBuilder text = _name;
        if (handle == window.Root && !built)
        {
            name ??= window.Title;
        }

        // A slider's thumb gives its range here, read when the node is written (design §13.1, "The selection group", "Slider").
        IAccessibilityRange? source = _tree.AccessibilityRangeOf(handle);
        if (source is not null)
        {
            if (!built)
            {
                name ??= source.Name;
            }

            if (source.NamePrefix is { } prefix && (built || name is not null))
            {
                _ = _prefixed.Clear().Append(prefix).Append(' ');
                _ = built ? _prefixed.Append(_name) : _prefixed.Append(name);
                (built, name, text) = (true, null, _prefixed);
            }
            else if (source.NamePrefix is { } alone)
            {
                name = alone;
            }
        }

        // What is chosen in a combo box the user types in, after its name: its value is the text typed (Issue #1660).
        if (info?.Chosen is { Length: > 0 } chosen && IsEditableComboBox(role, info.PartStates))
        {
            if (!built)
            {
                _ = _name.Clear().Append(name);
            }

            Append(text, chosen);
            (built, name) = (true, null);
        }

        // A node given a separator and no name joins its children's names once they are written (JoinNames): until then it keeps
        // the name it has. A node's write may change its name, so the node above that joins its children's joins them again.
        bool joins = !built && name is null && _tree.AccessibilityNameSeparatorOf(handle) is not null;
        node.JoinsNames = joins;
        if (joins)
        {
            QueueJoin(node);
        }

        if (node.Parent is { JoinsNames: true } joining)
        {
            QueueJoin(joining);
        }

        string? value = info?.Value ?? source?.ValueText ?? _tree.AccessibilityValueOf(handle);
        if (
            value is null
            && !folded
            && ShowsValueInContent(role, info?.PartStates ?? AccessibilityStates.None)
            && FoldText(_value, handle, info?.Chosen)
        )
        {
            value = Kept(_value, node.Value);
        }

        string? url = info?.Url;
        SemanticsRange? range = info?.Range ?? source?.Range;
        AccessibilityStates states = StatesOf(handle, info, range);
        string? description = relations is null ? info?.Description : DescriptionOf(info, relations, states, node.Description);
        ref UiNode n = ref _tree.Nodes.GetRef(handle);

        // A password field that shows its text scrolls by the widths of its characters, which would tell them (design §4.4.1, question
        // 9): its node does not scroll.
        bool scrolls =
            n.Layout.Style.IsScrollContainer && !(role == SemanticsRole.Edit && _tree.TextInputClientOf(handle) is { MaskedText: not null });
        Vector2 childOffset = scrolls ? -_tree.ScrollOffsetOf(handle) : Vector2.Zero;
        Size scrollRange = scrolls ? _tree.MaxScrollOffsetOf(handle) : default;

        // A box that zooms scales its children about the start of its padding box (UiTree.ScrolledPoint), and its range is the zoomed
        // content's.
        (float childScale, Vector2 childShift) = (1, Vector2.Zero);
        if (scrolls && _tree.ScrollStateOf(handle) is { ZoomValue: not 1 } zoomed)
        {
            childScale = zoomed.ZoomValue;
            childShift = _tree.ScrolledPoint(handle, Vector2.Zero) - childOffset;
            Vector2 zoomedRange = zoomed.MaxOffsetValue;
            scrollRange = new Size(zoomedRange.X, zoomedRange.Y);
        }

        Rect bounds =
            node.Parent is null ? _tree.DrawnRectOf(handle)
            : node.InOutline ? node.Bounds
            : BoundsOf(node);
        string? automationId = _tree.TestIdOf(handle);

        // The app's place and count win over a virtualized list's (design §4.4.1, "Level, place, and count"). A list that nests its
        // rows counts them in their sets: the list's functions give a row's place and the count a row's or the list's node holds.
        // The lists are looked up only when the information leaves a value out.
        (int place, int count) = _tree.AccessibilityPlaceOf(handle);
        int position = (info is { PositionInSet: > 0 } ? info.PositionInSet : place) - 1;
        int size = CountOrNone(info is { SizeOfSet: > 0 } ? info.SizeOfSet : count);
        (bool placeFromList, bool countFromList) = (false, false);
        if (position < 0 || size < 0)
        {
            IVirtualHost? rows = n.Parent.IsNone ? null : _tree.VirtualHostOf(n.Parent);
            if (rows is { HasOutline: true } && rows.IndexOf(handle, out int index))
            {
                (position, size, placeFromList, countFromList) = OutlineCounts(app, part, rows, index);
            }
            else
            {
                IVirtualHost? list = _tree.VirtualHostOf(handle);
                if (position < 0 && rows is not null && rows.IndexOf(handle, out index))
                {
                    position = index;
                }

                if (size < 0 && list is not null)
                {
                    size = list.HasOutline ? CountOrNone(list.OutlineCount(-1)) : list.Count;
                }
                else if (size < 0 && _ownedBy.Count > 0 && OwnedListOf(handle) is { } owned)
                {
                    // An owner holds the count of a list it owns, whose rows are its children (design §4.4.1, "The count on the
                    // container").
                    size = owned.HasOutline ? CountOrNone(owned.OutlineCount(-1)) : owned.Count;
                }
            }
        }

        (node.PlaceFromList, node.CountFromList) = (placeFromList, countFromList);

        // Row AX4 (design §4.4.1, "The shape of AX4"): a virtualized list's row of the role Row takes its item's index when its
        // information gives none, and a node the access key of an access text acts on takes its character when its information gives
        // none. Only a node that takes the focus can be one.
        int rowIndex = info?.Table is { RowIndex: > 0 } given ? given.RowIndex - 1 : -1;
        if (
            rowIndex < 0
            && role == SemanticsRole.Row
            && !n.Parent.IsNone
            && _tree.VirtualHostOf(n.Parent) is { } host
            && host.IndexOf(handle, out int item)
        )
        {
            rowIndex = host.RowIndexOf(item) - 1;
        }

        char? accessKey = info?.AccessKey;
        if (accessKey is null && _tree.AccessKeyOf is { } accessKeyOf)
        {
            char found = accessKeyOf(_tree, handle);
            accessKey = found == '\0' ? null : found;
        }

        bool renamed = !joins && (built ? !node.HasNameOf(text) : !node.HasNameOf(name));
        bool changed =
            node.Role != role
            || renamed
            || node.Description != description
            || node.Value != value
            || node.Url != url
            || node.States != states
            || node.Range != range
            || node.ChildOffset != childOffset
            || node.ChildScale != childScale
            || node.ChildShift != childShift
            || node.ScrollRange != scrollRange
            || node.Bounds != bounds
            || node.AutomationId != automationId
            || node.PositionInSet != position
            || node.SizeOfSet != size
            || node.RowIndex != rowIndex;
        if (renamed)
        {
            QueueHolders(handle);
        }

        node.Role = role;
        if (renamed && built)
        {
            node.SetName(text);
        }
        else if (renamed)
        {
            node.Name = name;
        }

        node.Description = description;
        node.Value = value;
        node.Url = url;

        // The values row AX1 added (design §4.4.1, "The shape AX1 adds"): a node that has none, and whose information, role, and
        // relations give none, writes none and makes no side object.
        string? roleDescription = _tree.AccessibilityRoleDescriptionOf(handle);
        if (
            node.More is not null
            || relations is not null
            || info is { GivesMore: true }
            || LiveOf(role) != SemanticsLive.Inherit
            || IsReadByItsList(node)
            || roleDescription is not null
            || accessKey is not null
        )
        {
            changed |= WriteMore(node, info, role, relations, roleDescription, (states & AccessibilityStates.Invalid) != 0);
            changed |= WriteTable(node, info, accessKey);
        }

        // Not compared: a field's placeholder comes from its options when the field is made, and the app cannot set it.
        node.Placeholder = info?.Placeholder;
        node.States = states;
        node.Range = range;
        bool moved = node.Bounds != bounds || node.ChildOffset != childOffset || node.ChildScale != childScale || node.ChildShift != childShift;
        node.ChildOffset = childOffset;
        node.ChildScale = childScale;
        node.ChildShift = childShift;
        node.ScrollRange = scrollRange;
        node.Bounds = bounds;
        node.AutomationId = automationId;
        node.PositionInSet = position;
        node.SizeOfSet = size;
        node.RowIndex = rowIndex;
        if (moved && _ownedBy.Count > 0 && _ownedBy.ContainsKey(handle))
        {
            MoveOwned(node);
        }

        // A field's runs follow its text, its layout, and its selection: a change of the text marks its leaf, a move of the selection
        // marks the field's own node (design §4.4.1, "The shape P02g2 adds").
        changed |= SyncTextRuns(node);
        return changed;
    }

    // The text runs of a text field (design §4.4.1, "The shape P02g2 adds", row P02g2): a container node under the field's node, in
    // the leaf's box, so that a scroll moves the container alone, groups under it in a long text, and one run node for each run of the
    // leaf's text. A run the same as before keeps its node and its id: the runs the same from the start and from the end are kept, those
    // between are written again in place, and the rest are added or taken away. Returns whether the field's own node changed: its runs
    // made or taken away, or its selection.
    private bool SyncTextRuns(AccessibilityNode node)
    {
        ITextInputClient? client = node.Role == SemanticsRole.Edit && node.ChildKey is null ? _tree.TextInputClientOf(node.Node) : null;
        ITextRunLines? lines = client?.RunLines;
        NodeHandle shown = client is null || lines is not null ? default : client.ShownText;
        TextLeaf? leaf = !shown.IsNone && _tree.Nodes.IsAlive(shown) ? _tree.Nodes.GetRef(shown).Text : null;
        if (client is null || (leaf is null && lines is null))
        {
            if (node.TextRuns is not { } gone)
            {
                return false;
            }

            RemoveTextRuns(gone);
            node.TextRuns = null;
            return true;
        }

        bool changed = false;
        if (node.TextRuns is not { } runs)
        {
            var container = new AccessibilityNode(new AccessibilityNodeId(_nextId++), node.Node) { Parent = node, TextPart = TextRunPart.Container };
            container.Stamp = _stamp;
            _byId[container.Id.Value] = container;
            _changes.Add(new AccessibilityChange(container.Id, AccessibilityChangeKind.Added));
            runs = new AccessibilityTextRuns(container);
            node.TextRuns = runs;
            changed = true;
        }

        if (lines is not null)
        {
            SyncLines(node, runs, lines);
            return Locate(runs, client.ShownSelection, lines.Text.Length) || changed;
        }

        // A password field's runs are its bullets, with no word starts and no characters' places, whether its part shows the text or
        // not, and their box is the field's: the leaf's is as wide as the text, so its change would tell the width of each character
        // typed (design §4.4.1, question 9).
        string? masked = client.MaskedText;
        Rect box = masked is null ? BoundsIn(shown, node.Node) : new Rect(0, 0, node.Bounds.Width, node.Bounds.Height);
        if (runs.Container.Bounds != box)
        {
            runs.Container.Bounds = box;
            Changed(runs.Container);
        }

        if (runs.Differs(leaf!, masked, box))
        {
            runs.Build(leaf!, masked, box);
            MatchRuns(runs);
        }

        return Locate(runs, client.ShownSelection, masked?.Length ?? leaf!.Length) || changed;
    }

    // The runs of a field that lays out the lines it shows alone: built step by step, and then the characters of the lines on the screen
    // given their places. A line that left the screen keeps those of its characters until it is written again.
    private void SyncLines(AccessibilityNode node, AccessibilityTextRuns runs, ITextRunLines lines)
    {
        runs.OwnWidths = true;
        for (bool more = true; more; )
        {
            more = lines.Advance();
            if (runs.Build(lines))
            {
                if (!more)
                {
                    PlaceBuilt(runs, lines);
                }

                MatchRuns(runs);
            }
        }

        (int first, int last) = lines.Laid;
        for (int line = first, at = last < first ? 0 : runs.Builder.Locate(lines.Starts[first]).Run; line <= last; line++)
        {
            int from = at;
            if (runs.Builder.PlaceLine(from, lines, line, out at))
            {
                PlaceRuns(runs, from, at);
                for (int i = from; i < at; i++)
                {
                    Changed(runs.Nodes[i]);
                }
            }
        }

        // After the lines are laid out, which can widen the box.
        (NodeHandle holder, Rect box) = lines.Place;
        Rect held = BoundsIn(holder, node.Node);
        box = new Rect(held.X + box.X, held.Y + box.Y, box.Width, box.Height);
        if (runs.Container.Bounds != box)
        {
            runs.Container.Bounds = box;
            Changed(runs.Container);
        }
    }

    // Gives the characters of the lines just built that are on the screen their places before the runs are matched to those replaced, whose
    // hashes have them: a run of a changed line before the change is then the one it was, and its node is not sent again.
    private static void PlaceBuilt(AccessibilityTextRuns runs, ITextRunLines lines)
    {
        TextRuns built = runs.Builder;
        int end = built.First + built.Added;
        (int line, int last) = lines.Laid;
        if (built.Added == 0 || last < line)
        {
            return;
        }

        int found = lines.Starts.BinarySearch(built[built.First].Start);
        line = Math.Max(line, found < 0 ? ~found - 1 : found);
        for (int at = built.Locate(lines.Starts[line]).Run; line <= last && at < end; line++)
        {
            _ = built.PlaceLine(at, lines, line, out at);
        }
    }

    // Writes where the selection is in the runs. Returns whether it moved.
    private static bool Locate(AccessibilityTextRuns runs, TextSelection selection, int length)
    {
        (int anchorRun, int anchor) = runs.Builder.Locate(Math.Clamp(selection.Anchor, 0, length));
        (int focusRun, int focus) = runs.Builder.Locate(Math.Clamp(selection.Caret, 0, length));
        var located = new TextRunSelection(runs.Nodes[anchorRun].Id, anchor, runs.Nodes[focusRun].Id, focus);
        if (runs.Selection == located)
        {
            return false;
        }

        runs.Selection = located;
        return true;
    }

    /// <summary>
    /// Scrolls to a run of a field's text, as assistive technology's ScrollIntoView of a part of the text asks. The field itself is
    /// brought into view by its node.
    /// </summary>
    /// <param name="run">The run's node.</param>
    public void ScrollToRun(AccessibilityNode run)
    {
        if (
            run.TextPart != TextRunPart.Run
            || run.RunsOfField is not { } runs
            || _tree.TextInputClientOf(run.Node) is not { } client
            || runs.Builder.OffsetOf(run.TextRunIndex, 0) is not (>= 0 and int offset)
        )
        {
            return;
        }

        if (client.RunLines is { } lines)
        {
            int line = lines.Starts.BinarySearch(offset);
            lines.ScrollTo(line >= 0 ? line : ~line - 1);
        }
        else
        {
            TextRuns.Run shown = runs.Builder[run.TextRunIndex];
            client.RevealShown(shown.Bounds, shown.RightToLeft);
        }
    }

    // Matches the runs built last to the nodes of the runs they replaced: the same runs from the start and from the end keep their
    // nodes, the nodes between take the runs between in order, and the rest are added or taken away. A run whose box moved is written
    // again, and so is a run that continues on a line whose next run is new. The nodes of the runs outside the build are not looked at
    // unless they moved.
    private void MatchRuns(AccessibilityTextRuns runs)
    {
        TextRuns built = runs.Builder;
        List<AccessibilityNode> nodes = runs.Nodes;
        ReadOnlySpan<int> replaced = built.Replaced;
        int first = built.First;
        int added = built.Added;
        int least = Math.Min(replaced.Length, added);
        int head = 0;
        while (head < least && replaced[head] == built[first + head].Hash)
        {
            head++;
        }

        int tail = 0;
        while (tail < least - head && replaced[^(tail + 1)] == built[first + added - 1 - tail].Hash)
        {
            tail++;
        }

        for (int i = first + head; i < first + least - tail; i++)
        {
            Changed(nodes[i]);
        }

        // From here on, the nodes that are too many or missing, after those written again and before those kept at the end.
        int at = first + least - tail;
        if (replaced.Length > added)
        {
            int gone = replaced.Length - added;
            for (int i = at; i < at + gone; i++)
            {
                _ = _byId.Remove(nodes[i].Id.Value);
                _changes.Add(new AccessibilityChange(nodes[i].Id, AccessibilityChangeKind.Removed));
                runs.Spare(nodes[i]);
            }

            nodes.RemoveRange(at, gone);
            TakeFromGroups(runs, at, gone);

            // The run before those that went may be the last of its group now, whose box then ends at it.
            first = Math.Min(first, Math.Max(at - 1, 0));
        }
        else if (added > replaced.Length)
        {
            // Room for all the new nodes at once: inserted one by one, each would move the nodes after it.
            int more = added - replaced.Length;
            int before = nodes.Count;
            CollectionsMarshal.SetCount(nodes, before + more);
            Span<AccessibilityNode> all = CollectionsMarshal.AsSpan(nodes);
            all[at..before].CopyTo(all[(at + more)..]);
            for (int i = at; i < at + more; i++)
            {
                AccessibilityNode run = runs.MakeRun(new AccessibilityNodeId(_nextId++));
                run.Stamp = _stamp;
                _byId[run.Id.Value] = run;
                _changes.Add(new AccessibilityChange(run.Id, AccessibilityChangeKind.Added));
                all[i] = run;
            }

            first = Math.Min(first, GiveToGroup(runs, at, more));
        }

        // The runs on each side of those written again name a new run as the next or the previous on their line.
        int previous = first + head - 1;
        if (previous >= 0 && built[previous].ContinuesOnNext)
        {
            Changed(nodes[previous]);
        }

        int after = first + added - tail;
        if (after > 0 && after < built.Count && built[after - 1].ContinuesOnNext)
        {
            Changed(nodes[after]);
        }

        int last = built.RestMoved || added != replaced.Length ? built.Count : first + added;
        PlaceRuns(runs, first, last);
    }

    // Takes runs away from the groups that held them, after their nodes left the list; a group with none left goes.
    private void TakeFromGroups(AccessibilityTextRuns runs, int at, int gone)
    {
        List<AccessibilityNode> groups = runs.Groups;
        if (groups.Count == 0)
        {
            Changed(runs.Container);
            return;
        }

        int before = runs.Nodes.Count + gone;
        int kept = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            AccessibilityNode group = groups[i];
            int start = group.TextRunIndex;
            int end = i + 1 < groups.Count ? groups[i + 1].TextRunIndex : before;
            int lost = Math.Min(end, at + gone) - Math.Max(start, at);
            if (lost == end - start)
            {
                _ = _byId.Remove(group.Id.Value);
                _changes.Add(new AccessibilityChange(group.Id, AccessibilityChangeKind.Removed));
                continue;
            }

            if (lost > 0)
            {
                Changed(group);
            }

            group.TextRunIndex = start <= at ? start : Math.Max(at, start - gone);
            groups[kept++] = group;
        }

        if (kept < groups.Count)
        {
            groups.RemoveRange(kept, groups.Count - kept);
            Changed(runs.Container);
        }
    }

    // Gives new runs, whose nodes are in the list, to the group at their place, and cuts the group in groups of GroupSize when it then
    // holds more than twice as many; the container's own runs are cut in the same way, as one group. Returns the first run that has
    // another parent now.
    private int GiveToGroup(AccessibilityTextRuns runs, int at, int more)
    {
        List<AccessibilityNode> groups = runs.Groups;
        if (groups.Count == 0)
        {
            Changed(runs.Container);
            if (runs.Nodes.Count <= 2 * AccessibilityTextRuns.GroupSize)
            {
                return at;
            }

            groups.Add(MakeGroup(runs, 0));
        }

        int holder = runs.GroupOf(at);
        for (int i = holder + 1; i < groups.Count; i++)
        {
            groups[i].TextRunIndex += more;
        }

        Changed(groups[holder]);
        int start = groups[holder].TextRunIndex;
        int count = runs.EndOf(holder) - start;
        if (count <= 2 * AccessibilityTextRuns.GroupSize)
        {
            return at;
        }

        // Room for all the new groups at once, as for the runs.
        int cuts = (count - 1) / AccessibilityTextRuns.GroupSize;
        int held = groups.Count;
        CollectionsMarshal.SetCount(groups, held + cuts);
        Span<AccessibilityNode> all = CollectionsMarshal.AsSpan(groups);
        all[(holder + 1)..held].CopyTo(all[(holder + 1 + cuts)..]);
        for (int i = 1; i <= cuts; i++)
        {
            all[holder + i] = MakeGroup(runs, start + (i * AccessibilityTextRuns.GroupSize));
        }

        Changed(runs.Container);
        return start;
    }

    private AccessibilityNode MakeGroup(AccessibilityTextRuns runs, int start)
    {
        var group = new AccessibilityNode(new AccessibilityNodeId(_nextId++), runs.Container.Node)
        {
            Parent = runs.Container,
            TextPart = TextRunPart.Group,
            TextRunIndex = start,
        };
        group.Stamp = _stamp;
        _byId[group.Id.Value] = group;
        _changes.Add(new AccessibilityChange(group.Id, AccessibilityChangeKind.Added));
        return group;
    }

    // Gives the runs of a range their place, and their box in their group or in the container. A group's box starts at the top of its
    // first run, so that the runs of a group that moves as a whole keep theirs. The runs of a group outside the range are looked at
    // when the group is new or its top moved.
    private void PlaceRuns(AccessibilityTextRuns runs, int first, int last)
    {
        // A box in a group is the difference of two places in the field: in a tall field it comes out up to a float's step off each
        // time the group moves (1/64 px at 200,000 px), which alone does not send the run again.
        const float Step = 1 / 32f;
        TextRuns built = runs.Builder;
        for (int i = first; i < last && runs.Groups.Count == 0; i++)
        {
            AccessibilityNode run = runs.Nodes[i];
            run.Parent = runs.Container;
            run.TextRunIndex = i;
            Rect bounds = built[i].Bounds;
            if (run.Bounds != bounds)
            {
                run.Bounds = bounds;
                Changed(run);
            }
        }

        for (int g = runs.GroupOf(first); g < runs.Groups.Count && runs.Groups[g].TextRunIndex < last; g++)
        {
            AccessibilityNode group = runs.Groups[g];
            int start = group.TextRunIndex;
            int end = runs.EndOf(g);
            float top = built[start].Bounds.Y;
            Rect bottom = built[end - 1].Bounds;
            bool whole = runs.Nodes[start].Parent != group || group.Bounds.Y != top;
            float right = runs.OwnWidths ? 0 : runs.Container.Bounds.Width;
            for (int i = start; i < end && runs.OwnWidths; i++)
            {
                Rect line = built[i].Bounds;
                right = Math.Max(right, line.X + line.Width);
            }

            var box = new Rect(0, top, right, bottom.Y + bottom.Height - top);
            if (group.Bounds != box)
            {
                group.Bounds = box;
                Changed(group);
            }

            for (int i = whole ? start : Math.Max(start, first); i < (whole ? end : Math.Min(end, last)); i++)
            {
                AccessibilityNode run = runs.Nodes[i];
                run.Parent = group;
                run.TextRunIndex = i;
                Rect bounds = built[i].Bounds;
                bounds = new Rect(bounds.X, bounds.Y - top, bounds.Width, bounds.Height);
                Rect had = run.Bounds;
                if (had.X != bounds.X || had.Width != bounds.Width || had.Height != bounds.Height || Math.Abs(had.Y - bounds.Y) > Step)
                {
                    run.Bounds = bounds;
                    Changed(run);
                }
            }
        }
    }

    // Names again the nodes of the runs, and of their groups, of a field shown again after it was hidden, as nodes added: what they hold
    // is still the text's, and the field's update matches the runs to the text as it is now (SyncTextRuns).
    private void RenewTextRuns(AccessibilityTextRuns runs)
    {
        Renamed(runs.Container);
        foreach (AccessibilityNode group in runs.Groups)
        {
            Renamed(group);
        }

        foreach (AccessibilityNode run in runs.Nodes)
        {
            Renamed(run);
        }

        void Renamed(AccessibilityNode node)
        {
            node.Rename(new AccessibilityNodeId(_nextId++));
            node.Stamp = _stamp;
            _byId[node.Id.Value] = node;
            _changes.Add(new AccessibilityChange(node.Id, AccessibilityChangeKind.Added));
        }
    }

    private void RemoveTextRuns(AccessibilityTextRuns runs)
    {
        foreach (AccessibilityNode group in runs.Groups)
        {
            _ = _byId.Remove(group.Id.Value);
            _changes.Add(new AccessibilityChange(group.Id, AccessibilityChangeKind.Removed));
        }

        foreach (AccessibilityNode run in runs.Nodes)
        {
            _ = _byId.Remove(run.Id.Value);
            _changes.Add(new AccessibilityChange(run.Id, AccessibilityChangeKind.Removed));
        }

        _ = _byId.Remove(runs.Container.Id.Value);
        _changes.Add(new AccessibilityChange(runs.Container.Id, AccessibilityChangeKind.Removed));
    }

    /// <summary>
    /// Selects a range of a text field's text, as assistive technology's text selection asks (AccessKit's <c>SetTextSelection</c>):
    /// only while the field has the focus, read-only or not (design §4.4.1, question 12). The selection is not an edit, and does not
    /// scroll the range into view, which a separate ScrollIntoView asks for (proposal, waiting for the owner).
    /// </summary>
    /// <param name="node">The field's node.</param>
    /// <param name="anchor">The id of the run of the selection's anchor.</param>
    /// <param name="anchorCharacter">The anchor's character in its run.</param>
    /// <param name="focus">The id of the run of the selection's focus, the caret.</param>
    /// <param name="focusCharacter">The focus's character in its run.</param>
    /// <returns>Whether the field took the selection.</returns>
    public bool SelectText(AccessibilityNode node, AccessibilityNodeId anchor, int anchorCharacter, AccessibilityNodeId focus, int focusCharacter)
    {
        if (
            node.TextRuns is not { } runs
            || node.ChildKey is not null
            || !_tree.Nodes.IsAlive(node.Node)
            || window.Focus.Focused != node.Node
            || _tree.TextInputClientOf(node.Node) is not { } client
        )
        {
            return false;
        }

        int start = runs.OffsetOf(anchor, anchorCharacter);
        int end = runs.OffsetOf(focus, focusCharacter);
        if (start < 0 || end < 0)
        {
            return false;
        }

        client.SelectShown(new TextSelection(start, end));
        return true;
    }

    // The place, from 0 as AccessKit counts it, and the count of the node of an item of a list that nests its rows, -1 for none, and
    // whether each came from the list: the node's information wins, the app's over the part's, else the list's functions give them
    // (design §4.4.1, "The place and the count"). The two are read apart: joining them (AccessibilityInfo.Over) makes a new one.
    private static (int Position, int Size, bool PlaceFromList, bool CountFromList) OutlineCounts(
        AccessibilityInfo? app,
        AccessibilityInfo? part,
        IVirtualHost host,
        int index
    )
    {
        int given =
            app is { PositionInSet: > 0 } ? app.PositionInSet
            : part is { PositionInSet: > 0 } ? part.PositionInSet
            : 0;
        int held =
            app is { SizeOfSet: > 0 } ? app.SizeOfSet
            : part is { SizeOfSet: > 0 } ? part.SizeOfSet
            : 0;
        int place = given > 0 ? given : host.OutlinePlace(index);
        int count = held > 0 ? held : host.OutlineCount(index);
        return (place - 1, CountOrNone(count), given == 0, held == 0);
    }

    private static int CountOrNone(int count) => count > 0 ? count : -1;

    // The level, the live setting, the orientation, the current item, the popup's kind, the role's description, and the relations' ids of a node that
    // has or takes one of them; the error message's only while the node is invalid.
    private bool WriteMore(
        AccessibilityNode node,
        AccessibilityInfo? info,
        SemanticsRole role,
        AccessibilityRelations? relations,
        string? roleDescription,
        bool invalid
    )
    {
        int level = info is { Level: > 0 } ? info.Level - 1 : -1;
        SemanticsLive live =
            info is { Live: not SemanticsLive.Inherit } ? info.Live
            : IsReadByItsList(node) ? SemanticsLive.Off
            : LiveOf(role);
        SemanticsOrientation orientation = info?.Orientation ?? SemanticsOrientation.None;
        SemanticsCurrent current = info?.Current ?? SemanticsCurrent.None;
        SemanticsPopup popup = info?.Popup ?? SemanticsPopup.None;
        bool changed =
            node.Level != level
            || node.Live != live
            || node.Orientation != orientation
            || node.Current != current
            || node.Popup != popup
            || !string.Equals(node.RoleDescription, roleDescription, StringComparison.Ordinal);
        node.Level = level;
        node.Live = live;
        node.Orientation = orientation;
        node.Current = current;
        node.Popup = popup;
        node.RoleDescription = roleDescription;

        // A node that never had a relation and has none writes no ids.
        if (relations is not null || node.HadRelations)
        {
            changed |= WriteRelations(node, relations, invalid);
        }

        return changed;
    }

    // The values row AX4 added (design §4.4.1, "The shape of AX4") but the row's index, which is on the node: a table's numbers,
    // counted from 0 as AccessKit counts an index, its sort, the keys of the node's command, and its access key. Returns whether one
    // changed.
    private static bool WriteTable(AccessibilityNode node, AccessibilityInfo? info, char? accessKey)
    {
        SemanticsTable? table = info?.Table;
        int columnIndex = table is { ColumnIndex: > 0 } ? table.ColumnIndex - 1 : -1;
        int rowCount = table?.RowCount ?? 0;
        int columnCount = table?.ColumnCount ?? 0;
        int rowSpan = table?.RowSpan ?? 0;
        int columnSpan = table?.ColumnSpan ?? 0;
        SemanticsSortDirection sort = table?.SortDirection ?? SemanticsSortDirection.None;

        // An empty text is the app's "none", over a part's keys (design §4.4.1, "The shape of AX4").
        string? shortcut = info?.KeyboardShortcut is { Length: > 0 } keys ? keys : null;
        bool changed =
            node.ColumnIndex != columnIndex
            || node.RowCount != rowCount
            || node.ColumnCount != columnCount
            || node.RowSpan != rowSpan
            || node.ColumnSpan != columnSpan
            || node.SortDirection != sort
            || !string.Equals(node.KeyboardShortcut, shortcut, StringComparison.Ordinal)
            || node.AccessKey != accessKey;
        node.ColumnIndex = columnIndex;
        node.RowCount = rowCount;
        node.ColumnCount = columnCount;
        node.RowSpan = rowSpan;
        node.ColumnSpan = columnSpan;
        node.SortDirection = sort;
        node.KeyboardShortcut = shortcut;
        node.AccessKey = accessKey;
        return changed;
    }

    // A node's name (design §4.4.1, "Folding on Windows"): the app's name, the text of the nodes that name it, its part's name, and
    // the text of its content for a role that takes its name from it, the first there is. A name of text (the labels', the
    // content's) is built in _name and makes no string: it returns null with built true then (design §4.4.1, "The buffer of a name").
    // folded tells that the name is the content's text.
    private string? NameOf(
        NodeHandle handle,
        AccessibilityInfo? app,
        AccessibilityInfo? part,
        SemanticsRole role,
        AccessibilityRelations? relations,
        out bool built,
        out bool folded
    )
    {
        (built, folded) = (false, false);
        if (app?.Name is { } own)
        {
            return own;
        }

        if (relations?.LabelledBy is { Count: > 0 } labels)
        {
            _name.Clear();
            foreach (NodeHandle label in labels)
            {
                // A node among its own labels gives its part's name there (WAI-ARIA's accname 1.2, step 2B): an info button is
                // named by its label and its own "Information" (design §13.1, "文字の入力の組", "情報ボタン付きのラベル").
                if (label == handle)
                {
                    if (part?.Name is { Length: > 0 } self)
                    {
                        Append(_name, self);
                    }

                    continue;
                }

                _ = AppendTargetText(_name, label, out _);
            }

            if (_name.Length > 0)
            {
                built = true;
                return null;
            }
        }

        if (part?.Name is { } partName)
        {
            return partName;
        }

        folded =
            TakesNameFromContent(role, (app?.PartStates ?? AccessibilityStates.None) | (part?.PartStates ?? AccessibilityStates.None))
            && FoldText(_name, handle, role == SemanticsRole.ComboBox ? part?.Chosen : null);
        built = folded;
        return null;
    }

    // A node's description with its relations: while the node is invalid, the text of its error message first, then the app's
    // description and the text of the nodes that describe it, joined by one space (design §4.4.1, "Folding on Windows"). A node invalid
    // with no error message gets no word of it: Windows says nothing of it until row AX2.
    // A description that is one string there already (a field's whole description, the error message's name when it is a string) is
    // that string, so that a change of the description to it makes none (row Q23, Issue #1236). A name in its node's buffer is no
    // string (design §4.4.1, "The buffer of a name"): the description is then its own string, made only when its text changes.
    private string? DescriptionOf(AccessibilityInfo? info, AccessibilityRelations relations, AccessibilityStates states, string? before)
    {
        _description.Clear();
        int parts = 0;
        string? whole = null;
        AccessibilityNode? wholeNode = null;
        if ((states & AccessibilityStates.Invalid) != 0 && !relations.ErrorMessage.IsNone)
        {
            Count(AppendTargetText(_description, relations.ErrorMessage, out AccessibilityNode? named), named, ref parts, ref wholeNode);
        }

        if (info?.Description is { Length: > 0 } own)
        {
            Append(_description, own);
            parts++;
            (whole, wholeNode) = (own, null);
        }

        if (relations.DescribedBy is { } described)
        {
            foreach (NodeHandle target in described)
            {
                Count(AppendTargetText(_description, target, out AccessibilityNode? named), named, ref parts, ref wholeNode);
            }
        }

        // A description is a string: the one part's node gives its name when that is a string; a name in a node's buffer is not made a
        // string here, which would take the buffer's place (Kept makes the description's own).
        whole =
            parts != 1 ? null
            : wholeNode is not null ? wholeNode.NameString
            : whole;
        return _description.Length == 0 ? null
            : whole is not null ? whole
            : Kept(_description, before);
    }

    // Counts a part a description appended from a node a relation names: its node's name, or the text of leaves, which is no name of
    // a node.
    private static void Count(bool appended, AccessibilityNode? named, ref int parts, ref AccessibilityNode? wholeNode)
    {
        if (appended)
        {
            parts++;
            wholeNode = named;
        }
    }

    /// <summary>
    /// Returns the text a node gives where it is named: its name when it is a node of the tree, or the text of its leaves; for a node
    /// with neither, the names given to the nodes under it, as an icon's. Unlike the tree's nodes it needs no update, so a part can
    /// read it with no assistive technology.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The text; empty for a node with none.</returns>
    internal string TextOf(NodeHandle node)
    {
        var text = new StringBuilder();
        if (!AppendTargetText(text, node, out _) && !node.IsNone && _tree.Nodes.IsAlive(node))
        {
            AppendGivenNames(text, node);
        }

        return text.ToString();
    }

    /// <summary>
    /// Returns the name a node has in the tree, or would have: its node's when the tree has it, else the name its information gives, or
    /// its text (<see cref="TextOf"/>). It needs no update, as <see cref="TextOf"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The name; empty for a node with none.</returns>
    internal string NameIn(NodeHandle node) =>
        !_nodes.ContainsKey(node)
        && _tree.Nodes.IsAlive(node)
        && !_tree.Nodes.GetRef(node).HidesSubtree
        && !IsExcluded(node)
        && _tree.AccessibilityInfoOf(node)?.Name is { Length: > 0 } given
            ? given
            : TextOf(node);

    // The names the app and the parts gave to the nodes of the tree under a node, in preorder; a named node's own are left out.
    private void AppendGivenNames(StringBuilder text, NodeHandle handle)
    {
        for (NodeHandle child = _tree.Nodes.GetRef(handle).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            if (_tree.Nodes.GetRef(child).HidesSubtree || IsExcluded(child))
            {
                continue;
            }

            if (RoleOf(child, folding: true) != SemanticsRole.None && _tree.AccessibilityInfoOf(child)?.Name is { Length: > 0 } name)
            {
                Append(text, name);
                continue;
            }

            AppendGivenNames(text, child);
        }
    }

    // The text a node a relation names gives: its node's name, or, for a node with none, the text of its leaves in preorder. A node
    // that is gone, or in a hidden or excluded subtree, gives none. Returns whether it appended text; named is the node whose name it
    // appended, null for the leaves' text. The name is appended from its buffer, so that it makes no string.
    private bool AppendTargetText(StringBuilder text, NodeHandle target, out AccessibilityNode? named)
    {
        named = null;
        if (target.IsNone || !_tree.Nodes.IsAlive(target))
        {
            return false;
        }

        // Out of the tree as CollectBelow leaves it out: hidden, excluded, or a virtualized list's row it does not lay out and that
        // holds no focus.
        for (NodeHandle at = target; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            ref UiNode n = ref _tree.Nodes.GetRef(at);
            if (n.HidesSubtree || IsExcluded(at))
            {
                return false;
            }

            if (!n.Parent.IsNone && _tree.VirtualHostOf(n.Parent) is { } rows && !ShowsRow(rows, at))
            {
                return false;
            }
        }

        if (_nodes.TryGetValue(target, out AccessibilityNode? node) && node.NameText.Length > 0)
        {
            Append(text, node.NameText);
            named = node;
            return true;
        }

        int length = text.Length;
        AppendText(text, target, top: true);
        return text.Length != length;
    }

    private static void Append(StringBuilder text, ReadOnlySpan<char> part)
    {
        if (text.Length > 0)
        {
            _ = text.Append(' ');
        }

        _ = text.Append(part);
    }

    // The text built, as the string there was when it is the same.
    private static string Kept(StringBuilder text, string? before) => before is not null && text.Equals(before.AsSpan()) ? before : text.ToString();

    // The ids of the nodes a node's relations name, those in the tree (design §4.4.1, "Relations"): a node that is gone, hidden,
    // excluded, out of a virtualized list's range, or has no node is not handed to AccessKit, nor is the error message while the node
    // is not invalid (WAI-ARIA 1.2 §6.7, aria-errormessage). Returns whether one changed.
    private bool WriteRelations(AccessibilityNode node, AccessibilityRelations? relations, bool invalid)
    {
        // A node among its own labels is no label AccessKit is told of: its name has the part's name there already (NameOf).
        bool changed = node.SetRelation(AccessibilityRelation.LabelledBy, IdsOf(relations?.LabelledBy, node.Id));
        changed |= node.SetRelation(AccessibilityRelation.DescribedBy, IdsOf(relations?.DescribedBy));
        changed |= node.SetRelation(AccessibilityRelation.Controls, IdsOf(relations?.Controls));
        AccessibilityNodeId error = relations is null || !invalid ? default : IdOf(relations.ErrorMessage);
        if (node.ErrorMessage != error)
        {
            node.ErrorMessage = error;
            changed = true;
        }

        return changed;
    }

    private ReadOnlySpan<AccessibilityNodeId> IdsOf(List<NodeHandle>? targets, AccessibilityNodeId self = default)
    {
        _ids.Clear();
        if (targets is not null)
        {
            foreach (NodeHandle target in targets)
            {
                if (IdOf(target) is { Value: not 0 } id && id != self)
                {
                    _ids.Add(id);
                }
            }
        }

        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_ids);
    }

    private AccessibilityNodeId IdOf(NodeHandle target) =>
        !target.IsNone && _tree.Nodes.IsAlive(target) && _nodes.TryGetValue(target, out AccessibilityNode? node) ? node.Id : default;

    // The node's active descendant (design §4.4.1, "Relations"): read from its signal, which a watch reads only while the tree is
    // made; an element's node, or the node of a key among the nodes the node's draw function adds. Returns whether it changed.
    private bool SyncActive(AccessibilityNode node)
    {
        AccessibilityRelations? held = _tree.AccessibilityRelationsOf(node.Node);
        if (held is null && node.More is null)
        {
            return false;
        }

        AccessibilityNodeId active = default;
        if (held is { } relations && (relations.ActiveElement is not null || relations.ActiveKey is not null))
        {
            if (!_descendantWatches.TryGetValue(node.Node, out AccessibilityWatch? watch))
            {
                watch = MakeActiveWatch(node.Node, relations);
                _descendantWatches[node.Node] = watch;
            }

            watch.Track();
            NoteActive(node.Node, relations, relations.ActiveKey is null ? relations.ReadElement : default);
            active = relations.ActiveKey is not null
                ? (relations.ReadKey is int key ? DrawnIdOf(node.Synthetic, key) : default)
                : IdOf(relations.ReadElement);
        }
        else
        {
            StopWatch(_descendantWatches, node.Node);
            if (held is not null)
            {
                NoteActive(node.Node, held, default);
            }
        }

        if (node.ActiveDescendant == active)
        {
            return false;
        }

        node.ActiveDescendant = active;
        return true;
    }

    // A watch of a node's active descendant, made once. Its lambda is in a method of its own: in SyncActive, the closure of the
    // relations would be made at each call, for each node made again, also one with no active descendant.
    private AccessibilityWatch MakeActiveWatch(NodeHandle holder, AccessibilityRelations relations) =>
        new(_tree, holder, () => ReadActive(relations));

    // Keeps the node an active descendant names in the reverse table, as the other relations' nodes are, so that its node being made
    // or taken away makes the holder's node again; the node it named before leaves the table unless another relation names it.
    private void NoteActive(NodeHandle holder, AccessibilityRelations relations, NodeHandle target)
    {
        NodeHandle before = relations.NotedActive;
        if (before == target)
        {
            return;
        }

        relations.NotedActive = target;
        if (!before.IsNone)
        {
            ForgetRelation(holder, relations, before);
        }

        if (!target.IsNone)
        {
            NoteRelation(holder, target);
        }
    }

    // What a watch of an active descendant runs: an element of another tree, and default, are none.
    private void ReadActive(AccessibilityRelations relations)
    {
        relations.ReadElement = relations.ActiveElement?.Get() is { } element && element.Tree == _tree ? element.Node : default;
        relations.ReadKey = relations.ActiveKey?.Get();
    }

    private static AccessibilityNodeId DrawnIdOf(List<AccessibilityNode> drawn, int key)
    {
        foreach (AccessibilityNode node in drawn)
        {
            if (node.ChildKey == key)
            {
                return node.Id;
            }

            if (DrawnIdOf(node.Children, key) is { Value: not 0 } id)
            {
                return id;
            }
        }

        return default;
    }

    // The nodes a node's draw function adds (design §4.4.1, "The nodes of a draw function"), after its children and its link nodes:
    // made again from what the function adds now, a node of a key there before keeping its id. The function runs in a watch, whose
    // signals mark the node. Returns whether the node's own list of them changed.
    private bool SyncSynthetic(AccessibilityNode owner)
    {
        AccessibleChildrenFunc? build = _tree.AccessibleChildrenOf(owner.Node);
        if (build is null && owner.More is null)
        {
            return false;
        }

        if (HasNoChildren(owner.Role, owner.States))
        {
#if DEBUG
            if (build is not null)
            {
                Invariant.Fail(
                    "A node whose draw function adds nodes (AccessibleChildren) has a role whose node holds no children, such as Image or Slider."
                );
            }
#endif
            build = null;
        }

        if (build is null)
        {
            StopWatch(_childWatches, owner.Node);
            if (owner.SyntheticCount == 0)
            {
                return false;
            }

            foreach (AccessibilityNode drawn in owner.Synthetic)
            {
                RemoveSynthetic(drawn);
            }

            owner.Synthetic.Clear();
            return true;
        }

        if (!_childWatches.TryGetValue(owner.Node, out AccessibilityWatch? watch))
        {
            watch = new AccessibilityWatch(_tree, owner.Node, _runBuild ??= RunBuild);
            _childWatches[owner.Node] = watch;
        }

        Rect box = _tree.DrawnRectOf(owner.Node);
        _drawn.Clear();
        _building = build;
        _buildBounds = new Rect(0, 0, box.Width, box.Height);
        try
        {
            watch.Track();
        }
        finally
        {
            _building = null;
        }

        _keyed.Clear();
        IndexSynthetic(owner.Synthetic);
        _made.Clear();
        _keys.Clear();
        for (int i = 0; i < _drawn.Count; i++)
        {
            AccessibleChildren.Entry entry = _drawn[i];
            bool repeated = !_keys.Add(entry.Key);
#if DEBUG
            if (repeated)
            {
                Invariant.Fail("A draw function added two nodes of one key (AccessibleChildren); a key is unique in the node that draws.");
            }
#endif

            // In Release a repeated key, and what a node of one holds, is dropped: the first node of the key is kept.
            if (repeated || (entry.Parent >= 0 && _made[entry.Parent] is null))
            {
                _made.Add(null);
                continue;
            }

            AccessibilityNode drawn = _keyed.Remove(entry.Key, out AccessibilityNode? before) ? before : MakeSynthetic(owner, entry.Key);

            // The draw function's coordinates are the node's box, which a scroll does not move, but AccessKit moves the node's children
            // by its scroll offset: the nodes it holds take the offset back.
            Rect bounds = entry.Parent < 0 ? Unscrolled(entry.Bounds, owner) : Offset(entry.Bounds, _drawn[entry.Parent].Bounds);
            if (WriteSynthetic(drawn, entry.Info, bounds))
            {
                Changed(drawn);
            }

            _made.Add(drawn);
        }

        // The lists are made again; a node that moved, came, or went changes the list it left and the list it joined.
        bool changed = false;
        owner.Synthetic.Clear();
        foreach (AccessibilityNode? drawn in _made)
        {
            drawn?.Children.Clear();
        }

        for (int i = 0; i < _made.Count; i++)
        {
            if (_made[i] is not { } drawn)
            {
                continue;
            }

            int at = _drawn[i].Parent;
            AccessibilityNode parent = at < 0 ? owner : _made[at]!;
            List<AccessibilityNode> list = at < 0 ? owner.Synthetic : parent.Children;
            if (drawn.Parent != parent || drawn.SyntheticIndex != list.Count)
            {
                changed |= ListChanged(drawn.Parent, owner) | ListChanged(parent, owner);
            }

            drawn.Parent = parent;
            drawn.SyntheticIndex = list.Count;
            list.Add(drawn);
        }

        foreach (AccessibilityNode gone in _keyed.Values)
        {
            changed |= ListChanged(gone.Parent, owner);
            gone.Children.Clear();
            _ = _byId.Remove(gone.Id.Value);
            _changes.Add(new AccessibilityChange(gone.Id, AccessibilityChangeKind.Removed));
        }

        _keyed.Clear();
        _made.Clear();
        return changed;
    }

    // Records the change of a list of drawn nodes: the owner's own list is the owner's change, which its caller records.
    private bool ListChanged(AccessibilityNode? parent, AccessibilityNode owner)
    {
        if (parent == owner)
        {
            return true;
        }

        if (parent is not null)
        {
            Changed(parent);
        }

        return false;
    }

    private void RunBuild() => _building!(_drawn, _buildBounds);

    private void IndexSynthetic(List<AccessibilityNode> drawn)
    {
        foreach (AccessibilityNode node in drawn)
        {
            if (node.ChildKey is int key)
            {
                _keyed[key] = node;
            }

            IndexSynthetic(node.Children);
        }
    }

    private AccessibilityNode MakeSynthetic(AccessibilityNode owner, int key)
    {
        var drawn = new AccessibilityNode(new AccessibilityNodeId(_nextId++), owner.Node) { ChildKey = key, Stamp = _stamp };
        _byId[drawn.Id.Value] = drawn;
        _changes.Add(new AccessibilityChange(drawn.Id, AccessibilityChangeKind.Added));
        return drawn;
    }

    // The values of a drawn node from the information its function gave: no action, so a range is read-only. A list that nests its
    // rows gives the place and the count of its item when the information gives none.
    private static bool WriteSynthetic(AccessibilityNode node, AccessibilityInfo info, Rect bounds, IVirtualHost? host = null, int item = -1)
    {
        SemanticsRole role = info.Role ?? SemanticsRole.Group;
        AccessibilityStates states = AppStates(info.States) | (info.Range is null ? AccessibilityStates.None : AccessibilityStates.ReadOnly);
        if ((info.States & SemanticsStates.Expandable) != 0)
        {
            states |= AccessibilityStates.Expandable;
            if ((info.States & SemanticsStates.Expanded) != 0)
            {
                states |= AccessibilityStates.Expanded;
            }
        }

        SemanticsLive live =
            info.Live != SemanticsLive.Inherit ? info.Live
            : host is { ReadsNewItems: true } ? SemanticsLive.Off
            : LiveOf(role);
        int level = info.Level > 0 ? info.Level - 1 : -1;
        int position = (info.PositionInSet > 0 ? info.PositionInSet : host?.OutlinePlace(item) ?? 0) - 1;
        int size = CountOrNone(info.SizeOfSet > 0 ? info.SizeOfSet : host?.OutlineCount(item) ?? 0);
        bool changed =
            node.Role != role
            || !node.HasNameOf(info.Name)
            || node.Description != info.Description
            || node.Value != info.Value
            || node.States != states
            || node.Range != info.Range
            || node.Bounds != bounds
            || node.Live != live
            || node.Orientation != info.Orientation
            || node.Current != info.Current
            || node.Popup != info.Popup
            || node.Level != level
            || node.PositionInSet != position
            || node.SizeOfSet != size;
        node.Role = role;
        node.Name = info.Name;
        node.Description = info.Description;
        node.Value = info.Value;
        node.States = states;
        node.Range = info.Range;
        node.Bounds = bounds;
        node.Live = live;
        node.Orientation = info.Orientation;
        node.Current = info.Current;
        node.Popup = info.Popup;
        node.Level = level;
        node.PositionInSet = position;
        node.SizeOfSet = size;
        return changed;
    }

    private static Rect Offset(Rect rect, Vector2 offset) => new(rect.X - offset.X, rect.Y - offset.Y, rect.Width, rect.Height);

    private static Rect Offset(Rect rect, Rect parent) => new(rect.X - parent.X, rect.Y - parent.Y, rect.Width, rect.Height);

    // A rectangle in a node's border box, in the coordinates of its children: its scroll and zoom taken back.
    private static Rect Unscrolled(Rect rect, AccessibilityNode node)
    {
        Vector2 start = (new Vector2(rect.X, rect.Y) - node.ChildShift - node.ChildOffset) / node.ChildScale;
        return new Rect(start.X, start.Y, rect.Width / node.ChildScale, rect.Height / node.ChildScale);
    }

    private void RemoveSynthetic(AccessibilityNode drawn)
    {
        foreach (AccessibilityNode child in drawn.Children)
        {
            RemoveSynthetic(child);
        }

        _ = _byId.Remove(drawn.Id.Value);
        _changes.Add(new AccessibilityChange(drawn.Id, AccessibilityChangeKind.Removed));
    }

    // The handlers of the actions other than a click a node has, which a disabled node and a drawn node do not take. Disabled is the
    // node's recorded state, as for a click (Win32Accessibility.Perform): the state assistive technology read, one rule for all actions.
    private AccessibilityHandlers? HandlersOf(AccessibilityNode node) =>
        node.ChildKey is null && _tree.Nodes.IsAlive(node.Node) && (node.States & AccessibilityStates.Disabled) == 0
            ? _tree.AccessibilityHandlersOf(node.Node)
            : null;

    // The handlers of the actions that change a node's value: none for a read-only node, which UIA shows read-only (RangeValue's and
    // Value's IsReadOnly), so that a request the adapter sends anyway does not change it.
    private AccessibilityHandlers? RangeHandlersOf(AccessibilityNode node) =>
        (node.States & AccessibilityStates.ReadOnly) != 0 || !CanBeWritable(node.Role) ? null : HandlersOf(node);

    // The roles whose value AccessKit lets be written: accesskit_consumer 0.39.1's `is_read_only` (`accesskit_consumer/src/node.rs`,
    // lines 469 to 476) is true for a role outside `is_read_only_supported` (lines 861 to 879: the text inputs of `is_text_input`,
    // lines 562 to 581, with the spin button, and the check box, combo box, grid, list box, menu items that check, radio button, radio
    // group, slider, switch, and tree grid), and for those of `should_have_read_only_state_by_default` (lines 881 to 899), none of which
    // is in the first list. A meter, a scroll bar, and a progress bar are read-only.
    private static bool CanBeWritable(SemanticsRole role) =>
        role
            is SemanticsRole.Edit
                or SemanticsRole.SearchBox
                or SemanticsRole.DateInput
                or SemanticsRole.TimeInput
                or SemanticsRole.DateTimeInput
                or SemanticsRole.SpinButton
                or SemanticsRole.CheckBox
                or SemanticsRole.ComboBox
                or SemanticsRole.Grid
                or SemanticsRole.ListBox
                or SemanticsRole.MenuItemCheckBox
                or SemanticsRole.MenuItemRadio
                or SemanticsRole.RadioButton
                or SemanticsRole.RadioGroup
                or SemanticsRole.Slider
                or SemanticsRole.Switch
                or SemanticsRole.TreeGrid;

    // Whether a node is under a virtualized list that has its new items read itself (VirtualOptions.FollowEnd): a row made again by a
    // scroll would otherwise be read again, as a live region of a list of the role Log (design §3.4, "下にそろえる一覧").
    private bool IsReadByItsList(AccessibilityNode node) => node.Parent is { } parent && _tree.VirtualHostOf(parent.Node) is { ReadsNewItems: true };

    // The setting a role's node gives a change of its name when the app gives none (WAI-ARIA 1.2's implicit aria-live of alert, status,
    // and log): AccessKit makes none from the role, and a node with none takes its parent's.
    private static SemanticsLive LiveOf(SemanticsRole role) =>
        role switch
        {
            SemanticsRole.Alert => SemanticsLive.Assertive,
            SemanticsRole.Status or SemanticsRole.Log => SemanticsLive.Polite,
            _ => SemanticsLive.Inherit,
        };

    // The node's border box from its parent's, at its drawn size where it has one (design §5.0, "The drawn size"): the boxes of
    // the nodes of the UI tree between them, which have no role, add up, and the transforms of the node and of those nodes move
    // it (a slider's thumb, design §13.1), as the frame draws them (each about the center of its border box,
    // WindowFrames.WindowBox); a transform that turns or skews takes the box around the four corners. The parent's own
    // transform is not applied: the box is in the parent's coordinates, and the parent's box, in its own parent's, carries the
    // parent's transform (its translation; a parent that turns or scales gives its children boxes in its untransformed space,
    // as XylemUI gives AccessKit no transform of a node). A popup's root has no parent, and its box is in the window's
    // coordinates.
    // A node owned, whose parent's node of the UI tree is not above it, is placed from where it is in the window (OwnedBoundsOf).
    // A node in a pinned child of its parent's scroll container (LayoutStyle.Pinned) is not scrolled or zoomed, which the parent's
    // children's offset and scale would do: its box is taken back from them.
    private Rect BoundsOf(AccessibilityNode node)
    {
        NodeHandle stop = node.Parent?.Node ?? default;
        if (_owned.Count > 0 && node.Parent is { } parent && !stop.IsNone && _tree.Nodes.IsAlive(stop) && !_tree.IsInSubtree(node.Node, stop))
        {
            return OwnedBoundsOf(node.Node, parent);
        }

        Rect bounds = BoundsIn(node.Node, stop);
        return node.Parent is { } scroller && InPinnedChild(node.Node, stop) ? Unscrolled(bounds, scroller) : bounds;
    }

    // Whether a node is in a pinned child of a scroll container, or is one, below which the node's parent's node is that container.
    private bool InPinnedChild(NodeHandle node, NodeHandle container)
    {
        if (container.IsNone || !_tree.Nodes.IsAlive(container) || !_tree.Nodes.GetRef(container).Layout.Style.IsScrollContainer)
        {
            return false;
        }

        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            ref UiNode n = ref _tree.Nodes.GetRef(at);
            if (n.Parent == container)
            {
                return n.Layout.Style.Pinned;
            }
        }

        return false;
    }

    // The box of a node that an owner holds, in the owner's coordinates: its place in the window, every scroll position above it
    // taken off, less the place the owner's coordinates start at, which AccessKit sums from the nodes above (the transform of each, its
    // box's origin and its children's offset; the window's node only scales). A transform on the way is not followed.
    private Rect OwnedBoundsOf(NodeHandle handle, AccessibilityNode parent)
    {
        Rect rect = _tree.DrawnRectOf(handle);
        Vector2 at = new Vector2(rect.X, rect.Y) + ShiftTaken(handle);
        Vector2 end = at + new Vector2(rect.Width, rect.Height);
        NodeHandle below = handle;
        for (
            NodeHandle current = _tree.Nodes.GetRef(handle).Parent;
            !current.IsNone && current != window.Root;
            below = current, current = _tree.Nodes.GetRef(current).Parent
        )
        {
            ref UiNode n = ref _tree.Nodes.GetRef(current);
            Vector2 place = new Vector2(n.Layout.Rect.X, n.Layout.Rect.Y) + ShiftTaken(current);
            at = _tree.IntoParent(below, at) + place;
            end = _tree.IntoParent(below, end) + place;
        }

        at = IntoChildren(parent, at);
        end = IntoChildren(parent, end);
        return new Rect(at.X, at.Y, end.X - at.X, end.Y - at.Y);
    }

    // A point of the window's node's coordinates in a node's children's: AccessKit sums the nodes above, each one's box's origin and
    // then its children's scale and offsets (Win32Accessibility.SetPlace), which the topmost node takes back first.
    private static Vector2 IntoChildren(AccessibilityNode node, Vector2 point)
    {
        if (node.Parent is null)
        {
            return point;
        }

        Vector2 start = new Vector2(node.Bounds.X, node.Bounds.Y) + node.ChildShift + node.ChildOffset;
        return (IntoChildren(node.Parent, point) - start) / node.ChildScale;
    }

    // How far the draw moves a node from its place in its parent (UiTree.StuckShiftOf); a child that stays at the visible start of its
    // span keeps the shift taken, which a later scroll compares with (SpanPin.MarkIn).
    private Vector2 ShiftTaken(NodeHandle node)
    {
        Vector2 shift = _tree.StuckShiftOf(node);
        if (_tree.SpanPinOf(node) is { } pin)
        {
            pin.Taken = shift.X;
        }

        return shift;
    }

    // Writes a child's box again, and an owner's children's: an owner may have moved in the window with its box the same in its
    // parent's coordinates (two columns scrolled alike), and the nodes it holds are placed from the window (OwnedBoundsOf).
    private bool SetBounds(AccessibilityNode child)
    {
        Rect bounds = BoundsOf(child);
        bool moved = child.Bounds != bounds;
        if (moved)
        {
            child.Bounds = bounds;
            Changed(child);
        }

        // A field that moved or took another size may have scrolled or wrapped its text again.
        if (child.TextRuns is not null && SyncTextRuns(child))
        {
            Changed(child);
        }

        if (_ownedBy.Count > 0 && _ownedBy.ContainsKey(child.Node))
        {
            MoveOwned(child);
        }

        return moved;
    }

    // The nodes owners hold are placed from the window (OwnedBoundsOf), so whatever moved above them or above their owners moves them:
    // they are placed after the work. An owner may be below a node another holds, which moves it again: the passes end when none moves,
    // and there are no more owners one below the other than there are owners.
    private void PlaceOwned()
    {
        bool moved = true;
        for (int pass = 0; moved && pass < _ownedBy.Count; pass++)
        {
            moved = false;
            foreach (NodeHandle owner in _ownedBy.Keys)
            {
                if (!_tree.Nodes.IsAlive(owner) || !_nodes.TryGetValue(owner, out AccessibilityNode? holder))
                {
                    continue;
                }

                foreach (AccessibilityNode child in holder.Children)
                {
                    if (!_tree.IsInSubtree(child.Node, owner))
                    {
                        moved |= SetBounds(child);
                    }
                }
            }
        }
    }

    // An owner may have moved: the nodes it holds stay where they are in the window, so their boxes in its coordinates change, and so
    // on below. A child whose node of the UI tree is gone has no box: the owner's own turn in this update takes it out.
    private void MoveOwned(AccessibilityNode owner)
    {
        foreach (AccessibilityNode child in owner.Children)
        {
            if (_tree.Nodes.IsAlive(child.Node))
            {
                _ = SetBounds(child);
            }
        }
    }

    // A node's box in the coordinates of an ancestor's node of the UI tree, the transforms between them included, and the scroll
    // positions of the scroll containers between them, which have no node whose children's offset would take them (a column view's
    // columns): the ancestor's own is its node's children's offset.
    private Rect BoundsIn(NodeHandle handle, NodeHandle stop)
    {
        ref UiNode n = ref _tree.Nodes.GetRef(handle);
        Rect rect = _tree.DrawnRectOf(handle);
        if (!HasTransformBelow(handle, stop))
        {
            Vector2 at = new Vector2(rect.X, rect.Y) + ShiftTaken(handle);
            NodeHandle below = handle;
            for (NodeHandle current = n.Parent; !current.IsNone && current != stop; below = current, current = _tree.Nodes.GetRef(current).Parent)
            {
                Rect r = _tree.Nodes.GetRef(current).Layout.Rect;
                at = _tree.IntoParent(below, at) + new Vector2(r.X, r.Y) + ShiftTaken(current);
            }

            return new Rect(at.X, at.Y, rect.Width, rect.Height);
        }

        Span<Vector2> corners = [new(0, 0), new(rect.Width, 0), new(0, rect.Height), new(rect.Width, rect.Height)];
        for (NodeHandle at = handle; !at.IsNone && at != stop; at = _tree.Nodes.GetRef(at).Parent)
        {
            ref UiNode u = ref _tree.Nodes.GetRef(at);
            Rect box = _tree.DrawnRectOf(at);
            var origin = new Vector2(box.X, box.Y) + ShiftTaken(at);
            Matrix3x2? transform = u.Visual?.Transform;
            var center = new Vector2(box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f));
            bool scrolled = u.Parent != stop;
            for (int c = 0; c < corners.Length; c++)
            {
                Vector2 p = corners[c] + origin;
                p = transform is { } matrix ? Vector2.Transform(p - center, matrix) + center : p;
                corners[c] = scrolled ? _tree.IntoParent(at, p) : p;
            }
        }

        Vector2 min = Vector2.Min(Vector2.Min(corners[0], corners[1]), Vector2.Min(corners[2], corners[3]));
        Vector2 max = Vector2.Max(Vector2.Max(corners[0], corners[1]), Vector2.Max(corners[2], corners[3]));
        return new Rect(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    // Whether the node or a node of the UI tree between it and its parent's node has a transform, or a box between them zooms.
    private bool HasTransformBelow(NodeHandle node, NodeHandle stop)
    {
        for (NodeHandle at = node; !at.IsNone && at != stop; at = _tree.Nodes.GetRef(at).Parent)
        {
            ref UiNode u = ref _tree.Nodes.GetRef(at);
            if (u.Visual?.Transform is not null || (u.Parent != stop && !u.Parent.IsNone && _tree.ScrollStateOf(u.Parent) is { ZoomValue: not 1 }))
            {
                return true;
            }
        }

        return false;
    }

    // The nodes of a list that nests its rows (design §4.4.1, "A flattened tree", VirtualOptions.AccessibleParent): each row the
    // list holds in the tree (in its range, or kept with the focus) goes under the node of its parent item, which is the parent's row's
    // node when the row is held too, and otherwise a node written from the item's information with no node of the UI tree. Rows come
    // in the order of their items, and an item's parent is before it, so a parent's node is made before its children's. Each node's
    // box is found in the list's coordinates and written in its parent's. Returns whether the list's own outline changed.
    private bool SyncOutline(AccessibilityNode list)
    {
        IVirtualHost? host = list.ChildKey is null ? _tree.VirtualHostOf(list.Node) : null;
        if (host is not { HasOutline: true } || HasNoChildren(list.Role, list.States))
        {
            if (list.ChildKey is not null || !_outlineItems.ContainsKey(list.Node))
            {
                return false;
            }

            ClearOwnedRows(list.Node);
            for (int i = 0; i < list.OwnOutlineCount; i++)
            {
                RemoveTree(list.Outline[i]);
            }

            _ = _outlineItems.Remove(list.Node);
            return list.EndOutline(own: true, 0);
        }

        if (_outlineDepth == _outlineScratch.Count)
        {
            _outlineScratch.Add(new OutlineScratch());
        }

        OutlineScratch scratch = _outlineScratch[_outlineDepth++];
        try
        {
            return PlaceRows(list, host, scratch);
        }
        finally
        {
            scratch.Clear();
            _outlineDepth--;
        }
    }

    private bool PlaceRows(AccessibilityNode list, IVirtualHost host, OutlineScratch scratch)
    {
        // The rows in the tree, as CollectBelow holds a flat list's.
        for (NodeHandle child = _tree.Nodes.GetRef(list.Node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            if (_tree.Nodes.GetRef(child).HidesSubtree || IsExcluded(child))
            {
                continue;
            }

            if (host.InRange(child, out int index) || ((HoldsFocus(child) || host.Keeps(child)) && host.IndexOf(child, out index)))
            {
                scratch.Rows.Add(new OutlineRow(index, child));
            }
        }

        if (!_outlineItems.TryGetValue(list.Node, out Dictionary<int, AccessibilityNode>? items))
        {
            items = [];
            _outlineItems[list.Node] = items;
        }

        CollectOld(list, own: true, scratch);
        if (_hadOwned)
        {
            // The items below a row that an owner holds, or held until the row was freed, are not below the list's node.
            foreach (OutlineRow outlineRow in scratch.Rows)
            {
                if (_nodes.TryGetValue(outlineRow.Row, out AccessibilityNode? below))
                {
                    CollectOld(below, own: false, scratch);
                }
            }

            foreach (AccessibilityNode item in items.Values)
            {
                if (scratch.Seen.Add(item))
                {
                    scratch.Old.Add(item);
                }

                CollectOld(item, own: false, scratch);
            }
        }

        // The rows' places across, and where the first row would start: a node written for an item takes its box from them.
        bool changed = false;
        Rect first = scratch.Rows.Count > 0 ? _tree.Nodes.GetRef(scratch.Rows[0].Row).Layout.Rect : default;
        float start = scratch.Rows.Count > 0 ? (host.Horizontal ? first.X : first.Y) - host.PositionOf(scratch.Rows[0].Index) : 0;
        foreach (OutlineRow outlineRow in scratch.Rows)
        {
            int index = outlineRow.Index;
            NodeHandle row = outlineRow.Row;

            // A row an owner holds is among the owner's children (Collect); the items below it go under it there. Before the owner's
            // turn in the update, its node may not be made yet, and SyncOwnedRows comes back after it, or be in another place still,
            // which it leaves here with the items below it.
            NodeHandle owner = OwnerOf(row);
            if (!owner.IsNone)
            {
                if (_nodes.TryGetValue(row, out AccessibilityNode? held))
                {
                    if (held.Parent is { } from && (held.InOutline || from.Node != owner))
                    {
                        Detach(held);
                        LetGo(held);
                        changed |= ListChanged(from, list);
                    }

                    SyncRowPlace(host, held, index);
                    _ = scratch.New.Add(held);
                    scratch.At[index] = new OutlinePlace(held, ScrolledBy(BoundsIn(row, list.Node), row));
                }

                continue;
            }

            // The parents not placed yet, nearest first, then from the top down.
            scratch.Chain.Clear();
            for (int at = host.OutlineParent(index); at >= 0 && !scratch.At.ContainsKey(at); at = host.OutlineParent(at))
            {
                scratch.Chain.Add(at);
            }

            for (int c = scratch.Chain.Count - 1; c >= 0; c--)
            {
                int item = scratch.Chain[c];
                OutlinePlace parentPlace = ParentOf(host, list, item, scratch);
                (AccessibilityNode parent, Rect parentBox) = (parentPlace.Node, parentPlace.Box);
                int id = host.OutlineId(item);
                if (!items.TryGetValue(id, out AccessibilityNode? node))
                {
                    node = new AccessibilityNode(new AccessibilityNodeId(_nextId++), list.Node)
                    {
                        ChildKey = id,
                        InOutline = true,
                        Stamp = _stamp,
                    };
                    _byId[node.Id.Value] = node;
                    _changes.Add(new AccessibilityChange(node.Id, AccessibilityChangeKind.Added));
                    items[id] = node;
                }

                float along = start + host.PositionOf(item);
                float length = host.LengthOf(item);
                Rect box = host.Horizontal ? new Rect(along, first.Y, length, first.Height) : new Rect(first.X, along, first.Width, length);
                changed |= Place(list, node, parent, scratch);
                if (WriteSynthetic(node, host.OutlineItem(item) ?? NoItemInfo, Offset(box, parentBox), host, item))
                {
                    Changed(node);
                }

                scratch.At[item] = new OutlinePlace(node, box);
            }

            {
                OutlinePlace parentPlace = ParentOf(host, list, index, scratch);
                (AccessibilityNode parent, Rect parentBox) = (parentPlace.Node, parentPlace.Box);
                Rect box = BoundsIn(row, list.Node);
                AccessibilityNode node;
                if (_nodes.TryGetValue(row, out AccessibilityNode? existing))
                {
                    // The row may come back from an owner whose turn in the update is still to come.
                    node = existing;
                    if (!node.InOutline)
                    {
                        if (node.Parent is { } from)
                        {
                            changed |= ListChanged(from, list);
                        }

                        Detach(node);
                        node.InOutline = true;
                    }

                    Rect bounds = Offset(box, parentBox);

                    if (node.Bounds != bounds)
                    {
                        node.Bounds = bounds;
                        Changed(node);
                    }

                    SyncRowPlace(host, node, index);
                }
                else
                {
                    node = Make(row, parent, outline: true);
                    node.Bounds = Offset(box, parentBox);
                }

                changed |= Place(list, node, parent, scratch);
                scratch.At[index] = new OutlinePlace(node, ScrolledBy(box, row));
            }
        }

        // The lists that ended shorter, and the nodes that left: a row's node goes with its subtree, after its own outline, whose
        // nodes are placed again or leave on their own.
        foreach (KeyValuePair<AccessibilityNode, int> pair in scratch.Cursor)
        {
            if (pair.Key.EndOutline(own: pair.Key == list, pair.Value))
            {
                changed |= ListChanged(pair.Key, list);
            }
        }

        foreach (AccessibilityNode node in scratch.New)
        {
            if (!scratch.Cursor.ContainsKey(node) && node.EndOutline(own: false, 0))
            {
                changed |= ListChanged(node, list);
            }
        }

        if (!scratch.Cursor.ContainsKey(list))
        {
            changed |= list.EndOutline(own: true, 0);
        }

        foreach (AccessibilityNode old in scratch.Old)
        {
            if (scratch.New.Contains(old))
            {
                continue;
            }

            _ = old.EndOutline(own: false, 0);
            if (old.ChildKey is int id)
            {
                if (_byId.Remove(old.Id.Value))
                {
                    _ = items.Remove(id);
                    host.ReleaseOutlineId(id);
                    _changes.Add(new AccessibilityChange(old.Id, AccessibilityChangeKind.Removed));
                }
            }
            else if (_nodes.TryGetValue(old.Node, out AccessibilityNode? same) && same == old)
            {
                RemoveTree(old);
            }
        }

        return changed;
    }

    // A change of the items moves a row's place and its group's count with no change of the row's own node: the values the list's
    // functions gave are read again. A value the row's information gave changes with the information, which marks the row.
    private void SyncRowPlace(IVirtualHost host, AccessibilityNode node, int index)
    {
        if (!node.PlaceFromList && !node.CountFromList)
        {
            return;
        }

        int position = node.PlaceFromList ? host.OutlinePlace(index) - 1 : node.PositionInSet;
        int size = node.CountFromList ? CountOrNone(host.OutlineCount(index)) : node.SizeOfSet;
        if (node.PositionInSet != position || node.SizeOfSet != size)
        {
            (node.PositionInSet, node.SizeOfSet) = (position, size);
            Changed(node);
        }
    }

    // Takes away the nodes of the items below the rows of a list that owners hold, when the list nests none any more.
    private void ClearOwnedRows(NodeHandle list)
    {
        if (_owned.Count == 0)
        {
            return;
        }

        foreach (NodeHandle row in _owned.Keys)
        {
            if (
                _tree.Nodes.IsAlive(row)
                && _tree.Nodes.GetRef(row).Parent == list
                && _nodes.TryGetValue(row, out AccessibilityNode? node)
                && !node.InOutline
                && node.OutlineCount > node.OwnOutlineCount
            )
            {
                for (int i = node.OwnOutlineCount; i < node.OutlineCount; i++)
                {
                    RemoveTree(node.Outline[i]);
                }

                _ = node.EndOutline(own: false, 0);
                Changed(node);
            }
        }
    }

    // The node an item's node goes under, and its box in the list's coordinates: the list's own node has none.
    private static OutlinePlace ParentOf(IVirtualHost host, AccessibilityNode list, int index, OutlineScratch scratch)
    {
        int parent = host.OutlineParent(index);
        return parent >= 0 && scratch.At.TryGetValue(parent, out OutlinePlace found) ? found : new OutlinePlace(list, default);
    }

    // Puts a node next in its parent's outline: unchanged while the list so far is the same, from where it differs otherwise. Returns
    // whether the list's own outline changed; another node's change is recorded.
    private bool Place(AccessibilityNode list, AccessibilityNode node, AccessibilityNode parent, OutlineScratch scratch)
    {
        _ = scratch.New.Add(node);
        _ = scratch.Cursor.TryGetValue(parent, out int at);
        bool changed = false;
        if (node.Parent != parent)
        {
            // Out of the outline it was in at once: that may be a row's that an owner holds, which this update may take away. The list
            // before this place is not touched, since a node is in one place of one outline.
            if (node.Parent is { } from && from.TakeFromOutline(node))
            {
                changed |= ListChanged(from, list);
            }

            node.Parent = parent;
            Changed(node);
        }

        if (parent.PlaceInOutline(own: parent == list, at, node))
        {
            changed |= ListChanged(parent, list);
        }

        scratch.Cursor[parent] = at + 1;
        return changed;
    }

    // The nodes a part of a node's outline held before this update, and those of the same list under them, that are not collected yet.
    private void CollectOld(AccessibilityNode node, bool own, OutlineScratch scratch)
    {
        int end = own ? node.OwnOutlineCount : node.OutlineCount;
        for (int i = own ? 0 : node.OwnOutlineCount; i < end; i++)
        {
            AccessibilityNode item = node.Outline[i];

            // Only an owner makes a node reachable from two places, so a list with none pays for no set.
            if (!_hadOwned || scratch.Seen.Add(item))
            {
                scratch.Old.Add(item);
                CollectOld(item, own: false, scratch);
            }
        }
    }

    // A row's box, moved by its scroll position when it scrolls: what the boxes of the items below it are counted from, since a reader
    // adds the offset of a node's children to each of them.
    private Rect ScrolledBy(Rect box, NodeHandle row) =>
        _tree.Nodes.GetRef(row).Layout.Style.IsScrollContainer ? Offset(box, _tree.ScrollOffsetOf(row)) : box;

    // The children of a node of the tree: the nodes with a role below its node of the UI tree, down to the first with a role on
    // each path, past the hidden subtrees. The window's children are its tree's, then each open popup's, from the back. A role whose
    // content is its value (a field, an image) has none.
    private void Collect(AccessibilityNode node)
    {
        if (HasNoChildren(node.Role, node.States))
        {
            return;
        }

        bool folding = TakesNameFromContent(node.Role, node.States);
        CollectBelow(node.Node, folding);

        // The nodes this node owns come after its own children, as ARIA's aria-owns puts them (design §13.1, question 46).
        if (_ownedBy.Count > 0 && _ownedBy.TryGetValue(node.Node, out List<NodeHandle>? owned))
        {
            foreach (NodeHandle held in owned)
            {
                if (OwnerOf(held) != node.Node)
                {
                    continue;
                }

                if (IsNestedRow(held) || RoleOf(held, folding) != SemanticsRole.None)
                {
                    _found.Add(held);
                }
                else
                {
                    CollectBelow(held, folding);
                }
            }
        }

        if (node.Node == window.Root)
        {
            foreach (NodeHandle root in _popupRoots)
            {
                if (_tree.Nodes.IsAlive(root) && !_tree.Nodes.GetRef(root).HidesSubtree && !IsExcluded(root))
                {
                    if (RoleOf(root, folding: false) != SemanticsRole.None)
                    {
                        _found.Add(root);
                    }
                    else
                    {
                        CollectBelow(root, folding: false);
                    }
                }
            }
        }
    }

    private void CollectBelow(NodeHandle parent, bool folding)
    {
#if DEBUG
        // A node with no role is no node of the tree, so its live setting says nothing (design §4.4.1, "Live regions"; Issue #1740).
        // Below a node that takes its name from its content, a text leaf has no role either, and its text is that node's name.
        if (
            !folding
            && _tree.AccessibilityInfoOf(parent)?.Live is SemanticsLive.Polite or SemanticsLive.Assertive
            && RoleOf(parent, folding: false) == SemanticsRole.None
        )
        {
            Invariant.Fail(
                "A node has a live setting (AccessibilityInfo.Live) and no role, so it is not in the accessibility tree and nothing is announced; give it a role, such as Status, Alert, or Group."
            );
        }
#endif

        // A virtualized list's rows in the tree are those it lays out, and a row it keeps outside its range while the row holds
        // the focus; a row kept for the pointer's capture, a drag, or KeepAlive is not (design §4.4.1, "Virtualized lists"). A list
        // that nests its rows places their nodes itself (SyncOutline), after its children. The list's pinned children, such as its
        // scroll bars (design §13.1, "The scroll group"), are no rows: they are its children either way.
        IVirtualHost? rows = _tree.VirtualHostOf(parent);
        bool outline = rows is { HasOutline: true };
        for (NodeHandle child = _tree.Nodes.GetRef(parent).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            ref readonly UiNode node = ref _tree.Nodes.GetRef(child);
            if (node.HidesSubtree || IsExcluded(child))
            {
                continue;
            }

            if (rows is not null && !node.Layout.Style.Pinned && (outline || !ShowsRow(rows, child)))
            {
                continue;
            }

            // A node owned is under its owner's node.
            if (!OwnerOf(child).IsNone)
            {
                _partMetOwned = true;
                continue;
            }

            if (RoleOf(child, folding) != SemanticsRole.None)
            {
                _found.Add(child);
            }
            else
            {
                CollectBelow(child, folding);
            }
        }
    }

    // Whether a node is left out with its subtree (design §4.4.1, "Excluded nodes").
    private bool IsExcluded(NodeHandle node) => _tree.IsAccessibilityExcluded(node);

    private bool HoldsFocus(NodeHandle node)
    {
        NodeHandle focused = window.Focus.Focused;
        return _tree.Nodes.IsAlive(focused) && _tree.IsInSubtree(focused, node);
    }

    // Whether a virtualized list's row is in the tree: in its range, holding the focus, or kept by the list (VirtualOptions.KeptIndex).
    private bool ShowsRow(IVirtualHost rows, NodeHandle row) => rows.InRange(row, out _) || HoldsFocus(row) || rows.Keeps(row);

    // The node that owns a node of the UI tree in the accessibility tree now (AccessibleOwner), or none, when the node stays under the
    // node above it. An update with a mark near one reads them all once, before its work (ReadHolders), so that all of it sees the same.
    private NodeHandle OwnerOf(NodeHandle node) => _owned.Count > 0 && _owned.TryGetValue(node, out Owned? owned) ? owned.Holder : default;

    // Whether a node can be under the owner it names, but for where the owner is: no owner, an owner gone or of another tree, the node
    // itself, and one whose role is none or holds no children own nothing, and neither the node nor the owner may be hidden, left out,
    // or a row its list does not hold there.
    private bool MayHold(NodeHandle node, NodeHandle owner) =>
        owner != node
        && _tree.Nodes.IsAlive(owner)
        && RoleOf(owner, folding: false) != SemanticsRole.None
        && !HoldsNone(owner)
        && Shown(node)
        && Shown(owner);

    // Whether a node has a role whose nodes hold no others. The states that say so are a part's (Editable), read from its information:
    // the node's own are those of the last update.
    private bool HoldsNone(NodeHandle node) =>
        HasNoChildren(RoleOf(node, folding: false), _tree.AccessibilityInfoOf(node)?.PartStates ?? AccessibilityStates.None);

    // Whether the owner taken for a node cannot hold it: the way up from the owner, by the owners taken for the nodes on it, leads back
    // to the node, or meets, before the first of those, a node that holds no others. When what comes after makes it fail, one of the
    // nodes there loses its owner first, and the way is another then.
    private bool LeadsNowhere(NodeHandle node)
    {
        int jumps = 0;
        for (NodeHandle at = _owned[node].Taken; !at.IsNone; )
        {
            if (at == node)
            {
                return true;
            }

            NodeHandle parent = _tree.Nodes.GetRef(at).Parent;
            NodeHandle jump = _owned.TryGetValue(at, out Owned? owned) ? owned.Taken : default;
            if (jump.IsNone && !parent.IsNone && IsNestedRow(at) && _tree.VirtualHostOf(parent) is { } rows && rows.IndexOf(at, out int index))
            {
                // The items a row is nested under are above it in the tree, though their rows are beside it in the UI tree.
                for (int item = rows.OutlineParent(index); item >= 0 && jump.IsNone; item = rows.OutlineParent(item))
                {
                    NodeHandle row = OwnedRowOf(rows, parent, item);
                    if (row == node)
                    {
                        return true;
                    }

                    jump = row.IsNone ? default : _owned[row].Taken;
                }
            }

            if (!jump.IsNone)
            {
                // A ring the node is not in: its own nodes lose their owners.
                if (++jumps > _owned.Count)
                {
                    return false;
                }

                at = jump;
                continue;
            }

            if (jumps == 0 && !parent.IsNone && HoldsNone(parent))
            {
                return true;
            }

            at = parent;
        }

        return false;
    }

    // Whether a node taken from a node's children may go under another node in this update.
    private bool KeepsMoved => _contentPlaced || _owned.Count > 0;

    // Whether a node taken from a node's children still has a node of its own, wherever it goes. A node with no role now gives its
    // children to the node above, and so leaves the tree at once: its own update would take them back. A text that a role above folds
    // into its name does the same, so a text goes on only when nothing is below it.
    private bool MayMove(NodeHandle node) =>
        _tree.Nodes.IsAlive(node)
        && (
            IsNestedRow(node)
            || RoleOf(node, folding: true) != SemanticsRole.None
            || (_tree.Nodes.GetRef(node).FirstChild.IsNone && RoleOf(node, folding: false) != SemanticsRole.None)
        )
        && Shown(node);

    // Whether a node is a row of a list that nests its rows (VirtualOptions.AccessibleParent).
    private bool IsNestedRow(NodeHandle node)
    {
        ref readonly UiNode n = ref _tree.Nodes.GetRef(node);
        return !n.Parent.IsNone && !n.Layout.Style.Pinned && _tree.VirtualHostOf(n.Parent) is { HasOutline: true };
    }

    // The row of an item among the nodes with an owner's signal, or none: there are few.
    private NodeHandle OwnedRowOf(IVirtualHost rows, NodeHandle list, int item)
    {
        foreach (NodeHandle node in _owned.Keys)
        {
            if (_tree.Nodes.IsAlive(node) && _tree.Nodes.GetRef(node).Parent == list && rows.IndexOf(node, out int index) && index == item)
            {
                return node;
            }
        }

        return default;
    }

    // Whether no box at or above a node is hidden or left out, or a row its list does not hold there.
    private bool Shown(NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            ref readonly UiNode n = ref _tree.Nodes.GetRef(at);
            if (n.HidesSubtree || IsExcluded(at))
            {
                return false;
            }

            if (!n.Parent.IsNone && !n.Layout.Style.Pinned && _tree.VirtualHostOf(n.Parent) is { } rows && !ShowsRow(rows, at))
            {
                return false;
            }
        }

        return true;
    }

    // The virtualized list an owner holds the rows of, the first it owns: none when it owns none.
    private IVirtualHost? OwnedListOf(NodeHandle owner)
    {
        if (!_ownedBy.TryGetValue(owner, out List<NodeHandle>? owned))
        {
            return null;
        }

        foreach (NodeHandle held in owned)
        {
            if (_tree.VirtualHostOf(held) is { } list && OwnerOf(held) == owner)
            {
                return list;
            }
        }

        return null;
    }

    // The owner read for a node owned, in the table of the nodes each owner names.
    private void Own(NodeHandle node, NodeHandle owner)
    {
        if (owner.IsNone)
        {
            return;
        }

        if (!_ownedBy.TryGetValue(owner, out List<NodeHandle>? owned))
        {
            owned = _listPool.Count > 0 ? _listPool.Pop() : [];
            _ownedBy[owner] = owned;
        }

        owned.Add(node);
    }

    private void Disown(NodeHandle node, NodeHandle owner)
    {
        if (!owner.IsNone && _ownedBy.TryGetValue(owner, out List<NodeHandle>? owned) && owned.Remove(node) && owned.Count == 0)
        {
            _ = _ownedBy.Remove(owner);
            _listPool.Push(owned);
        }
    }

    // What a watch of an owner's signal calls when the signal changes: the next update reads it.
    private void OwnerChanged(NodeHandle node)
    {
        if (_ownersChanged.Add(node))
        {
            window.NoteWork();
        }
    }

    // Reads the signals of the owners that changed: a node whose owner is another takes its place under the new one.
    private void ReadOwners()
    {
        foreach (NodeHandle node in _ownersChanged)
        {
            if (!_tree.Nodes.IsAlive(node) || !_owned.TryGetValue(node, out Owned? owned))
            {
                continue;
            }

            NodeHandle before = owned.Read;
            owned.Watch.Track();
            if (owned.Read != before)
            {
                Disown(node, before);
                Own(node, owned.Read);
                MarkOwnership(node, before, owned.Read);
                _ownedNearValid = false;
            }
        }

        _ownersChanged.Clear();
    }

    // Whether a mark of this update may change which owner takes a node owned, or where one is. Every change of a role, a state, a hidden
    // or excluded box, a list of children, a scroll position, and a box's place marks its own node, so that it is enough to look for
    // the marks among the nodes at and above those owned and their owners.
    private bool OwnedReached()
    {
        if (_ownedNearValid)
        {
            return MarksNearOwned();
        }

        FindOwnedNear();
        return true;
    }

    private bool MarksNearOwned()
    {
        foreach (NodeHandle node in _marked)
        {
            if (_ownedNear.Contains(node))
            {
                return true;
            }
        }

        foreach (NodeHandle node in _markedChildren)
        {
            if (_ownedNear.Contains(node))
            {
                return true;
            }
        }

        foreach (NodeHandle node in _markedSelf)
        {
            if (_ownedNear.Contains(node))
            {
                return true;
            }
        }

        foreach (NodeHandle node in _renewed)
        {
            if (_ownedNear.Contains(node))
            {
                return true;
            }
        }

        return false;
    }

    private void FindOwnedNear()
    {
        _ownedNear.Clear();
        _ = _ownedNear.Add(window.Root);
        foreach (NodeHandle node in _owned.Keys)
        {
            AddNear(node);
        }

        foreach (NodeHandle owner in _ownedBy.Keys)
        {
            AddNear(owner);
        }

        _ownedNearValid = true;
    }

    // Adds a node and those above it, up to the first there already.
    private void AddNear(NodeHandle node)
    {
        for (NodeHandle at = node; _tree.Nodes.IsAlive(at) && _ownedNear.Add(at); )
        {
            at = _tree.Nodes.GetRef(at).Parent;
        }
    }

    // Finds the owner that takes each node owned now (OwnerOf), and marks what changed: it depends on the roles, the hidden and excluded
    // boxes, and the owners above both, which mark neither. Every owner that may hold its node is taken first, and those that lead
    // nowhere are given up, all of a pass together, so that the answer is the same whatever the order the nodes took their owners in.
    // The nodes of one owner are put in the order of the UI tree, which a list built again changes.
    private void ReadHolders()
    {
        OwnersRead++;
        foreach (KeyValuePair<NodeHandle, Owned> pair in _owned)
        {
            pair.Value.Taken = _tree.Nodes.IsAlive(pair.Key) && MayHold(pair.Key, pair.Value.Read) ? pair.Value.Read : default;
        }

        bool gaveUp = true;
        while (gaveUp)
        {
            gaveUp = false;
            foreach (KeyValuePair<NodeHandle, Owned> pair in _owned)
            {
                pair.Value.GivenUp = !pair.Value.Taken.IsNone && LeadsNowhere(pair.Key);
                gaveUp |= pair.Value.GivenUp;
            }

            foreach (KeyValuePair<NodeHandle, Owned> pair in _owned)
            {
                if (pair.Value.GivenUp)
                {
                    pair.Value.Taken = default;
                }
            }
        }

        foreach (KeyValuePair<NodeHandle, Owned> pair in _owned)
        {
            NodeHandle before = pair.Value.Holder;
            if (pair.Value.Taken != before)
            {
                pair.Value.Holder = pair.Value.Taken;
                if (Root is not null)
                {
                    MarkOwnership(pair.Key, before, pair.Value.Holder);
                }
            }
        }

        foreach (KeyValuePair<NodeHandle, List<NodeHandle>> pair in _ownedBy)
        {
            if (Sort(pair.Value) && Root is not null && _tree.Nodes.IsAlive(pair.Key))
            {
                MarkChildren(pair.Key);
            }
        }
    }

    // Puts nodes in the order of the UI tree, and returns whether one moved: an insertion sort, since they are few and in order in
    // nearly every update.
    private bool Sort(List<NodeHandle> nodes)
    {
        bool moved = false;
        for (int i = 1; i < nodes.Count; i++)
        {
            NodeHandle node = nodes[i];
            int at = i;
            while (at > 0 && IsBefore(node, nodes[at - 1]))
            {
                nodes[at] = nodes[at - 1];
                at--;
            }

            nodes[at] = node;
            moved |= at != i;
        }

        return moved;
    }

    // Whether a node comes before another in the UI tree, a node before those below it.
    private bool IsBefore(NodeHandle a, NodeHandle b)
    {
        (int depthA, int depthB) = (UiDepthOf(a), UiDepthOf(b));
        (NodeHandle atA, NodeHandle atB) = (a, b);
        for (int i = depthA; i > depthB; i--)
        {
            atA = _tree.Nodes.GetRef(atA).Parent;
        }

        for (int i = depthB; i > depthA; i--)
        {
            atB = _tree.Nodes.GetRef(atB).Parent;
        }

        if (atA == atB)
        {
            return depthA < depthB;
        }

        while (_tree.Nodes.GetRef(atA).Parent != _tree.Nodes.GetRef(atB).Parent)
        {
            (atA, atB) = (_tree.Nodes.GetRef(atA).Parent, _tree.Nodes.GetRef(atB).Parent);
        }

        // Two trees of their own, such as two popups': any order that stays the same.
        if (_tree.Nodes.GetRef(atA).Parent.IsNone)
        {
            return atA.Index < atB.Index;
        }

        // From both at once, so that neighbours, as sorted nodes often are, end the walk at its first step.
        for (NodeHandle afterA = atA, afterB = atB; ; )
        {
            afterA = afterA.IsNone ? default : _tree.Nodes.GetRef(afterA).NextSibling;
            afterB = afterB.IsNone ? default : _tree.Nodes.GetRef(afterB).NextSibling;
            if (afterA == atB || afterB.IsNone)
            {
                return true;
            }

            if (afterB == atA || afterA.IsNone)
            {
                return false;
            }
        }
    }

    private int UiDepthOf(NodeHandle node)
    {
        int depth = 0;
        for (NodeHandle at = _tree.Nodes.GetRef(node).Parent; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            depth++;
        }

        return depth;
    }

    // Places again the rows of the lists that nest theirs and have one that an owner holds: the owner's node may have been made, or
    // have taken the row, after the list's turn in the update. A row made here may own a row of another list, which comes again then: no more
    // times than there are nodes owned.
    private void SyncOwnedRows()
    {
        ulong made = 0;
        for (int pass = 0; made != _nextId && pass <= _owned.Count; pass++)
        {
            made = _nextId;
            _outlineLists.Clear();
            foreach (KeyValuePair<NodeHandle, Owned> pair in _owned)
            {
                if (
                    !pair.Value.Holder.IsNone
                    && _tree.Nodes.IsAlive(pair.Key)
                    && IsNestedRow(pair.Key)
                    && _nodes.TryGetValue(_tree.Nodes.GetRef(pair.Key).Parent, out AccessibilityNode? list)
                    && !_outlineLists.Contains(list)
                )
                {
                    _outlineLists.Add(list);
                }
            }

            foreach (AccessibilityNode list in _outlineLists)
            {
                if (SyncOutline(list))
                {
                    Changed(list);
                }
            }
        }

        _outlineLists.Clear();
    }

    // A node's owner changed: the owner before, the owner now, and the node above the node owned take their children again, and the
    // scroll containers around the two owners their clipping.
    private void MarkOwnership(NodeHandle node, NodeHandle before, NodeHandle after)
    {
        if (_tree.Nodes.IsAlive(before))
        {
            MarkChildren(before);
            MarkClipping(before);
        }

        if (_tree.Nodes.IsAlive(after))
        {
            MarkChildren(after);
            MarkClipping(after);
        }

        MarkAbove(node);
    }

    // Whether an owner of nodes is at or below a node of the UI tree, which then does not clip its children.
    private bool HoldsOwner(NodeHandle box)
    {
        if (_ownedBy.Count == 0)
        {
            return false;
        }

        foreach (NodeHandle owner in _ownedBy.Keys)
        {
            if (_tree.IsInSubtree(owner, box))
            {
                return true;
            }
        }

        return false;
    }

    // The scroll containers at and above an owner, whose clipping depends on the owners inside them, make their nodes again.
    private void MarkClipping(NodeHandle owner)
    {
        for (NodeHandle at = owner; !at.IsNone && _tree.Nodes.IsAlive(at); at = _tree.Nodes.GetRef(at).Parent)
        {
            if (_tree.Nodes.GetRef(at).Layout.Style.IsScrollContainer)
            {
                MarkSelf(at);
            }
        }
    }

    // The node above a node owned takes its children again: the node goes back there when its owner leaves the tree.
    private void MarkAbove(NodeHandle node)
    {
        if (_tree.Nodes.IsAlive(node) && _tree.Nodes.GetRef(node).Parent is { IsNone: false } parent)
        {
            MarkChildren(parent);
        }
    }

    // Takes a node out of its parent's children, or out of the outline its list put it in.
    private static void Detach(AccessibilityNode node)
    {
        if (node.Parent is { } parent)
        {
            _ = node.InOutline ? parent.TakeFromOutline(node) : parent.Children.Remove(node);
            node.Parent = null;
        }

        node.InOutline = false;
    }

    // Moves a node made under another node to a node made now, with its subtree.
    private AccessibilityNode Adopt(AccessibilityNode existing, AccessibilityNode node)
    {
        if (existing.Parent is { } previous)
        {
            Detach(existing);
            Changed(previous);
            if (previous.JoinsNames)
            {
                QueueJoin(previous);
            }
        }

        existing.Parent = node;
        existing.Bounds = BoundsOf(existing);
        Moved(existing);
        return existing;
    }

    // Whether a node has a click handler of its own in the bubble phase, which a click routed from the node reaches first.
    private static bool TakesClick(NodeInput input)
    {
        foreach (HandlerEntry entry in input.Handlers)
        {
            if (entry.Kind == PointerEventKind.Click && entry.Phase == EventPhase.Bubble)
            {
                return true;
            }
        }

        return false;
    }

    // The nodes of a text leaf's link ranges (design §4.8): one Hyperlink node for each link, after the node's children, named by
    // the link's text and boxed by its lines. A text leaf whose text a role above folds into its name has no node of its own, and so
    // none of its links. Returns whether a link node was made or taken away.
    private bool SyncLinks(AccessibilityNode node)
    {
        int count =
            node.Role == SemanticsRole.Text && _tree.Nodes.GetRef(node.Node).Text is { Ranges: { HasLinks: true } ranges } ? ranges.Links.Length : 0;
        bool changed = false;
        while (node.Links.Count > count)
        {
            AccessibilityNode last = node.Links[^1];
            node.Links.RemoveAt(node.Links.Count - 1);
            _ = _byId.Remove(last.Id.Value);
            _changes.Add(new AccessibilityChange(last.Id, AccessibilityChangeKind.Removed));
            changed = true;
        }

        for (int i = 0; i < count; i++)
        {
            if (i == node.Links.Count)
            {
                var link = new AccessibilityNode(new AccessibilityNodeId(_nextId++), node.Node)
                {
                    Parent = node,
                    LinkIndex = i,
                    Role = SemanticsRole.Hyperlink,
                    States = AccessibilityStates.Clickable,
                };
                _ = WriteLink(link);
                link.Stamp = _stamp;
                _byId[link.Id.Value] = link;
                node.Links.Add(link);
                _changes.Add(new AccessibilityChange(link.Id, AccessibilityChangeKind.Added));
                changed = true;
            }
            else if (WriteLink(node.Links[i]))
            {
                Changed(node.Links[i]);
            }
        }

        return changed;
    }

    // A link node's name, the text of the link's ranges joined, and its box in its text leaf's border box: from the caret at the
    // link's start to the caret at its end on one line, and the lines it spans at the content's width on more.
    private bool WriteLink(AccessibilityNode link)
    {
        TextLeaf leaf = _tree.Nodes.GetRef(link.Node).Text!;
        TextRanges ranges = leaf.Ranges!;
        _name.Clear();
        int start = -1;
        int end = -1;
        foreach (PaintRun run in ranges.Paint)
        {
            if (run.Link == link.LinkIndex)
            {
                start = start < 0 ? run.Start : start;
                end = run.Start + run.Length;
                _ = _name.Append(leaf.Text.Slice(run.Start, run.Length));
            }
        }

        string? name =
            _name.Length == 0 ? null
            : link.Name is { } before && _name.Equals(before.AsSpan()) ? before
            : _name.ToString();
        Rect bounds = BoxOf(_tree, link.Node, start, end);

        string? url = ranges.Links[link.LinkIndex].Uri is { } uri ? Launcher.TextOf(uri) : null;

        // A link that takes the focus is focusable, and has the focus of assistive technology while it has the leaf's (design §13.1,
        // "文書の表示", "読み上げのフォーカス").
        AccessibilityStates states = AccessibilityStates.Clickable;
        if (ranges.IsLinkStop)
        {
            states |= AccessibilityStates.Focusable;
            if (window.Focus.Focused == link.Node && window.Focus.FocusedLink == link.LinkIndex)
            {
                states |= AccessibilityStates.Focused;
            }
        }

        bool changed = link.Name != name || link.Bounds != bounds || link.Url != url || link.States != states;
        link.Name = name;
        link.Bounds = bounds;
        link.Url = url;
        link.States = states;
        return changed;
    }

    /// <summary>
    /// Returns the box of a link of a text leaf in the leaf's border box: from the caret at the link's start to the caret at its end on
    /// one line, and the lines it spans at the content's width on more (design §4.8, "a11y"). The node of the link has it, and a move of
    /// Tab to a link brings it into view (design §13.1, "文書の表示").
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="leaf">The text leaf's node.</param>
    /// <param name="link">The index of the link.</param>
    /// <returns>The box; empty when the leaf has no lines or the link no text.</returns>
    internal static Rect LinkBoxOf(UiTree tree, NodeHandle leaf, int link)
    {
        int start = -1;
        int end = -1;
        foreach (PaintRun run in tree.Nodes.GetRef(leaf).Text!.Ranges!.Paint)
        {
            if (run.Link == link)
            {
                start = start < 0 ? run.Start : start;
                end = run.Start + run.Length;
            }
        }

        return BoxOf(tree, leaf, start, end);
    }

    // The box of the text from start to end, in the leaf's border box, as LinkBoxOf says; empty for a start of -1.
    private static Rect BoxOf(UiTree tree, NodeHandle node, int start, int end)
    {
        TextLeaf leaf = tree.Nodes.GetRef(node).Text!;
        if (start < 0 || !TextCaret.HasLines(leaf))
        {
            return default;
        }

        Rect first = TextCaret.CaretGeometry(leaf, start, Affinity.Downstream).Rect;
        Rect last = TextCaret.CaretGeometry(leaf, end, Affinity.Upstream).Rect;
        Edges edges = leaf.PaddingBorder;
        if (first.Y == last.Y)
        {
            (float left, float right) = TextCaret.TurnedExtent(leaf, start, end) ?? (first.X, last.X);
            return new Rect(edges.Left + left, edges.Top + first.Y, right - left, first.Height);
        }

        Rect box = tree.Nodes.GetRef(node).Layout.Rect;
        float width = box.Width - edges.Left - edges.Right;
        return new Rect(edges.Left, edges.Top + first.Y, width, last.Y + last.Height - first.Y);
    }

    // A node's role: the window's; the one its information gives (None leaves it out); a virtualized list's box and its rows; a box
    // that scrolls; a text leaf that no node above takes as its name; a Group for a node that takes the focus, so that the focus is
    // never on a node outside the tree.
    private SemanticsRole RoleOf(NodeHandle handle, bool folding)
    {
        if (handle == window.Root)
        {
            return SemanticsRole.Window;
        }

        if (_tree.AccessibilityInfoOf(handle)?.Role is { } role)
        {
            return role;
        }

        ref UiNode n = ref _tree.Nodes.GetRef(handle);
        if (_tree.VirtualHostOf(handle) is not null)
        {
            return SemanticsRole.List;
        }

        if (!n.Parent.IsNone && _tree.VirtualHostOf(n.Parent) is not null)
        {
            return SemanticsRole.ListItem;
        }

        if (n.Layout.Style.IsScrollContainer)
        {
            return SemanticsRole.ScrollViewer;
        }

        if (n.Text is not null && !folding)
        {
            return SemanticsRole.Text;
        }

        // A node whose draw function adds nodes is a group when it gives no role, so that the nodes have a node to be in (the owner's
        // decision in the Grill of PR #896).
        return n.Input is { Focusable: true } || _tree.AccessibleChildrenOf(handle) is not null ? SemanticsRole.Group : SemanticsRole.None;
    }

    // The text of the leaves of a node's subtree that have no role, in preorder, joined by one space, or the text the part gives in
    // its place, built in a buffer: returns whether there is any, so that a name of text makes no string (design §4.4.1, "The buffer of
    // a name").
    private bool FoldText(StringBuilder text, NodeHandle handle, string? given)
    {
        text.Clear();
        if (given is not null)
        {
            _ = text.Append(given);
            return text.Length > 0;
        }

        AppendText(text, handle, top: true);
        return text.Length > 0;
    }

    private void AppendText(StringBuilder text, NodeHandle handle, bool top)
    {
        ref UiNode n = ref _tree.Nodes.GetRef(handle);

        // A node that is a node of the tree under the folding one (CollectBelow) gives its text to its own node, not to the name.
        if (n.HidesSubtree || IsExcluded(handle) || (!top && RoleOf(handle, folding: true) != SemanticsRole.None))
        {
            return;
        }

        TextLeaf? withInlines = null;
        if (n.Text is { } leaf && leaf.Text.Length > 0)
        {
            if (leaf.Ranges is { HasInlines: true })
            {
                withInlines = leaf;
                AppendWithInlines(text, leaf);
            }
            else
            {
                if (text.Length > 0)
                {
                    _ = text.Append(' ');
                }

                _ = text.Append(leaf.Text);
            }
        }

        for (NodeHandle child = _tree.Nodes.GetRef(handle).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
        {
            if (withInlines is null || !IsInline(withInlines.Ranges!.Inlines, child))
            {
                AppendText(text, child, top: false);
            }
        }
    }

    // A leaf's text with its inline objects (design §4.8): each U+FFFC is left out, and the text of the child it stands for, when it is
    // no node of its own, is put in its place, so that "Page [field] of 12" reads in the order it shows. The spaces around a U+FFFC
    // become one, and none is left at the ends.
    private void AppendWithInlines(StringBuilder text, TextLeaf leaf)
    {
        if (text.Length > 0)
        {
            _ = text.Append(' ');
        }

        ReadOnlySpan<char> all = leaf.Text;
        ReadOnlySpan<InlineObject> inlines = leaf.Ranges!.Inlines;
        int from = 0;
        for (int k = 0; k <= inlines.Length; k++)
        {
            int to = k < inlines.Length ? Math.Clamp(inlines[k].Position, from, all.Length) : all.Length;
            ReadOnlySpan<char> part = all[from..to];
            _ = text.Append(text.Length == 0 || char.IsWhiteSpace(text[^1]) ? part.TrimStart() : part);
            TrimEnd(text);
            if (k < inlines.Length)
            {
                AppendText(text, inlines[k].Child, top: false);
                from = Math.Min(to + 1, all.Length);
            }
        }
    }

    private static void TrimEnd(StringBuilder text)
    {
        int end = text.Length;
        while (end > 0 && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        text.Length = end;
    }

    private static bool IsInline(ReadOnlySpan<InlineObject> inlines, NodeHandle child)
    {
        foreach (InlineObject inline in inlines)
        {
            if (inline.Child == child)
            {
                return true;
            }
        }

        return false;
    }

    private AccessibilityStates StatesOf(NodeHandle handle, AccessibilityInfo? info, SemanticsRange? range)
    {
        ref UiNode n = ref _tree.Nodes.GetRef(handle);
        var states = AccessibilityStates.None;
        if ((n.Pseudo & PseudoState.Disabled) != 0)
        {
            states |= AccessibilityStates.Disabled;
        }

        // A leaf whose links take the focus gives it to the node of its focused link (design §13.1, "読み上げのフォーカス").
        if (window.Focus.Focused == handle && window.Focus.FocusedLink < 0)
        {
            states |= AccessibilityStates.Focused;
        }

        if (n.Input is { Focusable: true })
        {
            states |= AccessibilityStates.Focusable;
        }

        if (n.Input is { } input && TakesClick(input))
        {
            states |= AccessibilityStates.Clickable;
        }

        // A list that nests its rows does not clip them: AccessKit leaves out a clipped node's child whose box and neighbours' boxes are
        // outside its box, with the child's subtree, and the node of an item above the viewport holds the rows that show (design
        // §4.4.1, "A flattened tree"). Nor does a box with an owner inside it, whose nodes owned are not where the owner is: the column
        // view's box, whose columns scrolled out to the left hold the columns that show (design §4.4.1, Issue #1434).
        if (n.Layout.Style.IsScrollContainer && _tree.VirtualHostOf(handle) is not { HasOutline: true } && !HoldsOwner(handle))
        {
            states |= AccessibilityStates.ClipsChildren;
        }

        // The scrolling a scroll container offers: the directions it can move in now, and a jump while it has room to scroll (design
        // §4.4.1, "The shape of AX4"; Flutter's scroll_position.dart, lines 754 to 765). A disabled one offers none.
        ref readonly LayoutStyle style = ref n.Layout.Style;
        if ((states & AccessibilityStates.Disabled) == 0 && (style.OverflowX == Overflow.Scroll || style.OverflowY == Overflow.Scroll))
        {
            states |= ScrollStatesOf(handle, style.OverflowX == Overflow.Scroll, style.OverflowY == Overflow.Scroll);
        }

        // The states a wrapping part adds (a field's Invalid and Required) join the app's and the part's.
        SemanticsStates own = (info?.States ?? SemanticsStates.None) | _tree.AddedAccessibilityStatesOf(handle);
        AccessibilityStates handled = _tree.AccessibilityHandlersOf(handle)?.States() ?? AccessibilityStates.None;

        // One true value of the open state: a popup's anchor's comes from its popup, another node's from the app's two bits, of which
        // Expanded alone is not read (design §4.4.1, "States").
        if (_tree.IsPopupAnchor(handle))
        {
            states |= AccessibilityStates.Expandable;
            if ((n.Pseudo & PseudoState.Open) != 0)
            {
                states |= AccessibilityStates.Expanded;
            }
        }
        else if ((own & SemanticsStates.Expandable) != 0)
        {
#if DEBUG
            if ((handled & AccessibilityStates.ExpandsByHandler) == 0)
            {
                Invariant.Fail(
                    "A node is expandable (SemanticsStates.Expandable) with no popup and no handler of Expand or Collapse (OnExpand, OnCollapse)."
                );
            }
#endif
            states |= AccessibilityStates.Expandable;
            if ((own & SemanticsStates.Expanded) != 0)
            {
                states |= AccessibilityStates.Expanded;
            }
        }

        // A range no handler can change is read-only, so that UIA does not show a value it can write (design §4.4.1, "Read-only"):
        // the information's, or the one a part gives (a read-only rating's, design §13.1, "Rating").
        if (
            range is not null
            && (handled & (AccessibilityStates.Increments | AccessibilityStates.Decrements | AccessibilityStates.SetsRangeValue)) == 0
        )
        {
            states |= AccessibilityStates.ReadOnly;
        }

        return states | AppStates(own) | handled | (info?.PartStates ?? AccessibilityStates.None);
    }

    // The scrolling actions a scroll container can take now, on the axes that scroll: back while its position is above 0, on while it is
    // below the largest, and a jump while the largest is above 0 on one of them.
    private AccessibilityStates ScrollStatesOf(NodeHandle handle, bool horizontal, bool vertical)
    {
        Vector2 position = _tree.ScrollOffsetOf(handle);
        Size max = _tree.MaxScrollOffsetOf(handle);
        var states = AccessibilityStates.None;
        if (vertical)
        {
            states |= position.Y > 0 ? AccessibilityStates.ScrollsUp : AccessibilityStates.None;
            states |= position.Y < max.Height ? AccessibilityStates.ScrollsDown : AccessibilityStates.None;
        }

        if (horizontal)
        {
            states |= position.X > 0 ? AccessibilityStates.ScrollsLeft : AccessibilityStates.None;
            states |= position.X < max.Width ? AccessibilityStates.ScrollsRight : AccessibilityStates.None;
        }

        if ((vertical && max.Height > 0) || (horizontal && max.Width > 0))
        {
            states |= AccessibilityStates.SetsScrollOffset;
        }

        return states;
    }

    // The states only the app knows, but the open state, as the tree's.
    private static AccessibilityStates AppStates(SemanticsStates own)
    {
        // Most nodes have none: one test, not nine.
        if (own == SemanticsStates.None)
        {
            return AccessibilityStates.None;
        }

        var states = AccessibilityStates.None;
        if ((own & SemanticsStates.Checked) != 0)
        {
            states |= AccessibilityStates.Checked;
        }

        if ((own & SemanticsStates.Mixed) != 0)
        {
            states |= AccessibilityStates.Mixed;
        }

        if ((own & SemanticsStates.Selected) != 0)
        {
            states |= AccessibilityStates.Selected;
        }

        if ((own & SemanticsStates.ReadOnly) != 0)
        {
            states |= AccessibilityStates.ReadOnly;
        }

        if ((own & SemanticsStates.Required) != 0)
        {
            states |= AccessibilityStates.Required;
        }

        if ((own & SemanticsStates.Invalid) != 0)
        {
            states |= AccessibilityStates.Invalid;
        }

        if ((own & SemanticsStates.Multiselectable) != 0)
        {
            states |= AccessibilityStates.Multiselectable;
        }

        if ((own & SemanticsStates.Busy) != 0)
        {
            states |= AccessibilityStates.Busy;
        }

        if ((own & SemanticsStates.Modal) != 0)
        {
            states |= AccessibilityStates.Modal;
        }

        if ((own & SemanticsStates.Checkable) != 0)
        {
            states |= AccessibilityStates.Checkable;
        }

        if ((own & SemanticsStates.Selectable) != 0)
        {
            states |= AccessibilityStates.Selectable;
        }

        return states;
    }

    // The roles that take their name from the text of their content, whose text leaves are not nodes of their own (Flutter merges a
    // button's children, Avalonia names a button by its content).
    // The roles row AX1 added take their name from their content as the table of roles says (design §4.4.1, "The shape AX1 adds").
    // A combo box the user types in is a text field: its text is its value, not its name.
    private static bool TakesNameFromContent(SemanticsRole role, AccessibilityStates states) =>
        IsEditableComboBox(role, states)
            ? false
            : role
                is SemanticsRole.Button
                    or SemanticsRole.CheckBox
                    or SemanticsRole.RadioButton
                    or SemanticsRole.ComboBox
                    or SemanticsRole.Hyperlink
                    or SemanticsRole.ListItem
                    or SemanticsRole.MenuItem
                    or SemanticsRole.TabItem
                    or SemanticsRole.ToolTip
                    or SemanticsRole.Text
                    or SemanticsRole.Status
                    or SemanticsRole.Alert
                    or SemanticsRole.Switch
                    or SemanticsRole.MenuItemCheckBox
                    or SemanticsRole.MenuItemRadio
                    or SemanticsRole.ListBoxItem
                    or SemanticsRole.TreeItem
                    or SemanticsRole.Cell
                    or SemanticsRole.GridCell
                    or SemanticsRole.ColumnHeader
                    or SemanticsRole.RowHeader
                    or SemanticsRole.Heading
                    or SemanticsRole.Disclosure;

    // The roles whose content is their value, with no children in the tree, and a combo box the user types in.
    private static bool HasNoChildren(SemanticsRole role, AccessibilityStates states) =>
        IsEditableComboBox(role, states)
        || role
            is SemanticsRole.Edit
                or SemanticsRole.Image
                or SemanticsRole.Slider
                or SemanticsRole.ProgressBar
                or SemanticsRole.Separator
                or SemanticsRole.Meter
                or SemanticsRole.SpinButton
                or SemanticsRole.SearchBox
                or SemanticsRole.ScrollBar
                or SemanticsRole.DateInput
                or SemanticsRole.TimeInput
                or SemanticsRole.DateTimeInput;

    // A box that shows the option chosen (a select's): its content is its name while nothing else names it, and its value when
    // something does, so that a screen reader reads both and neither twice (design §4.4.1, "The value of a select", Issue #1660).
    private static bool ShowsValueInContent(SemanticsRole role, AccessibilityStates states) =>
        role == SemanticsRole.ComboBox && !IsEditableComboBox(role, states);

    // A text field with a list of candidates (design §13.1, "文字の入力の組", "候補の一覧を付けた欄の役").
    private static bool IsEditableComboBox(SemanticsRole role, AccessibilityStates states) =>
        role == SemanticsRole.ComboBox && (states & AccessibilityStates.Editable) != 0;

    private bool PopupRootsChanged()
    {
        IReadOnlyList<PopupHandle> open = window.Popups.Opened;
        if (open.Count != _popupRoots.Count)
        {
            return true;
        }

        for (int i = 0; i < open.Count; i++)
        {
            if (open[i].Root != _popupRoots[i])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether a modal popup hides a node from assistive technology (design §4.4.1, "Behind a modal popup"): it is behind the
    /// modal popup, and is neither one of the window's buttons nor what a popup that is a live region tells.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it is hidden.</returns>
    public bool IsHidden(AccessibilityNode node) =>
        window.Popups.IsBehindModal(node.Node) && (_tree.TopOf(node.Node) == window.Root || HiddenInPopup(node));

    /// <summary>
    /// Returns whether a node of a popup is hidden by a mark of its own, which hides what is below it too: the popup's top node when it
    /// is no live region, and each node that is operated. The mark depends on nothing between the two, so that the nodes marked again
    /// when a modal popup opens or closes are all that had it (ChangedOperated). The window's own content is hidden as one, with none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it has the mark.</returns>
    public bool HidesItself(AccessibilityNode node)
    {
        if (!HidesContent || node.Parent is null || !window.Popups.IsBehindModal(node.Node))
        {
            return false;
        }

        AccessibilityNode top = node;
        while (top.Parent is { Parent: not null } above)
        {
            top = above;
        }

        return _tree.TopOf(top.Node) != window.Root && window.Popups.IsBehindModal(top.Node) && (top == node ? !IsLive(top) : IsOperated(node));
    }

    // Whether a popup's top node makes it a live region.
    private static bool IsLive(AccessibilityNode top) => top.Live is not (SemanticsLive.Inherit or SemanticsLive.Off);

    // A popup behind a modal one that is a live region (a toast, a teaching tip) keeps its text, which the eye sees through the modal
    // popup's backdrop, and hides what is operated in it, which nothing can operate before the modal popup closes. Another is hidden.
    private static bool HiddenInPopup(AccessibilityNode node)
    {
        bool operated = false;
        AccessibilityNode at = node;
        while (at.Parent is { Parent: not null } above)
        {
            operated |= IsOperated(at);
            at = above;
        }

        return operated || !IsLive(at);
    }

    // Whether a node is there to be operated. A box that takes the focus only to be scrolled or read is not.
    private static bool IsOperated(AccessibilityNode node) =>
        (node.States & AccessibilityStates.Clickable) != 0
        || (
            (node.States & (AccessibilityStates.Focusable | AccessibilityStates.ClipsChildren)) == AccessibilityStates.Focusable
            && node.Role is not (SemanticsRole.Group or SemanticsRole.Text)
        );

    // Records the nodes below a popup's that are operated, those below another too: they are marked hidden, or no longer, when a modal
    // popup opens or closes (HidesItself).
    private void ChangedOperated(AccessibilityNode node)
    {
        ChangedOperated(node.Children);
        ChangedOperated(node.Links);
        if (node.SyntheticCount > 0)
        {
            ChangedOperated(node.Synthetic);
        }

        if (node.OutlineCount > 0)
        {
            ChangedOperated(node.Outline);
        }
    }

    private void ChangedOperated(List<AccessibilityNode> nodes)
    {
        foreach (AccessibilityNode node in nodes)
        {
            if (IsOperated(node))
            {
                Changed(node);
            }

            ChangedOperated(node);
        }
    }

    // Counts the window's own children, which come before the open popups' (Collect).
    private void CountContent()
    {
        List<AccessibilityNode> children = Root!.Children;
        int count = children.Count;
        while (_popupRoots.Count > 0 && count > 0 && _popupRoots.Contains(_tree.TopOf(children[count - 1].Node)))
        {
            count--;
        }

        ContentCount = count;
    }

    // Takes again the window's buttons that stay while a modal popup hides the content, and their boxes in the window. The window's
    // node, and the nodes the buttons were taken from or go back to, are handed on with them, since their children change.
    private void SyncKept()
    {
        int before = _kept.Count;
        if (HidesContent && window.WindowButtons is { } buttons)
        {
            foreach (NodeHandle button in buttons)
            {
                if (
                    _tree.Nodes.IsAlive(button)
                    && _tree.Nodes.GetRef(button).Input is { IsWindowButton: true }
                    && _nodes.TryGetValue(button, out AccessibilityNode? node)
                    && _tree.TopOf(button) == window.Root
                )
                {
                    _kept.Add(new KeptNode(node, InWindow(node)));
                }
            }
        }

        ReadOnlySpan<KeptNode> all = CollectionsMarshal.AsSpan(_kept);
        if (!SameKept(all[..before], all[before..]))
        {
            Changed(Root!);
            foreach (KeptNode kept in all)
            {
                if (_byId.ContainsKey(kept.Node.Id.Value))
                {
                    Changed(kept.Node);
                    Changed(kept.Node.Parent!);
                }
            }
        }

        _kept.RemoveRange(0, before);
    }

    private static bool SameKept(ReadOnlySpan<KeptNode> before, ReadOnlySpan<KeptNode> now)
    {
        if (before.Length != now.Length)
        {
            return false;
        }

        for (int i = 0; i < now.Length; i++)
        {
            if (before[i].Id != now[i].Id || before[i].Bounds != now[i].Bounds)
            {
                return false;
            }
        }

        return true;
    }

    // A node's box in the coordinates of the window's node: the boxes of the nodes above it and their children's offsets add up.
    private static Rect InWindow(AccessibilityNode node)
    {
        var at = new Vector2(node.Bounds.X, node.Bounds.Y);
        var size = new Vector2(node.Bounds.Width, node.Bounds.Height);
        for (AccessibilityNode? above = node.Parent; above?.Parent is not null; above = above.Parent)
        {
            at = (at * above.ChildScale) + new Vector2(above.Bounds.X, above.Bounds.Y) + above.ChildShift + above.ChildOffset;
            size *= above.ChildScale;
        }

        return new Rect(at.X, at.Y, size.X, size.Y);
    }

    private void SnapshotPopupRoots()
    {
        _topModal = window.Popups.TopModalRoot;
        _popupRoots.Clear();
        IReadOnlyList<PopupHandle> open = window.Popups.Opened;
        for (int i = 0; i < open.Count; i++)
        {
            _popupRoots.Add(open[i].Root);
        }
    }

    private void Send()
    {
        if (_changes.Count > 0)
        {
            Bridge?.NodesChanged(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_changes));
            _changes.Clear();
        }
    }

    // A node owned: its owner's signal, what reads it in the accessibility stage, and the owner it read (none for default, an element
    // of another tree, or before the first read).
    private sealed class Owned(IReadOnlySignal<Element> signal)
    {
        public AccessibilityWatch Watch { get; set; } = null!;

        public NodeHandle Read { get; set; }

        // The owner that takes the node in the tree (OwnerOf), or none.
        public NodeHandle Holder { get; set; }

        // The owner that ReadHolders takes for the node so far, and whether its pass gives it up.
        public NodeHandle Taken { get; set; }

        public bool GivenUp { get; set; }

        // The body of the watch, made once for the node.
        public Action ReadOwner(UiTree tree) => () => Read = signal.Get() is { } element && element.Tree == tree ? element.Node : default;
    }

    // What one update of a list's outline uses, kept for the next.
    private sealed class OutlineScratch
    {
        // The rows the list holds in the tree, with their items.
        public List<OutlineRow> Rows { get; } = [];

        // The node and the box of each item placed.
        public Dictionary<int, OutlinePlace> At { get; } = [];

        // The items above a row that are not placed yet.
        public List<int> Chain { get; } = [];

        // The nodes placed, and those the outline held before.
        public HashSet<AccessibilityNode> New { get; } = [];

        public List<AccessibilityNode> Old { get; } = [];

        // The nodes in Old, each of them once; empty while no node has named an owner.
        public HashSet<AccessibilityNode> Seen { get; } = [];

        // How many nodes each parent's outline has so far.
        public Dictionary<AccessibilityNode, int> Cursor { get; } = [];

        public void Clear()
        {
            Rows.Clear();
            At.Clear();
            Chain.Clear();
            New.Clear();
            Old.Clear();
            Seen.Clear();
            Cursor.Clear();
        }
    }

    // A row of a list that nests its rows, with its item's index. A plain struct, not a value tuple, whose comparers NativeAOT would
    // compile: the tuples of these two made the executable about 6 KB larger (row B4's first implementation PR).
    private readonly struct OutlineRow(int index, NodeHandle row)
    {
        public int Index { get; } = index;

        public NodeHandle Row { get; } = row;
    }

    /// <summary>
    /// A button of the window that stays while a modal popup hides the content it is in.
    /// </summary>
    /// <param name="node">The button's node.</param>
    /// <param name="bounds">Its box, in the coordinates of the window's node.</param>
    internal readonly struct KeptNode(AccessibilityNode node, Rect bounds)
    {
        /// <summary>
        /// Gets the button's node.
        /// </summary>
        public AccessibilityNode Node { get; } = node;

        /// <summary>
        /// Gets its box, in the coordinates of the window's node.
        /// </summary>
        public Rect Bounds { get; } = bounds;

        /// <summary>
        /// Gets the button's id when it was taken: a node made again in its place after it was hidden is the same object under a new
        /// id.
        /// </summary>
        public AccessibilityNodeId Id { get; } = node.Id;
    }

    // What taking a part again did: nothing in the list, a change of the list, or nothing because the node is to be made whole.
    private enum PartResult
    {
        Same,
        Changed,
        Whole,
    }

    // A part of a node's children to take again: the node of the UI tree a mark is on, and the owner's part before it (-1 for none).
    private readonly struct Part(NodeHandle start, int previous)
    {
        public NodeHandle Start { get; } = start;

        public int Previous { get; } = previous;
    }

    // An item's node in a list's outline, with its box in the list's coordinates.
    private readonly struct OutlinePlace(AccessibilityNode node, Rect box)
    {
        public AccessibilityNode Node { get; } = node;

        public Rect Box { get; } = box;
    }
}
