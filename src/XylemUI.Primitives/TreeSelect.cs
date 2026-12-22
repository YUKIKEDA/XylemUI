using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The tree selects (design §13.1, "選ぶ組の残り", "ツリーから選ぶ Select").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a tree select that chooses one node (design §13.1, "選ぶ組の残り", "ツリーから選ぶ Select"; Ant Design's
    /// <c>TreeSelect</c>): a box that takes the focus and shows the text of the node whose key is the value, and opens a tree of the
    /// nodes below it. Enter, Space, F4, Alt+Down, and the arrows open it, and Alt+Up and F4 close it again; in the open tree the keys
    /// are the tree's (<see cref="Tree{T, TKey}"/>), and Enter, Space, or a press on a row choose its node, close the tree, and give the
    /// focus back to the box. Esc and a press outside close it with the value kept. A value that no node has shows an empty box, and
    /// the signal is not written; to find the value's node, the box reads the children of every node. The search field, when the options ask for one, keeps the nodes whose text holds
    /// it, ignoring case, with their ancestors and descendants, and opens them all while it has text; emptying it opens the nodes that
    /// were open before. Assistive technology reads a combo box, whose list is a tree. The tree select has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the nodes apart in the whole tree.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the select calls it once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read.</param>
    /// <param name="value">The key of the node chosen, written both ways.</param>
    /// <param name="textOf">The text of an item, which the box shows, the search finds, and typing finds.</param>
    /// <param name="row">Makes the look of a row of the open tree; its <see cref="TreeRowLook{T}.IsSelected"/> is whether the row's
    /// node is the value's.</param>
    /// <param name="options">Whether the select searches, which nodes can be chosen, and the list's look and height; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element TreeSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<TKey> value,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        TreeSelectOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckTreeSelect(roots, key, children, hasChildren, textOf, row);
        RequireScope(nameof(TreeSelect));
        return new TreeSelectState<T, TKey>(roots, key, children, hasChildren, textOf, row, options ?? new()) { Value = value }.Build();
    }

    /// <summary>
    /// Makes a tree select that checks many nodes (design §13.1, "選ぶ組の残り", "ツリーから選ぶ Select"; Ant Design's
    /// <c>TreeSelect</c> with <c>treeCheckable</c>), as <see cref="TreeSelect{T, TKey}"/> does otherwise: the open tree has the checks
    /// of <see cref="TreeOptions{T, TKey}.Checked"/>, linked, and Enter, Space, or a press on a row toggle its node's check and keep the
    /// tree open. The box shows a tag for each checked node that <see cref="TreeSelectOptions{T, TKey}.Shown"/> chooses, in the tree's
    /// order, up to <see cref="TreeSelectOptions{T, TKey}.MaxTags"/>, and then the count of the rest. The open list has a search field
    /// unless the options say otherwise.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the select calls it once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read.</param>
    /// <param name="checkedKeys">The keys of the checked nodes, written both ways.</param>
    /// <param name="textOf">The text of an item, which the search finds and typing finds.</param>
    /// <param name="row">Makes the look of a row of the open tree.</param>
    /// <param name="tag">Makes the look of a checked node's tag in the box.</param>
    /// <param name="options">Which checked nodes show, whether the select searches, which nodes can be chosen, and the list's look and
    /// height; the defaults when <see langword="null"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element TreeMultiSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> checkedKeys,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        Func<T, Element> tag,
        TreeSelectOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(checkedKeys);
        ArgumentNullException.ThrowIfNull(tag);
        CheckTreeSelect(roots, key, children, hasChildren, textOf, row);
        if (options?.MaxTags is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxTags, "The most tags is 0 or more.");
        }

        RequireScope(nameof(TreeMultiSelect));
        return new TreeSelectState<T, TKey>(roots, key, children, hasChildren, textOf, row, options ?? new())
        {
            Checked = checkedKeys,
            Tag = tag,
        }.Build();
    }

    private static void CheckTreeSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row
    )
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(textOf);
        ArgumentNullException.ThrowIfNull(row);
    }

    // One tree select: its box, the popup of its tree, the search, and the nodes the search keeps.
    private sealed class TreeSelectState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        TreeSelectOptions<T, TKey> settings
    )
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly Signal<string> _search = Signal.Create(string.Empty);
        private readonly Signal<IReadOnlySet<TKey>> _expanded = Signal.Create<IReadOnlySet<TKey>>(new HashSet<TKey>());
        private readonly Dictionary<TKey, IReadOnlySignal<IReadOnlyList<T>>> _source = [];
        private readonly Dictionary<TKey, IReadOnlySignal<IReadOnlyList<T>>> _shownChildren = [];
        private readonly List<T> _tags = [];
        private Computed<Kept?> _kept = null!;
        private IReadOnlySet<TKey> _openBefore = new HashSet<TKey>();
        private bool _searching;
        private UiTree _tree = null!;
        private NodeHandle _box;
        private PopupBlock _block = null!;
        private NodeHandle _list;

        // The key chosen, for a select of one; the keys checked and the look of a tag, for one of many.
        public Signal<TKey>? Value { get; init; }

        public Signal<IReadOnlySet<TKey>>? Checked { get; init; }

        public Func<T, Element>? Tag { get; init; }

        private bool Many => Checked is not null;

        public Element Build()
        {
            _kept = Computed.Create(Keep);
            Computed<IReadOnlyList<T>> shownRoots = Computed.Create(() => _kept.Get() is { } kept ? kept.Roots : roots.Get());
            _ = Effect.Create(() => FollowSearch(_kept.Get()));
            Element box = Many ? ManyBox() : OneBox();
            _tree = box.Tree!;
            _box = box.Node;
            _block = PopupBlock.Create(
                _tree,
                _box,
                _open,
                () => List(shownRoots),
                new PopupOptions { Placement = PopupPlacement.Below, ConsumeOutsidePress = true },
                _ => _tree.Focus.FocusFirstIn(_list)
            );
            _tree.SetPartAccessibility(_box, Roles.ComboBox);
            return box.Focusable().PartKeyContext(PrimitiveKeyBindings.SelectContext).OnClick(Toggle).OnActionsOf<SelectAction>(BoxAction);
        }

        // The box of a select of one: the text of the value's node, or nothing.
        private Element OneBox() => Box(Elements.Text(() => Find(Value!.Get()) is (true, T item) ? textOf(item) : string.Empty));

        // The box of a select of many: the tags of the checked nodes shown, and the count of the rest past the most tags.
        private Element ManyBox()
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            Computed<IReadOnlyList<T>> tags = Computed.Create<IReadOnlyList<T>>(() =>
            {
                IReadOnlySet<TKey> set = Checked!.Get();
                _tags.Clear();
                TreeSelectFilter.Shown(roots.Get(), key, ReadChildren, set.Contains, Enabled, settings.Shown, _tags);
                int most = settings.MaxTags ?? int.MaxValue;
                return _tags.Count <= most ? [.. _tags] : [.. _tags.GetRange(0, most)];
            });
            Element rest = Elements.Text(() =>
            {
                int count = _tags.Count - tags.Get().Count;
                return count > 0 ? strings.Get().TreeSelectMoreTagsLabel(count) : string.Empty;
            });
            return Row(Box().For(tags, key, item => Tag!(item.Get())), rest);
        }

        // The open list: the search field, when there is one, above the tree, which is at least as wide as the box.
        private Element List(IReadOnlySignal<IReadOnlyList<T>> shownRoots)
        {
            Element tree = Tree(
                shownRoots,
                key,
                ShownChildren,
                ShownHasChildren,
                _expanded,
                new SelectionModel<TKey>(SelectionMode.None),
                textOf,
                Many ? row : look => row(look with { IsSelected = Computed.Create(() => Keys.Equals(key(look.Item.Get()), Value!.Get())) }),
                new TreeOptions<T, TKey>
                {
                    Checked = Checked,
                    IsEnabled = settings.IsEnabled,
                    OnInvoke = Many ? null : Choose,
                    InvokeToggles = Many,
                }
            );
            _list = tree.Node;
            float width = _tree.Nodes.GetRef(_box).Layout.Rect.Width;
            _tree.SetStyle(
                tree.Node,
                _tree.Nodes.GetRef(tree.Node).Layout.Style with
                {
                    MinWidth = Length.Px(width),
                    MaxHeight = Length.Px(settings.MaxDropDownHeight),
                }
            );
            Element content = settings.Search ?? Many ? Column(SearchField(_search), tree) : tree;
            return settings.Panel?.Invoke(content) ?? content;
        }

        private bool IsOpen => _block.Popup is { Closing: false };

        private void Toggle()
        {
            if (IsOpen)
            {
                _block.Dismiss();
            }
            else
            {
                _open.Set(true);
            }
        }

        // The closed box's keys open the tree (APG's combobox pattern, "Combobox Keyboard Interaction", Down Arrow and Alt + Down
        // Arrow); Alt+Up, Alt+Down, and F4 also close it.
        private void BoxAction(in ActionEvent<SelectAction> e)
        {
            SelectStep step = e.Action.Step;
            if (step == SelectStep.Toggle)
            {
                Toggle();
            }
            else if (!IsOpen && e.TargetNode == _box && step is SelectStep.Open or SelectStep.Previous or SelectStep.Next)
            {
                _open.Set(true);
            }
            else
            {
                e.Propagate();
            }
        }

        // The tree closes and gives the focus back to the box, and then the value changes.
        private void Choose(TKey chosen)
        {
            _block.Dismiss();
            Value!.Set(chosen);
        }

        private bool Enabled(T item) => settings.IsEnabled?.Invoke(item) ?? true;

        // A node's own children, read once.
        private IReadOnlySignal<IReadOnlyList<T>> Source(T item)
        {
            TKey k = key(item);
            if (!_source.TryGetValue(k, out IReadOnlySignal<IReadOnlyList<T>>? list))
            {
                list = children(item);
                _source.Add(k, list);
            }

            return list;
        }

        // A node's children for the box, which reads them all, as Ant's box reads its whole data: a checked node or the value under a
        // node the tree never opened still shows.
        private IReadOnlyList<T>? ReadChildren(T item) => hasChildren(item) ? Source(item).Get() : null;

        // A node's children in the tree: those the search keeps while it has text, else its own.
        private IReadOnlySignal<IReadOnlyList<T>> ShownChildren(T item)
        {
            TKey k = key(item);
            if (!_shownChildren.TryGetValue(k, out IReadOnlySignal<IReadOnlyList<T>>? list))
            {
                list = Computed.Create(() =>
                    _kept.Get() is { } kept ? (kept.Children.TryGetValue(k, out List<T>? some) ? some : []) : Source(item).Get()
                );
                _shownChildren.Add(k, list);
            }

            return list;
        }

        private bool ShownHasChildren(T item) =>
            _kept.Get() is { } kept ? kept.Children.TryGetValue(key(item), out List<T>? some) && some!.Count > 0 : hasChildren(item);

        // The node of a key, in the tree's order.
        private (bool Found, T Item) Find(TKey k)
        {
            return Walk(roots.Get());

            (bool, T) Walk(IReadOnlyList<T> nodes)
            {
                foreach (T node in nodes)
                {
                    if (Keys.Equals(key(node), k))
                    {
                        return (true, node);
                    }

                    if (ReadChildren(node) is { } below && Walk(below) is (true, T found))
                    {
                        return (true, found);
                    }
                }

                return (false, default!);
            }
        }

        // The nodes the search keeps (rc-tree-select v5.27.0's useFilterTreeData.ts lines 31 to 45): a node whose text holds the
        // search, with every node below it, and a node with such a node below it; null while the search is empty. It reads every
        // node's children, as Ant's search reads its whole data.
        private Kept? Keep()
        {
            string search = _search.Get();
            if (search.Length == 0)
            {
                return null;
            }

            var kept = new Kept();
            kept.Roots = Filter(roots.Get(), keepAll: false);
            return kept;

            List<T> Filter(IReadOnlyList<T> nodes, bool keepAll)
            {
                var result = new List<T>();
                foreach (T node in nodes)
                {
                    bool match = keepAll || TreeSelectFilter.Matches(textOf(node), search);
                    List<T> below = hasChildren(node) ? Filter(Source(node).Get(), match) : [];
                    if (match || below.Count > 0)
                    {
                        result.Add(node);
                        kept.Children[key(node)] = below;
                        if (below.Count > 0)
                        {
                            _ = kept.Open.Add(key(node));
                        }
                    }
                }

                return result;
            }
        }

        // While the search has text every node it keeps is open; emptying it opens again the nodes that were open before
        // (Issue #1595's decision 10).
        private void FollowSearch(Kept? kept)
        {
            if (kept is not null)
            {
                if (!_searching)
                {
                    _openBefore = _expanded.Peek();
                    _searching = true;
                }

                _expanded.Set(kept.Open);
            }
            else if (_searching)
            {
                _searching = false;
                _expanded.Set(_openBefore);
            }
        }

        // The nodes a search keeps, the children it keeps of each, and the nodes it opens.
        private sealed class Kept
        {
            public List<T> Roots { get; set; } = [];

            public Dictionary<TKey, List<T>> Children { get; } = [];

            public HashSet<TKey> Open { get; } = [];
        }
    }
}
