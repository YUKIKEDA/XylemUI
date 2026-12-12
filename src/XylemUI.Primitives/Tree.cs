using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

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
    /// with the shown ones (<see cref="ListBox{T, TKey}"/>): the selection's modes and keys, typing, invoking, and Tab. The right arrow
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
    /// new set is a <see cref="HashSet{T}"/> with the comparer of the set it copies when that is a <see cref="HashSet{T}"/>, and with the
    /// key type's own equality otherwise; the tree finds nodes by the key type's own equality either way.</param>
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
            Signal.Create<IReadOnlyList<T>>(Array.Empty<T>()),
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

    // One tree: its nodes read so far, flattened in their order with the shown ones as the list box's rows. Each node's subtree is
    // the run of nodes after it of its size, so that its children are found by jumping over their subtrees.
    private sealed class TreeState<T, TKey> : ListBoxState<T, TKey>
        where TKey : notnull
    {
        private readonly Signal<IReadOnlyList<T>> _visible;
        private readonly Signal<IReadOnlyList<Entry>> _entries = Signal.Create<IReadOnlyList<Entry>>(Array.Empty<Entry>());
        private readonly Signal<int> _version = Signal.Create(0);

        // Written when a node opens whose children were not read, so that the tree is read again.
        private readonly Signal<int> _restructure = Signal.Create(0);
        private readonly IReadOnlySignal<IReadOnlyList<T>> _roots;
        private readonly Func<T, IReadOnlySignal<IReadOnlyList<T>>> _children;
        private readonly Func<T, bool> _hasChildren;
        private readonly Signal<IReadOnlySet<TKey>> _expanded;
        private readonly Func<T, string> _textOf;
        private readonly Func<TreeRowLook<T>, Element> _look;
        private readonly TreeOptions<T, TKey> _options;
        private readonly Signal<IReadOnlySet<TKey>>? _checks;
        private readonly bool _link;

        // The children's lists of the nodes read, by key; the nodes the last flattening read, and the one before.
        private readonly Dictionary<TKey, IReadOnlySignal<IReadOnlyList<T>>> _childrenOf = [];
        private readonly List<TKey> _unread = [];
        private readonly List<TKey> _inherit = [];
        private readonly List<TKey> _chain = [];
        private readonly List<int> _opened = [];
        private readonly HashSet<TKey> _visited = [];
        private readonly Dictionary<TKey, RowState> _rowOf = [];
        private readonly Dictionary<TKey, AccessibilityInfo> _ancestorInfo = [];
        private readonly List<AccessibilityInfo?> _rowInfos = [];
        private Dictionary<TKey, int> _nodeOf = [];
        private Dictionary<TKey, int> _previous = [];

        // For each node: its key, item, parent, level from 0, subtree's size, place among its siblings from 1, number of children
        // read, row (-1 when hidden), whether it is open, whether its children were read, and its check's state when worked out (0 for
        // not yet).
        private TKey[] _keys = [];
        private T[] _items = [];
        private int[] _parent = [];
        private int[] _depth = [];
        private int[] _size = [];
        private int[] _place = [];
        private int[] _childCount = [];
        private int[] _rowOfNode = [];
        private bool[] _open = [];
        private bool[] _read = [];
        private byte[] _checkOf = [];
        private int[] _nodeOfRow = [];
        private int _nodeCount;
        private int _rowCount;
        private int _rootCount;

        // Whether the flattening left out a node whose key came before.
        private bool _repeated;

        // The open nodes' set the rows follow.
        private IReadOnlySet<TKey>? _shownFor;

        // The set and the version the worked-out checks are for.
        private IReadOnlySet<TKey>? _checkedFor;
        private int _checkedVersion = -1;

        // The node a flattening that hid the focused row moves the focus to.
        private TKey _refocus = default!;
        private bool _hasRefocus;

        // The level of the row being made, for its look.
        private int _making;

        public TreeState(
            Signal<IReadOnlyList<T>> visible,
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
                visible,
                key,
                selection,
                static _ => default,
                new ListBoxOptions<T, TKey>
                {
                    IsEnabled = options.IsEnabled,
                    TextOf = textOf,
                    OnInvoke = options.OnInvoke,
                    RubberBand = false,
                }
            )
        {
            _visible = visible;
            _roots = roots;
            _children = children;
            _hasChildren = hasChildren;
            _expanded = expanded;
            _textOf = textOf;
            _look = look;
            _options = options;
            _checks = options.Checked;
            _link = options.LinkChecks;
            _ = Effect.Create(Flatten);
            _ = Effect.Create(Opened);
        }

        protected override string KeyContext => PrimitiveKeyBindings.ListBoxContext + " " + PrimitiveKeyBindings.TreeContext;

        protected override bool CanMove => false;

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
            _ = box.VirtualFor(_entries, static e => new RowKey(e.Key, e.Level), MakeEntry, list, options);
        }

        protected override int ItemTotal(IReadOnlyList<T> list) => _nodeCount;

        protected override bool Exists(TKey k) => _nodeOf.ContainsKey(k);

        // Reads the nodes from the roots down: a node's children when it is open or was read before, so that the selection and the
        // checks under a closed node stay while the node is in the tree. The shown nodes are the list box's items, in their order. It
        // runs when the roots or a list of children read changes, and when a node opens whose children were not read (Opened).
        private void Flatten()
        {
            IReadOnlyList<T> roots = _roots.Get();
            _ = _restructure.Get();
            IReadOnlySet<TKey> open = _expanded.Peek();
            _shownFor = open;
            IReadOnlySet<TKey>? checks = _link ? _checks?.Peek() : null;
            KeepFocusChain();
            (_nodeOf, _previous) = (_previous, _nodeOf);
            _nodeOf.Clear();
            _inherit.Clear();
            (_nodeCount, _rowCount, _rootCount, _repeated) = (0, 0, 0, false);
            for (int i = 0; i < roots.Count; i++)
            {
                if (Visit(roots[i], -1, 0, _rootCount + 1, visible: true, open, checks, parentChecked: false) > 0)
                {
                    _rootCount++;
                }
            }

            // The children's lists of the nodes that are gone are not followed any more.
            foreach (TKey k in _childrenOf.Keys)
            {
                if (!_nodeOf.ContainsKey(k))
                {
                    _unread.Add(k);
                }
            }

            foreach (TKey k in _unread)
            {
                _ = _childrenOf.Remove(k);
                _ = _ancestorInfo.Remove(k);
            }

            _unread.Clear();
            Publish();
            if (_inherit.Count > 0)
            {
                HashSet<TKey> next = CopyOf(_checks!.Peek());
                foreach (TKey k in _inherit)
                {
                    _ = next.Add(k);
                }

                _checks.Set(next);
            }

            // A key names one node (the answer to question 42): the later node is left out, and the change is reported once.
            if (_repeated)
            {
                ErrorReporting.Report(
                    new InvalidOperationException(
                        "The nodes of a tree have a key each: a key came again, and the later node is left out with the nodes below it."
                    ),
                    ExceptionSource.Effect
                );
            }
        }

        // Follows the open nodes' set (design §13.1, round 3's question 5): the nodes that opened or closed are found from the
        // difference of the set before and the set now. When each of them was read, the rows are found again from the nodes read, a
        // closed node's subtree jumped over, with no key looked up and no list of children read; a node that opens with its children
        // not read has the tree read again (Flatten).
        private void Opened()
        {
            IReadOnlySet<TKey> open = _expanded.Get();
            IReadOnlySet<TKey>? before = _shownFor;
            if (before is null || ReferenceEquals(open, before))
            {
                return;
            }

            _opened.Clear();
            foreach (TKey k in open)
            {
                if (!before.Contains(k) && _nodeOf.TryGetValue(k, out int n))
                {
                    if (!_read[n])
                    {
                        _restructure.Set(_restructure.Peek() + 1);
                        return;
                    }

                    _opened.Add(n);
                }
            }

            KeepFocusChain();
            _shownFor = open;
            foreach (int n in _opened)
            {
                _open[n] = true;
            }

            foreach (TKey k in before)
            {
                if (!open.Contains(k) && _nodeOf.TryGetValue(k, out int n))
                {
                    _open[n] = false;
                }
            }

            _rowCount = 0;
            for (int n = 0; n < _nodeCount; )
            {
                GrowRows(_rowCount + 1);
                _rowOfNode[n] = _rowCount;
                _nodeOfRow[_rowCount++] = n;
                if (_open[n])
                {
                    n++;
                    continue;
                }

                Array.Fill(_rowOfNode, -1, n + 1, _size[n] - 1);
                n += _size[n];
            }

            Publish();
        }

        // Gives the rows found to the list box and to the virtualized rows, after choosing where a hidden focused row's focus goes.
        private void Publish()
        {
            ChooseRefocus();
            var entries = new Entry[_rowCount];
            var shown = new T[_rowCount];
            for (int row = 0; row < _rowCount; row++)
            {
                int node = _nodeOfRow[row];
                entries[row] = new Entry(_items[node], _keys[node], _depth[node] + 1);
                shown[row] = _items[node];
            }

            _version.Set(_version.Peek() + 1);
            _visible.Set(shown);
            _entries.Set(entries);
        }

        // Reads a node and the nodes below it; returns the number of nodes read, 0 for a key that came before. It calls itself for each
        // child, so the depth of the stack follows the depth of the tree.
        private int Visit(
            T item,
            int parent,
            int depth,
            int place,
            bool visible,
            IReadOnlySet<TKey> open,
            IReadOnlySet<TKey>? checks,
            bool parentChecked
        )
        {
            TKey k = KeyOf(item);
            int n = _nodeCount;
            if (!_nodeOf.TryAdd(k, n))
            {
                _repeated = true;
                return 0;
            }

            if (parentChecked && !checks!.Contains(k) && !_previous.ContainsKey(k))
            {
                _inherit.Add(k);
            }

            Grow(n + 1);
            _nodeCount++;
            (_keys[n], _items[n], _parent[n], _depth[n], _place[n], _childCount[n]) = (k, item, parent, depth, place, 0);
            bool isOpen = open.Contains(k);
            _open[n] = isOpen;
            _read[n] = false;
            _rowOfNode[n] = -1;
            if (visible)
            {
                GrowRows(_rowCount + 1);
                _rowOfNode[n] = _rowCount;
                _nodeOfRow[_rowCount++] = n;
            }

            if (!_childrenOf.TryGetValue(k, out IReadOnlySignal<IReadOnlyList<T>>? kids) && isOpen)
            {
                kids = _children(item);
                _childrenOf[k] = kids;
            }

            if (kids is not null)
            {
                _read[n] = true;
                IReadOnlyList<T> list = kids.Get();
                bool isChecked = checks is not null && (checks.Contains(k) || (parentChecked && !_previous.ContainsKey(k)));
                int count = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (Visit(list[i], n, depth + 1, count + 1, visible && isOpen, open, checks, isChecked) > 0)
                    {
                        count++;
                    }
                }

                _childCount[n] = count;
            }

            _size[n] = _nodeCount - n;
            return _size[n];
        }

        // The keys from the focused row's up to its root, before a flattening may hide the row.
        private void KeepFocusChain()
        {
            _chain.Clear();

            // The first flattening runs before the list's box is made.
            if (Tree is null || !TryFocusedKey(out TKey focused) || !_nodeOf.TryGetValue(focused, out int n))
            {
                return;
            }

            for (; n >= 0; n = _parent[n])
            {
                _chain.Add(_keys[n]);
            }
        }

        // Closing a node that holds the focus moves the focus to the node (design §13.1, round 1's question 12): the nearest of the
        // focused row's ancestors that is shown.
        private void ChooseRefocus()
        {
            for (int i = 0; i < _chain.Count; i++)
            {
                if (_nodeOf.TryGetValue(_chain[i], out int n) && _rowOfNode[n] >= 0)
                {
                    if (i > 0)
                    {
                        (_refocus, _hasRefocus) = (_chain[i], true);
                    }

                    return;
                }
            }
        }

        // Moves the focus once the rows have the flattening's items: the effect is made after the virtualized rows'.
        private void Refocus()
        {
            _ = _entries.Get();
            if (!_hasRefocus)
            {
                return;
            }

            _hasRefocus = false;
            if (_nodeOf.TryGetValue(_refocus, out int n) && _rowOfNode[n] >= 0)
            {
                _ = List.FocusIndex(_rowOfNode[n]);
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
            Computed<CheckState>? check = _checks is null ? null : Computed.Create(() => CheckOf(k));
            var state = new RowState(this, k, _making, item, isExpanded, check);
            _rowOf[k] = state;
            Scope.OnCleanup(() =>
            {
                if (_rowOf.TryGetValue(k, out RowState? kept) && kept == state)
                {
                    _ = _rowOf.Remove(k);
                }
            });

            ITreeRowParts? outer = _treeRow;
            _treeRow = state;
            Element element;
            try
            {
                element = _look(new TreeRowLook<T>(item, _making, isSelected, isExpanded, check));
            }
            finally
            {
                _treeRow = outer;
            }

            return element.OnExpand(() => SetOpen(k, true)).OnCollapse(() => SetOpen(k, false));
        }

        // A row's information: a tree's item with its level, whether it is selected, and whether it opens and is open. The structure
        // is read so that a node whose children come or go is written again.
        protected override AccessibilityInfo RowInfo(TKey k, bool selected)
        {
            _ = _version.Get();
            RowState state = _rowOf[k];
            bool open = state.IsExpanded.Get();
            bool expandable = _nodeOf.TryGetValue(k, out int n) && Expandable(n);
            int index =
                ((state.Level - 1) * 8) + (selected && Mode != SelectionMode.None ? 1 : 0) + (expandable ? 2 : 0) + (expandable && open ? 4 : 0);
            while (_rowInfos.Count <= index)
            {
                _rowInfos.Add(null);
            }

            return _rowInfos[index] ??= new AccessibilityInfo
            {
                Role = SemanticsRole.TreeItem,
                Level = state.Level,
                States =
                    ((index & 1) != 0 ? SemanticsStates.Selected : SemanticsStates.None)
                    | ((index & 2) != 0 ? SemanticsStates.Expandable : SemanticsStates.None)
                    | ((index & 4) != 0 ? SemanticsStates.Expanded : SemanticsStates.None),
            };
        }

        // A node opens when it has children, or says it has before they are read.
        private bool Expandable(int n) => _childCount[n] > 0 || _hasChildren(_items[n]);

        private void SetOpen(TKey k, bool open)
        {
            IReadOnlySet<TKey> set = _expanded.Peek();
            if (set.Contains(k) == open || (open && (!_nodeOf.TryGetValue(k, out int n) || !Expandable(n))))
            {
                return;
            }

            HashSet<TKey> next = CopyOf(set);
            _ = open ? next.Add(k) : next.Remove(k);
            _expanded.Set(next);
        }

        private void Act(in ActionEvent<TreeAction> e)
        {
            if (!TryRowKey(e.TargetNode, out TKey k) || !_nodeOf.TryGetValue(k, out int n) || _rowOfNode[n] < 0)
            {
                e.Propagate();
                return;
            }

            int row = _rowOfNode[n];
            switch (e.Action.Step)
            {
                case TreeStep.Expand when _open[n] && _childCount[n] > 0:
                    MoveToRow(row + 1, row);
                    break;
                case TreeStep.Expand:
                    SetOpen(k, true);
                    break;
                case TreeStep.Collapse when _open[n] && Expandable(n):
                    SetOpen(k, false);
                    break;
                case TreeStep.Collapse when _parent[n] >= 0:
                    MoveToRow(_rowOfNode[_parent[n]], row);
                    break;
                case TreeStep.ExpandSiblings:
                    ExpandSiblings(n);
                    break;
                case TreeStep.ExpandSubtree:
                    ExpandSubtree(n);
                    break;
                case TreeStep.CollapseAll when _expanded.Peek().Count > 0:
                    _expanded.Set(new HashSet<TKey>(Comparer(_expanded.Peek())));
                    break;
                default:
                    break;
            }
        }

        // Moves to a row as the arrows along the list do, when its item can be chosen.
        private void MoveToRow(int to, int from)
        {
            if (_options.IsEnabled?.Invoke(_items[_nodeOfRow[to]]) ?? true)
            {
                MoveTo(to, from, extend: false, keep: false);
            }
        }

        // Opens the closed siblings of a node that have children, the node's own included (APG's tree view, *).
        private void ExpandSiblings(int n)
        {
            IReadOnlySet<TKey> set = _expanded.Peek();
            HashSet<TKey>? next = null;
            int parent = _parent[n];
            int end = parent < 0 ? _nodeCount : parent + _size[parent];
            for (int at = parent + 1; at < end; at += _size[at])
            {
                if (!set.Contains(_keys[at]) && Expandable(at))
                {
                    next ??= CopyOf(set);
                    _ = next.Add(_keys[at]);
                }
            }

            if (next is not null)
            {
                _expanded.Set(next);
            }
        }

        // Opens a node and the nodes below it, reading the children of each as they are now.
        private void ExpandSubtree(int n)
        {
            HashSet<TKey> next = CopyOf(_expanded.Peek());
            _visited.Clear();
            Open(_items[n], next);
            _visited.Clear();
            _expanded.Set(next);
        }

        private void Open(T item, HashSet<TKey> next)
        {
            TKey k = KeyOf(item);
            if (!_visited.Add(k) || (!_hasChildren(item) && !_childrenOf.ContainsKey(k)))
            {
                return;
            }

            _ = next.Add(k);
            if (!_childrenOf.TryGetValue(k, out IReadOnlySignal<IReadOnlyList<T>>? kids))
            {
                kids = _children(item);
                _childrenOf[k] = kids;
            }

            IReadOnlyList<T> list = kids.Get();
            for (int i = 0; i < list.Count; i++)
            {
                Open(list[i], next);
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
            && (Within(node, state.Check) || (Within(node, state.Disclosure) && _nodeOf.TryGetValue(k, out int n) && Expandable(n)));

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
            if (_nodeOf.TryGetValue(k, out int n) && Expandable(n))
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
            return _nodeOf.TryGetValue(k, out int n) ? StateOf(n, set) : CheckState.Unchecked;
        }

        private CheckState StateOf(int n, IReadOnlySet<TKey> set)
        {
            if (!_link || _childCount[n] == 0)
            {
                return set.Contains(_keys[n]) ? CheckState.Checked : CheckState.Unchecked;
            }

            int version = _version.Peek();
            if (!ReferenceEquals(set, _checkedFor) || version != _checkedVersion)
            {
                Array.Clear(_checkOf, 0, _nodeCount);
                (_checkedFor, _checkedVersion) = (set, version);
            }

            if (_checkOf[n] != 0)
            {
                return (CheckState)(_checkOf[n] - 1);
            }

            bool any = false;
            bool all = true;
            int end = n + _size[n];
            for (int child = n + 1; child < end; child += _size[child])
            {
                CheckState s = StateOf(child, set);
                any |= s != CheckState.Unchecked;
                all &= s == CheckState.Checked;
            }

            CheckState state =
                all ? CheckState.Checked
                : any ? CheckState.Mixed
                : CheckState.Unchecked;
            _checkOf[n] = (byte)(state + 1);
            return state;
        }

        // Toggles a node's check: with linked checks, the node and every node read below it, and then each ancestor by its children.
        private void ToggleCheck(TKey k)
        {
            if (_checks is null || !_nodeOf.TryGetValue(k, out int n))
            {
                return;
            }

            IReadOnlySet<TKey> set = _checks.Peek();
            bool on = StateOf(n, set) != CheckState.Checked;
            HashSet<TKey> next = CopyOf(set);
            int end = _link ? n + _size[n] : n + 1;
            for (int at = n; at < end; at++)
            {
                _ = on ? next.Add(_keys[at]) : next.Remove(_keys[at]);
            }

            if (_link)
            {
                for (int p = _parent[n]; p >= 0; p = _parent[p])
                {
                    _ = StateOf(p, next) == CheckState.Checked ? next.Add(_keys[p]) : next.Remove(_keys[p]);
                }
            }

            _checks.Set(next);
        }

        // The row of a row's parent node, or -1 for a root: the row that stays over its children and the node their nodes go under.
        private int ParentRow(int row)
        {
            int parent = _parent[_nodeOfRow[row]];
            return parent < 0 ? -1 : _rowOfNode[parent];
        }

        private int PlaceOf(int row) => _place[_nodeOfRow[row]];

        // The number of a node's children shown, which its node holds for assistive technology; the roots' for the tree's node (-1).
        private int CountOf(int row)
        {
            if (row < 0)
            {
                return _rootCount;
            }

            int n = _nodeOfRow[row];
            return _open[n] ? _childCount[n] : 0;
        }

        // The information of an open node whose row is not made, kept for the node until its name, level, or selection changes.
        private AccessibilityInfo AncestorInfo(int row)
        {
            int n = _nodeOfRow[row];
            TKey k = _keys[n];
            string name = _textOf(_items[n]);
            bool selected = Mode != SelectionMode.None && Selection.PeekSelected(k);
            int level = _depth[n] + 1;
            if (
                _ancestorInfo.TryGetValue(k, out AccessibilityInfo? kept)
                && kept.Name == name
                && kept.Level == level
                && (kept.States & SemanticsStates.Selected) != 0 == selected
            )
            {
                return kept;
            }

            var info = new AccessibilityInfo
            {
                Role = SemanticsRole.TreeItem,
                Name = name,
                Level = level,
                States = SemanticsStates.Expandable | SemanticsStates.Expanded | (selected ? SemanticsStates.Selected : SemanticsStates.None),
            };
            _ancestorInfo[k] = info;
            return info;
        }

        // A copy of an app's set, with its comparer when it is a HashSet; another set (an immutable one, or one with a comparer of its own)
        // gives the key type's own equality, which is also how the tree finds its nodes (_nodeOf).
        private static HashSet<TKey> CopyOf(IReadOnlySet<TKey> set)
        {
            var next = new HashSet<TKey>(set.Count + 1, Comparer(set));
            foreach (TKey k in set)
            {
                _ = next.Add(k);
            }

            return next;
        }

        private static IEqualityComparer<TKey>? Comparer(IReadOnlySet<TKey> set) => (set as HashSet<TKey>)?.Comparer;

        private void Grow(int count)
        {
            if (count <= _keys.Length)
            {
                return;
            }

            int size = Math.Max(16, Math.Max(count, _keys.Length * 2));
            Array.Resize(ref _keys, size);
            Array.Resize(ref _items, size);
            Array.Resize(ref _parent, size);
            Array.Resize(ref _depth, size);
            Array.Resize(ref _size, size);
            Array.Resize(ref _place, size);
            Array.Resize(ref _childCount, size);
            Array.Resize(ref _rowOfNode, size);
            Array.Resize(ref _open, size);
            Array.Resize(ref _read, size);
            Array.Resize(ref _checkOf, size);
            _checkedFor = null;
        }

        private void GrowRows(int count)
        {
            if (count > _nodeOfRow.Length)
            {
                Array.Resize(ref _nodeOfRow, Math.Max(16, Math.Max(count, _nodeOfRow.Length * 2)));
            }
        }

        // A row of the flat list: a shown node's item, key, and level from 1. The level is part of the row's key, so that a node that
        // moves to another level gets a row of its own.
        private readonly struct Entry(T item, TKey key, int level) : IEquatable<Entry>
        {
            public T Item { get; } = item;

            public TKey Key { get; } = key;

            public int Level { get; } = level;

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
            public TKey Key { get; } = key;

            public int Level { get; } = level;

            public bool Equals(RowKey other) => Level == other.Level && EqualityComparer<TKey>.Default.Equals(Key, other.Key);

            public override bool Equals(object? obj) => obj is RowKey other && Equals(other);

            public override int GetHashCode() => EqualityComparer<TKey>.Default.GetHashCode(Key);
        }

        // A made row's state: its level, whether it is open, its check, and the parts its look marked.
        private sealed class RowState(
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
