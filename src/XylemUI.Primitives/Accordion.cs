using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;

namespace XylemUI.Primitives;

/// <content>
/// The accordion (design §13.1, "The container group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes an accordion that opens one section at a time (design §13.1, "Accordion"): a column of sections, one for each item,
    /// each a header that opens and closes its content as an <see cref="Expander"/> does. A click on a closed section's header,
    /// Enter, and Space write its key to <paramref name="expanded"/>, which closes the section open before; on the open section's
    /// header they write <see langword="null"/>, which closes every section, unless the options make it not collapsible: it then
    /// stays open, and assistive technology reads its header as one that cannot be pressed, which keeps the focus. A key that no item
    /// has opens nothing, and the signal is not written. A section's content is made the first time it opens and kept after, hidden
    /// and paused while it is closed; a section whose key leaves the items is taken out and its scope disposed. The accordion has
    /// no arrow keys and no role of its own; with no items it shows nothing.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, a value type.</typeparam>
    /// <param name="items">The items, one section for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="expanded">The key of the open section; <see langword="null"/> for none.</param>
    /// <param name="header">Makes a section's header from its item, again when the item changes: a node of the current tree with no
    /// parent.</param>
    /// <param name="content">Makes a section's content from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The heading's level, whether the open section closes, and the motion; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The accordion's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1.</exception>
    public static Element Accordion<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey?> expanded,
        Func<T, Element> header,
        Func<IReadOnlySignal<T>, Element> content,
        AccordionOptions? options = null
    )
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(expanded);
        return AccordionState<T, TKey>.Create(items, key, new OneValueOpen<TKey>(expanded, options), header, content, options);
    }

    /// <summary>
    /// Makes an accordion that opens one section at a time, as the overload for a key of a value type does, for a key of a
    /// reference type (design §13.1, "Accordion").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, a reference type.</typeparam>
    /// <param name="items">The items, one section for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="expanded">The key of the open section; <see langword="null"/> for none.</param>
    /// <param name="header">Makes a section's header from its item, again when the item changes: a node of the current tree with no
    /// parent.</param>
    /// <param name="content">Makes a section's content from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The heading's level, whether the open section closes, and the motion; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The accordion's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1.</exception>
    public static Element Accordion<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey?> expanded,
        Func<T, Element> header,
        Func<IReadOnlySignal<T>, Element> content,
        AccordionOptions? options = null
    )
        where TKey : class
    {
        ArgumentNullException.ThrowIfNull(expanded);
        return AccordionState<T, TKey>.Create(items, key, new OneReferenceOpen<TKey>(expanded, options), header, content, options);
    }

    /// <summary>
    /// Makes an accordion whose sections open and close each by itself (design §13.1, "Accordion"): a click on a section's header,
    /// Enter, and Space write the set of open keys with the section's key added or taken out, whatever the options' collapsible
    /// says. A key of the set that no item has opens nothing, and the set is not written. Otherwise it is as the accordion that
    /// opens one section.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, one section for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="expanded">The keys of the open sections. A set written keeps the comparer of the set it replaces, when that is
    /// a <see cref="HashSet{T}"/>.</param>
    /// <param name="header">Makes a section's header from its item, again when the item changes: a node of the current tree with no
    /// parent.</param>
    /// <param name="content">Makes a section's content from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The heading's level and the motion; the defaults when <see langword="null"/>.</param>
    /// <returns>The accordion's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1.</exception>
    public static Element Accordion<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<IReadOnlySet<TKey>> expanded,
        Func<T, Element> header,
        Func<IReadOnlySignal<T>, Element> content,
        AccordionOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(expanded);
        return AccordionState<T, TKey>.Create(items, key, new ManyOpen<TKey>(expanded), header, content, options);
    }

    /// <summary>
    /// Which sections of an accordion are open, and what a press on a header writes.
    /// </summary>
    /// <typeparam name="TKey">The type of a key.</typeparam>
    internal abstract class AccordionOpen<TKey>
        where TKey : notnull
    {
        /// <summary>
        /// Gets the comparer of the keys.
        /// </summary>
        protected static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        /// <summary>
        /// Returns whether a key's section is open, read so that the caller follows it.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>Whether it is open.</returns>
        public abstract bool IsOpen(TKey key);

        /// <summary>
        /// Returns whether a key's section is open now, read so that no caller follows it.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>Whether it is open.</returns>
        public abstract bool IsOpenNow(TKey key);

        /// <summary>
        /// Returns whether a key's section, open, cannot be closed from its header, read so that the caller follows it.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>Whether it stays open.</returns>
        public virtual bool Stays(TKey key) => false;

        /// <summary>
        /// Opens or closes a key's section, as a press on its header or assistive technology's Expand and Collapse ask.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <param name="open">Whether it opens.</param>
        public abstract void Set(TKey key, bool open);
    }

    // One section open, of a key of a value type.
    private sealed class OneValueOpen<TKey>(Signal<TKey?> expanded, AccordionOptions? options) : AccordionOpen<TKey>
        where TKey : struct
    {
        private readonly bool _collapsible = options?.Collapsible ?? true;

        public override bool IsOpen(TKey key) => expanded.Get() is { } open && Keys.Equals(open, key);

        public override bool IsOpenNow(TKey key) => expanded.Peek() is { } open && Keys.Equals(open, key);

        public override bool Stays(TKey key) => !_collapsible && IsOpen(key);

        public override void Set(TKey key, bool open)
        {
            bool now = IsOpenNow(key);
            if (open && !now)
            {
                expanded.Set(key);
            }
            else if (!open && now && _collapsible)
            {
                expanded.Set(null);
            }
        }
    }

    // One section open, of a key of a reference type.
    private sealed class OneReferenceOpen<TKey>(Signal<TKey?> expanded, AccordionOptions? options) : AccordionOpen<TKey>
        where TKey : class
    {
        private readonly bool _collapsible = options?.Collapsible ?? true;

        public override bool IsOpen(TKey key) => expanded.Get() is { } open && Keys.Equals(open, key);

        public override bool IsOpenNow(TKey key) => expanded.Peek() is { } open && Keys.Equals(open, key);

        public override bool Stays(TKey key) => !_collapsible && IsOpen(key);

        public override void Set(TKey key, bool open)
        {
            bool now = IsOpenNow(key);
            if (open && !now)
            {
                expanded.Set(key);
            }
            else if (!open && now && _collapsible)
            {
                expanded.Set(null);
            }
        }
    }

    // Each section open by itself: a set of keys, written again whole, as a tree's open nodes are.
    private sealed class ManyOpen<TKey>(Signal<IReadOnlySet<TKey>> expanded) : AccordionOpen<TKey>
        where TKey : notnull
    {
        public override bool IsOpen(TKey key) => expanded.Get().Contains(key);

        public override bool IsOpenNow(TKey key) => expanded.Peek().Contains(key);

        public override void Set(TKey key, bool open)
        {
            IReadOnlySet<TKey> set = expanded.Peek();
            if (set.Contains(key) == open)
            {
                return;
            }

            var next = new HashSet<TKey>(set.Count + 1, (set as HashSet<TKey>)?.Comparer);
            foreach (TKey k in set)
            {
                _ = next.Add(k);
            }

            _ = open ? next.Add(key) : next.Remove(key);
            expanded.Set(next);
        }
    }

    /// <summary>
    /// One accordion: its sections, one for each key of the items, each in a scope of its own under the accordion's.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    internal sealed class AccordionState<T, TKey>
        where TKey : notnull
    {
        private static readonly EqualityComparer<T> Items = EqualityComparer<T>.Default;

        private readonly IReadOnlySignal<IReadOnlyList<T>> _items;
        private readonly Func<T, TKey> _key;
        private readonly AccordionOpen<TKey> _open;
        private readonly Func<T, Element> _header;
        private readonly Func<IReadOnlySignal<T>, Element> _content;
        private readonly ExpandMotion? _motion;
        private readonly Func<DisclosureParts, Element>? _frame;
        private readonly int _level;
        private readonly string? _maker;
        private readonly Dictionary<TKey, Section> _sections = [];
        private readonly List<Section> _order = [];
        private readonly List<Section> _gone = [];
        private UiTree _tree = null!;
        private NodeHandle _box;
        private ScopeRef _owner;
        private IReadOnlyList<T>? _list;

        private AccordionState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            AccordionOpen<TKey> open,
            Func<T, Element> header,
            Func<IReadOnlySignal<T>, Element> content,
            AccordionOptions? options
        )
        {
            (_items, _key, _open, _header, _content) = (items, key, open, header, content);
            _motion = options?.Motion;
            _frame = options?.Frame;
            _level = HeadingLevelOf(options?.HeadingLevel, nameof(options));
            _maker = Scope.NameOf(Scope.CurrentRef);
        }

        /// <summary>
        /// Makes an accordion in a scope of its own under the current one.
        /// </summary>
        /// <param name="items">The items.</param>
        /// <param name="key">The key of an item.</param>
        /// <param name="open">Which sections are open.</param>
        /// <param name="header">Makes a header.</param>
        /// <param name="content">Makes a content.</param>
        /// <param name="options">The options.</param>
        /// <returns>The accordion's box.</returns>
        public static Element Create(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            AccordionOpen<TKey> open,
            Func<T, Element> header,
            Func<IReadOnlySignal<T>, Element> content,
            AccordionOptions? options
        )
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(key);
            ArgumentNullException.ThrowIfNull(header);
            ArgumentNullException.ThrowIfNull(content);
            RequireScope(nameof(Accordion));
            var accordion = new AccordionState<T, TKey>(items, key, open, header, content, options);
            Element box = Column();
            accordion._tree = box.Tree!;
            accordion._box = box.Node;
            _ = Scope.Create(
                () =>
                {
                    accordion._owner = Scope.CurrentRef;
                    _ = Effect.Create(accordion.Changed);
                },
                nameof(Accordion)
            );
            return box;
        }

        // The items changed: each kept section takes its item, and makes its header again when the item is another; the sections whose
        // key left are taken out and disposed; new keys get sections; and the sections are put in the order of the items.
        private void Changed()
        {
            IReadOnlyList<T> list = _items.Get();
            if (ReferenceEquals(list, _list))
            {
                return;
            }

            _list = list;
            foreach (Section section in _order)
            {
                section.Seen = false;
            }

            bool moved = false;
            int at = 0;
            for (int i = 0; i < list.Count; i++)
            {
                T item = list[i];
                TKey k = _key(item);
                if (_sections.TryGetValue(k, out Section? section))
                {
                    // A key that repeats is the first item's section.
                    if (section.Seen)
                    {
                        continue;
                    }

                    T old = section.Item.Peek();
                    section.Item.Set(item);
                    if (!Items.Equals(old, item))
                    {
                        MakeHeader(section, item);
                    }
                }
                else
                {
                    section = Build(k, item);
                    _sections[k] = section;
                }

                section.Seen = true;
                moved |= at >= _order.Count || _order[at] != section;
                at++;
            }

            foreach (Section section in _order)
            {
                if (!section.Seen && _sections.Remove(section.Key))
                {
                    _gone.Add(section);
                }
            }

            _tree.WindowOfPart(_box).Focus.HoldMoves();
            try
            {
                foreach (Section section in _gone)
                {
                    if (_tree.Nodes.IsAlive(section.Root))
                    {
                        _tree.WindowOfPart(_box).Focus.Lose(section.Root);
                    }

                    Scope.Dispose(section.Scope);
                }
            }
            finally
            {
                _tree.WindowOfPart(_box).Focus.ReleaseMoves();
            }

            moved |= _gone.Count > 0 || at != _order.Count;
            _gone.Clear();
            if (moved)
            {
                Order(list);
            }
        }

        // Puts the sections in the order of the items: taken out together, and put back one after the other, which keeps the focus.
        // Every section is seen here; a key that repeats is placed once, at its first item, which clears its mark.
        private void Order(IReadOnlyList<T> list)
        {
            _order.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                if (_sections.TryGetValue(_key(list[i]), out Section? section) && section.Seen)
                {
                    section.Seen = false;
                    _order.Add(section);
                }
            }

            _tree.DetachChildren(_box);
            NodeHandle previous = default;
            foreach (Section section in _order)
            {
                _tree.InsertAfter(_box, previous, section.Root);
                previous = section.Root;
            }
        }

        // Makes a section in a scope of its own under the accordion's: its header, its expansion, and the effect that opens and
        // closes it.
        private Section Build(TKey k, T item)
        {
            var section = new Section(k, Signal.Create(item));
            section.Scope = InScope(
                _owner,
                () =>
                {
                    section.Owner = Scope.CurrentRef;
                    Element button = DisclosureButton(Box(), () => Toggle(k), () => _open.Set(k, open: true), () => _open.Set(k, open: false))
                        .FocusableWhenDisabled();
                    section.Button = button.Node;
                    Computed<bool> isOpen = Computed.Create(() => _open.IsOpen(k));
                    Computed<bool> stays = Computed.Create(() => _open.Stays(k));
                    DisclosureParts? parts = _frame is null ? null : Framed(button, isOpen, stays, _frame);
                    section.HeaderBox = parts?.Header.Node ?? button.Node;
                    MakeHeader(section, item);
                    var expansion = new Expansion(_tree, () => _content(section.Item), _motion, nameof(Accordion), parts);
                    expansion.Attach();
                    Element root = Column(InHeading(button, _level), expansion.Clip);
                    section.Root = root.Node;
                    UiTree tree = _tree;
                    NodeHandle node = button.Node;
                    _ = Effect.Create(() =>
                    {
                        bool open = isOpen.Get();
                        expansion.Show(open);
                        tree.SetPartAccessibility(node, open ? Roles.DisclosureOpen : Roles.DisclosureClosed);
                    });
                    _ = button.Disabled(stays);
                },
                "Accordion section"
            );
            return section;
        }

        private void Toggle(TKey k) => _open.Set(k, !_open.IsOpenNow(k));

        // Makes a section's header from its item, in a scope of its own under the section's, in place of the one made before. The
        // header's last cleanup takes it out of its box first, so that its removal frees only what the header's scope owns.
        private void MakeHeader(Section section, T item)
        {
            if (section.HeaderMade)
            {
                Scope.Dispose(section.HeaderScope);
            }

            section.HeaderMade = true;
            NodeHandle box = section.HeaderBox;
            section.HeaderScope = InScope(
                section.Owner,
                () =>
                {
                    Element element;
                    try
                    {
                        element = _header(item);
                        ErrorNode.Verify(_tree, element, "A header of Accordion must return a node of the same window with no parent.");
                    }
                    catch (Exception exception) when (exception is not InvariantViolationException)
                    {
                        element = ErrorNode.Create(_tree, exception, _maker);
                    }

                    _tree.AppendChild(box, element.Node);
                    UiTree tree = _tree;
                    Scope.OnCleanup(() =>
                    {
                        if (tree.Nodes.IsAlive(box))
                        {
                            tree.DetachChildren(box);
                        }
                    });
                },
                "Accordion header"
            );
        }

        // Runs a body in a new scope under another, with the window as the current one, and with no effect reading what it reads.
        private ScopeHandle InScope(ScopeRef owner, Action body, string name)
        {
            UiWindow? previousWindow = UiWindow.Current;
            Computation? running = ReactiveRuntime.Current;
            if (!Scope.TryEnter(owner, out ScopeRef previousScope))
            {
                throw new InvalidOperationException("The scope of Accordion was disposed.");
            }

            UiWindow.Current = _tree.WindowOfPart(_box);
            ReactiveRuntime.Current = null;
            try
            {
                return Scope.Create(body, name);
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiWindow.Current = previousWindow;
                Scope.Exit(previousScope);
            }
        }

        // A section: its key, its item's signal, its scope, its root and button, and its header's scope.
        private sealed class Section(TKey key, Signal<T> item)
        {
            public TKey Key { get; } = key;

            public Signal<T> Item { get; } = item;

            public ScopeHandle Scope { get; set; }

            public ScopeRef Owner { get; set; }

            public NodeHandle Root { get; set; }

            public NodeHandle Button { get; set; }

            // The box the header goes in: the button, or the box a theme's frame holds.
            public NodeHandle HeaderBox { get; set; }

            public ScopeHandle HeaderScope { get; set; }

            public bool HeaderMade { get; set; }

            public bool Seen { get; set; }
        }
    }
}
