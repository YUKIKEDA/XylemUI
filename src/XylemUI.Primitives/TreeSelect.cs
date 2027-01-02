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
    /// the signal is not written; to find the value's node, the box reads the children of every node. The tree opens with the focus on
    /// the value's row, its ancestors opened. With <see cref="TreeSelectOptions{T, TKey}.Search"/>, the text of the search is typed
    /// in the box, which holds the focus while the tree is open: the arrows move the tree's active row, the left and the right ones
    /// close and open its node, and Enter chooses it. The search keeps the nodes whose text holds it, ignoring case, with their
    /// ancestors and descendants, and opens them all while it has text; emptying it opens the nodes that were open before, and closing
    /// the tree empties it. Assistive technology reads a combo box that opens a tree, and the text that no node matches as it appears.
    /// The tree select has no look of its own.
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
    /// node is the value's, or, while the box takes the search, whether the row is the active one.</param>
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
    /// order, in a row, up to <see cref="TreeSelectOptions{T, TKey}.MaxTags"/>, and then the count of the rest. The checks link over
    /// the whole tree, the nodes a search hides included. The box takes the search after the tags unless the options say otherwise.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the select calls it once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read.</param>
    /// <param name="checkedKeys">The keys of the checked nodes, written both ways.</param>
    /// <param name="textOf">The text of an item, which the search finds and typing finds.</param>
    /// <param name="row">Makes the look of a row of the open tree; while the box takes the search, its
    /// <see cref="TreeRowLook{T}.IsSelected"/> is whether the row is the active one.</param>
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

        // The rows made, by key, and the active row and its key, while the box takes the search.
        private readonly Dictionary<TKey, Element> _rows = [];
        private readonly Signal<Element> _active = Signal.Create(default(Element));
        private readonly Signal<(bool Has, TKey Key)> _activeKey = Signal.Create((false, default(TKey)!));
        private Computed<Kept?> _kept = null!;
        private Computed<Dictionary<TKey, CheckState>> _checks = null!;
        private IReadOnlySet<TKey> _openBefore = new HashSet<TKey>();
        private bool _searching;
        private UiTree _tree = null!;
        private NodeHandle _box;
        private PopupBlock _block = null!;
        private NodeHandle _list;
        private NodeHandle _field;
        private Func<string> _chosenText = null!;
        private KeyContext? _plain;
        private KeyContext? _flagged;
        private TreeState<T, TKey>? _state;

        // The key chosen, for a select of one; the keys checked and the look of a tag, for one of many.
        public Signal<TKey>? Value { get; init; }

        public Signal<IReadOnlySet<TKey>>? Checked { get; init; }

        public Func<T, Element>? Tag { get; init; }

        private bool Many => Checked is not null;

        private bool Searches => settings.Search ?? Many;

        public Element Build()
        {
            _kept = Computed.Create(Keep);
            if (Many)
            {
                _checks = Computed.Create(WholeChecks);
            }

            Computed<IReadOnlyList<T>> shownRoots = Computed.Create(() => _kept.Get() is { } kept ? kept.Roots : roots.Get());
            _ = Effect.Create(() => FollowSearch(_kept.Get()));
            Element box = Many ? ManyBox() : OneBox();
            if (settings.Dress is { } dress)
            {
                // What the box shows takes the width the trailing part leaves, as in the select's box.
                Element content = Row(box.FlexGrow(1).MinWidth(0)).FlexGrow(1).MinWidth(0);
                box = settings.Trailing is { } trailing ? Row(content, trailing()) : Row(content);
                dress(box, content, default, _open);
            }

            _tree = box.Tree!;
            _box = box.Node;
            _block = PopupBlock.Create(
                _tree,
                Searches ? _field : _box,
                _open,
                () => List(shownRoots),
                new PopupOptions
                {
                    // A box that takes the search keeps the focus in its field, as the candidate list's field does, and the tree opens
                    // under the whole box, which only an attached popup's target gives.
                    ShowMode = Searches ? PopupShowMode.Attached : PopupShowMode.Standard,
                    Placement = settings.Placement,
                    ConsumeOutsidePress = true,
                    PlacementTarget = Searches ? _box : default,
                },
                Opened
            );
            _block.Closed = Closed;
            if (!Searches)
            {
                _tree.SetPartAccessibility(_box, Roles.ComboBox with { Popup = SemanticsPopup.Tree });
                GiveChosen(_box);
                return box.Focusable().PartKeyContext(PrimitiveKeyBindings.SelectContext).OnClick(Toggle).OnActionsOf<SelectAction>(BoxAction);
            }

            // A box that takes the search is a combo box the user types in (design §13.1, "文字の入力の組", "候補の一覧を付けた欄の役"):
            // the field holds the focus and the tree's active row, and the field's name and placeholder stay its own.
            // The app holds the box: its Focus() gives the field the focus (design §7.1, "`Element.Focus()` と `IsFocused()`").
            _tree.SetFocusTarget(_box, _field);
            AccessibilityInfo own = _tree.PartAccessibilityOf(_field) ?? Roles.Edit;
            _tree.SetPartAccessibility(
                _field,
                own with
                {
                    Role = SemanticsRole.ComboBox,
                    PartStates = own.PartStates | AccessibilityStates.Editable,
                    Popup = SemanticsPopup.Tree,
                }
            );
            GiveChosen(_field);
            _plain = _tree.Nodes.GetRef(_field).Input?.PartKeyContext;
            _flagged = _plain?.WithName(PrimitiveKeyBindings.TreeSelectOpenContext);
            _ = new Element(_tree, _field)
                .OnActionsOf<ListAction>(FieldListAction)
                .OnActionsOf<TreeAction>(FieldTreeAction)
                .OnActionsOf<SelectAction>(BoxAction)
                .OnAction<CandidatesActions.Close>(CloseAction)
                .ActiveDescendant(_active);
            return box.OnClick(PressBox);
        }

        // Gives assistive technology the text of what is chosen, whatever the app draws for it (design §4.4.1, "The value of a select",
        // Issue #1660): the box's name or value, or, in a box that takes the search, more of the field's name.
        private void GiveChosen(NodeHandle node)
        {
            Computed<string> text = Computed.Create(_chosenText);
            _ = Effect.Create(() =>
            {
                string chosen = text.Get();
                _tree.SetPartAccessibility(node, (_tree.PartAccessibilityOf(node) ?? Roles.ComboBox) with { Chosen = chosen });
            });
        }

        // The box of a select of one: what shows the value's node, or nothing, and the field of the search when there is one. The value
        // does not show while the search has text (rc-select v14.16.8's SingleSelector.tsx lines 61 and 119).
        private Element OneBox()
        {
            Computed<IReadOnlyList<T>> chosen = Computed.Create<IReadOnlyList<T>>(() => Find(Value!.Get()) is (true, T item) ? [item] : []);
            _chosenText = () => chosen.Get() is [T item] ? textOf(item) : string.Empty;
            Func<T, Element>? label = settings.Label;
            Func<Element> shown = label is null ? () => Elements.Text(_chosenText) : () => Row().For(chosen, key, item => label(item.Get()));
            if (!Searches)
            {
                return Row(shown());
            }

            Computed<bool> idle = Computed.Create(() => _search.Get().Length == 0);
            return Row(Show(idle, shown), SearchBox());
        }

        // The box of a select of many: the tags of the checked nodes shown in a row, the count of the rest past the most tags, and the
        // field of the search when there is one (rc-select's Overflow: the items, the rest, and then the input).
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
            Computed<int> more = Computed.Create(() => tags.Get().Count is int shown ? _tags.Count - shown : 0);
            string MoreText() => more.Get() is int count and > 0 ? strings.Get().TreeSelectMoreTagsLabel(count) : string.Empty;
            _chosenText = () => string.Join(' ', tags.Get().Select(textOf).Append(MoreText()).Where(static text => text.Length > 0));
            Func<Element> text = () => Elements.Text(MoreText);
            Element rest = settings.Rest is { } look ? Show(Computed.Create(() => more.Get() > 0), () => look(text())) : text();
            Element chips = Row().For(tags, key, item => Chip(item.Get()));
            Element all = Searches ? Row(chips, rest, SearchBox()) : Row(chips, rest);
            settings.ChipsDress?.Invoke(all);
            settings.ChipsDress?.Invoke(chips);
            return all;
        }

        // A tag: the app's look, in the theme's chip with a button that unchecks the node when it can be chosen (rc-select v14.16.8's
        // MultipleSelector.tsx lines 115 to 123 and 156: a disabled option's tag is not closable). The button takes no focus, and a
        // press on it neither moves the focus nor opens the tree; the keys uncheck a node in the open tree.
        private Element Chip(T item)
        {
            Element look = Tag!(item);
            if (settings.Chip is not { } chip)
            {
                return look;
            }

            Element remove = default;
            if (Enabled(item))
            {
                TKey k = key(item);
                remove = Box(settings.RemoveContent?.Invoke() ?? Elements.Text("✕"))
                    .KeepsFocusOnPress()
                    .On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
                    {
                        e.StopPropagation();
                        Uncheck(k);
                    });
            }

            return chip(item, look, remove);
        }

        // Unchecks a checked node over the whole tree, as a toggle of its row does.
        private void Uncheck(TKey k)
        {
            bool on = false;
            Untracked(() => on = _checks.Get().TryGetValue(k, out CheckState now) && now == CheckState.Checked);
            if (on)
            {
                ToggleCheck(k);
            }
        }

        // The field of the search, which fills the rest of the box; a user's edit opens the tree.
        private Element SearchBox()
        {
            Element field = TextField(
                _search,
                new TextFieldOptions
                {
                    KeyContext = PrimitiveKeyBindings.TreeSelectSearchContext,
                    UserEdited = SearchEdited,
                    FieldMade = made => _field = made.Node,
                }
            );

            // A form field around the select names and describes the field, which holds the focus, not the box. A theme's framed field
            // passes itself.
            if (FieldContext.Current.Use() is { CanAttach: true } wrapping)
            {
                wrapping.Attach(field);
            }

            return field.FlexGrow(1);
        }

        // The open list: the tree, at least as wide as the box, and the text of no result while a search keeps nothing.
        private Element List(IReadOnlySignal<IReadOnlyList<T>> shownRoots)
        {
            _rows.Clear();
            var state = new TreeState<T, TKey>(
                shownRoots,
                key,
                ShownChildren,
                ShownHasChildren,
                _expanded,
                new SelectionModel<TKey>(SelectionMode.None),
                textOf,
                Look,
                new TreeOptions<T, TKey>
                {
                    Checked = Checked,
                    LinkChecks = false,
                    CheckOf = Many ? k => _checks.Get().TryGetValue(k, out CheckState s) ? s : CheckState.Unchecked : null,
                    ToggleCheck = Many ? ToggleCheck : null,
                    IsEnabled = settings.IsEnabled,
                    OnInvoke = Many ? null : Choose,
                    InvokeToggles = Many,
                    KeysOutside = Searches,
                    StopChanged = Searches ? ActiveMoved : null,
                    ScrollBars = settings.ScrollBars,
                }
            );
            _state = state;
            Element tree = state.BuildTree();
            _list = tree.Node;
            float width = _tree.Nodes.GetRef(_box).Layout.Rect.Width;
            _tree.SetStyle(
                tree.Node,
                _tree.WrittenStyleOf(tree.Node) with
                {
                    MinWidth = Length.Px(width),
                    MaxHeight = Length.Px(settings.MaxDropDownHeight),
                }
            );
            settings.TreeDress?.Invoke(tree);
            Element content = tree;
            if (Searches)
            {
                // A press in the open list leaves the focus in the field. The search's first match is the active row, else the value's
                // or the first row, at the start and at each change of the search (rc-tree-select v5.27.0's OptionList.tsx lines 247
                // to 266); the tree has taken the nodes the search keeps before this effect runs.
                _ = tree.KeepsFocusOnPress();
                _ = Effect.Create(() =>
                {
                    _ = _kept.Get();
                    Untracked(MoveToStart);
                });
                IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
                Computed<bool> none = Computed.Create(() => _kept.Get() is { Roots.Count: 0 });

                // The focus stays in the field, so the text is read as it appears (Issue #1742).
                content = Column(tree, Show(none, () =>
                    {
                        Element empty = LiveText.Polite(() => strings.Get().NoResultsFound);
                        settings.EmptyDress?.Invoke(empty);
                        return empty;
                    }));
            }
            else
            {
                // Tab and Shift+Tab close the tree and move on from the box, as the select's list does (Avalonia's ComboBox.cs
                // lines 277 to 280); the popup's focus scope would keep them inside it.
                content = Column(content).PartKeyContext(PrimitiveKeyBindings.TreeSelectListContext).OnActionsOf<SelectAction>(BoxAction);
            }

            return settings.Panel?.Invoke(content) ?? content;
        }

        // A row's look: in a box that takes the search, the active row is the one shown selected, as APG's tree popup selects the row
        // it moves to (combobox-pattern.html, "Tree Popup Keyboard Interaction"); else, in a select of one, the value's row.
        private Element Look(TreeRowLook<T> look)
        {
            TKey k = default!;
            Untracked(() => k = key(look.Item.Get()));
            IReadOnlySignal<bool> selected =
                Searches ? Computed.Create(() => _activeKey.Get() is (true, TKey at) && Keys.Equals(at, k))
                : Many ? look.IsSelected
                : Computed.Create(() => Keys.Equals(k, Value!.Get()));
            Element made = row(look with { IsSelected = selected });
            if (Searches)
            {
                _rows[k] = made;
                if (_activeKey.Peek() is (true, TKey at) && Keys.Equals(at, k))
                {
                    _active.Set(made);
                }

                Scope.OnCleanup(() =>
                {
                    if (_rows.TryGetValue(k, out Element kept) && kept == made)
                    {
                        _ = _rows.Remove(k);
                        if (_active.Peek() == made)
                        {
                            _active.Set(default);
                        }
                    }
                });
            }

            return made;
        }

        // The tree's active row moved: the field's active descendant follows it, while its row is made.
        private void ActiveMoved()
        {
            if (_state is { } state && state.TryStop(out TKey k))
            {
                _activeKey.Set((true, k));
                _active.Set(_rows.TryGetValue(k, out Element made) ? made : default);
            }
            else
            {
                _activeKey.Set((false, default!));
                _active.Set(default);
            }
        }

        // The row the open tree starts at: the search's first match that can be chosen; with no search, the value's node in a select of
        // one; else the first row (rc-tree-select v5.27.0's OptionList.tsx lines 251 to 265).
        private void MoveToStart()
        {
            if (_state is not { } state)
            {
                return;
            }

            string search = _search.Peek();
            if (search.Length > 0)
            {
                if (FirstMatch(roots.Get(), search) is (true, TKey match))
                {
                    _ = state.MoveToKey(match);
                }
            }
            else if (!Many && Find(Value!.Peek()) is (true, T item))
            {
                _ = state.MoveToKey(key(item));
            }
        }

        // The first node, in the tree's order, whose text holds the search and that can be chosen.
        private (bool Found, TKey Key) FirstMatch(IReadOnlyList<T> nodes, string search)
        {
            foreach (T node in nodes)
            {
                if (Enabled(node) && TreeSelectFilter.Matches(textOf(node), search))
                {
                    return (true, key(node));
                }

                if (ReadChildren(node) is { } below && FirstMatch(below, search) is (true, TKey found))
                {
                    return (true, found);
                }
            }

            return (false, default!);
        }

        // The popup opened: with a search, the field controls the tree and sends it the keys; without one, the focus goes to the value's
        // row in a select of one, else to the first row (rc-tree-select's OptionList.tsx lines 99 to 103 scroll to the value's).
        private void Opened(NodeHandle root)
        {
            if (Searches)
            {
                _tree.SetPartKeyContext(_field, _flagged);
                _tree.AddAccessibilityRelation(_field, AccessibilityRelation.Controls, _list);
                return;
            }

            if (Many || Find(Value!.Peek()) is not (true, T item) || !_state!.MoveToKey(key(item)))
            {
                _ = _tree.WindowOfPart(_box).Focus.FocusFirstIn(_list);
            }
        }

        // The popup closed: the field takes its own keys again, and the search empties, of one and of many alike
        // (rc-select keeps the search of many until the select loses the focus).
        private void Closed()
        {
            if (Searches)
            {
                _tree.SetPartKeyContext(_field, _plain);
                _tree.RemoveAccessibilityRelation(_field, AccessibilityRelation.Controls, _list);
                _search.Set(string.Empty);
            }

            _state = null;
            _activeKey.Set((false, default!));
            _active.Set(default);
        }

        private bool IsOpen => _block.Popup is { Closing: false };

        // Opens the tree, with the value's node's ancestors open, so that its row shows.
        private void Open()
        {
            if (!Many && PathOf(Value!.Peek()) is { Count: > 0 } ancestors)
            {
                IReadOnlySet<TKey> open = _expanded.Peek();
                PersistentSet<TKey>.Builder? next = null;
                foreach (TKey k in ancestors)
                {
                    if (!open.Contains(k))
                    {
                        (next ??= PersistentSet<TKey>.Of(open).ToBuilder(remember: true)).Add(k);
                    }
                }

                if (next is not null)
                {
                    _expanded.Set(next.ToSet());
                }
            }

            _open.Set(true);
        }

        // The keys of the ancestors of a key's node; null when no node has the key.
        private HashSet<TKey>? PathOf(TKey k)
        {
            var ancestors = new HashSet<TKey>();
            return PathTo(roots.Get(), k, ancestors, out _) ? ancestors : null;
        }

        private void Toggle()
        {
            if (IsOpen)
            {
                _block.Dismiss();
            }
            else
            {
                Open();
            }
        }

        // A press on a box that takes the search focuses the field and opens the tree; it does not close it (rc-select keeps a
        // searching select open at a press on its box).
        private void PressBox()
        {
            _ = _tree.WindowOfPart(_box).Focus.Focus(_field);
            if (!IsOpen)
            {
                Open();
            }
        }

        // A user's edit of the search opens the tree while the field holds the focus.
        private void SearchEdited()
        {
            if (!IsOpen && _tree.WindowOfPart(_box).Focus.Focused == _field)
            {
                Open();
            }
        }

        // The closed box's keys open the tree (APG's combobox pattern, "Combobox Keyboard Interaction", Down Arrow and Alt + Down
        // Arrow); Alt+Up, Alt+Down, and F4 also close it; Tab and Shift+Tab close the open tree and move the focus on from the box.
        private void BoxAction(in ActionEvent<SelectAction> e)
        {
            SelectStep step = e.Action.Step;
            if (step == SelectStep.Toggle)
            {
                Toggle();
            }
            else if (IsOpen && step is SelectStep.CloseAndFocusNext or SelectStep.CloseAndFocusPrevious)
            {
                _block.Dismiss();
                IAction move = step == SelectStep.CloseAndFocusNext ? new FocusActions.Next() : new FocusActions.Previous();
                _ = _tree.WindowOfPart(_box).Actions.Dispatch(_tree.WindowOfPart(_box).Focus.KeyTarget, move);
            }
            else if (!IsOpen && e.TargetNode == (Searches ? _field : _box) && step is SelectStep.Open or SelectStep.Previous or SelectStep.Next)
            {
                Open();
            }
            else
            {
                e.Propagate();
            }
        }

        // The keys the field sends the open tree.
        private void FieldListAction(in ActionEvent<ListAction> e)
        {
            if (IsOpen && _state is { } state)
            {
                state.ActOutside(e.Action);
            }
            else
            {
                e.Propagate();
            }
        }

        private void FieldTreeAction(in ActionEvent<TreeAction> e)
        {
            if (IsOpen && _state is { } state)
            {
                state.ActOutside(e.Action.Step);
            }
            else
            {
                e.Propagate();
            }
        }

        private void CloseAction(in ActionEvent<CandidatesActions.Close> e)
        {
            if (IsOpen)
            {
                _block.Dismiss();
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

        // The check of every node of the whole tree, for the set checked: a node that can be chosen and has children that can is
        // checked when all of those are, unchecked when none is and none is mixed, and mixed otherwise; a node that cannot be chosen,
        // or whose children all cannot, has its key's check (rc-tree v5.13.1's conductUtil.ts, lines 58 to 89, which rc-tree-select
        // v5.27.0 conducts with: a disabled node, and a node under a disabled parent, leave the parent's check as it is, and a
        // parent counts its enabled children only). The checks link over the whole tree, not over the nodes a search shows (rc-tree-select v5.27.0 conducts its checks over the entities of its whole data: useCheckedKeys.ts lines 23 to 27). It reads
        // every node's children, as the box does, and is worked out again only when the set or a list of children changes.
        private Dictionary<TKey, CheckState> WholeChecks()
        {
            IReadOnlySet<TKey> set = Checked!.Get();
            var states = new Dictionary<TKey, CheckState>();
            foreach (T node in roots.Get())
            {
                _ = StateIn(node, set, states, path: null);
            }

            return states;
        }

        // A node's check, its descendants' first; the check of each node of the path, the ancestors of a node toggled, is written to
        // the builder, so that the ancestor's key is in the set while it is checked.
        private CheckState StateIn(
            T node,
            IReadOnlySet<TKey> set,
            Dictionary<TKey, CheckState> states,
            (HashSet<TKey> Keys, PersistentSet<TKey>.Builder Set)? path
        )
        {
            TKey k = key(node);
            bool any = false;
            bool all = true;
            bool counted = false;
            bool enabled = Enabled(node);
            if (ReadChildren(node) is { Count: > 0 } below)
            {
                foreach (T child in below)
                {
                    CheckState s = StateIn(child, set, states, path);
                    if (enabled && Enabled(child))
                    {
                        counted = true;
                        any |= s != CheckState.Unchecked;
                        all &= s == CheckState.Checked;
                    }
                }
            }

            CheckState state;
            if (!counted)
            {
                state = set.Contains(k) ? CheckState.Checked : CheckState.Unchecked;
            }
            else
            {
                state =
                    all ? CheckState.Checked
                    : any ? CheckState.Mixed
                    : CheckState.Unchecked;
                if (path is { } on && on.Keys.Contains(k))
                {
                    _ = state == CheckState.Checked ? on.Set.Add(k) : on.Set.Remove(k);
                }
            }

            states[k] = state;
            return state;
        }

        // Toggles a node's check over the whole tree: the node and every node below it that can be chosen, through nodes that can, and
        // then each ancestor by its children (rc-tree's conductUtil.ts, lines 47 to 53 and 119 to 131: a disabled child keeps its check,
        // and the nodes under it too). A node the search hides is checked with the rest.
        private void ToggleCheck(TKey k)
        {
            var ancestors = new HashSet<TKey>();
            if (!PathTo(roots.Get(), k, ancestors, out T item))
            {
                return;
            }

            PersistentSet<TKey> set = PersistentSet<TKey>.Of(Checked!.Peek());
            bool on = true;
            Untracked(() => on = !(_checks.Get().TryGetValue(k, out CheckState now) && now == CheckState.Checked));
            PersistentSet<TKey>.Builder builder = set.ToBuilder(remember: false);
            Mark(item, builder, on);
            set = builder.ToSet();
            foreach (T node in roots.Get())
            {
                _ = StateIn(node, set, [], (ancestors, builder));
            }

            Checked.Set(builder.ToSet());

            void Mark(T node, PersistentSet<TKey>.Builder into, bool check)
            {
                _ = check ? into.Add(key(node)) : into.Remove(key(node));
                if (ReadChildren(node) is { } below)
                {
                    foreach (T child in below)
                    {
                        if (Enabled(child))
                        {
                            Mark(child, into, check);
                        }
                    }
                }
            }
        }

        // Finds the node of a key, with the keys of its ancestors.
        private bool PathTo(IReadOnlyList<T> nodes, TKey k, HashSet<TKey> ancestors, out T found)
        {
            foreach (T node in nodes)
            {
                TKey at = key(node);
                if (Keys.Equals(at, k))
                {
                    found = node;
                    return true;
                }

                if (ReadChildren(node) is { } below && PathTo(below, k, ancestors, out found))
                {
                    _ = ancestors.Add(at);
                    return true;
                }
            }

            found = default!;
            return false;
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
