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
    /// the focus to the tab before or after that can be chosen, round the ends, and select it; Home and End go to the first and the
    /// last such tab. Enter and Space go on to the ancestors. The selected tab is scrolled into view when the tabs overflow, and
    /// with <see cref="TabStripOptions{T}.ScrollButton"/> two buttons scroll them. Assistive technology reads a set of tabs that
    /// requires a selection, and each tab with its place in the set. The strip has no look.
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
        return new TabStripState<T, TKey>(items, key, selected, tab, options ?? new TabStripOptions<T>()).Build(null);
    }

    /// <summary>
    /// One tab strip: its tabs by key and by node, the key it selected last, and the list it was selected in.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="selected">The key of the selected tab.</param>
    /// <param name="look">Makes the look of a tab.</param>
    /// <param name="settings">The settings.</param>
    internal sealed class TabStripState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, Element> look,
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
        private readonly ScrollState _scroll = new();
        private UiTree _tree = null!;
        private IReadOnlyList<T> _items = [];

        // The key the strip selected last, which is in _items, and its tab once made.
        private TKey _current = default!;
        private bool _hasCurrent;
        private Tab? _selectedTab;

        /// <summary>
        /// Gets the node that holds the tabs, whose role is the set of tabs.
        /// </summary>
        public NodeHandle List { get; private set; }

        /// <summary>
        /// Gets or sets what is told of each tab made, with its key: a set of tabs names its panel by it.
        /// </summary>
        public Action<TKey, Element>? TabMade { get; set; }

        private bool Horizontal => settings.Orientation == SemanticsOrientation.Horizontal;

        /// <summary>
        /// Makes the strip's nodes.
        /// </summary>
        /// <param name="tabMade">What is told of each tab made; <see langword="null"/> for nothing.</param>
        /// <returns>The strip.</returns>
        public Element Build(Action<TKey, Element>? tabMade)
        {
            TabMade = tabMade;
            Element list = Horizontal ? Row() : Column();
            (_tree, List) = (list.Tree!, list.Node);
            _ = Effect.Create(Sync);
            _ = list.For(items, key, MakeTab);

            // The number of tabs is on the strip's node, where assistive technology reads each tab's count (design §4.4.1, "The count
            // on the container"; the owner's decision, https://github.com/YUKIKEDA/XylemUI/pull/1238#issuecomment-7645138225); it changes only
            // with the items.
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(
                    List,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Tab,
                        States = SemanticsStates.Required,
                        Orientation = settings.Orientation,
                        SizeOfSet = _count.Get(),
                    }
                )
            );
            _ = list.PartKeyContext(
                    Horizontal
                        ? PrimitiveKeyBindings.TabStripContext + " " + PrimitiveKeyBindings.HorizontalContext
                        : PrimitiveKeyBindings.TabStripContext
                )
                .OnActionsOf<TabStripAction>(Act);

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

            return Horizontal ? Row([.. parts]) : Column([.. parts]);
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
        /// Gets the node of the selected tab, or none before it is made.
        /// </summary>
        /// <returns>The node.</returns>
        public NodeHandle SelectedNode() => _selectedTab?.Node ?? default;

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
            }

            if (list.Count == 0)
            {
                // Nothing to select: the signal stays, and the key of a removed tab is not the one selected last any more.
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
                replacement = Find(-1, 1, wrap: false);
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
                    if (_indexOf.TryGetValue(key(old[i]), out int now) && (pass == 1 || CanChoose(now)))
                    {
                        return now;
                    }
                }

                for (int i = place - 1; i >= 0; i--)
                {
                    if (_indexOf.TryGetValue(key(old[i]), out int now) && (pass == 1 || CanChoose(now)))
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

        // Whether the item at an index can be chosen: by the app's function, and, once its tab is made, by the tab's marks (an
        // ancestor disabled, the tab hidden).
        private bool CanChoose(int index)
        {
            T item = _items[index];
            if (settings.IsEnabled is { } enabled && !enabled(item))
            {
                return false;
            }

            return !_tabs.TryGetValue(key(item), out Tab? tab) || IsEnabledByMarks(_tree, tab.Node);
        }

        // The index of the item that can be chosen from an index by a step, past the others; round the ends when wrap is set, else
        // stopping at them. -1 when none can.
        private int Find(int from, int by, bool wrap)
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

                if (CanChoose(at))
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
            Tab? next = has && _tabs.TryGetValue(k, out Tab? found) ? found : null;
            if (_selectedTab == next)
            {
                return;
            }

            _selectedTab?.Selected.Set(false);
            _selectedTab = next;
            if (next is not null)
            {
                next.Selected.Set(true);
                _tree.Focus.BringIntoView(next.Node);
            }
        }

        // A tab: the look made from its item's signal, which takes the focus and a press; its state follows the selection, its place,
        // and the number of tabs.
        private Element MakeTab(IReadOnlySignal<T> item, IReadOnlySignal<int> place)
        {
            TKey k = key(item.Get());
            var selectedNow = Signal.Create(_hasCurrent && Keys.Equals(k, _current));
            IReadOnlySignal<bool> enabled = settings.IsEnabled is { } isEnabled ? Computed.Create(() => isEnabled(item.Get())) : Signal.Create(true);
            Element element = look(new TabLook<T>(item, selectedNow, enabled)).Focusable();
            if (settings.IsEnabled is not null)
            {
                _ = element.Disabled(Computed.Create(() => !enabled.Get()));
            }

            var tab = new Tab(k, element.Node, selectedNow);
            _tabs[k] = tab;
            _tabAt[tab.Node] = tab;
            if (selectedNow.Peek())
            {
                _selectedTab = tab;
                _tree.Focus.BringIntoView(tab.Node);
            }

            UiTree tree = _tree;
            _ = element.OnClick(() => Choose(tab));
            _ = Effect.Create(() =>
            {
                bool on = selectedNow.Get();
                tab.Write(place.Get() + 1);
                tree.SetPseudoState(tab.Node, PseudoState.Selected, on);
                tree.SetPartAccessibility(tab.Node, on ? tab.On! : tab.Off!);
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
            });
            TabMade?.Invoke(k, element);
            return element;
        }

        // A press: the tab takes the focus and is selected.
        private void Choose(Tab tab)
        {
            if (_tree.Focus.Focused != tab.Node && _tree.Focus.CanFocus(tab.Node))
            {
                _ = _tree.Focus.Focus(tab.Node);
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

            if (_tree.Focus.Focused != to.Node)
            {
                _ = _tree.Focus.Focus(to.Node);
            }

            selected.Set(to.Key);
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
                LayoutStyle style = tree.Nodes.GetRef(node).Layout.Style;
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

        // A tab made: its key, its node, its selected signal, and its two accessibility values for its place.
        private sealed class Tab(TKey key, NodeHandle node, Signal<bool> selected)
        {
            private int _place;

            public TKey Key { get; } = key;

            public NodeHandle Node { get; } = node;

            public Signal<bool> Selected { get; } = selected;

            public AccessibilityInfo? On { get; private set; }

            public AccessibilityInfo? Off { get; private set; }

            // Makes the two values again only when the place changed, so that a change of the selection allocates nothing.
            public void Write(int place)
            {
                if (On is not null && place == _place)
                {
                    return;
                }

                _place = place;
                On = new AccessibilityInfo
                {
                    Role = SemanticsRole.TabItem,
                    States = SemanticsStates.Selected,
                    PositionInSet = place,
                };
                Off = new AccessibilityInfo { Role = SemanticsRole.TabItem, PositionInSet = place };
            }
        }
    }
}
