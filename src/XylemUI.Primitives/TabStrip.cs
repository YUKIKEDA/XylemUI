using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The tab strip (design §13.1, "The container group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a tab strip (design §13.1, "The container group"; the strip of WinUI's SelectorBar and Avalonia's TabStrip): a row of
    /// tabs, one for each item, of which the tab of <paramref name="selected"/> is selected. There is always a selected tab while
    /// there are items: when the selected tab's item leaves, the tab after it is selected, else the one before; a key no item has
    /// selects the first tab that can be chosen; with no item, the signal stays as it is. The strip writes the key it selects back.
    /// A press on a tab selects it and focuses it. Tab stops once in the strip, at the selected tab. The arrows along the strip move
    /// the focus to the tab before or after that can be chosen, round the ends; Home and End go to the first and the last such tab.
    /// By default the tab the focus moves to is selected, and Enter and Space go on to the ancestors; with
    /// <see cref="TabStripOptions{T}.Selection"/> at <see cref="TabSelection.Manual"/>, the keys move the focus alone, and Enter and
    /// Space select the focused tab. The selected tab is scrolled into view when the tabs overflow, and
    /// with <see cref="TabStripOptions{T}.ScrollButton"/> two buttons scroll them. A tab that can be closed asks for its close
    /// (<see cref="TabStripOptions{T}.CloseRequested"/>) with its close button, Delete, and the middle button pressed and released on
    /// it; with <see cref="TabStripOptions{T}.MoveRequested"/>, a tab dragged within the strip asks to move. Assistive technology
    /// reads a set of tabs that requires a selection, and each tab with its place in the set. The strip has no look.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one tab for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written both ways.</param>
    /// <param name="tab">Makes the look of a tab; the tab is the node it returns, which the strip makes take the focus.</param>
    /// <param name="options">Which way the strip runs, which tabs can be chosen, what lies around the tabs, and the scroll buttons;
    /// the defaults when <see langword="null"/>.</param>
    /// <returns>The strip.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element TabStrip<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, Element> tab,
        TabStripOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(tab);
        RequireScope(nameof(TabStrip));
        return new TabStripState<T, TKey>(items, key, selected, TabStripState<T, TKey>.LookOf(tab), options ?? new TabStripOptions<T>()).Build(null);
    }

    /// <summary>
    /// The value a drag of a tab carries.
    /// </summary>
    /// <typeparam name="TKey">The type of a tab's key.</typeparam>
    /// <param name="home">What the drag belongs to: the tab's strip, so that no other strip takes it, or the dock of the strip.</param>
    /// <param name="key">The tab's key.</param>
    internal sealed class TabDrag<TKey>(object home, TKey key)
    {
        /// <summary>
        /// Gets what the drag belongs to.
        /// </summary>
        public object Home { get; } = home;

        /// <summary>
        /// Gets the tab's key.
        /// </summary>
        public TKey Key { get; } = key;
    }

    /// <summary>
    /// One tab strip: its tabs by key and by node, the key it selected last, and the list it was selected in.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="selected">The key of the selected tab.</param>
    /// <param name="look">Makes the look of a tab from its look's values, its place from 0, and its step's state.</param>
    /// <param name="settings">The settings.</param>
    internal sealed class TabStripState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, IReadOnlySignal<int>, IReadOnlySignal<StepState>, Element> look,
        TabStripOptions<T> settings
    )
        where TKey : notnull
    {
        // How far a press of a scroll button scrolls the tabs, in logical pixels (WinUI's TabView.cpp line 30, c_scrollAmount, and
        // lines 1103 to 1115).
        private const float ScrollStep = 50;

        // How near an end a position counts as the end (WinUI's TabView.cpp lines 697 and 700 to 735).
        private const float EndThreshold = 0.1f;

        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        // The scroll buttons repeat after 50 ms and then every 100 ms while held (WinUI's TabView.xaml lines 158 and 164).
        private static readonly RepeatButtonOptions ScrollRepeat = new()
        {
            Delay = TimeSpan.FromMilliseconds(50),
            Interval = TimeSpan.FromMilliseconds(100),
        };

        private readonly Dictionary<TKey, int> _indexOf = [];
        private readonly Dictionary<TKey, Tab> _tabs = [];
        private readonly Dictionary<NodeHandle, Tab> _tabAt = [];
        private readonly Signal<int> _count = Signal.Create(0);

        // The place of the key selected last, -1 for none: whether a step can be reached reads it.
        private readonly Signal<int> _currentPlace = Signal.Create(-1);
        private readonly ScrollState _scroll = new();
        private UiTree _tree = null!;
        private IReadOnlyList<T> _items = [];

        // The key the strip selected last, which is in _items, and its tab once made.
        private TKey _current = default!;
        private bool _hasCurrent;
        private Tab? _selectedTab;

        // The tab asked to close while it had the focus, until the items next change: the tab selected then takes the focus.
        private TKey _refocus = default!;
        private bool _hasRefocus;
        private bool _focusSelected;

        // Whether the selected tab is scrolled into view when the items next change: a move was asked.
        private bool _revealOnChange;

        // The accessibility values of the tabs by place and step state, selected and not, for the number of tabs and the strings they
        // were made for.
        private AccessibilityInfo?[] _infoOn = [];
        private AccessibilityInfo?[] _infoOff = [];
        private int _infoCount = -1;
        private IReadOnlySignal<PrimitiveStrings>? _strings;
        private PrimitiveStrings? _infoStrings;

        // The tab the middle button went down on, until it comes up.
        private Tab? _middle;

        /// <summary>
        /// Gets the node that holds the tabs, whose role is the set of tabs.
        /// </summary>
        public NodeHandle List { get; private set; }

        /// <summary>
        /// Gets or sets what is told of each tab made, with its key: a set of tabs names its panel by it.
        /// </summary>
        public Action<TKey, Element>? TabMade { get; set; }

        /// <summary>
        /// Gets or sets the state of an item's step, which assistive technology reads as the tab's description; <see langword="null"/>
        /// for a strip of tabs, whose tabs have none. A stepper sets it before <see cref="Build"/>.
        /// </summary>
        public Func<T, StepState>? StepStates { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the strip is a stepper's, whose selected step is its current step (row B5's Q17;
        /// design §4.4.1, "Row exceptions"). A stepper sets it before <see cref="Build"/>.
        /// </summary>
        public bool IsStepper { get; set; }

        /// <summary>
        /// Gets or sets whether a step can be reached from the selected one, with its item, its place, and the place of the selected
        /// step (-1 for none); <see langword="null"/> when every tab can. A step that cannot is disabled until it can. A linear
        /// stepper sets it before <see cref="Build"/>.
        /// </summary>
        public Func<T, int, int, bool>? Reach { get; set; }

        /// <summary>
        /// Gets or sets what is told of a tab's key just before its close is asked: a set of tabs gives the focus in its content to
        /// the content shown next.
        /// </summary>
        public Action<TKey>? Closing { get; set; }

        /// <summary>
        /// Gets or sets what a drag of a tab belongs to: a strip takes the tabs of the strips with the same home, and by default its
        /// own alone. A dock sets it, with <see cref="Takes"/> and <see cref="Arrived"/>, before <see cref="Build"/>.
        /// </summary>
        public object? Home { get; set; }

        /// <summary>
        /// Gets or sets whether the strip takes the tab of another strip of its home.
        /// </summary>
        public Func<TKey, bool>? Takes { get; set; }

        /// <summary>
        /// Gets or sets what is told when a tab of another strip is dropped on this one, with the place it takes: the place of the
        /// tab it is dropped on, else after the last one.
        /// </summary>
        public Action<TKey, int>? Arrived { get; set; }

        /// <summary>
        /// Gets the strip's node, around the tabs, the scroll buttons, and what leads and trails them.
        /// </summary>
        public NodeHandle Frame { get; private set; }

        private bool Horizontal => settings.Orientation == SemanticsOrientation.Horizontal;

        private bool Manual => settings.Selection == TabSelection.Manual;

        /// <summary>
        /// Makes the look function of a strip of tabs, which takes the look's values alone.
        /// </summary>
        /// <param name="tab">Makes the look of a tab.</param>
        /// <returns>The look function.</returns>
        public static Func<TabLook<T>, IReadOnlySignal<int>, IReadOnlySignal<StepState>, Element> LookOf(Func<TabLook<T>, Element> tab) =>
            (look, _, _) => tab(look);

        /// <summary>
        /// Makes the strip's nodes.
        /// </summary>
        /// <param name="tabMade">What is told of each tab made; <see langword="null"/> for nothing.</param>
        /// <returns>The strip.</returns>
        public Element Build(Action<TKey, Element>? tabMade)
        {
            TabMade = tabMade;
            Element list = Horizontal ? Row() : Column();
            if (settings.Gap is { } gap)
            {
                _ = Effect.Create(() => list.Gap(gap.Get()));
            }

            if (Horizontal && settings.ShrinkTabs)
            {
                _ = list.MinWidth(0);
            }

            (_tree, List) = (list.Tree!, list.Node);
            if (StepStates is not null)
            {
                _strings = PrimitiveStrings.Use();
            }

            _ = Effect.Create(Sync);
            _ = list.For(items, key, MakeTab);

            // The number of tabs is on the strip's node, where assistive technology reads each tab's count (design §4.4.1, "The count
            // on the container"; the owner's decision, https://github.com/YUKIKEDA/XylemUI/pull/1238#issuecomment-7645138225); it changes only
            // with the items. The strip writes no Required, though a tab is always selected: AccessKit would also tell it as a field that
            // a form requires (design §13.1, Issue #1447).
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(
                    List,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Tab,
                        Orientation = settings.Orientation,
                        SizeOfSet = _count.Get(),
                    }
                )
            );
            string context = PrimitiveKeyBindings.TabStripContext;
            if (Horizontal)
            {
                context += " " + PrimitiveKeyBindings.HorizontalContext;
            }

            if (Manual)
            {
                context += " " + PrimitiveKeyBindings.ManualContext;
            }

            _ = list.PartKeyContext(context).OnActionsOf<TabStripAction>(Act);

            // The viewport scrolls along the strip; a box that scrolls has no automatic minimum, so it shrinks and the tabs overflow.
            Element viewport = Horizontal
                ? Row(list).Overflow(Overflow.Hidden, Overflow.Visible).ScrollState(_scroll)
                : Column(list).Overflow(Overflow.Visible, Overflow.Hidden).ScrollState(_scroll);
            var parts = new List<Element>(5);
            if (settings.Leading is { } leading)
            {
                parts.Add(leading());
            }

            if (settings.ScrollButton is { } scrollButton)
            {
                parts.Add(ScrollButton(scrollButton, ScrollDirection.Backward));
                parts.Add(viewport);
                parts.Add(ScrollButton(scrollButton, ScrollDirection.Forward));
            }
            else
            {
                parts.Add(viewport);
            }

            if (settings.Trailing is { } trailing)
            {
                parts.Add(trailing());
            }

            Element strip = Horizontal ? Row([.. parts]) : Column([.. parts]);
            Frame = strip.Node;
            if (settings.MoveRequested is not null)
            {
                // A tab dropped on the strip off the tabs goes to the last place (zed's pane.rs lines 3716 to 3719). A tab that cannot
                // be chosen is disabled, and a disabled node takes no drop, so a drop on it comes here and takes its place.
                NodeHandle box = strip.Node;
                _ = strip.DropTarget(
                    new DropTargetOptions<TabDrag<TKey>>
                    {
                        CanDrop = CanDrop,
                        Drop = (in DragEvent<TabDrag<TKey>> e) => DropAt(e.Value.Key, PlaceAt(box, e.Position)),
                    }
                );
            }

            return strip;
        }

        /// <summary>
        /// Returns the tab before or after the selected one that can be chosen, round the ends.
        /// </summary>
        /// <param name="forward">Whether to look after the selected tab.</param>
        /// <param name="next">The key of the tab found.</param>
        /// <param name="node">The tab found.</param>
        /// <returns>Whether a tab other than the selected one can be chosen.</returns>
        public bool Step(bool forward, out TKey next, out NodeHandle node)
        {
            int at = _hasCurrent && _indexOf.TryGetValue(_current, out int index) ? index : -1;
            int found = Find(at, forward ? 1 : -1, wrap: true);
            if (found < 0 || found == at)
            {
                (next, node) = (default!, default);
                return false;
            }

            next = key(_items[found]);
            node = _tabs[next].Node;
            return true;
        }

        /// <summary>
        /// Finds the item next to a key that the user can choose, in the items' order, with no wrap: what a swipe of the content shows
        /// (design §13.1, "The content's touch swipe"). The keys pass over the same items.
        /// </summary>
        /// <param name="from">The key.</param>
        /// <param name="forward">Whether to look after it, else before.</param>
        /// <param name="next">The key found.</param>
        /// <returns>Whether one was found.</returns>
        public bool Neighbor(TKey from, bool forward, out TKey next)
        {
            int found = _indexOf.TryGetValue(from, out int index) ? Find(index, forward ? 1 : -1, wrap: false) : -1;
            next = found < 0 ? default! : key(_items[found]);
            return found >= 0;
        }

        /// <summary>
        /// Returns whether a node of the strip is an empty part of it: no tab, and nothing in the boxes before and after the tabs.
        /// </summary>
        /// <param name="node">The node.</param>
        /// <returns>Whether it is the strip's own box, or one of those it lays its parts out in.</returns>
        public bool IsBlank(NodeHandle node) => node == Frame || node == List || _tree.Nodes.GetRef(node).Parent == Frame;

        /// <summary>
        /// Gets the node of the selected tab, or none before it is made.
        /// </summary>
        /// <returns>The node.</returns>
        public NodeHandle SelectedNode() => _selectedTab?.Node ?? default;

        /// <summary>
        /// Gets the node of a key's tab.
        /// </summary>
        /// <param name="k">The key.</param>
        /// <returns>The node, or none when the key has no tab.</returns>
        public NodeHandle NodeOf(TKey k) => _tabs.TryGetValue(k, out Tab? tab) ? tab.Node : default;

        /// <summary>
        /// Asks to close the selected tab, when it can be closed.
        /// </summary>
        /// <returns>Whether the close was asked.</returns>
        public bool CloseSelected() => _hasCurrent && RequestClose(_current);

        /// <summary>
        /// Asks to move the selected tab one place, when it is not at that end and moves can be asked (zed's
        /// <c>swap_item_left</c> and <c>swap_item_right</c>, pane.rs lines 1561 to 1590).
        /// </summary>
        /// <param name="forward">Whether to move it toward the end.</param>
        /// <returns>Whether the move was asked.</returns>
        public bool Move(bool forward)
        {
            if (settings.MoveRequested is null || !_hasCurrent || !_indexOf.TryGetValue(_current, out int at))
            {
                return false;
            }

            int to = forward ? at + 1 : at - 1;
            if (to < 0 || to >= _items.Count || !CanMove(_items[at]))
            {
                return false;
            }

            MoveTo(_current, to);
            return true;
        }

        // Whether the app lets an item's tab be moved.
        private bool CanMove(T item) => settings.IsMovable is null || settings.IsMovable(item);

        // Whether a tab of the items can be closed: it can be chosen, and the app's function says so.
        private bool CanClose(int index) =>
            settings.CloseRequested is not null && settings.IsClosable is { } closable && closable(_items[index]) && CanChoose(index);

        // Asks to close a tab that can be. A tab that has the focus gives it, once the items change without it, to the tab selected
        // then (WinUI's TabView.cpp lines 1017 to 1086).
        private bool RequestClose(TKey k)
        {
            if (!_indexOf.TryGetValue(k, out int index) || !CanClose(index))
            {
                return false;
            }

            if (_tabs.TryGetValue(k, out Tab? tab) && _tree.IsInSubtree(_tree.WindowOfPart(List).Focus.Focused, tab.Node))
            {
                (_refocus, _hasRefocus) = (k, true);
            }

            Closing?.Invoke(k);
            settings.CloseRequested!(_items[index]);
            return true;
        }

        // Asks to move a tab to a place, unless it is there.
        private void MoveTo(TKey k, int to)
        {
            if (settings.MoveRequested is not { } move || !_indexOf.TryGetValue(k, out int from) || from == to)
            {
                return;
            }

            _revealOnChange = true;
            move(_items[from], to);
        }

        // A point of the strip's border box in a node's box below it: from the top down, each box's parent's scroll and zoom taken
        // back, then the box's origin taken off.
        private Vector2 IntoBox(NodeHandle node, NodeHandle strip, Vector2 point)
        {
            NodeHandle parent = _tree.Nodes.GetRef(node).Parent;
            Vector2 at = parent.IsNone || parent == strip ? point : IntoBox(parent, strip, point);
            Rect box = _tree.Nodes.GetRef(node).Layout.Rect;
            return _tree.FromParent(node, at) - (new Vector2(box.X, box.Y) + _tree.StuckShiftOf(node));
        }

        // A tab dropped on a place, or off the tabs (-1): one of this strip goes there, or last; another strip's comes in there, or
        // after the last tab.
        private void DropAt(TKey k, int place)
        {
            if (_indexOf.ContainsKey(k))
            {
                MoveTo(k, place < 0 ? _items.Count - 1 : place);
            }
            else
            {
                Arrived?.Invoke(k, place < 0 ? _items.Count : place);
            }
        }

        // The place of the tab under a point of the strip, else -1.
        private int PlaceAt(NodeHandle strip, Vector2 point)
        {
            // The point in the coordinates of the node that holds the tabs: the scroll and the zoom of each box on the way down taken
            // back, and its origin taken off, as the frame draws it (UiTree.FromParent, UiTree.StuckShiftOf).
            Vector2 at = IntoBox(List, strip, point);

            for (int i = 0; i < _items.Count; i++)
            {
                if (_tabs.TryGetValue(key(_items[i]), out Tab? tab))
                {
                    Rect rect = _tree.Nodes.GetRef(tab.Node).Layout.Rect;
                    if (at.X >= rect.X && at.Y >= rect.Y && at.X < rect.X + rect.Width && at.Y < rect.Y + rect.Height)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        // Whether the strip takes a drag: of a tab of its own, or of another strip of its home that it says it takes.
        private bool CanDrop(TabDrag<TKey> drag) =>
            ReferenceEquals(drag.Home, Home ?? this) && (_indexOf.ContainsKey(drag.Key) || Takes?.Invoke(drag.Key) == true);

        // The items or the key changed: a key no item has is replaced, and the tabs show the key selected.
        private void Sync()
        {
            IReadOnlyList<T> list = items.Get();
            TKey want = selected.Get();
            IReadOnlyList<T> old = _items;
            if (!ReferenceEquals(list, old))
            {
                _indexOf.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    _indexOf[key(list[i])] = i;
                }

                _items = list;
                _count.Set(list.Count);

                // The answer to a close or a move asked: a tab closed with the focus gives it to the tab selected now; a tab moved
                // is scrolled into view.
                if (_hasRefocus && !_indexOf.ContainsKey(_refocus))
                {
                    _focusSelected = true;
                }

                if (_revealOnChange && _selectedTab is { } shown)
                {
                    _tree.WindowOfPart(List).Focus.BringIntoView(shown.Node);
                }

                (_hasRefocus, _revealOnChange) = (false, false);
            }

            if (list.Count == 0)
            {
                // Nothing to select: the signal stays, and the key of a removed tab is not the one selected last any more.
                _focusSelected = false;
                Select(default!, has: false);
                return;
            }

            if (_indexOf.ContainsKey(want))
            {
                Select(want, has: true);
                return;
            }

            // The selected tab's item left: the tab after it, else the one before (design §13.1, round 8). Another key: the first.
            int replacement = -1;
            if (_hasCurrent && Keys.Equals(want, _current) && !ReferenceEquals(list, old) && IndexIn(old, _current) is int place and >= 0)
            {
                replacement = Neighbour(old, place);
            }

            if (replacement < 0)
            {
                replacement = Find(-1, 1, wrap: false, repair: true);
            }

            if (replacement < 0)
            {
                replacement = 0;
            }

            selected.Set(key(list[replacement]));
        }

        // The item of the old list nearest after the place, else before it, that the list still has and that can be chosen; one
        // that cannot be chosen when none can.
        private int Neighbour(IReadOnlyList<T> old, int place)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = place + 1; i < old.Count; i++)
                {
                    if (_indexOf.TryGetValue(key(old[i]), out int now) && (pass == 1 || CanTake(now)))
                    {
                        return now;
                    }
                }

                for (int i = place - 1; i >= 0; i--)
                {
                    if (_indexOf.TryGetValue(key(old[i]), out int now) && (pass == 1 || CanTake(now)))
                    {
                        return now;
                    }
                }
            }

            return -1;
        }

        private int IndexIn(IReadOnlyList<T> list, TKey k)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (Keys.Equals(key(list[i]), k))
                {
                    return i;
                }
            }

            return -1;
        }

        // Whether the item at an index can be chosen: by the app's function, and, once its tab is made, by the tab's marks (the tab
        // or an ancestor disabled or hidden). A hidden tab takes no focus and is not chosen, as Avalonia's TabControl selects the first
        // item that is shown and can be used (design §13.1, the key no item has).
        private bool CanChoose(int index)
        {
            T item = _items[index];
            if (settings.IsEnabled is { } enabled && !enabled(item))
            {
                return false;
            }

            return !_tabs.TryGetValue(key(item), out Tab? tab) || (IsEnabledByMarks(_tree, tab.Node) && IsShown(_tree, tab.Node));
        }

        // Whether the strip may select the item at an index in place of a key that left or that no item has: as CanChoose, but a step
        // that cannot be reached from the step selected last is taken too, since the place it is reached from is the one replaced
        // (a stepper's reach limits what the user chooses, not what the strip selects in place of a key). The tab's own disabled
        // mark is the app's function and the reach together, so it is not read: the function is asked directly, and the ancestors'
        // marks and whether the tab or an ancestor is hidden are read as CanChoose reads them.
        private bool CanTake(int index)
        {
            if (Reach is null)
            {
                return CanChoose(index);
            }

            T item = _items[index];
            if (settings.IsEnabled is { } enabled && !enabled(item))
            {
                return false;
            }

            return _tabs.TryGetValue(key(item), out Tab? tab)
                ? IsEnabledByMarks(_tree, _tree.Nodes.GetRef(tab.Node).Parent) && IsShown(_tree, tab.Node)
                : IsEnabledByMarks(_tree, List);
        }

        // The index of the item that can be chosen from an index by a step, past the others; round the ends when wrap is set, else
        // stopping at them. -1 when none can.
        private int Find(int from, int by, bool wrap, bool repair = false)
        {
            int count = _items.Count;
            for (int step = 1; step <= count; step++)
            {
                int at = from + (by * step);
                if (wrap)
                {
                    at = ((at % count) + count) % count;
                }
                else if (at < 0 || at >= count)
                {
                    return -1;
                }

                if (repair ? CanTake(at) : CanChoose(at))
                {
                    return at;
                }
            }

            return -1;
        }

        // The tabs show the key selected: the old tab's state goes off, the new tab's on, and it is scrolled into view.
        private void Select(TKey k, bool has)
        {
            (_current, _hasCurrent) = (k, has);
            _currentPlace.Set(has && _indexOf.TryGetValue(k, out int place) ? place : -1);
            Tab? next = has && _tabs.TryGetValue(k, out Tab? found) ? found : null;
            if (_selectedTab != next)
            {
                _selectedTab?.Selected.Set(false);
                _selectedTab = next;
                if (next is not null)
                {
                    next.Selected.Set(true);
                    _tree.WindowOfPart(List).Focus.BringIntoView(next.Node);
                }
            }

            if (_focusSelected && next is not null)
            {
                _focusSelected = false;
                FocusAfterClose(next.Node);
            }
        }

        // The tab selected after a close takes the focus, unless the focus went elsewhere meanwhile.
        private void FocusAfterClose(NodeHandle node)
        {
            NodeHandle focused = _tree.WindowOfPart(List).Focus.Focused;
            bool lost = !_tree.Nodes.IsAlive(focused) || _tree.IsInSubtree(focused, List);
            if (lost && focused != node && _tree.WindowOfPart(List).Focus.CanFocus(node))
            {
                _ = _tree.WindowOfPart(List).Focus.Focus(node);
            }
        }

        // A tab: the look made from its item's signal, which takes the focus and a press; its state follows the selection, its place,
        // and the number of tabs.
        private Element MakeTab(IReadOnlySignal<T> item, IReadOnlySignal<int> place)
        {
            TKey k = key(item.Get());
            var selectedNow = Signal.Create(_hasCurrent && Keys.Equals(k, _current));
            Func<T, bool>? isEnabled = settings.IsEnabled;
            Func<T, int, int, bool>? reach = Reach;
            bool limited = isEnabled is not null || reach is not null;
            IReadOnlySignal<bool> enabled = limited
                ? Computed.Create(() =>
                    (isEnabled is null || isEnabled(item.Get())) && (reach is null || reach(item.Get(), place.Get(), _currentPlace.Get()))
                )
                : Signal.Create(true);
            IReadOnlySignal<StepState> stepState = StepStates is { } stateOf
                ? Computed.Create(() => stateOf(item.Get()))
                : Signal.Create(StepState.None);
            bool closes = settings.IsClosable is not null && settings.CloseRequested is not null;
            IReadOnlySignal<bool> closable = closes ? Computed.Create(() => settings.IsClosable!(item.Get())) : Signal.Create(false);
            Element? closeButton =
                closes && settings.CloseButton is { } icon ? TabCloseButton(icon(), () => RequestClose(k), closable, selectedNow) : null;
            Element element = look(new TabLook<T>(item, selectedNow, enabled, closable, closeButton), place, stepState).Focusable();
            if (limited)
            {
                _ = element.Disabled(Computed.Create(() => !enabled.Get()));
            }

            var tab = new Tab(k, element.Node, selectedNow);
            _tabs[k] = tab;
            _tabAt[tab.Node] = tab;
            if (closes)
            {
                // The middle button pressed and released on the tab asks for its close (zed's on_aux_click, pane.rs lines 2942 to
                // 2951); the press captures the pointer, so the release comes here wherever it is.
                _ = element
                    .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
                    {
                        if (e.Button == PointerButton.Middle)
                        {
                            _middle = tab;
                        }
                    })
                    .On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent e) => MiddleUp(tab, e));
            }

            if (settings.MoveRequested is not null)
            {
                // A tab that can be chosen is dragged within the strip, with its look made again under the pointer (zed's
                // DraggedTab, pane.rs lines 5055 to 5080); dropped on a tab, it takes that tab's place (pane.rs lines 2983 to 2987).
                if (CanMove(item.Get()))
                {
                    _ = element.DragSource(
                        () => new TabDrag<TKey>(Home ?? this, k),
                        new DragSourceOptions { Preview = () => look(new TabLook<T>(item, selectedNow, enabled, closable, null), place, stepState) }
                    );
                }

                _ = element.DropTarget(
                    new DropTargetOptions<TabDrag<TKey>>
                    {
                        CanDrop = CanDrop,
                        Drop = (in DragEvent<TabDrag<TKey>> e) =>
                        {
                            if (_indexOf.TryGetValue(k, out int place))
                            {
                                DropAt(e.Value.Key, place);
                            }
                        },
                    }
                );
            }

            if (selectedNow.Peek())
            {
                _selectedTab = tab;
                _tree.WindowOfPart(List).Focus.BringIntoView(tab.Node);
            }

            UiTree tree = _tree;
            _ = element.OnClick(() => Choose(tab));
            _ = Effect.Create(() =>
            {
                bool on = selectedNow.Get();
                tree.SetPseudoState(tab.Node, PseudoState.Selected, on);
                tree.SetPartAccessibility(tab.Node, InfoAt(place.Get() + 1, _count.Get(), on, stepState.Get()));
                tree.SetTabStop(tab.Node, on);
            });
            Scope.OnCleanup(() =>
            {
                if (_tabs.TryGetValue(k, out Tab? kept) && kept == tab)
                {
                    _ = _tabs.Remove(k);
                }

                _ = _tabAt.Remove(tab.Node);
                if (_selectedTab == tab)
                {
                    _selectedTab = null;
                }

                if (_middle == tab)
                {
                    _middle = null;
                }
            });
            TabMade?.Invoke(k, element);
            return element;
        }

        // A press: the tab takes the focus and is selected.
        private void Choose(Tab tab)
        {
            if (_tree.WindowOfPart(List).Focus.Focused != tab.Node && _tree.WindowOfPart(List).Focus.CanFocus(tab.Node))
            {
                _ = _tree.WindowOfPart(List).Focus.Focus(tab.Node);
            }

            selected.Set(tab.Key);
        }

        // The arrows, Home, and End, from the focused tab of this strip; a focus elsewhere in it leaves them to its ancestors.
        private void Act(in ActionEvent<TabStripAction> e)
        {
            if (!_tabAt.TryGetValue(e.TargetNode, out Tab? from) || !_indexOf.TryGetValue(from.Key, out int at))
            {
                e.Propagate();
                return;
            }

            // A tab that cannot be chosen is disabled, and a disabled tab loses the focus, so the focused tab can be chosen.
            if (e.Action.Step == TabStep.Select)
            {
                selected.Set(from.Key);
                return;
            }

            if (e.Action.Step == TabStep.Close)
            {
                if (!RequestClose(from.Key))
                {
                    e.Propagate();
                }

                return;
            }

            int found = e.Action.Step switch
            {
                TabStep.Previous => Find(at, -1, wrap: true),
                TabStep.Next => Find(at, 1, wrap: true),
                TabStep.First => Find(-1, 1, wrap: false),
                _ => Find(_items.Count, -1, wrap: false),
            };
            if (found < 0 || !_tabs.TryGetValue(key(_items[found]), out Tab? to))
            {
                return;
            }

            if (_tree.WindowOfPart(List).Focus.Focused != to.Node)
            {
                _ = _tree.WindowOfPart(List).Focus.Focus(to.Node);
            }

            if (!Manual)
            {
                selected.Set(to.Key);
            }
        }

        // The accessibility value of a tab at a place among a number of tabs, selected or not, with its step's state: made once for
        // each place and state while the number and the strings stay, so that a change of the selection or of a step's state, and a
        // move that keeps the number, allocates nothing. A step that is done or in error is described so (design §13.1, round 2's
        // question 9), and a stepper's selected step is its current step (row B5's Q17; design §4.4.1, "Row exceptions").
        private AccessibilityInfo InfoAt(int place, int count, bool on, StepState state)
        {
            PrimitiveStrings? strings = _strings?.Get();
            if (count != _infoCount || !ReferenceEquals(strings, _infoStrings))
            {
                int size = _strings is null ? count : count * 3;
                (_infoCount, _infoStrings, _infoOn, _infoOff) = (count, strings, new AccessibilityInfo?[size], new AccessibilityInfo?[size]);
            }

            AccessibilityInfo?[] infos = on ? _infoOn : _infoOff;
            int slot = _strings is null ? place - 1 : ((int)state * count) + place - 1;
            return infos[slot] ??= new AccessibilityInfo
            {
                Role = SemanticsRole.TabItem,
                States = on ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                PositionInSet = place,
                Current = on && IsStepper ? SemanticsCurrent.Step : SemanticsCurrent.None,
                Description = state switch
                {
                    StepState.Completed => strings!.StepCompletedDescription,
                    StepState.Error => strings!.StepErrorDescription,
                    _ => null,
                },
            };
        }

        // The middle button up: a close is asked when it went down on the same tab and comes up over it.
        private void MiddleUp(Tab tab, in PointerEvent e)
        {
            if (e.Button != PointerButton.Middle)
            {
                return;
            }

            bool same = _middle == tab;
            _middle = null;
            Vector2 at = e.LocalPosition;
            Rect rect = _tree.Nodes.GetRef(tab.Node).Layout.Rect;
            if (same && at.X >= 0 && at.Y >= 0 && at.X < rect.Width && at.Y < rect.Height)
            {
                _ = RequestClose(tab.Key);
            }
        }

        // A button that scrolls the tabs by a step while held: no Tab stop, no node in the accessibility tree, the focus kept where it
        // is on a press (WinUI's TabView.xaml lines 158 and 164), shown only while the tabs overflow, and disabled at its end.
        private Element ScrollButton(Func<ScrollButtonLook, Element> content, ScrollDirection direction)
        {
            bool back = direction == ScrollDirection.Backward;
            Computed<bool> enabled = Computed.Create(() =>
            {
                float offset = Along(_scroll.Offset.Get());
                float max = Along(_scroll.MaxOffset.Get());
                return back ? offset > EndThreshold : max - offset > EndThreshold;
            });
            Computed<bool> overflows = Computed.Create(() => Along(_scroll.MaxOffset.Get()) > 0);
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            Element button = RepeatButton(
                    content(new ScrollButtonLook(direction, enabled)),
                    () => ScrollBy(back ? -ScrollStep : ScrollStep),
                    ScrollRepeat
                )
                .TabStop(false)
                .KeepsFocusOnPress()
                .Disabled(Computed.Create(() => !enabled.Get()))
                .Tooltip(() => Elements.Text(() => back ? strings.Get().TabScrollBackwardTooltip : strings.Get().TabScrollForwardTooltip));
            UiTree tree = button.Tree!;
            NodeHandle node = button.Node;
            tree.SetPartAccessibility(node, Roles.Excluded);
            _ = Effect.Create(() =>
            {
                bool shown = overflows.Get();
                LayoutStyle style = tree.WrittenStyleOf(node);
                if (style.Hidden == shown)
                {
                    tree.SetStyle(node, style with { Hidden = !shown });
                }
            });
            return button;
        }

        private float Along(Vector2 value) => Horizontal ? value.X : value.Y;

        private void ScrollBy(float by)
        {
            Vector2 offset = _scroll.OffsetValue;
            Vector2 max = _scroll.MaxOffsetValue;
            _scroll.ScrollTo(
                Horizontal ? new Vector2(Math.Clamp(offset.X + by, 0, max.X), offset.Y) : new Vector2(offset.X, Math.Clamp(offset.Y + by, 0, max.Y))
            );
        }

        // A tab made: its key, its node, and its selected signal.
        private sealed class Tab(TKey key, NodeHandle node, Signal<bool> selected)
        {
            public TKey Key { get; } = key;

            public NodeHandle Node { get; } = node;

            public Signal<bool> Selected { get; } = selected;
        }
    }
}
