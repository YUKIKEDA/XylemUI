using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The cascader (design §13.1, "選ぶ組の残り", "多段の Select（Cascader）").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a cascader, Ant Design's <c>Cascader</c> (design §13.1, "選ぶ組の残り", "多段の Select（Cascader）"): a box that takes the
    /// focus and shows the texts of the value's path, joined by <see cref="CascaderOptions{T}.Separator"/>, and opens a column view
    /// (<see cref="ColumnView{T, TKey}"/>) of the nodes. Enter, Space, F4, Alt+Down, and the arrows open it on the value's path, and
    /// Alt+Up and F4 close it again; in the open view the keys are the view's, and moving in a column shows the node's children
    /// after it, without choosing it. A click or Enter on a node with no children chooses its path, closes the view, and gives the
    /// focus back to the box; with <see cref="CascaderOptions{T}.ChooseAnyLevel"/>, a click on a node with children chooses its path
    /// and keeps the view open on its children, and Enter on it chooses its path and closes the view. Esc and a
    /// press outside close it with the value kept. With <see cref="CascaderOptions{T}.OpenOnHover"/>, the pointer over a node opens
    /// its children's column. A value whose keys no path has shows an empty box, and the signal is not written. The search field,
    /// when the options ask for one, shows in place of the columns, while it has text, the paths a node of which holds it, ignoring
    /// case, each in one row of the texts joined: those that end at a node with no children, and with
    /// <see cref="CascaderOptions{T}.ChooseAnyLevel"/> every path. Assistive technology reads a combo box, whose list is a tree, and
    /// the text that no path matches as it appears. The cascader has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key; the keys of a node's children differ.</typeparam>
    /// <param name="roots">The nodes of the first column, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the cascader calls it once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read.</param>
    /// <param name="path">The keys of the path chosen, from a root down, written both ways; the cascader writes a new list.</param>
    /// <param name="textOf">The text of an item, which the box shows, the search finds, and typing finds.</param>
    /// <param name="row">Makes the look of a row of the open columns, as <see cref="ColumnView{T, TKey}"/>'s.</param>
    /// <param name="options">Which nodes can be chosen, how the next column opens, the separator, the search, and the list's look; the
    /// defaults when <see langword="null"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Cascader<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> path,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        CascaderOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(textOf);
        ArgumentNullException.ThrowIfNull(row);
        RequireScope(nameof(Cascader));
        return new CascaderState<T, TKey>(roots, key, children, hasChildren, path, textOf, row, options ?? new CascaderOptions<T>()).Build();
    }

    // One cascader: its box, the popup of its columns, the path the columns show, and the search's results.
    private sealed class CascaderState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> value,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        CascaderOptions<T> settings
    )
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly Signal<string> _search = Signal.Create(string.Empty);

        // The path the open columns show, which moving in them writes; the value changes only when a path is chosen.
        private readonly Signal<IReadOnlyList<TKey>> _shown = Signal.Create<IReadOnlyList<TKey>>(Array.Empty<TKey>());

        // The children's lists of the nodes read, by the keys of the path to the node: a key is unique only among its siblings.
        private readonly Dictionary<CascaderPath<TKey>, IReadOnlySignal<IReadOnlyList<T>>> _source = [];
        private UiTree _tree = null!;
        private NodeHandle _box;
        private PopupBlock _block = null!;
        private NodeHandle _list;

        // The columns' node, whose height the search's results take, as Ant Design's results are one column of the columns' height.
        private NodeHandle _columns;

        // The locale provided where the cascader is made, whose language its columns measure their texts in.
        private IReadOnlySignal<Locale>? _locale;

        public Element Build()
        {
            Element box = Box(Elements.Text(BoxText));
            _ = Localization.Locale.TryUseInside(out _locale);
            if (settings.Dress is { } dress)
            {
                // The path's text takes the width the trailing part leaves, as a select's value does.
                Element content = Row(box.FlexGrow(1).MinWidth(0)).FlexGrow(1).MinWidth(0);
                box = settings.Trailing is { } trailing ? Row(content, trailing()) : Row(content);
                dress(box, content, default, _open);
            }

            _tree = box.Tree!;
            _box = box.Node;
            _block = PopupBlock.Create(_tree, _box, _open, List, new PopupOptions { Placement = settings.Placement, ConsumeOutsidePress = true }, _ =>
                _tree.WindowOfPart(_box).Focus.FocusFirstIn(_list)
            );
            _tree.SetPartAccessibility(_box, Roles.ComboBox);
            FieldContext.AttachPart(box);
            return box.Focusable().PartKeyContext(PrimitiveKeyBindings.SelectContext).OnClick(Toggle).OnActionsOf<SelectAction>(BoxAction);
        }

        // The texts of the value's path, joined; nothing for a value whose keys no path has.
        private string BoxText()
        {
            IReadOnlyList<TKey> keys = value.Get();
            if (keys.Count == 0)
            {
                return string.Empty;
            }

            var texts = new string[keys.Count];
            IReadOnlyList<T> items = roots.Get();
            for (int depth = 0; depth < keys.Count; depth++)
            {
                int at = IndexOf(items, keys[depth]);
                if (at < 0)
                {
                    return string.Empty;
                }

                T item = items[at];
                texts[depth] = textOf(item);
                if (depth + 1 < keys.Count)
                {
                    if (!hasChildren(item))
                    {
                        return string.Empty;
                    }

                    items = Source(keys, depth + 1, item).Get();
                }
            }

            return string.Join(settings.Separator, texts);
        }

        // The open list: the search field, when there is one, above the columns, or above the results while it has text.
        private Element List()
        {
            Element content;
            if (settings.Search)
            {
                Computed<bool> searching = Computed.Create(() => _search.Get().Length > 0);
                content = Column(settings.SearchField?.Invoke(_search) ?? SearchField(_search), Show(searching, Results, Columns));
            }
            else
            {
                content = Columns();
            }

            // The list is at least as wide as the box, as a select's (TreeSelect).
            _ = content.MinWidth(_tree.Nodes.GetRef(_box).Layout.Rect.Width);
            _list = content.Node;
            return settings.Panel?.Invoke(content) ?? content;
        }

        private Element Columns()
        {
            Element view = ColumnView(
                roots,
                key,
                children,
                hasChildren,
                _shown,
                textOf,
                Look,
                new ColumnViewOptions<T>
                {
                    IsEnabled = settings.IsEnabled,
                    OnInvoke = Invoked,
                    ChildrenAt = (depth, item) => Source(_shown.Peek(), depth + 1, item),
                    ScrollBars = settings.ScrollBars,
                    DressColumn = settings.DressColumn,
                    FitWidth = settings.FitColumns is { } fit ? (box, items) => FitWidth(fit, box, items) : null,
                }
            );
            settings.DressColumns?.Invoke(view);
            _columns = view.Node;
            return view;
        }

        // A column's width from its texts: the widest with what a row adds, between the least and the most (UiTree.WidestText: all
        // the texts of a short column, the widest the estimate finds of a long one). The measuring stops at the first text that
        // reaches the most, and keeps nothing for an item; it runs again for the locale's new language.
        private float FitWidth(CascaderColumnFit fit, NodeHandle box, IReadOnlyList<T> items)
        {
            TextLanguage language = _locale is { } locale ? TextLanguage.FromTag(locale.Get().ToLanguageTag()) : TextLanguage.FromTag("und");
            float around = fit.Around();
            float room = fit.Most - around;
            float widest = _tree.WidestText(box, (items, textOf), items.Count, static (list, i) => list.textOf(list.items[i]), language, room);
            return Math.Clamp(widest + around, fit.Least, fit.Most);
        }

        // A row of the columns: the app's look, which a click chooses and, with the option, the pointer opens.
        private Element Look(TreeRowLook<T> look)
        {
            Element element = row(look);
            int depth = look.Level - 1;
            IReadOnlySignal<T> item = look.Item;
            _ = element.OnClick(() => Clicked(depth, Untracked(item)));
            if (settings.OpenOnHover)
            {
                _ = element.On(PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => Hovered(depth, Untracked(item)));
            }

            return element;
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
                Open();
            }
        }

        // The list opens on the value's path, with the search empty.
        private void Open()
        {
            _shown.Set(value.Peek());
            _search.Set(string.Empty);
            _open.Set(true);
        }

        // The closed box's keys open the list (APG's combobox pattern, "Combobox Keyboard Interaction", Down Arrow and Alt + Down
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
                Open();
            }
            else
            {
                e.Propagate();
            }
        }

        private bool Enabled(T item) => settings.IsEnabled?.Invoke(item) ?? true;

        // A click on a node: a node with no children is chosen; one with children opens its column, which the view does as it selects
        // the row, and with the option is chosen too (MiddleClicked).
        private void Clicked(int depth, T item)
        {
            if (!Enabled(item))
            {
                return;
            }

            TKey[] chosen = PathTo(depth, key(item));
            if (!hasChildren(item))
            {
                Choose(chosen);
            }
            else if (settings.ChooseAnyLevel)
            {
                MiddleClicked(chosen);
            }
        }

        // A click on a node with children when any level can be chosen: the value is its path, and the list stays open on its
        // children's column (Issue #1595's decision 15).
        private void MiddleClicked(TKey[] chosen)
        {
            if (!SamePath(value.Peek(), chosen))
            {
                value.Set(chosen);
            }
        }

        // Enter on a row, once the shown path ends at its node: a node with no children is chosen, and with the option any node.
        private void Invoked(int depth)
        {
            IReadOnlyList<TKey> shown = _shown.Peek();
            if (NodeAt(shown, depth) is (true, T item) && Enabled(item) && (settings.ChooseAnyLevel || !hasChildren(item)))
            {
                Choose(Prefix(shown, depth + 1));
            }
        }

        // The pointer over a node shows the path to it, which opens its children's column (Ant Design's expandTrigger of hover).
        private void Hovered(int depth, T item)
        {
            TKey[] to = PathTo(depth, key(item));
            if (Enabled(item) && !SamePath(_shown.Peek(), to))
            {
                _shown.Set(to);
            }
        }

        // The list closes and gives the focus back to the box, and then the value changes.
        private void Choose(IReadOnlyList<TKey> chosen)
        {
            _block.Dismiss();
            if (!SamePath(value.Peek(), chosen))
            {
                value.Set(chosen);
            }
        }

        // The shown path's keys before a depth, then a key.
        private TKey[] PathTo(int depth, TKey k)
        {
            IReadOnlyList<TKey> shown = _shown.Peek();
            var to = new TKey[depth + 1];
            for (int i = 0; i < depth && i < shown.Count; i++)
            {
                to[i] = shown[i];
            }

            to[depth] = k;
            return to;
        }

        // The node at a depth of a path, read from the roots down.
        private (bool Found, T Item) NodeAt(IReadOnlyList<TKey> keys, int depth)
        {
            IReadOnlyList<T> items = Untracked(roots);
            for (int i = 0; i <= depth && i < keys.Count; i++)
            {
                int at = IndexOf(items, keys[i]);
                if (at < 0)
                {
                    return (false, default!);
                }

                if (i == depth)
                {
                    return (true, items[at]);
                }

                if (!hasChildren(items[at]))
                {
                    return (false, default!);
                }

                items = Untracked(Source(keys, i + 1, items[at]));
            }

            return (false, default!);
        }

        // A node's children, read once for the node of a path, from the path's first keys; the columns, the box, and the search
        // share them.
        private IReadOnlySignal<IReadOnlyList<T>> Source(IReadOnlyList<TKey> keys, int count, T item)
        {
            var at = new CascaderPath<TKey>(Prefix(keys, count));
            if (!_source.TryGetValue(at, out IReadOnlySignal<IReadOnlyList<T>>? list))
            {
                list = children(item);
                _source.Add(at, list);
            }

            return list;
        }

        // The results of the search: the paths a node of which holds it, in the tree's order (rc-cascader v3.34.0's
        // useSearchOptions.ts lines 26 to 86); every node's children are read, as Ant's search reads its whole data.
        private Element Results()
        {
            Computed<IReadOnlyList<CascaderResult<T, TKey>>> results = Computed.Create<IReadOnlyList<CascaderResult<T, TKey>>>(FindResults);
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            Computed<bool> none = Computed.Create(() => results.Get().Count == 0);

            // A list that makes only the rows in view has no height of its own: it takes the height the columns had, and with none
            // laid out, the 200 of a select's list (SelectOptions.MaxDropDownHeight).
            float height = _tree.Nodes.IsAlive(_columns) ? _tree.Nodes.GetRef(_columns).Layout.Rect.Height : 0;
            height = height > 0 ? height : 200;

            // In a column of its own: the block of the search's Show keeps the node it was given, which this Show replaces. The focus
            // stays in the search field, so the text is read as it appears (Issue #1742).
            return Column(
                Show(
                    none,
                    () =>
                    {
                        Element text = LiveText.Polite(() => strings.Get().CascaderNotFoundLabel);
                        return settings.NotFound?.Invoke(text) ?? text;
                    },
                    () =>
                        ListBox(
                                results,
                                static r => r.Key,
                                new SelectionModel<CascaderPath<TKey>>(SelectionMode.None),
                                ResultLook,
                                new ListBoxOptions<CascaderResult<T, TKey>, CascaderPath<TKey>>
                                {
                                    IsEnabled = static r => r.IsEnabled,
                                    TextOf = static r => r.Text,
                                    OnInvoke = k => Choose(k.Keys),
                                    ScrollBars = settings.ScrollBars,
                                }
                            )
                            .Height(height)
                )
            );
        }

        private List<CascaderResult<T, TKey>> FindResults()
        {
            string search = _search.Get();
            var found = new List<CascaderResult<T, TKey>>();
            var items = new List<T>();
            var keys = new List<TKey>();
            Walk(roots.Get(), matched: false, enabled: true);
            return found;

            void Walk(IReadOnlyList<T> nodes, bool matched, bool enabled)
            {
                foreach (T node in nodes)
                {
                    items.Add(node);
                    keys.Add(key(node));
                    bool match = matched || textOf(node).Contains(search, StringComparison.OrdinalIgnoreCase);
                    bool can = enabled && Enabled(node);
                    bool has = hasChildren(node);
                    if (match && (!has || settings.ChooseAnyLevel))
                    {
                        T[] path = [.. items];
                        var texts = new string[path.Length];
                        for (int i = 0; i < path.Length; i++)
                        {
                            texts[i] = textOf(path[i]);
                        }

                        string text = string.Join(settings.Separator, texts);
                        found.Add(new CascaderResult<T, TKey>(new CascaderPath<TKey>([.. keys]), path, text, can));
                    }

                    if (has)
                    {
                        Walk(Source(keys, keys.Count, node).Get(), match, can);
                    }

                    items.RemoveAt(items.Count - 1);
                    keys.RemoveAt(keys.Count - 1);
                }
            }
        }

        // A result's look: the app's, or its text alone (Issue #1595's decision 15).
        private Element ResultLook(ListRowLook<CascaderResult<T, TKey>> look)
        {
            CascaderResult<T, TKey> result = Untracked(look.Item);
            if (settings.ResultRow is { } make)
            {
                Computed<bool> selected = Computed.Create(() => SamePath(value.Get(), look.Item.Get().Key.Keys));
                return make(new CascaderResultLook<T>(result.Path, result.Text, selected, result.IsEnabled));
            }

            return Box(Elements.Text(() => look.Item.Get().Text));
        }

        private int IndexOf(IReadOnlyList<T> items, TKey k)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (Keys.Equals(key(items[i]), k))
                {
                    return i;
                }
            }

            return -1;
        }

        private static TKey[] Prefix(IReadOnlyList<TKey> keys, int count)
        {
            var prefix = new TKey[Math.Min(count, keys.Count)];
            for (int i = 0; i < prefix.Length; i++)
            {
                prefix[i] = keys[i];
            }

            return prefix;
        }

        // Reads a signal without making the running computation depend on it.
        private static TValue Untracked<TValue>(IReadOnlySignal<TValue> signal)
        {
            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                return signal.Get();
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        private static bool SamePath(IReadOnlyList<TKey> a, IReadOnlyList<TKey> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }

            for (int i = 0; i < a.Count; i++)
            {
                if (!Keys.Equals(a[i], b[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    // A result of a cascader's search: its path's keys and nodes, their texts joined, and whether it can be chosen.
    private sealed class CascaderResult<T, TKey>(CascaderPath<TKey> key, T[] path, string text, bool isEnabled)
        where TKey : notnull
    {
        public CascaderPath<TKey> Key { get; } = key;

        public T[] Path { get; } = path;

        public string Text { get; } = text;

        public bool IsEnabled { get; } = isEnabled;
    }

    // The keys of a path, equal to another path of the same keys: a result's key in the list of results.
    private readonly struct CascaderPath<TKey>(TKey[] keys) : IEquatable<CascaderPath<TKey>>
        where TKey : notnull
    {
        public TKey[] Keys { get; } = keys;

        public bool Equals(CascaderPath<TKey> other)
        {
            if (Keys.Length != other.Keys.Length)
            {
                return false;
            }

            for (int i = 0; i < Keys.Length; i++)
            {
                if (!EqualityComparer<TKey>.Default.Equals(Keys[i], other.Keys[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public override bool Equals(object? obj) => obj is CascaderPath<TKey> other && Equals(other);

        public override int GetHashCode()
        {
            var hash = default(HashCode);
            foreach (TKey k in Keys)
            {
                hash.Add(k);
            }

            return hash.ToHashCode();
        }
    }
}
