using System.Runtime.InteropServices;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;

namespace XylemUI.Primitives;

/// <content>
/// The tree (design §13.1, "The list and data group", "Tree").
/// </content>
public static partial class Primitive
{
    // The row a tree's look function is making, which TreeDisclosure and TreeCheck mark nodes in; null outside a tree's row.
    private static ITreeRowParts? _treeRow;

    /// <summary>
    /// Makes a tree (design §13.1, "The list and data group", "Tree"): the open nodes flattened into one list box's rows, each node's
    /// children read from <paramref name="children"/> when it is first opened. Everything a list box does with its rows the tree does
    /// with the shown ones (<see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>): the selection's modes and keys, typing, invoking, and Tab. The right arrow
    /// opens a closed node and moves to an open node's first child, the left arrow closes an open node and moves to the parent of
    /// another, and <c>*</c> opens the focused node's siblings (<see cref="TreeActions"/>). Closing a node that holds the focus moves the
    /// focus to it; the selection under it stays. A key leaves the selection when no node the tree has read has it, so a node under a
    /// closed node stays selected; Control+A selects every node, those under closed nodes and those not read yet included. Assistive
    /// technology reads a tree of nested items, each with its level, its place and count among its siblings, and whether it is open.
    /// The tree has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the nodes apart in the whole tree.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the nodes differ, by the key type's own equality, and a node
    /// whose key came before is left out with the nodes below it (the answer to question 42). The tree reads a node's children within
    /// the reading of its parent, so a chain of nodes as deep as tens of thousands can run out of the thread's stack.</param>
    /// <param name="children">The function that gives a node's children; the tree calls it once for a node, when the node is first
    /// opened or opened with its subtree, and follows the list it returns.</param>
    /// <param name="hasChildren">Whether a node has children before they are read, so that it shows as one that opens.</param>
    /// <param name="expanded">The keys of the open nodes, which the app keeps; the tree writes a new set when a node opens or closes. The
    /// new set shares its structure with the set it was made from, so that a write costs in proportion to the logarithm of the open
    /// nodes, and it finds keys with the comparer of the set it was made from when that is a <see cref="HashSet{T}"/> or a set the tree
    /// wrote, and with the key type's own equality otherwise; the tree finds nodes by the key type's own equality either way. Either
    /// list of nodes may be a <see cref="ListSignal{T, TKey}"/>, whose splices replace only the rows of the nodes they change.</param>
    /// <param name="selection">The selection, whose mode the tree follows.</param>
    /// <param name="textOf">The text of an item, which typing finds it by and which names a node assistive technology reads when its
    /// row is not made; it returns a text the item keeps.</param>
    /// <param name="row">Makes the look of a row; the row is the node it returns, which the tree makes take the focus.</param>
    /// <param name="options">The tree's checks, which items can be chosen, what invokes them, and whether ancestors stay; the defaults
    /// when <see langword="null"/>.</param>
    /// <returns>The tree's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope. A change of the
    /// nodes that names a key twice (a node that is its own descendant included) is reported to <see cref="ErrorReporting"/> with this
    /// type, once for the change, and the later node is left out with the nodes below it.</exception>
    public static Element Tree<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> expanded,
        SelectionModel<TKey> selection,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        TreeOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(expanded);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(textOf);
        ArgumentNullException.ThrowIfNull(row);
        RequireScope(nameof(Tree));
        return new TreeState<T, TKey>(
            roots,
            key,
            children,
            hasChildren,
            expanded,
            selection,
            textOf,
            row,
            options ?? new TreeOptions<T, TKey>()
        ).BuildTree();
    }

    /// <summary>
    /// Marks a node of a tree's row as the row's disclosure, the mark that opens and closes the node (design §13.1, "Tree"; the answer
    /// to question 37): a press on it opens or closes a node with children and selects nothing, the mouse's at its down and a touch's
    /// or a pen's at its click. The node is no Tab stop and is left out of the accessibility tree, which reads the row's open state. On
    /// a node with no children a press is the row's.
    /// </summary>
    /// <param name="element">A node of the row the look function is making.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">No tree's look function is making a row.</exception>
    public static Element TreeDisclosure(this Element element)
    {
        (_treeRow ?? throw NoTreeRow(nameof(TreeDisclosure))).MarkDisclosure(element);
        return element;
    }

    /// <summary>
    /// Marks a node of a tree's row as the row's check box (design §13.1, "Tree"; the answer to question 39): assistive technology
    /// reads it as a check box named by the item's text, checked, unchecked, or mixed, whose click toggles the check, and a press on it
    /// toggles the check and selects nothing. The node is no Tab stop: Space toggles the focused row's check.
    /// </summary>
    /// <param name="element">A node of the row the look function is making.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">No tree's look function is making a row, or the tree has no checks
    /// (<see cref="TreeOptions{T, TKey}.Checked"/>).</exception>
    public static Element TreeCheck(this Element element)
    {
        (_treeRow ?? throw NoTreeRow(nameof(TreeCheck))).MarkCheck(element);
        return element;
    }

    private static InvalidOperationException NoTreeRow(string name) =>
        new($"{name} marks a node of a tree's row, inside the function that makes the row's look.");

    /// <summary>
    /// The parts the look of a tree's row being made marks.
    /// </summary>
    private interface ITreeRowParts
    {
        /// <summary>
        /// Marks the row's disclosure.
        /// </summary>
        /// <param name="element">The node.</param>
        void MarkDisclosure(Element element);

        /// <summary>
        /// Marks the row's check box.
        /// </summary>
        /// <param name="element">The node.</param>
        void MarkCheck(Element element);
    }

    // One tree: the nodes read so far, each an object with its parent, level, place, children, and whether it is open, and the shown
    // nodes as the rows of one list signal, which the list box's part and the virtualized rows both read (design §13.1, "ツリーの行",
    // questions 6, 7, 10, 19, 20, and 22). Opening a node inserts its shown descendants after its row, closing removes them, and a
    // change of a list of children replaces the rows of the children that changed: each costs in proportion to the rows it changes.
    private class TreeState<T, TKey> : ListBoxState<T, TKey>
        where TKey : notnull
    {
        private static readonly Comparison<TreeNode> ByDepth = static (a, b) => a.Depth.CompareTo(b.Depth);

        private readonly ListSignal<Entry, RowKey> _rows;
        private readonly Signal<int> _version = Signal.Create(0);

        // Written when a node read can be chosen or not anew, so that the linked checks are worked out again.
        private readonly Signal<int> _enabledVersion = Signal.Create(0);

        // With linked checks and a function of the items that can be chosen, the effect of each node read that follows its children
        // (FollowEnabled); kept apart from the nodes, so that a tree without them gives no node a field more.
        private readonly Dictionary<TreeNode, Effect>? _follows;

        // Written when a list of children changes, so that Settle takes the changes of a batch in one pass.
        private readonly Signal<int> _pending = Signal.Create(0);
        private readonly Func<T, IReadOnlySignal<IReadOnlyList<T>>> _children;
        private readonly Func<T, bool> _hasChildren;
        private readonly Signal<IReadOnlySet<TKey>> _expanded;
        private readonly Func<T, string> _textOf;
        private readonly Func<TreeRowLook<T>, Element> _look;
        private readonly TreeOptions<T, TKey> _options;
        private readonly Signal<IReadOnlySet<TKey>>? _checks;
        private readonly bool _link;

        // The scope the nodes' effects belong to: the tree's, whichever effect reads a node.
        private readonly ScopeRef _scope;

        // The node above the roots, always open, at level 0; its children are the roots.
        private readonly TreeNode _top;
        private readonly SegmentedHashMap<TKey, TreeNode> _nodeOf = new();
        private readonly List<TreeNode> _dirty = [];
        private readonly List<TreeNode> _made = [];
        private readonly Dictionary<TKey, TreeNode> _detached = [];
        private readonly HashSet<TKey> _gone = [];
        private readonly List<TKey> _inherit = [];
        private readonly List<TKey> _chain = [];
        private readonly List<TKey> _changes = [];
        private readonly List<TreeNode> _changed = [];
        private readonly List<Frame> _walk = [];
        private readonly Dictionary<TKey, RowState> _rowOf = [];
        private readonly List<AccessibilityInfo?> _rowInfos = [];

        // Whether a change left out a node whose key another node has; the number of such nodes in the tree; and whether the change is
        // one of the lists of nodes, which reports them again while any is left out.
        private bool _repeated;
        private int _excluded;
        private bool _settling;

        // The open nodes' set the nodes follow.
        private IReadOnlySet<TKey> _shownFor;

        // The set, the version, and the version of the nodes that can be chosen the worked-out checks are for, and the stamp a node's
        // worked-out check is valid at.
        private IReadOnlySet<TKey>? _checkedFor;
        private int _checkedVersion = -1;
        private int _checkedEnabled = -1;
        private int _checkStamp;

        // The node a change that hid the focused row moves the focus to.
        private TKey _refocus = default!;
        private bool _hasRefocus;

        // The level of the row being made, for its look.
        private int _making;

        public TreeState(
            IReadOnlySignal<IReadOnlyList<T>> roots,
            Func<T, TKey> key,
            Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
            Func<T, bool> hasChildren,
            Signal<IReadOnlySet<TKey>> expanded,
            SelectionModel<TKey> selection,
            Func<T, string> textOf,
            Func<TreeRowLook<T>, Element> look,
            TreeOptions<T, TKey> options
        )
            : base(
                new RowItems(),
                key,
                selection,
                static _ => default,
                new ListBoxOptions<T, TKey>
                {
                    IsEnabled = options.IsEnabled,
                    TextOf = textOf,
                    OnInvoke = options.OnInvoke ?? (options.InvokeToggles ? static _ => { } : null),
                    RubberBand = false,
                    ScrollBars = options.ScrollBars,
                }
            )
        {
            _rows = ((RowItems)Items).Rows;
            ((RowItems)Items).Resolve = RowOfKey;
            _children = children;
            _hasChildren = hasChildren;
            _expanded = expanded;
            _textOf = textOf;
            _look = look;
            _options = options;
            _checks = options.Checked;
            _link = options.LinkChecks;
            _follows = _checks is not null && _link && options.IsEnabled is not null ? [] : null;
            _scope = Scope.CurrentRef;
            _shownFor = expanded.Peek();
            _top = new TreeNode(default!, default!)
            {
                Open = true,
                Depth = -1,
                Source = roots,
            };
            _ = Effect.Create(Settle);
            _ = Effect.Create(Opened);
            Begin();
            try
            {
                Read(_top);
                _top.Shown = RowsBelow(_top);
                var source = new RowSource(this, _top, 0, _top.Children!.Count);
                _rows.SpliceFrom(0, 0, ref source);
            }
            finally
            {
                Finish();
            }
        }

        protected override string KeyContext => PrimitiveKeyBindings.ListBoxContext + " " + PrimitiveKeyBindings.TreeContext;

        protected override bool CanMove => false;

        protected override bool KeepsIndex => false;

        public Element BuildTree()
        {
            Element box = Build().OnActionsOf<TreeAction>(Act);
            _ = Effect.Create(Refocus);
            return box;
        }

        protected override AccessibilityInfo ListInfo() =>
            Mode is SelectionMode.Multiple or SelectionMode.Extended ? Roles.MultiselectableTree : Roles.Tree;

        protected override void Fill(Element box, VirtualListState list)
        {
            VirtualOptions options = (_options.Virtual ?? new VirtualOptions()) with
            {
                StickyParent = _options.StickyAncestors ? ParentRow : null,
                AccessibleParent = ParentRow,
                AccessibleItem = AncestorInfo,
                AccessiblePlace = PlaceOf,
                AccessibleCount = CountOf,
            };
            _ = box.VirtualFor(_rows, MakeEntry, list, options);
        }

        // Every node read is an item of the selection, those under closed nodes included.
        protected override int ItemTotal(IReadOnlyList<T> list) => _nodeOf.Count;

        // A key's row: its node's, by the rows' key table.
        protected override bool TryIndexOf(TKey k, out int index)
        {
            index = _nodeOf.TryGetValue(k, out TreeNode? node) ? RowOf(node) : -1;
            return index >= 0;
        }

        // A node is there while its parent's children hold it now, and its parent is there: the nodes take a change of the lists when
        // the batch ends (Settle).
        protected override bool Holds(TKey k)
        {
            if (!_nodeOf.TryGetValue(k, out TreeNode? node))
            {
                return false;
            }

            for (; node.Parent is { } parent; node = parent)
            {
                if (!HoldsKey(parent.Source!, node.Key))
                {
                    return false;
                }
            }

            return true;
        }

        // Reads a node's children: an effect of the node's own reads its list now, and again when it changes (question 19).
        private void Read(TreeNode node)
        {
            node.Source ??= _children(node.Item);
            node.Children = [];
            if (node.Source is ListSignal<T, TKey> spliced)
            {
                node.Spliced = spliced;
                spliced.AddListener(node);
            }

            if (Scope.TryEnter(_scope, out ScopeRef previous))
            {
                try
                {
                    node.Watch = Effect.Create(() => Watch(node));
                    if (_follows is not null)
                    {
                        bool first = true;
                        _follows[node] = Effect.Create(() =>
                        {
                            FollowEnabled(node, first);
                            first = false;
                        });
                    }
                }
                finally
                {
                    Scope.Exit(previous);
                }
            }
        }

        // The node's effect: the first run makes the children; a later one keeps the list for Settle, which takes all the lists a
        // batch changed together, so that a node moved from one list to another in the batch keeps its key.
        private void Watch(TreeNode node)
        {
            IReadOnlyList<T> list = node.Source!.Get();
            if (!node.Built)
            {
                node.Built = true;
                for (int i = 0; i < list.Count; i++)
                {
                    node.Children!.Add(Make(list[i], node));
                }

                Renumber(node);
                return;
            }

            node.Latest = list;
            if (!node.Dirty)
            {
                node.Dirty = true;
                _dirty.Add(node);
                _pending.Set(_pending.Peek() + 1);
            }
        }

        // Makes a node for an item under a parent, and reads its children when it is open. A key another node has leaves the node out,
        // with the nodes below it (the answer to question 42); the change is reported once.
        private TreeNode Make(T item, TreeNode parent)
        {
            TKey k = KeyOf(item);
            var node = new TreeNode(k, item) { Parent = parent, Depth = parent.Depth + 1 };
            if (!_nodeOf.TryAdd(k, node))
            {
                node.Excluded = true;
                (_repeated, _excluded) = (true, _excluded + 1);
                return node;
            }

            // A node read under a checked parent takes the check (design §13.1, round 1's question 13), when both can be chosen
            // (rc-tree's conductUtil.ts, lines 47 to 53).
            if (
                _link
                && _checks?.Peek() is { } checks
                && (parent.Inherited || (parent != _top && checks.Contains(parent.Key) && Enabled(parent)))
                && !checks.Contains(k)
                && Enabled(node)
            )
            {
                node.Inherited = true;
                _inherit.Add(k);
            }

            if (_shownFor.Contains(k))
            {
                node.Open = true;
                Read(node);
                node.Shown = RowsBelow(node);
            }

            return node;
        }

        // Follows the open nodes' set (design §13.1, questions 6 and 20): a set the tree wrote from the set it read gives the keys it
        // changed, and another set is compared with the one before, in proportion to the open nodes. A node that opens has its shown
        // descendants inserted after its row, and one that closes has them removed.
        private void Opened()
        {
            IReadOnlySet<TKey> open = _expanded.Get();
            IReadOnlySet<TKey> before = _shownFor;
            if (ReferenceEquals(open, before))
            {
                return;
            }

            _changes.Clear();
            PersistentSet<TKey>? link = open as PersistentSet<TKey>;
            while (link is not null && !ReferenceEquals(link, before))
            {
                if (link.Changes is { } changes)
                {
                    for (int i = changes.Count - 1; i >= 0; i--)
                    {
                        _changes.Add(changes[i]);
                    }
                }
                else
                {
                    _changes.Add(link.Changed);
                }

                link = link.Origin;
            }

            if (link is null)
            {
                _changes.Clear();
                foreach (TKey k in open)
                {
                    if (!before.Contains(k))
                    {
                        _changes.Add(k);
                    }
                }

                foreach (TKey k in before)
                {
                    if (!open.Contains(k))
                    {
                        _changes.Add(k);
                    }
                }
            }

            (open as PersistentSet<TKey>)?.ForgetOrigin();
            Begin();
            try
            {
                _shownFor = open;

                // The nodes by depth: those that close from the top, so that a subtree closed at once removes its rows with its top and
                // its deeper nodes close while they are hidden; and those that open from the deepest, so that a subtree opened at once
                // opens its deeper nodes while they are hidden and inserts its rows with its top.
                foreach (TKey k in _changes)
                {
                    if (_nodeOf.TryGetValue(k, out TreeNode? node))
                    {
                        _changed.Add(node);
                    }
                }

                _changed.Sort(ByDepth);
                foreach (TreeNode node in _changed)
                {
                    if (!open.Contains(node.Key))
                    {
                        CloseNode(node);
                    }
                }

                for (int i = _changed.Count - 1; i >= 0; i--)
                {
                    if (open.Contains(_changed[i].Key))
                    {
                        OpenNode(_changed[i]);
                    }
                }

                _changes.Clear();
                _changed.Clear();
            }
            finally
            {
                Finish();
            }
        }

        private void OpenNode(TreeNode node)
        {
            if (node.Open || node.Excluded)
            {
                return;
            }

            if (node.Children is null)
            {
                Read(node);
            }

            node.Open = true;
            int rows = RowsBelow(node);
            node.Shown = rows;
            Propagate(node.Parent, rows);
            if (rows > 0 && Visible(node))
            {
                var source = new RowSource(this, node, 0, node.Children!.Count);
                _rows.SpliceFrom(RowOf(node) + 1, 0, ref source);
            }
        }

        private void CloseNode(TreeNode node)
        {
            if (!node.Open)
            {
                return;
            }

            int rows = node.Shown;
            if (rows > 0 && Visible(node))
            {
                _rows.Splice(RowOf(node) + 1, rows, default);
            }

            node.Open = false;
            node.Shown = 0;
            Propagate(node.Parent, -rows);
        }

        // Takes the lists of children a batch changed (design §13.1, question 7): for each, the children from the first that differs to
        // the last that differs leave their parent, and then the new ones come in, a node whose key left in the batch coming back with
        // the nodes read below it. A list signal gives the range its splices touched; another list is compared by keys and items, in
        // proportion to its children. The shown rows of each range are replaced as a range.
        private void Settle()
        {
            _ = _pending.Get();
            if (_dirty.Count == 0)
            {
                return;
            }

            Begin();
            _settling = true;
            try
            {
                foreach (TreeNode node in _dirty)
                {
                    Detach(node);
                }

                foreach (TreeNode node in _dirty)
                {
                    Attach(node);
                    (node.Dirty, node.Latest, node.DirtyFront, node.DirtyBack) = (false, null, int.MaxValue, int.MaxValue);
                }

                _dirty.Clear();
                foreach (TreeNode node in _detached.Values)
                {
                    Dispose(node);
                }

                _detached.Clear();
            }
            finally
            {
                Finish();
            }
        }

        private void Detach(TreeNode node)
        {
            IReadOnlyList<T> list = node.Latest!;
            List<TreeNode> old = node.Children!;
            int limit = Math.Min(old.Count, list.Count);
            int front = 0;
            int back = 0;
            if (node.Spliced is not null)
            {
                front = Math.Min(node.DirtyFront, limit);
                back = Math.Min(node.DirtyBack, limit - front);
            }
            else
            {
                while (front < limit && Same(old[front], list[front]))
                {
                    front++;
                }

                while (back < limit - front && Same(old[old.Count - 1 - back], list[list.Count - 1 - back]))
                {
                    back++;
                }
            }

            int end = old.Count - back;
            (node.Front, node.NewEnd) = (front, list.Count - back);
            if (front == end)
            {
                return;
            }

            int rows = 0;
            for (int i = front; i < end; i++)
            {
                rows += RowsOf(old[i]);
            }

            if (node.Open && rows > 0 && Visible(node))
            {
                _rows.Splice(StartOf(node, front), rows, default);
            }

            for (int i = front; i < end; i++)
            {
                TreeNode child = old[i];
                if (child.Excluded)
                {
                    _excluded--;
                }
                else
                {
                    Forget(child);
                    child.Parent = null;
                    _detached[child.Key] = child;
                }
            }

            old.RemoveRange(front, end - front);
            Propagate(node, -rows);
        }

        private void Attach(TreeNode node)
        {
            IReadOnlyList<T> list = node.Latest!;
            int front = node.Front;
            if (front == node.NewEnd)
            {
                Renumber(node);
                return;
            }

            _made.Clear();
            int rows = 0;
            for (int i = front; i < node.NewEnd; i++)
            {
                T item = list[i];
                TreeNode child = _detached.Remove(KeyOf(item), out TreeNode? kept) ? Reattach(kept, item, node) : Make(item, node);
                rows += RowsOf(child);
                _made.Add(child);
            }

            node.Children!.InsertRange(front, _made);
            _made.Clear();
            Renumber(node);
            Propagate(node, rows);
            if (node.Open && rows > 0 && Visible(node))
            {
                var source = new RowSource(this, node, front, node.NewEnd);
                _rows.SpliceFrom(StartOf(node, front), 0, ref source);
            }
        }

        // A node that left a list in the batch and comes back, here or under another node: it keeps the nodes read below it.
        private TreeNode Reattach(TreeNode node, T item, TreeNode parent)
        {
            if (!Remember(node))
            {
                Dispose(node);
                (_repeated, _excluded) = (true, _excluded + 1);
                return new TreeNode(node.Key, item)
                {
                    Parent = parent,
                    Depth = parent.Depth + 1,
                    Excluded = true,
                };
            }

            (node.Item, node.Parent, node.Info, node.Known) = (item, parent, null, false);
            if (node.Depth != parent.Depth + 1)
            {
                SetDepth(node, parent.Depth + 1);
            }

            return node;
        }

        private static bool Same(TreeNode node, T item) => EqualityComparer<T>.Default.Equals(node.Item, item);

        // Takes a node and the nodes read below it out of the node table.
        private void Forget(TreeNode node)
        {
            _ = _nodeOf.Remove(node.Key);
            if (node.Children is { } children)
            {
                foreach (TreeNode child in CollectionsMarshal.AsSpan(children))
                {
                    if (!child.Excluded)
                    {
                        Forget(child);
                    }
                }
            }
        }

        // Puts them back; false when another node took a key in the meantime.
        private bool Remember(TreeNode node)
        {
            if (!_nodeOf.TryAdd(node.Key, node))
            {
                return false;
            }

            if (node.Children is { } children)
            {
                foreach (TreeNode child in CollectionsMarshal.AsSpan(children))
                {
                    if (!child.Excluded && !Remember(child))
                    {
                        child.Excluded = true;
                        (_repeated, _excluded) = (true, _excluded + 1);
                    }
                }
            }

            return true;
        }

        private static void SetDepth(TreeNode node, int depth)
        {
            node.Depth = depth;
            if (node.Children is { } children)
            {
                foreach (TreeNode child in CollectionsMarshal.AsSpan(children))
                {
                    SetDepth(child, depth + 1);
                }
            }
        }

        // Lets a node that left the tree go, with the nodes read below it: their effects stop, and their keys that no node has any more
        // leave the selection when the change ends (design §13.1, "実装の 6 つ目で、決まったことから従う形" 2).
        private void Dispose(TreeNode node)
        {
            node.Watch?.Dispose();
            if (_follows is not null && _follows.Remove(node, out Effect? follow))
            {
                follow.Dispose();
            }

            node.Spliced?.RemoveListener(node);
            (node.Watch, node.Spliced) = (null, null);
            if (node.Excluded)
            {
                _excluded--;
            }
            else if (!_nodeOf.TryGetValue(node.Key, out _) && Selection.Holds(node.Key))
            {
                _ = _gone.Add(node.Key);
            }

            if (node.Children is { } children)
            {
                foreach (TreeNode child in CollectionsMarshal.AsSpan(children))
                {
                    Dispose(child);
                }
            }
        }

        // The places of a node's children among their siblings, from 1, and their number.
        private static void Renumber(TreeNode node)
        {
            int place = 0;
            foreach (TreeNode child in CollectionsMarshal.AsSpan(node.Children!))
            {
                if (!child.Excluded)
                {
                    child.Place = ++place;
                }
            }

            node.Count = place;
        }

        // The rows a child takes while its parent is open and shown: its own and its shown descendants'.
        private static int RowsOf(TreeNode node) => node.Excluded ? 0 : 1 + node.Shown;

        private static int RowsBelow(TreeNode node)
        {
            int rows = 0;
            foreach (TreeNode child in CollectionsMarshal.AsSpan(node.Children!))
            {
                rows += RowsOf(child);
            }

            return rows;
        }

        // Adds to the shown descendants of a node and of each open node above it, up to the first that is closed.
        private static void Propagate(TreeNode? node, int delta)
        {
            for (; node is not null && node.Open && delta != 0; node = node.Parent)
            {
                node.Shown += delta;
            }
        }

        // Whether a node's row is shown: every node above it is open, up to the node above the roots.
        private bool Visible(TreeNode node)
        {
            if (node == _top)
            {
                return true;
            }

            for (TreeNode? parent = node.Parent; ; parent = parent.Parent)
            {
                if (parent is null || !parent.Open)
                {
                    return false;
                }

                if (parent == _top)
                {
                    return !node.Excluded;
                }
            }
        }

        // A node's row, or -1 when it is not shown; -1 for the node above the roots.
        private int RowOf(TreeNode node) => node == _top ? -1 : _rows.IndexOfSlot(node);

        // A row's key's row: its node's, at the node's level.
        private int RowOfKey(RowKey k) => _nodeOf.TryGetValue(k.Key, out TreeNode? node) && node.Depth + 1 == k.Level ? RowOf(node) : -1;

        // The row where the shown rows of a node's child at an index start.
        private int StartOf(TreeNode node, int index)
        {
            for (int i = index - 1; i >= 0; i--)
            {
                TreeNode child = node.Children![i];
                if (!child.Excluded)
                {
                    return RowOf(child) + 1 + child.Shown;
                }
            }

            return RowOf(node) + 1;
        }

        // Before a change: the batch, and the keys from the focused row's node up to its root.
        private void Begin()
        {
            ReactiveRuntime.EnterBatch();
            _chain.Clear();

            // The first change runs before the list's box is made.
            if (Tree is null || !TryFocusedKey(out TKey focused) || !_nodeOf.TryGetValue(focused, out TreeNode? node))
            {
                return;
            }

            for (; node is not null && node != _top; node = node.Parent)
            {
                _chain.Add(node.Key);
            }
        }

        // After a change: the checks the new nodes take, the keys that left, where a hidden focused row's focus goes, and the report of
        // a key that came twice.
        private void Finish()
        {
            try
            {
                if (_inherit.Count > 0)
                {
                    PersistentSet<TKey>.Builder set = PersistentSet<TKey>.Of(_checks!.Peek()).ToBuilder(remember: false);
                    foreach (TKey k in _inherit)
                    {
                        set.Add(k);
                    }

                    _inherit.Clear();
                    _checks.Set(set.ToSet());
                }

                if (_gone.Count > 0)
                {
                    Selection.PruneKeys(_gone);
                    _gone.Clear();
                }

                Selection.ItemCount = _nodeOf.Count;
                _version.Set(_version.Peek() + 1);
                ChooseRefocus();
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }

            // A change of the lists of nodes reports while a node is left out, as each change that names a key twice does.
            bool report = _repeated || (_settling && _excluded > 0);
            (_repeated, _settling) = (false, false);
            if (report)
            {
                ErrorReporting.Report(
                    new InvalidOperationException(
                        "The nodes of a tree have a key each: a key came again, and the later node is left out with the nodes below it."
                    ),
                    ExceptionSource.Effect
                );
            }
        }

        // Closing a node that holds the focus moves the focus to the node (design §13.1, round 1's question 12): the nearest of the
        // focused row's ancestors that is shown.
        private void ChooseRefocus()
        {
            for (int i = 0; i < _chain.Count; i++)
            {
                if (_nodeOf.TryGetValue(_chain[i], out TreeNode? node) && Visible(node))
                {
                    if (i > 0)
                    {
                        (_refocus, _hasRefocus) = (_chain[i], true);
                    }

                    return;
                }
            }
        }

        // Moves the focus once the rows have the change: the effect is made after the virtualized rows'.
        private void Refocus()
        {
            _ = _rows.Get();
            if (!_hasRefocus)
            {
                return;
            }

            _hasRefocus = false;
            if (_nodeOf.TryGetValue(_refocus, out TreeNode? node) && RowOf(node) is int row and >= 0)
            {
                _ = List.FocusIndex(row);
            }
        }

        private Element MakeEntry(IReadOnlySignal<Entry> entry)
        {
            _making = entry.Get().Level;
            IReadOnlySignal<T> item = Computed.Create(() => entry.Get().Item);
            return MakeRow(item);
        }

        protected override Element MakeLook(IReadOnlySignal<T> item, TKey k, IReadOnlySignal<bool> isSelected)
        {
            Computed<bool> isExpanded = Computed.Create(() => _expanded.Get().Contains(k));
            Func<TKey, CheckState>? owned = _options.CheckOf;
            Computed<CheckState>? check =
                _checks is null ? null
                : owned is not null ? Computed.Create(() => owned(k))
                : Computed.Create(() => CheckOf(k));
            var state = new RowState(this, k, _making, item, isExpanded, check);
            _rowOf[k] = state;
            Scope.OnCleanup(() =>
            {
                if (_rowOf.TryGetValue(k, out RowState? kept) && kept == state)
                {
                    _ = _rowOf.Remove(k);
                }
            });

            Element element = MakeTreeRow(state, new TreeRowLook<T>(item, _making, isSelected, isExpanded, check));
            return element.OnExpand(() => SetOpen(k, true)).OnCollapse(() => SetOpen(k, false));
        }

        // Makes a row's look from what the row's look function sees; a tree table makes its cells instead.
        protected virtual Element MakeTreeRow(RowState state, TreeRowLook<T> look) => MakeMarked(state, _look, look);

        // Runs a function that makes a row's look, or a part of it, while the parts it marks are the row's.
        protected static Element MakeMarked(RowState state, Func<TreeRowLook<T>, Element> make, TreeRowLook<T> look)
        {
            ITreeRowParts? outer = _treeRow;
            _treeRow = state;
            try
            {
                return make(look);
            }
            finally
            {
                _treeRow = outer;
            }
        }

        // The role of a node's row: a tree's item, or a tree table's row.
        protected virtual SemanticsRole ItemRole => SemanticsRole.TreeItem;

        // A row's information: a tree's item (a tree table's row) with its level, whether it is selected, and whether it opens and is
        // open. The structure is read so that a node whose children come or go is written again.
        protected override AccessibilityInfo RowInfo(TKey k, bool selected)
        {
            _ = _version.Get();
            RowState state = _rowOf[k];
            bool open = state.IsExpanded.Get();
            bool expandable = _nodeOf.TryGetValue(k, out TreeNode? node) && Expandable(node);
            int index =
                ((state.Level - 1) * 8) + (selected && Mode != SelectionMode.None ? 1 : 0) + (expandable ? 2 : 0) + (expandable && open ? 4 : 0);
            while (_rowInfos.Count <= index)
            {
                _rowInfos.Add(null);
            }

            return _rowInfos[index] ??= new AccessibilityInfo
            {
                Role = ItemRole,
                Level = state.Level,
                States =
                    (Mode != SelectionMode.None ? SemanticsStates.Selectable : SemanticsStates.None)
                    | ((index & 1) != 0 ? SemanticsStates.Selected : SemanticsStates.None)
                    | ((index & 2) != 0 ? SemanticsStates.Expandable : SemanticsStates.None)
                    | ((index & 4) != 0 ? SemanticsStates.Expanded : SemanticsStates.None),
            };
        }

        // A node opens when it has children, or says it has before they are read.
        private bool Expandable(TreeNode node) => node.Count > 0 || _hasChildren(node.Item);

        // Writes the open nodes' set: a set that shares its structure with the one before and remembers the key it changed (question 20).
        private void SetOpen(TKey k, bool open)
        {
            IReadOnlySet<TKey> set = _expanded.Peek();
            if (set.Contains(k) == open || (open && (!_nodeOf.TryGetValue(k, out TreeNode? node) || !Expandable(node))))
            {
                return;
            }

            PersistentSet<TKey> next = PersistentSet<TKey>.Of(set);
            _expanded.Set(open ? next.With(k) : next.Without(k));
        }

        private void Act(in ActionEvent<TreeAction> e)
        {
            if (!TryRowKey(e.TargetNode, out TKey k) || !ActOn(k, e.Action.Step))
            {
                e.Propagate();
            }
        }

        // A tree key of a tree whose rows take no focus, sent by the node that holds it: it acts on the row Tab stops at.
        public void ActOutside(TreeStep step)
        {
            if (TryStop(out TKey k))
            {
                _ = ActOn(k, step);
            }
        }

        protected override bool RowsTakeFocus => !_options.KeysOutside;

        protected override bool TakesTab => !_options.KeysOutside;

        protected override void StopChanged() => _options.StopChanged?.Invoke();

        // A tree key on a node's row; false when the node has no row.
        private bool ActOn(TKey k, TreeStep step)
        {
            if (!_nodeOf.TryGetValue(k, out TreeNode? node) || RowOf(node) < 0)
            {
                return false;
            }

            int row = RowOf(node);

            switch (step)
            {
                case TreeStep.Expand when node.Open && node.Count > 0:
                    MoveToRow(row + 1, row);
                    break;
                case TreeStep.Expand:
                    SetOpen(k, true);
                    break;
                case TreeStep.Collapse when node.Open && Expandable(node):
                    SetOpen(k, false);
                    break;
                case TreeStep.Collapse when node.Parent != _top:
                    MoveToRow(RowOf(node.Parent!), row);
                    break;
                case TreeStep.ExpandSiblings:
                    ExpandSiblings(node);
                    break;
                case TreeStep.ExpandSubtree:
                    ExpandSubtree(node);
                    break;
                case TreeStep.CollapseAll when _expanded.Peek().Count > 0:
                    IReadOnlySet<TKey> set = _expanded.Peek();
                    _expanded.Set(PersistentSet<TKey>.Empty((set as PersistentSet<TKey>)?.Comparer ?? (set as HashSet<TKey>)?.Comparer));
                    break;
                default:
                    break;
            }

            return true;
        }

        // Moves to a row as the arrows along the list do, when its item can be chosen.
        private void MoveToRow(int to, int from)
        {
            if (_options.IsEnabled?.Invoke(_rows[to].Item) ?? true)
            {
                MoveTo(to, from, extend: false, keep: false);
            }
        }

        // Opens the closed siblings of a node that have children, the node's own included (APG's tree view, *).
        private void ExpandSiblings(TreeNode node)
        {
            IReadOnlySet<TKey> set = _expanded.Peek();
            PersistentSet<TKey>.Builder? next = null;
            foreach (TreeNode sibling in node.Parent!.Children!)
            {
                if (!sibling.Excluded && !set.Contains(sibling.Key) && Expandable(sibling))
                {
                    (next ??= PersistentSet<TKey>.Of(set).ToBuilder(remember: true)).Add(sibling.Key);
                }
            }

            if (next is not null)
            {
                _expanded.Set(next.ToSet());
            }
        }

        // Opens a node and the nodes below it, reading the children of each as they are now.
        private void ExpandSubtree(TreeNode node)
        {
            PersistentSet<TKey>.Builder next = PersistentSet<TKey>.Of(_expanded.Peek()).ToBuilder(remember: true);
            Begin();
            try
            {
                Open(node, next);
            }
            finally
            {
                Finish();
            }

            _expanded.Set(next.ToSet());
        }

        private void Open(TreeNode node, PersistentSet<TKey>.Builder next)
        {
            if (node.Excluded || !Expandable(node))
            {
                return;
            }

            next.Add(node.Key);
            if (node.Children is null)
            {
                Read(node);
            }

            foreach (TreeNode child in CollectionsMarshal.AsSpan(node.Children!))
            {
                Open(child, next);
            }
        }

        // Space toggles the focused row's check in a tree with checks (the answer to question 39); Control and Shift with it select.
        protected override bool TakeAction(TKey k, ListAction action)
        {
            if (_checks is null || action is not ListActions.SelectFocused || action.Extend || action.Keep)
            {
                return false;
            }

            ToggleCheck(k);
            return true;
        }

        // A tree select's tree that chooses many toggles a node's check where another tree invokes it: at Enter and at a click on the
        // row (design §13.1, "ツリーから選ぶ Select").
        protected override void Invoke(TKey k)
        {
            if (_options.InvokeToggles)
            {
                ToggleCheck(k);
            }
            else
            {
                base.Invoke(k);
            }
        }

        // A double click on a node opens or closes it when nothing invokes it (the answer to question 38).
        protected override void DoubleClick(TKey k, bool invoked = false)
        {
            if (_options.OnInvoke is not null)
            {
                base.DoubleClick(k, invoked);
            }
            else
            {
                Toggle(k);
            }
        }

        // A press of the left button (a touch and a pen press as it) on a row's parts selects nothing: the disclosure's handlers open
        // and close the node (OpenAtDown, OpenAtClick), and the check box's click toggles the check (RowState.MarkCheck). A right
        // press on them is the row's, which selects it and focuses it (round 1's question 9).
        protected override bool PressPart(TKey k, in PointerEvent e) => e.Button == PointerButton.Left && OnPart(k, e.TargetNode);

        // The click needs no check of the button: Core sends a pointer's click for the left button only (WindowInput.Up). A click with
        // no button comes from ClickFromKey, which assistive technology, a button's keys, and an access key call; on the check box it
        // returns from ListBox.Click whether the part takes it or not.
        protected override bool ClickPart(TKey k, in PointerEvent e) => OnPart(k, e.TargetNode);

        // Whether a node is in a row's check box, or in its disclosure while the node opens.
        private bool OnPart(TKey k, NodeHandle node) =>
            _rowOf.TryGetValue(k, out RowState? state)
            && (Within(node, state.Check) || (Within(node, state.Disclosure) && _nodeOf.TryGetValue(k, out TreeNode? n) && Expandable(n)));

        // The mouse's left button opens or closes a node at the down of a press on its disclosure, and a touch or a pen at the click
        // (the answer to question 37).
        private void OpenAtDown(TKey k, in PointerEvent e)
        {
            if (e.Button == PointerButton.Left && e.PointerType is not (PointerType.Touch or PointerType.Pen))
            {
                Toggle(k);
            }
        }

        private void OpenAtClick(TKey k, in PointerEvent e)
        {
            if (e.PointerType is PointerType.Touch or PointerType.Pen)
            {
                Toggle(k);
            }
        }

        private void Toggle(TKey k)
        {
            if (_nodeOf.TryGetValue(k, out TreeNode? node) && Expandable(node))
            {
                SetOpen(k, !_expanded.Peek().Contains(k));
            }
        }

        // Whether a node is a part or below it.
        private bool Within(NodeHandle node, NodeHandle part)
        {
            if (part.IsNone)
            {
                return false;
            }

            for (NodeHandle at = node; !at.IsNone; at = Tree.Nodes.GetRef(at).Parent)
            {
                if (at == part)
                {
                    return true;
                }
            }

            return false;
        }

        // The check of a node, worked out from the set and the nodes read (design §13.1, round 1's question 13).
        private CheckState CheckOf(TKey k)
        {
            IReadOnlySet<TKey> set = _checks!.Get();
            _ = _version.Get();
            _ = _enabledVersion.Get();
            return _nodeOf.TryGetValue(k, out TreeNode? node) ? StateOf(node, set) : CheckState.Unchecked;
        }

        // A read node's second effect, with linked checks and a function of the items that can be chosen: reads whether each of its
        // children can be chosen and keeps it in the child, so that a change of one, when the function reads a signal, works the
        // checks out again. Each node read has its own, so that opening a node reads its children alone, and opening or closing one
        // read before reads nothing. The first run, just after the node's Watch made the children in the list's order, finds each
        // child by its place; a later run finds it by its place when the place still holds its item, and else by its key. A child
        // this run does not find, made later by Settle, asks the function when the checks first need it (Enabled). A run after the
        // first also marks the checks, which a change of the list marks anyway.
        private void FollowEnabled(TreeNode node, bool first)
        {
            IReadOnlyList<T> list = node.Source!.Get();
            List<TreeNode> children = node.Children!;
            bool aligned = children.Count == list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                T item = list[i];
                bool disabled = !_options.IsEnabled!(item);
                if (aligned && EqualityComparer<T>.Default.Equals(children[i].Item, item))
                {
                    (children[i].Known, children[i].Disabled) = (true, disabled);
                }
                else if (_nodeOf.TryGetValue(KeyOf(item), out TreeNode? child))
                {
                    (child.Known, child.Disabled) = (true, disabled);
                }
            }

            if (!first)
            {
                _enabledVersion.Set(_enabledVersion.Peek() + 1);
            }
        }

        // Whether a node can be chosen: with linked checks and a function, the answer the node keeps, asked once when no
        // FollowEnabled has written it; else the function's.
        private bool Enabled(TreeNode node)
        {
            if (_follows is null)
            {
                return _options.IsEnabled?.Invoke(node.Item) ?? true;
            }

            if (!node.Known)
            {
                (node.Known, node.Disabled) = (true, !_options.IsEnabled!(node.Item));
            }

            return !node.Disabled;
        }

        private CheckState StateOf(TreeNode node, IReadOnlySet<TKey> set)
        {
            if (!_link || node.Count == 0)
            {
                return set.Contains(node.Key) ? CheckState.Checked : CheckState.Unchecked;
            }

            (int version, int enabled) = (_version.Peek(), _enabledVersion.Peek());
            if (!ReferenceEquals(set, _checkedFor) || version != _checkedVersion || enabled != _checkedEnabled)
            {
                _checkStamp++;
                (_checkedFor, _checkedVersion, _checkedEnabled) = (set, version, enabled);
            }

            if (node.CheckStamp == _checkStamp)
            {
                return node.Check;
            }

            // A node that cannot be chosen, and one whose children all cannot, has its own key's check; a parent counts the children
            // that can be chosen (rc-tree v5.13.1's conductUtil.ts, lines 58 to 89).
            bool any = false;
            bool all = true;
            bool counted = false;
            if (Enabled(node))
            {
                foreach (TreeNode child in CollectionsMarshal.AsSpan(node.Children!))
                {
                    if (child.Excluded || !Enabled(child))
                    {
                        continue;
                    }

                    CheckState s = StateOf(child, set);
                    counted = true;
                    any |= s != CheckState.Unchecked;
                    all &= s == CheckState.Checked;
                }
            }

            CheckState state =
                !counted ? (set.Contains(node.Key) ? CheckState.Checked : CheckState.Unchecked)
                : all ? CheckState.Checked
                : any ? CheckState.Mixed
                : CheckState.Unchecked;
            (node.Check, node.CheckStamp) = (state, _checkStamp);
            return state;
        }

        // Toggles a node's check: with linked checks, the node and every node read below it that can be chosen, through nodes that can,
        // and then each ancestor by its children (rc-tree v5.13.1's conductUtil.ts, lines 47 to 53 and 119 to 131). The set shares its
        // structure with the one before (question 22).
        private void ToggleCheck(TKey k)
        {
            if (_checks is not null && _options.ToggleCheck is { } toggle)
            {
                toggle(k);
                return;
            }

            if (_checks is null || !_nodeOf.TryGetValue(k, out TreeNode? node))
            {
                return;
            }

            PersistentSet<TKey> set = PersistentSet<TKey>.Of(_checks.Peek());
            bool on = StateOf(node, set) != CheckState.Checked;
            PersistentSet<TKey>.Builder builder = set.ToBuilder(remember: false);
            Mark(node, builder, on);
            set = builder.ToSet();
            if (_link)
            {
                for (TreeNode? parent = node.Parent; parent is not null && parent != _top; parent = parent.Parent)
                {
                    bool changed = StateOf(parent, set) == CheckState.Checked ? builder.Add(parent.Key) : builder.Remove(parent.Key);
                    if (changed)
                    {
                        set = builder.ToSet();
                    }
                }
            }

            _checks.Set(set);
        }

        private void Mark(TreeNode node, PersistentSet<TKey>.Builder set, bool on)
        {
            if (on)
            {
                set.Add(node.Key);
            }
            else
            {
                set.Remove(node.Key);
            }

            if (_link && node.Children is { } children)
            {
                foreach (TreeNode child in CollectionsMarshal.AsSpan(children))
                {
                    if (!child.Excluded && Enabled(child))
                    {
                        Mark(child, set, on);
                    }
                }
            }
        }

        // The row of a row's parent node, or -1 for a root: the row that stays over its children and the node their nodes go under.
        private int ParentRow(int row)
        {
            TreeNode parent = _rows[row].Node.Parent!;
            return parent == _top ? -1 : RowOf(parent);
        }

        private int PlaceOf(int row) => _rows[row].Node.Place;

        // The number of a node's children shown, which its node holds for assistive technology; the roots' for the tree's node (-1).
        private int CountOf(int row)
        {
            if (row < 0)
            {
                return _top.Count;
            }

            TreeNode node = _rows[row].Node;
            return node.Open ? node.Count : 0;
        }

        // The information of an open node whose row is not made, kept on the node until its name, level, or selection changes.
        private AccessibilityInfo AncestorInfo(int row)
        {
            TreeNode node = _rows[row].Node;
            string name = _textOf(node.Item);
            bool selected = Mode != SelectionMode.None && Selection.PeekSelected(node.Key);
            int level = node.Depth + 1;
            if (node.Info is { } kept && kept.Name == name && kept.Level == level && (kept.States & SemanticsStates.Selected) != 0 == selected)
            {
                return kept;
            }

            return node.Info = new AccessibilityInfo
            {
                Role = ItemRole,
                Name = name,
                Level = level,
                States =
                    SemanticsStates.Expandable
                    | SemanticsStates.Expanded
                    | (Mode != SelectionMode.None ? SemanticsStates.Selectable : SemanticsStates.None)
                    | (selected ? SemanticsStates.Selected : SemanticsStates.None),
            };
        }

        // A node the tree read: its item, its place in the tree, its children once read with the effect that reads them, whether it is
        // open, and the number of its shown descendants while it is open.
        private sealed class TreeNode(TKey key, T item) : ListSlot, IListSpliceListener
        {
            public readonly TKey Key = key;
            public T Item = item;
            public TreeNode? Parent;
            public List<TreeNode>? Children;
            public IReadOnlySignal<IReadOnlyList<T>>? Source;
            public ListSignal<T, TKey>? Spliced;
            public Effect? Watch;
            public IReadOnlyList<T>? Latest;
            public AccessibilityInfo? Info;
            public int Depth;
            public int Place;
            public int Count;
            public int Shown;
            public int Front;
            public int NewEnd;
            public int CheckStamp;
            public int DirtyFront = int.MaxValue;
            public int DirtyBack = int.MaxValue;
            public CheckState Check;
            public bool Open;
            public bool Built;
            public bool Dirty;
            public bool Excluded;
            public bool Inherited;

            // With linked checks and a function of the items that can be chosen, what the function said of the item, once asked (Known);
            // the parent's FollowEnabled writes it again when the function's answer can have changed, so that working the checks out
            // reads a field, not the function, for each node.
            public bool Known;
            public bool Disabled;

            void IListSpliceListener.Removing(int start, int count) { }

            void IListSpliceListener.Inserted(int start, int count) { }

            // The children a list signal's splices left in place at its start and its end, until Settle takes the change.
            void IListSpliceListener.Spliced(int start, int removed, int inserted)
            {
                DirtyFront = Math.Min(DirtyFront, start);
                DirtyBack = Math.Min(DirtyBack, Spliced!.Count - start - inserted);
            }
        }

        // The rows of the shown nodes, as the items the list box part reads: a read records a read of the rows' list signal.
        private sealed class RowItems : IReadOnlySignal<IReadOnlyList<T>>, IReadOnlyList<T>
        {
            // The rows record their leaves in their nodes, and a key's row comes from its node (design §13.1, "ツリーの行").
            public RowItems() => Rows = new(static e => new RowKey(e.Key, e.Level), static e => e.Node, k => Resolve!(k));

            public ListSignal<Entry, RowKey> Rows { get; }

            public Func<RowKey, int>? Resolve { get; set; }

            public int Count => Rows.Count;

            public T this[int index] => Rows[index].Item;

            public IReadOnlyList<T> Get()
            {
                _ = Rows.Get();
                return this;
            }

            public IEnumerator<T> GetEnumerator()
            {
                foreach (Entry entry in Rows)
                {
                    yield return entry.Item;
                }
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        // Gives the rows of the shown descendants of a node's children [from, to), in order, from the nodes; the walk's stack is the
        // tree's, so that it allocates nothing once grown (design §3.4, "割り当て").
        private readonly struct RowSource : IListSource<Entry>
        {
            private readonly TreeState<T, TKey> _owner;

            public RowSource(TreeState<T, TKey> owner, TreeNode node, int from, int to)
            {
                _owner = owner;
                owner._walk.Clear();
                owner._walk.Add(new Frame(node, from, to));
            }

            public bool TryNext(out Entry item)
            {
                List<Frame> walk = _owner._walk;
                while (walk.Count > 0)
                {
                    Frame top = walk[^1];
                    if (top.Next == top.End)
                    {
                        walk.RemoveAt(walk.Count - 1);
                        continue;
                    }

                    walk[^1] = new Frame(top.Node, top.Next + 1, top.End);
                    TreeNode child = top.Node.Children![top.Next];
                    if (child.Excluded)
                    {
                        continue;
                    }

                    if (child.Open && child.Children is { Count: > 0 } children)
                    {
                        walk.Add(new Frame(child, 0, children.Count));
                    }

                    item = new Entry(child.Item, child.Key, child.Depth + 1, child);
                    return true;
                }

                item = default;
                return false;
            }
        }

        // A step of the walk: a node and the next and the end of its children to read.
        private readonly struct Frame(TreeNode node, int next, int end)
        {
            public TreeNode Node { get; } = node;

            public int Next { get; } = next;

            public int End { get; } = end;
        }

        // A row of the flat list: a shown node's item, key, and level from 1, and the node. The level is part of the row's key, so that a
        // node that moves to another level gets a row of its own.
        private readonly struct Entry(T item, TKey key, int level, TreeNode node) : IEquatable<Entry>
        {
            public T Item { get; } = item;

            public TKey Key => key;

            public int Level { get; } = level;

            public TreeNode Node { get; } = node;

            public bool Equals(Entry other) =>
                Level == other.Level && EqualityComparer<TKey>.Default.Equals(Key, other.Key) && EqualityComparer<T>.Default.Equals(Item, other.Item);

            public override bool Equals(object? obj) => obj is Entry other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(Key, Level);
        }

        // A row's key in the flat list: its node's key and its level (Entry). A key names one node in the tree (question 42), so rows
        // with the same node key are rare, and the hash is the node key's alone: a row costs its key's own hash. With the hash of the
        // pair (a value tuple), taking a list of 11,000 rows again took about 2.5 times as long (docs/benchmarks/b4f-tree.md).
        private readonly struct RowKey(TKey key, int level) : IEquatable<RowKey>
        {
            public TKey Key => key;

            public int Level { get; } = level;

            public bool Equals(RowKey other) => Level == other.Level && EqualityComparer<TKey>.Default.Equals(Key, other.Key);

            public override bool Equals(object? obj) => obj is RowKey other && Equals(other);

            public override int GetHashCode() => EqualityComparer<TKey>.Default.GetHashCode(Key);
        }

        // A made row's state: its key, its level, whether it is open, its check, and the parts its look marked.
        protected sealed class RowState(
            TreeState<T, TKey> owner,
            TKey key,
            int level,
            IReadOnlySignal<T> item,
            IReadOnlySignal<bool> isExpanded,
            IReadOnlySignal<CheckState>? check
        ) : ITreeRowParts
        {
            private AccessibilityInfo?[]? _checkInfos;
            private string? _checkName;

            public TKey Key => key;

            public int Level { get; } = level;

            public IReadOnlySignal<bool> IsExpanded { get; } = isExpanded;

            public NodeHandle Disclosure { get; private set; }

            public NodeHandle Check { get; private set; }

            public void MarkDisclosure(Element element)
            {
                Disclosure = element.Node;
                element.Tree!.SetPartAccessibility(element.Node, Roles.Excluded);
                _ = element
                    .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => owner.OpenAtDown(key, e))
                    .On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => owner.OpenAtClick(key, e));
            }

            public void MarkCheck(Element element)
            {
                if (check is null)
                {
                    throw new InvalidOperationException("TreeCheck marks the check box of a tree that has checks (TreeOptions.Checked).");
                }

                Check = element.Node;
                UiTree tree = element.Tree!;
                NodeHandle node = element.Node;
                _ = element.OnClick(() => owner.ToggleCheck(key));
                _ = Effect.Create(() => tree.SetPartAccessibility(node, CheckInfo(check.Get(), owner._textOf(item.Get()))));
            }

            // The check box's information, kept for each state while the item's text stays.
            private AccessibilityInfo CheckInfo(CheckState state, string name)
            {
                if (_checkInfos is null || name != _checkName)
                {
                    (_checkInfos, _checkName) = (new AccessibilityInfo?[3], name);
                }

                return _checkInfos[(int)state] ??= new AccessibilityInfo
                {
                    Role = SemanticsRole.CheckBox,
                    Name = name,
                    States = state switch
                    {
                        CheckState.Checked => SemanticsStates.Checked,
                        CheckState.Mixed => SemanticsStates.Mixed,
                        _ => SemanticsStates.None,
                    },
                };
            }
        }
    }
}
