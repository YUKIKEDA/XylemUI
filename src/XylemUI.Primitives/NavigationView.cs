using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The navigation view (design §13.1, "The navigation group", "NavigationView").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a navigation view (design §13.1, "The navigation group", "NavigationView"; WinUI's NavigationView) with keys of a value
    /// type: a pane of items at the left, and the content of the selected item. The items come as a tree's do: each item with
    /// children holds them under it, open while its key is in <see cref="NavigationViewOptions{T, TKey}.Expanded"/>; the list at the
    /// pane's foot (<see cref="NavigationViewOptions{T, TKey}.FooterItems"/>) shares the selection. A press of an item, Enter, and
    /// Space select it (<see cref="NavigationViewOptions{T, TKey}.SelectsOnInvoked"/>) and open or close it when it has children;
    /// a closed item over the selected one shows the selection (<see cref="NavigationItemLook{T}.IsChildSelected"/>). The selection
    /// may be <see langword="null"/>, and becomes so when its key leaves the items. Each content is made the first time its item is
    /// selected, and kept, hidden and paused, while another is, as in a <see cref="Stack{T, TKey}"/>.
    /// <para>
    /// The form (<see cref="NavigationViewMode"/>) follows the view's own width under <see cref="NavigationViewMode.Auto"/>. In the
    /// left form the pane pushes the content, and the button at its top closes it to the compact strip; in the compact form the
    /// strip pushes the content and the pane opens over it in a modal <see cref="Drawer"/>; in the minimal form the button lies over
    /// the content, and the pane opens in the drawer. Esc and a press on the drawer's backdrop close it, and so does the press of an
    /// item with no children. While the pane is closed to the strip, the children of an item at the top show in a
    /// <see cref="Flyout"/> beside it, which closes when an item with no children is selected in it.
    /// </para>
    /// <para>
    /// Tab stops once in each list, at the selected item, or at the item that shows the selection, or at the first item. The up and
    /// down arrows move the focus alone among the items shown, Home and End to the ends, and the focus stops at the ends. Assistive
    /// technology reads the pane as navigation named "Navigation menu", the lists as lists, each item as a list item with its level,
    /// place, and count, selected or not, open or closed when it has children, and the current page when it is selected or shows the
    /// selection; a heading as a heading of level 3; and no line. The view has no look: the item's function and the options' looks
    /// make it.
    /// </para>
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the items apart in the whole tree.</typeparam>
    /// <param name="roots">The items of the pane's main list, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ, and an item whose key came before is
    /// left out with the items under it, from the selection's search and from the lists drawn, and each change that gives a key twice
    /// is reported once to <see cref="ErrorReporting"/>.</param>
    /// <param name="children">The function that gives an item's children; the view calls it once for an item.</param>
    /// <param name="hasChildren">Whether an item has children, read when its look is made.</param>
    /// <param name="selected">The key of the selected item, written both ways; <see langword="null"/> selects none.</param>
    /// <param name="item">Makes the look of an item; an item that can be chosen is the node it returns, which the view makes take the
    /// focus.</param>
    /// <param name="content">Makes the content of an item from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The form, the items' kinds and states, the pane's state and sizes, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The view's root, which holds the pane and the content.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element NavigationView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<TKey?> selected,
        Func<NavigationItemLook<T>, Element> item,
        Func<IReadOnlySignal<T>, Element> content,
        NavigationViewOptions<T, TKey>? options = null
    )
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(selected);
        return NavigationView(roots, key, children, hasChildren, new ValueNavigationSelection<TKey>(selected), item, content, options);
    }

    /// <summary>
    /// Makes a navigation view with keys of a reference type, as
    /// <see cref="NavigationView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{T, IReadOnlySignal{IReadOnlyList{T}}}, Func{T, bool}, Signal{TKey?}, Func{NavigationItemLook{T}, Element}, Func{IReadOnlySignal{T}, Element}, NavigationViewOptions{T, TKey}?)"/>
    /// does with keys of a value type.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the items apart in the whole tree.</typeparam>
    /// <param name="roots">The items of the pane's main list, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives an item's children; the view calls it once for an item.</param>
    /// <param name="hasChildren">Whether an item has children, read when its look is made.</param>
    /// <param name="selected">The key of the selected item, written both ways; <see langword="null"/> selects none.</param>
    /// <param name="item">Makes the look of an item.</param>
    /// <param name="content">Makes the content of an item from its item's signal.</param>
    /// <param name="options">The form, the items' kinds and states, the pane's state and sizes, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The view's root, which holds the pane and the content.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element NavigationView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<TKey?> selected,
        Func<NavigationItemLook<T>, Element> item,
        Func<IReadOnlySignal<T>, Element> content,
        NavigationViewOptions<T, TKey>? options = null
    )
        where TKey : class
    {
        ArgumentNullException.ThrowIfNull(selected);
        return NavigationView(roots, key, children, hasChildren, new ReferenceNavigationSelection<TKey>(selected), item, content, options);
    }

    private static Element NavigationView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        NavigationSelection<TKey> selected,
        Func<NavigationItemLook<T>, Element> item,
        Func<IReadOnlySignal<T>, Element> content,
        NavigationViewOptions<T, TKey>? options
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(NavigationView));
        return new NavigationViewState<T, TKey>(roots, key, children, hasChildren, selected, item, content, options ?? new()).Build();
    }

    /// <summary>
    /// A key or none, as the stack of a navigation view and the item that shows its selection take it.
    /// </summary>
    /// <typeparam name="TKey">The type of a key.</typeparam>
    /// <param name="key">The key.</param>
    private readonly struct NavigationKey<TKey>(TKey key) : IEquatable<NavigationKey<TKey>>
        where TKey : notnull
    {
        public TKey Key { get; } = key;

        public bool Has { get; } = true;

        public bool Is(TKey other) => Has && EqualityComparer<TKey>.Default.Equals(Key, other);

        public bool Equals(NavigationKey<TKey> other) => Has == other.Has && (!Has || EqualityComparer<TKey>.Default.Equals(Key, other.Key));

        public override bool Equals(object? obj) => obj is NavigationKey<TKey> other && Equals(other);

        public override int GetHashCode() => Has ? EqualityComparer<TKey>.Default.GetHashCode(Key) : 0;
    }

    /// <summary>
    /// The selection of a navigation view, which reads and writes the app's signal of a nullable key of either kind of type.
    /// </summary>
    /// <typeparam name="TKey">The type of a key.</typeparam>
    private abstract class NavigationSelection<TKey>
        where TKey : notnull
    {
        // Reads the key, tracked; false for none.
        public abstract bool Read(out TKey key);

        // Reads the key, untracked; false for none.
        public abstract bool Peek(out TKey key);

        public abstract void Write(TKey key);

        public abstract void Clear();
    }

    private sealed class ValueNavigationSelection<TKey>(Signal<TKey?> signal) : NavigationSelection<TKey>
        where TKey : struct
    {
        public override bool Read(out TKey key) => Unwrap(signal.Get(), out key);

        public override bool Peek(out TKey key) => Unwrap(signal.Peek(), out key);

        public override void Write(TKey key) => signal.Set(key);

        public override void Clear() => signal.Set(null);

        private static bool Unwrap(TKey? value, out TKey key)
        {
            key = value.GetValueOrDefault();
            return value.HasValue;
        }
    }

    private sealed class ReferenceNavigationSelection<TKey>(Signal<TKey?> signal) : NavigationSelection<TKey>
        where TKey : class
    {
        public override bool Read(out TKey key) => Unwrap(signal.Get(), out key);

        public override bool Peek(out TKey key) => Unwrap(signal.Peek(), out key);

        public override void Write(TKey key) => signal.Set(key);

        public override void Clear() => signal.Set(null);

        private static bool Unwrap(TKey? value, out TKey key)
        {
            key = value!;
            return value is not null;
        }
    }

    /// <summary>
    /// One navigation view: its form and the pane's open state, every item by key, the panes it shows, and the stack of the content.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    private sealed class NavigationViewState<T, TKey>
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        // The keys of the split view of the resizable left form: the pane and the content, or the content alone.
        private static readonly IReadOnlyList<int> PaneAndContent = [0, 1];
        private static readonly IReadOnlyList<int> ContentAlone = [1];

        private static readonly AccessibilityInfo HeaderInfo = new() { Role = SemanticsRole.Heading, Level = 3 };
        private static readonly AccessibilityInfo SeparatorInfo = new() { Excluded = true };

        private readonly IReadOnlySignal<IReadOnlyList<T>> _roots;
        private readonly Func<T, TKey> _key;
        private readonly Func<T, IReadOnlySignal<IReadOnlyList<T>>> _children;
        private readonly Func<T, bool> _hasChildren;
        private readonly NavigationSelection<TKey> _selected;
        private readonly Func<NavigationItemLook<T>, Element> _look;
        private readonly Func<IReadOnlySignal<T>, Element> _content;
        private readonly NavigationViewOptions<T, TKey> _options;
        private readonly Signal<IReadOnlySet<TKey>> _expanded;
        private readonly Signal<bool> _open;
        private readonly Signal<bool> _drawerOpen = Signal.Create(false);
        private readonly LayoutSizeState _size = new();

        // The form the view has taken, written after the pane's open state follows a change of form.
        private readonly Signal<NavigationViewMode> _mode = Signal.Create(NavigationViewMode.LeftCompact);
        private readonly IReadOnlySignal<NavigationViewMode> _band;
        private readonly IReadOnlySignal<bool> _closedCompact;
        private readonly Computed<bool> _leftOpen;
        private readonly Computed<bool> _isMinimal;
        private readonly IReadOnlySignal<bool> _false = Signal.Create(false);

        // Every item read, by key, and the generation of that table, which the items that show the selection read.
        private readonly Dictionary<TKey, Entry> _entries = [];
        private readonly Dictionary<TKey, IReadOnlySignal<IReadOnlyList<T>>> _childLists = [];
        private readonly Signal<int> _generation = Signal.Create(0);
        private readonly Signal<IReadOnlyList<T>> _all = Signal.Create<IReadOnlyList<T>>([]);

        // The accessibility values of the items, by place, level, and state; and of the lists, by role and count.
        private readonly Dictionary<long, AccessibilityInfo> _itemInfos = [];
        private readonly Dictionary<long, AccessibilityInfo> _listInfos = [];
        private readonly Action _applyBand;
        private UiTree _tree = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private PrimitiveStrings? _toggleStrings;
        private AccessibilityInfo? _toggleOpen;
        private AccessibilityInfo? _toggleClosed;

        // The form the open state followed last, and whether the pane was closed by other than a change of form: a close by the
        // user (the button, the drawer's Esc and backdrop, the press of an item in the drawer) or by the app (WinUI's
        // m_wasForceClosed, NavigationView.cpp lines 4882 to 4904).
        private NavigationViewMode _bandApplied;
        private NavigationViewMode _bandNow;
        private bool _hasBand;
        private bool _userClosed;
        private bool _bandClosing;

        public NavigationViewState(
            IReadOnlySignal<IReadOnlyList<T>> roots,
            Func<T, TKey> key,
            Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
            Func<T, bool> hasChildren,
            NavigationSelection<TKey> selected,
            Func<NavigationItemLook<T>, Element> look,
            Func<IReadOnlySignal<T>, Element> content,
            NavigationViewOptions<T, TKey> options
        )
        {
            (_roots, _key, _children, _hasChildren, _selected, _look, _content, _options) = (
                roots,
                key,
                children,
                hasChildren,
                selected,
                look,
                content,
                options
            );
            _expanded = options.Expanded ?? Signal.Create<IReadOnlySet<TKey>>(new HashSet<TKey>());
            _open = options.PaneOpen ?? Signal.Create(true);
            NavigationViewMode fixedMode = options.Mode;
            (double compact, double expanded) = (options.CompactModeThreshold, options.ExpandedModeThreshold);
            _band =
                fixedMode != NavigationViewMode.Auto
                    ? Signal.Create(fixedMode)
                    : Computed.Create(() => BandOf(_size.Size.Get().Width, compact, expanded));
            _closedCompact = Computed.Create(() =>
                _mode.Get() == NavigationViewMode.LeftCompact || (_mode.Get() == NavigationViewMode.Left && !_open.Get())
            );
            _leftOpen = Computed.Create(() => _mode.Get() == NavigationViewMode.Left && _open.Get());
            _isMinimal = Computed.Create(() => _mode.Get() == NavigationViewMode.LeftMinimal);
            _applyBand = ApplyBand;
        }

        private enum PaneKind : byte
        {
            // The pane in the view: the left form's pane, closed to the strip or open, and the compact strip.
            Inline,

            // The pane in the drawer of the compact and the minimal forms.
            Drawer,

            // The children of an item at the top, in a flyout from the strip.
            Flyout,
        }

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();

            // The pane's open state: the closes that are not a change of form's mark the pane as closed by the user (WinUI's
            // OnIsPaneOpenChanged), and an open clears the mark. It runs before the form's effect, so that the app's first false marks it.
            _ = Effect.Create(() =>
            {
                bool open = _open.Get();
                if (open)
                {
                    _userClosed = false;
                }
                else if (!_bandClosing)
                {
                    _userClosed = true;
                }

                _bandClosing = false;
            });
            _ = Effect.Create(Flatten);
            _ = Effect.Create(() =>
            {
                _bandNow = _band.Get();
                ReactiveRuntime.Batch(_applyBand);
            });

            // The drawer opens while the pane is open out of the left form; a close of the drawer (Esc, the backdrop) closes the pane.
            _ = Effect.Create(() => _drawerOpen.Set(_open.Get() && _mode.Get() != NavigationViewMode.Left));
            _ = Effect.Create(() =>
            {
                if (!_drawerOpen.Get() && _open.Peek() && _mode.Peek() != NavigationViewMode.Left)
                {
                    _open.Set(false);
                }
            });

            IReadOnlySignal<NavigationKey<TKey>> shown = Computed.Create(() => _selected.Read(out TKey k) ? new NavigationKey<TKey>(k) : default);
            Element stack = StackState<T, NavigationKey<TKey>>
                .Create(_all, item => new NavigationKey<TKey>(_key(item)), shown, _content, null)
                .Element;
            _tree = stack.Tree!;
            Grow(stack);
            Element main;
            Element strip;
            if (_options.Resizable)
            {
                Signal<double> length = _options.PaneLength ?? Signal.Create(_options.OpenPaneLength);
                var weight = Signal.Create(1d);
                string name = _strings.Get().DrawerLabel;

                // The pane collapses so that its splitter acts on it (SplitPane.Collapsible): its range is the pane's width, Home
                // takes it to the strip's, and Enter, which collapses it, closes the pane to the strip.
                var collapsed = Signal.Create(false);
                _ = Effect.Create(() =>
                {
                    if (collapsed.Get())
                    {
                        collapsed.Set(false);
                        _open.Set(false);
                    }
                });
                main = SplitView(
                    Computed.Create(() => _leftOpen.Get() ? PaneAndContent : ContentAlone),
                    static i => i,
                    i =>
                        i == 0
                            ? new SplitPane(length)
                            {
                                KeepsPixels = true,
                                Minimum = _options.CompactPaneLength,
                                Collapsible = true,
                                IsCollapsed = collapsed,
                                Name = name,
                            }
                            : new SplitPane(weight),
                    item => Untracked(item) == 0 ? Pane(PaneKind.Inline) : stack,
                    new SplitViewOptions { Splitter = _options.Splitter }
                );
                Grow(main);
                strip = Show(Computed.Create(() => !_leftOpen.Get() && !_isMinimal.Get()), () =>
                    Slot(Pane(PaneKind.Inline), _options.CompactPaneLength)
                );
            }
            else
            {
                Element slot = Slot(Pane(PaneKind.Inline), _options.CompactPaneLength);
                NodeHandle node = slot.Node;
                _ = Effect.Create(() =>
                {
                    NavigationViewMode mode = _mode.Get();
                    double width = mode == NavigationViewMode.Left && _open.Get() ? _options.OpenPaneLength : _options.CompactPaneLength;
                    LayoutStyle style = _tree.Nodes.GetRef(node).Layout.Style;
                    LayoutStyle next = style with { Width = Length.Px((float)width), Hidden = mode == NavigationViewMode.LeftMinimal };
                    if (next != style)
                    {
                        _tree.SetStyle(node, next);
                    }
                });
                strip = slot;
                main = stack;
            }

            Element toggle = Show(_isMinimal, () => Toggle().Absolute(0, 0));
            DialogOptions? look = DialogPresenter.Current.Use().Dialog;
            Element drawer = Drawer(
                _drawerOpen,
                () => Slot(Pane(PaneKind.Drawer), _options.OpenPaneLength),
                new DrawerOptions
                {
                    Side = DrawerSide.Start,
                    Backdrop = look?.Backdrop,
                    Motion = look?.Motion,
                    BackdropMotion = look?.BackdropMotion,
                }
            );

            // Only the automatic form reads the view's width; a fixed form writes no size after a layout.
            Element view = Row(strip, main, toggle, drawer);
            return _options.Mode == NavigationViewMode.Auto ? view.LayoutSize(_size) : view;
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

        // The form of a width (WinUI's UpdateAdaptiveLayout, NavigationView.cpp lines 1642 to 1671): 0, before the first layout, is
        // the compact form.
        private static NavigationViewMode BandOf(float width, double compact, double expanded) =>
            width >= expanded ? NavigationViewMode.Left
            : width > 0 && width < compact ? NavigationViewMode.LeftMinimal
            : NavigationViewMode.LeftCompact;

        // A node that takes what is left of the row and may shrink below its content.
        private static void Grow(Element element)
        {
            UiTree tree = element.Tree!;
            LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
            tree.SetStyle(element.Node, style with { FlexGrow = 1, MinWidth = Length.Px(0) });
        }

        // A box of a fixed width that clips the pane in it and does not shrink.
        private static Element Slot(Element pane, double width) =>
            Box(pane).Width((float)width).Overflow(Overflow.Hidden, Overflow.Visible).MinWidth((float)width);

        // The pane's open state follows a change of form (design §13.1, "NavigationView", Q21; WinUI's NavigationView.cpp lines
        // 1679 to 1702): the left form opens it unless it was closed by other than a change of form; the compact form closes it when
        // it comes from the left form or first; the minimal form closes it.
        private void ApplyBand()
        {
            NavigationViewMode band = _bandNow;
            NavigationViewMode before = _bandApplied;
            bool first = !_hasBand;
            (_bandApplied, _hasBand) = (band, true);
            if (band == NavigationViewMode.Left)
            {
                if ((first || before != band) && !_userClosed)
                {
                    _open.Set(true);
                }
            }
            else if (band == NavigationViewMode.LeftMinimal ? first || before != band : first || before == NavigationViewMode.Left)
            {
                CloseForBand();
            }

            _mode.Set(band);
        }

        private void CloseForBand()
        {
            if (_open.Peek())
            {
                _bandClosing = true;
                _open.Set(false);
            }
        }

        // Every item, by key, with its parent: the roots and the foot's items, and under each item with children its children, read
        // at once (the view searches the whole tree for the selection, as WinUI's SearchEntireTreeForIndexPath does). The selected
        // key that no item has any more is cleared (design §13.1, "NavigationView", PR #1262's question 2).
        private void Flatten()
        {
            IReadOnlyList<T> roots = _roots.Get();
            IReadOnlyList<T>? foot = _options.FooterItems?.Get();
            _entries.Clear();
            var all = new List<T>();
            bool repeated = Walk(roots, default!, hasParent: false, all);
            if (foot is not null)
            {
                repeated |= Walk(foot, default!, hasParent: false, all);
            }

            _all.Set(all);
            _generation.Set(_generation.Peek() + 1);
            if (_selected.Peek(out TKey k) && !_entries.ContainsKey(k))
            {
                _selected.Clear();
            }

            // A key given twice leaves the later item out with the items under it, and each change that does reports once, as a
            // tree's repeated key does (design §13.1, "TreeView", row B4's question 42).
            if (repeated)
            {
                ErrorReporting.Report(
                    new InvalidOperationException(
                        "The items of a navigation view have a key each: a key came again, and the later item is left out with the items below it."
                    ),
                    ExceptionSource.Effect
                );
            }
        }

        // Reads a list's items and those under them; whether a key came again.
        private bool Walk(IReadOnlyList<T> items, TKey parent, bool hasParent, List<T> all)
        {
            bool repeated = false;
            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i];
                if (KindOf(item) != NavigationItemKind.Item)
                {
                    continue;
                }

                TKey k = _key(item);
                if (_entries.ContainsKey(k))
                {
                    repeated = true;
                    continue;
                }

                _entries[k] = new Entry(parent, hasParent, items, i);
                all.Add(item);
                if (_hasChildren(item))
                {
                    repeated |= Walk(ChildrenOf(item).Get(), k, hasParent: true, all);
                }
            }

            return repeated;
        }

        // Whether the item at a place of a list is the one its key was read for: false for a later item of a key given twice.
        private bool IsKept(IReadOnlyList<T> list, int index)
        {
            T item = list[index];
            return KindOf(item) != NavigationItemKind.Item
                || (_entries.TryGetValue(_key(item), out Entry? entry) && ReferenceEquals(entry.List, list) && entry.Index == index);
        }

        private NavigationItemKind KindOf(T item) => _options.KindOf?.Invoke(item) ?? NavigationItemKind.Item;

        // The children of an item, from the app's function called once for its key.
        private IReadOnlySignal<IReadOnlyList<T>> ChildrenOf(T item)
        {
            TKey k = _key(item);
            if (!_childLists.TryGetValue(k, out IReadOnlySignal<IReadOnlyList<T>>? list))
            {
                list = _children(item);
                _childLists[k] = list;
            }

            return list;
        }

        // The button that opens and closes the pane: a button named "Navigation menu", open or closed (design §13.1, Q11 and Q23).
        private Element Toggle()
        {
            Element button = Button(_options.PaneToggleIcon?.Invoke() ?? Box(), () => _open.Set(!_open.Peek()))
                .OnExpand(() => _open.Set(true))
                .OnCollapse(() => _open.Set(false));
            NodeHandle node = button.Node;
            _ = Effect.Create(() => _tree.SetPartAccessibility(node, ToggleInfo(_strings.Get(), _open.Get())));
            return button;
        }

        private AccessibilityInfo ToggleInfo(PrimitiveStrings strings, bool open)
        {
            if (!ReferenceEquals(strings, _toggleStrings))
            {
                (_toggleStrings, _toggleOpen, _toggleClosed) = (strings, null, null);
            }

            return open
                ? _toggleOpen ??= new AccessibilityInfo
                {
                    Role = SemanticsRole.Button,
                    Name = strings.DrawerLabel,
                    States = SemanticsStates.Expandable | SemanticsStates.Expanded,
                }
                : _toggleClosed ??= new AccessibilityInfo
                {
                    Role = SemanticsRole.Button,
                    Name = strings.DrawerLabel,
                    States = SemanticsStates.Expandable,
                };
        }

        // A pane: the button, the header, the search field, the main list, the footer, and the list at the foot, in a column that
        // assistive technology reads as navigation, wrapped in the app's look (WinUI's NavigationView.xaml lines 291 to 390).
        private Element Pane(PaneKind kind)
        {
            var view = new PaneView(this, kind, null);
            var parts = new List<Element>(6) { Toggle() };
            if (_options.PaneHeader is { } header)
            {
                parts.Add(header());
            }

            if (_options.PaneSearch is { } search)
            {
                parts.Add(search());
            }

            Element scroller = Column(new ItemList(view, _roots, 1, top: true).Build()).Overflow(Overflow.Visible, Overflow.Hidden);
            _tree.SetStyle(scroller.Node, _tree.Nodes.GetRef(scroller.Node).Layout.Style with { FlexGrow = 1, MinHeight = Length.Px(0) });
            parts.Add(scroller);
            if (_options.PaneFooter is { } footer)
            {
                parts.Add(footer());
            }

            if (_options.FooterItems is { } foot)
            {
                parts.Add(new ItemList(view, foot, 1, top: true).Build());
            }

            Element column = Column([.. parts]);
            NodeHandle node = column.Node;
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(node, new AccessibilityInfo { Role = SemanticsRole.Navigation, Name = _strings.Get().DrawerLabel })
            );
            return _options.Pane?.Invoke(_mode, column) ?? column;
        }

        // Opens or closes an item with children, or flips it when open is null: in its flyout while its pane is closed to the strip,
        // else in the expanded set, written as a new set with the comparer of the set it copies.
        private void Expand(ItemView view, bool? open)
        {
            if (view.FlyoutOpen is { } flyout && Untracked(view.Pane.ClosedCompact))
            {
                flyout.Set(open ?? !flyout.Peek());
                return;
            }

            IReadOnlySet<TKey> now = _expanded.Peek();
            bool was = now.Contains(view.Key);
            if (open == was)
            {
                return;
            }

            HashSet<TKey> next = now is HashSet<TKey> set ? new HashSet<TKey>(set, set.Comparer) : new HashSet<TKey>(now);
            _ = was ? next.Remove(view.Key) : next.Add(view.Key);
            _expanded.Set(next);
        }

        // An item invoked by a press, Enter, or Space (design §13.1, "NavigationView", Q7 and Q8; WinUI's
        // OnNavigationViewItemInvoked, NavigationView.cpp lines 1100 to 1131): it is selected unless its SelectsOnInvoked says no; one
        // with children opens or closes, in a flyout from the strip at the top; one with no children selected in a flyout closes
        // the flyout, and one in the drawer closes the drawer (ClosePaneIfNeccessaryAfterItemIsClicked, lines 5390 to 5396).
        private void Invoke(ItemView view)
        {
            T item = Untracked(view.Item);
            bool selects = _options.SelectsOnInvoked?.Invoke(item) ?? true;
            if (selects)
            {
                _selected.Write(view.Key);
            }

            if (view.HasChildren)
            {
                Expand(view, null);
                return;
            }

            if (view.Pane.Kind == PaneKind.Flyout && selects)
            {
                view.Pane.FlyoutRoot!.FlyoutOpen!.Set(false);
            }
            else if (view.Pane.Kind == PaneKind.Drawer)
            {
                _open.Set(false);
            }
        }

        private AccessibilityInfo ItemInfo(int place, int level, bool selected, bool current, bool expandable, bool expanded)
        {
            int flags = (selected ? 1 : 0) | (current ? 2 : 0) | (expandable ? 4 : 0) | (expanded ? 8 : 0);
            long id = (uint)place | ((long)level << 32) | ((long)flags << 48);
            if (!_itemInfos.TryGetValue(id, out AccessibilityInfo? info))
            {
                SemanticsStates states = selected ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable;
                if (expandable)
                {
                    states |= expanded ? SemanticsStates.Expandable | SemanticsStates.Expanded : SemanticsStates.Expandable;
                }

                info = new AccessibilityInfo
                {
                    Role = SemanticsRole.ListItem,
                    States = states,
                    Level = level,
                    PositionInSet = place,
                    Current = current ? SemanticsCurrent.Page : SemanticsCurrent.None,
                };
                _itemInfos[id] = info;
            }

            return info;
        }

        private AccessibilityInfo ListInfo(bool top, int count)
        {
            long id = (uint)count | (top ? 1L << 32 : 0);
            if (!_listInfos.TryGetValue(id, out AccessibilityInfo? info))
            {
                info = new AccessibilityInfo { Role = top ? SemanticsRole.List : SemanticsRole.Group, SizeOfSet = count };
                _listInfos[id] = info;
            }

            return info;
        }

        // An item read: its parent's key, when it has one, and the list and place it was read at.
        private sealed class Entry(TKey parent, bool hasParent, IReadOnlyList<T> list, int index)
        {
            public TKey Parent { get; } = parent;

            public bool HasParent { get; } = hasParent;

            public IReadOnlyList<T> List { get; } = list;

            public int Index { get; } = index;
        }

        // A run of a list's items: those before the first heading, or a heading and those after it up to the next. Assistive
        // technology counts the places of the items that can be chosen, from 1 (0 for a line), and their number in each run, as
        // WinUI's GetPositionOrSetCountHelper starts again at each heading (NavigationViewItemAutomationPeer.cpp lines 279 to 310).
        private sealed class Section(NavigationKey<TKey> key, T header, T[] items, int[] places, int count)
        {
            // The heading's key; none for the run before the first heading.
            public NavigationKey<TKey> Key { get; } = key;

            public T Header { get; } = header;

            public T[] Items { get; } = items;

            public int[] Places { get; } = places;

            public int Count { get; } = count;
        }

        // One pane the view shows (the pane in the view, the drawer's, or a flyout's list of children): its items by node and by key,
        // and the key of the item that shows the selection in it.
        private sealed class PaneView
        {
            public PaneView(NavigationViewState<T, TKey> owner, PaneKind kind, ItemView? flyoutRoot)
            {
                (Owner, Kind, FlyoutRoot) = (owner, kind, flyoutRoot);
                ClosedCompact = kind == PaneKind.Inline ? owner._closedCompact : owner._false;
                Indicator = Computed.Create(FindIndicator);
            }

            public NavigationViewState<T, TKey> Owner { get; }

            public PaneKind Kind { get; }

            public ItemView? FlyoutRoot { get; }

            // Whether the pane is the strip: the children of its items at the top show in flyouts, and no other item shows.
            public IReadOnlySignal<bool> ClosedCompact { get; }

            public Computed<NavigationKey<TKey>> Indicator { get; }

            public Dictionary<NodeHandle, ItemView> ViewAt { get; } = [];

            public Dictionary<TKey, ItemView> ViewOf { get; } = [];

            public Signal<int> Views { get; } = Signal.Create(0);

            // Whether an item's children show in the pane now.
            public static bool ShowsChildren(TKey k, IReadOnlySet<TKey> expanded, bool closedCompact) => !closedCompact && expanded.Contains(k);

            // The deepest shown ancestor of the selected item when the item itself is not shown: its highest ancestor whose children
            // do not show (WinUI's FindLowestLevelContainerToDisplaySelectionIndicator, NavigationView.cpp line 6141). In a flyout,
            // the ancestors below the flyout's item alone.
            private NavigationKey<TKey> FindIndicator()
            {
                NavigationViewState<T, TKey> owner = Owner;
                _ = owner._generation.Get();
                if (!owner._selected.Read(out TKey k) || !owner._entries.TryGetValue(k, out Entry? entry))
                {
                    return default;
                }

                IReadOnlySet<TKey> expanded = owner._expanded.Get();
                bool closedCompact = ClosedCompact.Get();
                NavigationKey<TKey> found = default;
                while (entry.HasParent)
                {
                    TKey parent = entry.Parent;
                    if (FlyoutRoot is { } root && Keys.Equals(parent, root.Key))
                    {
                        break;
                    }

                    if (!ShowsChildren(parent, expanded, closedCompact))
                    {
                        found = new NavigationKey<TKey>(parent);
                    }

                    if (!owner._entries.TryGetValue(parent, out entry))
                    {
                        break;
                    }
                }

                return found;
            }
        }

        // One item made in a pane: its key, node, and level, its state's signals, and, at the top of the strip, the flyout
        // of its children.
        private sealed class ItemView(PaneView pane, TKey key, IReadOnlySignal<T> item, int level, bool hasChildren)
        {
            public PaneView Pane { get; } = pane;

            public TKey Key { get; } = key;

            public IReadOnlySignal<T> Item { get; } = item;

            public int Level { get; } = level;

            public bool HasChildren { get; } = hasChildren;

            public NodeHandle Node { get; set; }

            public Signal<bool>? FlyoutOpen { get; set; }
        }

        // A list of items: the pane's main list or its foot's, a flyout's list of children (top), or the children of an item.
        private sealed class ItemList(PaneView pane, IReadOnlySignal<IReadOnlyList<T>> items, int level, bool top)
        {
            private NavigationViewState<T, TKey> Owner => pane.Owner;

            public NodeHandle Box { get; private set; }

            // The list's box, filled with its runs of items, read as a list, or as a group under an item.
            public Element Build()
            {
                NavigationViewState<T, TKey> owner = Owner;
                IReadOnlySignal<IReadOnlyList<Section>> sections = Computed.Create(() => Split(items.Get()));
                Element box = Column().For(sections, static s => s.Key, RenderSection);
                Box = box.Node;
                UiTree tree = box.Tree!;
                NodeHandle node = box.Node;
                _ = Effect.Create(() =>
                {
                    IReadOnlyList<Section> list = sections.Get();
                    int count = list.Count > 0 && !list[0].Key.Has ? list[0].Count : 0;
                    tree.SetPartAccessibility(node, owner.ListInfo(top, count));
                });
                if (top)
                {
                    _ = box.PartKeyContext(PrimitiveKeyBindings.NavigationViewContext).OnActionsOf<NavigationViewAction>(Act);
                    _ = Effect.Create(SetTabStop);
                }

                return box;
            }

            // The runs of a list's items, split at each heading; a run before the first heading only when it holds an item. An item
            // of a key given before is left out with the items under it, as the table of items leaves it out.
            private Section[] Split(IReadOnlyList<T> read)
            {
                NavigationViewState<T, TKey> owner = Owner;
                _ = owner._generation.Get();
                IReadOnlyList<T> list = Kept(owner, read);
                var runs = new List<Section>();
                NavigationKey<TKey> key = default;
                T header = default!;
                int start = 0;
                for (int i = 0; i <= list.Count; i++)
                {
                    if (i < list.Count && owner.KindOf(list[i]) != NavigationItemKind.Header)
                    {
                        continue;
                    }

                    if (key.Has || i > start)
                    {
                        var run = new T[i - start];
                        int[] places = new int[run.Length];
                        int count = 0;
                        for (int j = 0; j < run.Length; j++)
                        {
                            run[j] = list[start + j];
                            places[j] = owner.KindOf(run[j]) == NavigationItemKind.Item ? ++count : 0;
                        }

                        runs.Add(new Section(key, header, run, places, count));
                    }

                    if (i < list.Count)
                    {
                        key = new NavigationKey<TKey>(owner._key(list[i]));
                        header = list[i];
                        start = i + 1;
                    }
                }

                return [.. runs];
            }

            // The items of a list that the table of items kept: the list itself when it keeps them all.
            private static IReadOnlyList<T> Kept(NavigationViewState<T, TKey> owner, IReadOnlyList<T> list)
            {
                List<T>? kept = null;
                for (int i = 0; i < list.Count; i++)
                {
                    if (owner.IsKept(list, i))
                    {
                        kept?.Add(list[i]);
                    }
                    else if (kept is null)
                    {
                        kept = new List<T>(list.Count);
                        for (int j = 0; j < i; j++)
                        {
                            kept.Add(list[j]);
                        }
                    }
                }

                return kept ?? list;
            }

            // A run of items; one after a heading is a group that holds the heading and counts its items' places.
            private Element RenderSection(IReadOnlySignal<Section> section)
            {
                NavigationViewState<T, TKey> owner = Owner;
                UiTree tree = owner._tree;
                Element items = Column()
                    .For(Computed.Create(() => (IReadOnlyList<T>)section.Get().Items), owner._key, (item, place) => Render(item, place, section));
                if (!Untracked(section).Key.Has)
                {
                    return items;
                }

                Element header = owner._look(
                    new(
                        Computed.Create(() => section.Get().Header),
                        level,
                        NavigationItemKind.Header,
                        owner._false,
                        owner._false,
                        owner._false,
                        owner._mode
                    )
                );
                tree.SetPartAccessibility(header.Node, HeaderInfo);
                Element group = Column(header, items);
                NodeHandle node = group.Node;
                _ = Effect.Create(() => tree.SetPartAccessibility(node, owner.ListInfo(top: false, section.Get().Count)));
                return group;
            }

            // An item: a line, or an item that can be chosen with the box of its children under it.
            private Element Render(IReadOnlySignal<T> item, IReadOnlySignal<int> place, IReadOnlySignal<Section> section)
            {
                NavigationViewState<T, TKey> owner = Owner;
                UiTree tree = owner._tree;
                T value = Untracked(item);
                NavigationItemKind kind = owner.KindOf(value);
                if (kind != NavigationItemKind.Item)
                {
                    Element mark = owner._look(new(item, level, kind, owner._false, owner._false, owner._false, owner._mode));
                    tree.SetPartAccessibility(mark.Node, SeparatorInfo);
                    return mark;
                }

                TKey k = owner._key(value);
                bool hasChildren = owner._hasChildren(value);
                var view = new ItemView(pane, k, item, level, hasChildren);
                if (hasChildren && pane.Kind == PaneKind.Inline && level == 1)
                {
                    view.FlyoutOpen = Signal.Create(false);
                }

                Computed<bool> selected = Computed.Create(() => owner._selected.Read(out TKey s) && Keys.Equals(s, k));
                Computed<bool> childSelected = Computed.Create(() => pane.Indicator.Get().Is(k));
                IReadOnlySignal<bool> shows = hasChildren
                    ? Computed.Create(() => PaneView.ShowsChildren(k, owner._expanded.Get(), pane.ClosedCompact.Get()))
                    : owner._false;
                IReadOnlySignal<bool> expanded = view.FlyoutOpen is { } open
                    ? Computed.Create(() => pane.ClosedCompact.Get() ? open.Get() : shows.Get())
                    : shows;
                Element element = owner
                    ._look(new(item, level, kind, selected, childSelected, expanded, owner._mode))
                    .Focusable()
                    .OnClick(() => owner.Invoke(view));
                if (hasChildren)
                {
                    _ = element.OnExpand(() => owner.Expand(view, true)).OnCollapse(() => owner.Expand(view, false));
                }

                if (owner._options.IsEnabled is { } isEnabled)
                {
                    _ = element.Disabled(Computed.Create(() => !isEnabled(item.Get())));
                }

                NodeHandle node = element.Node;
                view.Node = node;
                pane.ViewAt[node] = view;
                pane.ViewOf[k] = view;
                pane.Views.Set(pane.Views.Peek() + 1);
                Scope.OnCleanup(() =>
                {
                    _ = pane.ViewAt.Remove(node);
                    if (pane.ViewOf.TryGetValue(k, out ItemView? kept) && kept == view)
                    {
                        _ = pane.ViewOf.Remove(k);
                    }

                    pane.Views.Set(pane.Views.Peek() + 1);
                });
                _ = Effect.Create(() =>
                {
                    bool on = selected.Get();
                    tree.SetPseudoState(node, PseudoState.Selected, on);
                    tree.SetPartAccessibility(
                        node,
                        owner.ItemInfo(PlaceOf(section.Get(), place.Get()), level, on, on || childSelected.Get(), hasChildren, expanded.Get())
                    );
                });
                if (view.FlyoutOpen is { } flyout)
                {
                    // The children of an item at the top of the strip show in a flyout beside it (WinUI's ShouldRepeaterShowInFlyout,
                    // NavigationViewItem.cpp lines 1080 to 1083), which closes when the pane opens. A box around the item anchors it:
                    // an anchor reads open only while its popup is, and the item reads its flyout's state in the strip and its list's
                    // in the open pane, from its handlers; the box has no role and reads as nothing.
                    // The flyout is named by the item, as a flyout with no title is named by what opened it (PR #1443).
                    element = Box(element)
                        .Flyout(flyout, () => FlyoutList(view), new FlyoutOptions { Placement = PopupPlacement.Right, NamedBy = node });
                    _ = Effect.Create(() =>
                    {
                        if (!pane.ClosedCompact.Get())
                        {
                            flyout.Set(false);
                        }
                    });
                }

                if (!hasChildren)
                {
                    return element;
                }

                Element children = new ItemList(pane, owner.ChildrenOf(value), level + 1, top: false).Build();
                NodeHandle box = children.Node;
                _ = Effect.Create(() =>
                {
                    LayoutStyle style = tree.Nodes.GetRef(box).Layout.Style;
                    bool hidden = !shows.Get();
                    if (style.Hidden != hidden)
                    {
                        tree.SetStyle(box, style with { Hidden = hidden });
                    }
                });
                return Column(element, children);
            }

            // The place of an item among those of its run that can be chosen; 0 while the run and the places of its rows disagree.
            private static int PlaceOf(Section section, int index) => index >= 0 && index < section.Places.Length ? section.Places[index] : 0;

            // The list of a flyout of an item's children, at the items' level.
            private Element FlyoutList(ItemView root)
            {
                NavigationViewState<T, TKey> owner = Owner;
                var flyout = new PaneView(owner, PaneKind.Flyout, root);
                return new ItemList(flyout, owner.ChildrenOf(Untracked(root.Item)), 2, top: true).Build();
            }

            // Tab stops at one item of the list: the selected item, else the one that shows the selection, else the first that can
            // take the focus (design §13.1, the table of the keys; WinUI's OnRepeaterGettingFocus, NavigationView.cpp lines 3462
            // to 3466). It runs again when the items, the selection, or the nodes that can take the focus change.
            private void SetTabStop()
            {
                NavigationViewState<T, TKey> owner = Owner;
                UiTree tree = owner._tree;
                tree.Actions.TrackOrder();
                _ = pane.Views.Get();
                NodeHandle stop = default;
                if (owner._selected.Read(out TKey k))
                {
                    stop = Usable(k);
                }

                NavigationKey<TKey> indicator = pane.Indicator.Get();
                if (stop.IsNone && indicator.Has)
                {
                    stop = Usable(indicator.Key);
                }

                if (stop.IsNone)
                {
                    stop = Walk(NavigationStep.First, default);
                }

                foreach (ItemView view in pane.ViewAt.Values)
                {
                    if (IsUnder(view))
                    {
                        tree.SetTabStop(view.Node, view.Node == stop);
                    }
                }
            }

            // The node of a key's item in this list, when it can take the focus now.
            private NodeHandle Usable(TKey k)
            {
                UiTree tree = Owner._tree;
                return
                    pane.ViewOf.TryGetValue(k, out ItemView? view)
                    && tree.Nodes.IsAlive(view.Node)
                    && tree.IsInSubtree(view.Node, Box)
                    && IsEnabledByMarks(tree, view.Node)
                    && IsShown(tree, view.Node)
                    ? view.Node
                    : default;
            }

            private bool IsUnder(ItemView view) => Owner._tree.Nodes.IsAlive(view.Node) && Owner._tree.IsInSubtree(view.Node, Box);

            private void Act(in ActionEvent<NavigationViewAction> e)
            {
                UiTree tree = Owner._tree;
                NodeHandle focused = tree.Focus.Focused;
                if (!pane.ViewAt.TryGetValue(focused, out ItemView? view) || !tree.IsInSubtree(focused, Box))
                {
                    e.Propagate();
                    return;
                }

                NavigationStep step = e.Action.Step;
                if (step == NavigationStep.Invoke)
                {
                    Owner.Invoke(view);
                    return;
                }

                NodeHandle target = Walk(step, focused);
                if (target.IsNone)
                {
                    e.Propagate();
                    return;
                }

                _ = tree.Focus.Focus(target);
            }

            // The item a step goes to from a node, among the items shown in the list that can take the focus, in the order of the
            // tree; none past the ends.
            private NodeHandle Walk(NavigationStep step, NodeHandle from)
            {
                UiTree tree = Owner._tree;
                NodeHandle first = default;
                NodeHandle last = default;
                NodeHandle before = default;
                NodeHandle after = default;
                bool passed = false;
                for (NodeHandle node = Box; !node.IsNone; node = NextInSubtree(tree, node, Box))
                {
                    bool at = node == from;
                    if (!at && (!pane.ViewAt.ContainsKey(node) || !IsEnabledByMarks(tree, node) || !IsShown(tree, node)))
                    {
                        continue;
                    }

                    if (first.IsNone)
                    {
                        first = node;
                    }

                    last = node;
                    if (at)
                    {
                        passed = true;
                    }
                    else if (!passed)
                    {
                        before = node;
                    }
                    else if (after.IsNone)
                    {
                        after = node;
                    }
                }

                return step switch
                {
                    NavigationStep.Previous => before,
                    NavigationStep.Next => after,
                    NavigationStep.First => first,
                    _ => last,
                };
            }
        }
    }
}
