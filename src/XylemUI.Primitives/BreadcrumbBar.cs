using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// What a theme lays on the parts a breadcrumb bar makes itself (design §13.1, "The navigation group", "BreadcrumbBar").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Ellipsis">Takes the node of the "…" button.</param>
/// <param name="ListItem">Makes the look of an item of the "…" button's list, in place of the bar's.</param>
/// <param name="List">Takes the "…" button's list, whose children are its items.</param>
/// <param name="Panel">Takes the box of the flyout that holds the list.</param>
internal sealed record BreadcrumbBarDress<T>(
    Action<Element> Ellipsis,
    Func<BreadcrumbItemLook<T>, Element> ListItem,
    Action<Element> List,
    Action<Element> Panel
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "BreadcrumbBarDress";
        }

        var text = RecordText.Begin("BreadcrumbBarDress");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The breadcrumb bar (design §13.1, "The navigation group", "BreadcrumbBar").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a breadcrumb bar (design §13.1, "The navigation group", "BreadcrumbBar"; WinUI's BreadcrumbBar): a row of an item for
    /// each place of the path, the root first, after a "…" button. The items that do not fit are hidden from the root on, the root
    /// among them, and the last item, the current page, is always shown (<see cref="ElementExtensions.OverflowItems"/> from
    /// <see cref="OverflowFrom.Start"/>); the "…" button shows while an item is hidden, and opens a list below it of the hidden
    /// items, the one nearest the current page first (<see cref="OverflowList(Element, Signal{bool}, Func{Element}, OverflowListOptions?)"/>).
    /// An item is found by its place: when the items change, the item at a place keeps its node and its focus, and its look's
    /// <see cref="BreadcrumbItemLook{T}.Item"/> takes the new item. A press, Enter, and Space on an item, the last one too, call
    /// <paramref name="onItemClick"/> with the item and its place; on an item of the list, they close the list first. Tab stops once
    /// in the bar: coming from outside it, at the "…" button while it shows, else at the first item shown; the left and the right
    /// arrows move the focus to the button or the item before or after that is shown, and stop at the ends, where the key goes on
    /// to the ancestors (<see cref="BreadcrumbBarActions"/>, <see cref="PrimitiveKeyBindings.BreadcrumbBarContext"/>). Assistive
    /// technology reads the bar as a navigation landmark, each item as a button named by its content, the last as the current page,
    /// and the "…" button as a button named "More" in the window's language that opens and closes; the separators are not read. It
    /// has no look: <paramref name="item"/> makes each item's look, which is the item's node, and <paramref name="options"/> the
    /// button's content and the separators.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items, the root first and the current page last.</param>
    /// <param name="item">Makes the look of an item, in the bar and in the "…" button's list: a node of the current tree with no
    /// parent, which the bar makes a button that takes the focus.</param>
    /// <param name="onItemClick">What a click of an item runs, with the item and its place from 0 (WinUI's ItemClicked, whose
    /// arguments are the item and its index).</param>
    /// <param name="options">The "…" button's content and the separators; the text "…" and no separator when
    /// <see langword="null"/>.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element BreadcrumbBar<T>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<BreadcrumbItemLook<T>, Element> item,
        Action<T, int> onItemClick,
        BreadcrumbBarOptions? options = null
    ) => BreadcrumbBar(items, item, onItemClick, options, dress: null);

    /// <summary>
    /// Makes a breadcrumb bar whose own parts <paramref name="dress"/> lays a look on.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items, the root first and the current page last.</param>
    /// <param name="item">Makes the look of an item of the bar.</param>
    /// <param name="onItemClick">What a click of an item runs.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <param name="dress">What a theme lays on the bar's own parts; <see langword="null"/> for none.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    internal static Element BreadcrumbBar<T>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<BreadcrumbItemLook<T>, Element> item,
        Action<T, int> onItemClick,
        BreadcrumbBarOptions? options,
        BreadcrumbBarDress<T>? dress
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(onItemClick);
        RequireScope(nameof(BreadcrumbBar));
        UiTree tree = UiWindow.Current?.Tree
            ?? throw new InvalidOperationException("BreadcrumbBar is made while a window's root function runs; no window is current.");
        return new BreadcrumbBarState<T>(tree, items, item, onItemClick, options ?? new BreadcrumbBarOptions(), dress).Build();
    }

    /// <summary>
    /// One breadcrumb bar: its box, the nodes of its "…" button and of its items' buttons by place, and the button the focus is on
    /// while it is in the bar.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="tree">The tree the bar is made in.</param>
    /// <param name="items">The items.</param>
    /// <param name="look">Makes the look of an item.</param>
    /// <param name="onItemClick">What a click of an item runs.</param>
    /// <param name="options">The settings.</param>
    /// <param name="dress">What a theme lays on the bar's own parts.</param>
    private sealed class BreadcrumbBarState<T>(
        UiTree tree,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<BreadcrumbItemLook<T>, Element> look,
        Action<T, int> onItemClick,
        BreadcrumbBarOptions options,
        BreadcrumbBarDress<T>? dress
    )
    {
        // WinUI names the bar's landmark Navigation (BreadcrumbBar.xaml line 329) and gives it no name.
        private static readonly AccessibilityInfo BarInfo = new() { Role = SemanticsRole.Navigation };

        // The last item is the current page (design §13.1, the table of roles, Q14).
        private static readonly AccessibilityInfo CurrentInfo = Roles.Button with { Current = SemanticsCurrent.Page };

        // WinUI's chevron is Raw (BreadcrumbBar.xaml lines 313 and 314), and Fluent v9's divider aria-hidden
        // (react-breadcrumb's useBreadcrumbDivider.tsx, the root li).
        private static readonly AccessibilityInfo SeparatorInfo = new() { Excluded = true };

        // The "…" button's list below it, centered on it (WinUI's flyout at FlyoutPlacementMode::Bottom, BreadcrumbBarItem.cpp line
        // 522; the owner's answer to question C5 on PR #1494). Without room below it flips above, and it slides into the window
        // sideways, as WinUI's popup falls back from Bottom to Top and shifts into the window.
        private static readonly OverflowListOptions ListOptions = new() { Placement = new PopupPlacement(PopupAnchor.Bottom, PopupAnchor.Bottom) };

        private readonly OverflowState _overflow = new();

        // The buttons of the items, by their places.
        private readonly List<NodeHandle> _buttons = [];
        private readonly Signal<bool> _listOpen = Signal.Create(false);
        private readonly Signal<bool> _notCurrent = Signal.Create(false);
        private readonly IReadOnlySignal<PrimitiveStrings> _strings = PrimitiveStrings.Use();
        private NodeHandle _bar;
        private NodeHandle _ellipsis;

        // The button that has the focus while the focus is in the bar, Tab's stop then; none while the focus is outside.
        private NodeHandle _focused;

        public Element Build()
        {
            Computed<IReadOnlyList<Entry>> entries = Computed.Create<IReadOnlyList<Entry>>(() => Entries(items.Get()));
            Element bar = Row().For(entries, static e => e.Index, Render).OverflowItems(_overflow, OverflowFrom.Start).MinWidth(0);
            _bar = bar.Node;
            tree.SetPartAccessibility(_bar, BarInfo);
            _ = Effect.Create(ShowStops);
            return bar.PartKeyContext(PrimitiveKeyBindings.BreadcrumbBarContext)
                .OnActionsOf<BreadcrumbBarAction>(Act)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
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

        // The entries of the box: the "…" button first, as WinUI's is the repeater's element 0 (BreadcrumbLayout.cpp line 51), then
        // the items by their places.
        private static Entry[] Entries(IReadOnlyList<T> list)
        {
            var entries = new Entry[list.Count + 1];
            entries[0] = new Entry(-1, default!);
            for (int i = 0; i < list.Count; i++)
            {
                entries[i + 1] = new Entry(i, list[i]);
            }

            return entries;
        }

        private Element Render(IReadOnlySignal<Entry> entry)
        {
            int index = Untracked(entry).Index;
            return index < 0 ? EllipsisSlot() : ItemSlot(entry, index);
        }

        // An item and its separator: the look is a button that clicks the item at its place, read as the current page while it is
        // the last, when the box keeps it and the separator hides (WinUI's LastItem state collapses the chevron, BreadcrumbBar.xaml
        // line 90).
        private Element ItemSlot(IReadOnlySignal<Entry> entry, int index)
        {
            Computed<T> item = Computed.Create(() => entry.Get().Item);
            Computed<bool> isCurrent = Computed.Create(() => index == items.Get().Count - 1);
            Element button = look(new BreadcrumbItemLook<T>(item, isCurrent));
            NodeHandle node = button.Node;
            UiTree at = tree;
            _ = Effect.Create(() => at.SetPartAccessibility(node, isCurrent.Get() ? CurrentInfo : Roles.Button));
            button = AsButton(button, () => onItemClick(Untracked(item), index));
            Keep(index, node);
            return Slot(button, isCurrent).OverflowKeep(isCurrent);
        }

        // The "…" button and its separator: the box's overflow button, which opens the list of the hidden items.
        private Element EllipsisSlot()
        {
            Element button = Box(options.EllipsisIcon?.Invoke() ?? Elements.Text("…")).OverflowList(_listOpen, List, ListOptions, dress?.Panel);
            dress?.Ellipsis(button);
            _ellipsis = button.Node;
            UiTree at = tree;
            NodeHandle node = _ellipsis;
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            _ = Effect.Create(() => at.SetPartAccessibility(node, Roles.Button with { Name = strings.Get().MoreButtonTooltip }));
            button = button.Tooltip(() => Elements.Text(() => strings.Get().MoreButtonTooltip));
            return Slot(button, null).OverflowButton();
        }

        // A look made a button: it takes the focus, an access text in it clicks it, and Enter and Space click it.
        private Element AsButton(Element button, Action click)
        {
            NodeHandle node = button.Node;
            button = button.Focusable().OnClick(click);
            RegisterHost(tree, node, ButtonHost.Instance);
            return WithButtonKeys(button, acceptsEnter: true);
        }

        // A button and the separator after it, hidden while the button's item is the last.
        private Element Slot(Element button, Computed<bool>? last)
        {
            if (options.Separator is not { } make)
            {
                return Row(button);
            }

            Element separator = make();
            NodeHandle node = separator.Node;
            UiTree at = tree;
            at.SetPartAccessibility(node, SeparatorInfo);
            if (last is not null)
            {
                _ = Effect.Create(() => SetHidden(at, node, last.Get()));
            }

            return Row(button, separator);
        }

        // Keeps the button of the item at a place, until its row goes.
        private void Keep(int index, NodeHandle node)
        {
            while (_buttons.Count <= index)
            {
                _buttons.Add(default);
            }

            _buttons[index] = node;
            Scope.OnCleanup(() =>
            {
                if (index < _buttons.Count && _buttons[index] == node)
                {
                    _buttons[index] = default;
                    while (_buttons.Count > 0 && _buttons[^1].IsNone)
                    {
                        _buttons.RemoveAt(_buttons.Count - 1);
                    }
                }
            });
        }

        // The "…" button's list, made each time it opens: the items the box hides, the one nearest the current page first (WinUI's
        // CloneEllipsisItemSource reverses them, BreadcrumbBarItem.cpp lines 279 to 299). A click of one closes the list and clicks
        // the item (OnClickEvent, lines 712 to 734).
        private Element List()
        {
            IReadOnlyList<T> list = Untracked(items);
            int hidden = Math.Min(_overflow.HiddenCountValue, list.Count);
            var entries = new Element[hidden];
            for (int k = 0; k < hidden; k++)
            {
                int index = hidden - 1 - k;
                T value = list[index];
                var view = new BreadcrumbItemLook<T>(Signal.Create(value), _notCurrent);
                Element entry = dress?.ListItem(view) ?? look(view);
                entries[k] = AsButton(entry, () =>
                {
                    _listOpen.Set(false);
                    onItemClick(value, index);
                });
            }

            Element column = Column(entries);
            dress?.List(column);
            return column;
        }

        // The node of a stop: the "…" button at 0, then the items' buttons.
        private NodeHandle StopAt(int stop) => stop == 0 ? _ellipsis : _buttons[stop - 1];

        private int StopCount => _buttons.Count + 1;

        // The stop of a node, or -1 when it is none.
        private int StopOf(NodeHandle node)
        {
            if (node.IsNone)
            {
                return -1;
            }

            if (node == _ellipsis)
            {
                return 0;
            }

            int at = _buttons.IndexOf(node);
            return at < 0 ? -1 : at + 1;
        }

        private bool IsStop(NodeHandle node) => !node.IsNone && tree.Nodes.IsAlive(node) && IsEnabledByMarks(tree, node) && IsShown(tree, node);

        // Tab stops at the button the focus is on while it is in the bar; coming from outside, at the "…" button while it shows,
        // else at the first item shown (WinUI's OnGettingFocus sets the focused index to 0 or 1, BreadcrumbBar.cpp lines 370 to
        // 391). It runs again when the nodes that can take the focus change, the hidden ones and the rows among them.
        private void ShowStops()
        {
            tree.WindowOfPart(_bar).Actions.TrackOrder();
            SetStops();
        }

        private void SetStops()
        {
            NodeHandle stop = IsStop(_focused) ? _focused : default;
            for (int k = 0; stop.IsNone && k < StopCount; k++)
            {
                if (IsStop(StopAt(k)))
                {
                    stop = StopAt(k);
                }
            }

            for (int k = 0; k < StopCount; k++)
            {
                NodeHandle node = StopAt(k);
                if (!node.IsNone && tree.Nodes.IsAlive(node))
                {
                    tree.SetTabStop(node, node == stop || stop.IsNone);
                }
            }
        }

        // The focus came to a button of the bar: Tab stops there while the focus stays, so that Shift+Tab leaves the bar.
        private void FocusIn(in FocusEvent e)
        {
            if (StopOf(e.TargetNode) >= 0 && e.TargetNode != _focused)
            {
                _focused = e.TargetNode;
                SetStops();
            }
        }

        // The focus left the bar: Tab coming back stops at the "…" button or the first item shown again.
        private void FocusOut(in FocusEvent e)
        {
            NodeHandle now = tree.WindowOfPart(_bar).Focus.Focused;
            if (!_focused.IsNone && (!tree.Nodes.IsAlive(now) || !IsWithin(tree, now, _bar)))
            {
                _focused = default;
                SetStops();
            }
        }

        // The arrows, from a focused button of the bar: to the stop before or after that can take the focus, the hidden ones passed;
        // past an end, the key goes on to the ancestors (WinUI's MoveFocus, BreadcrumbBar.cpp lines 427 to 460).
        private void Act(in ActionEvent<BreadcrumbBarAction> e)
        {
            int at = StopOf(e.TargetNode);
            if (at >= 0)
            {
                int by = e.Action.Forward ? 1 : -1;
                for (int k = at + by; k >= 0 && k < StopCount; k += by)
                {
                    NodeHandle next = StopAt(k);
                    if (!next.IsNone && tree.WindowOfPart(_bar).Focus.CanFocus(next))
                    {
                        _ = tree.WindowOfPart(_bar).Focus.Focus(next);
                        return;
                    }
                }
            }

            e.Propagate();
        }

        // An entry of the box by its place: the "…" button at -1, else the item at that place.
        private readonly struct Entry(int index, T item) : IEquatable<Entry>
        {
            public int Index { get; } = index;

            public T Item { get; } = item;

            public bool Equals(Entry other) => Index == other.Index && EqualityComparer<T>.Default.Equals(Item, other.Item);

            public override bool Equals(object? obj) => obj is Entry other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(Index, Item);
        }
    }
}
