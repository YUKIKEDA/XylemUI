using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// What a theme lays on the nodes of a command bar once they are made (design §13.1, "The menu and toolbar group", "CommandBar"):
/// the nodes that take the states, the keys, and the roles, around the looks the options made.
/// </summary>
/// <param name="Bar">Takes the node of a button or a toggle of the bar, the look the options made in it, and the item;
/// <see langword="null"/> for none.</param>
/// <param name="Menu">Takes the node of a button or a toggle of the "More" menu, the look the options made in it, and the item;
/// <see langword="null"/> for none.</param>
/// <param name="More">Takes the "More" button's node and the look the options made in it; <see langword="null"/> for none.</param>
internal sealed record CommandBarDress(
    Action<Element, Element, CommandBarItem>? Bar,
    Action<Element, Element, CommandBarItem>? Menu,
    Action<Element, Element>? More
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarDress";
        }

        var text = RecordText.Begin("CommandBarDress");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The command bar (design §13.1, "The menu and toolbar group", "CommandBar").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a command bar (design §13.1, "The menu and toolbar group", "CommandBar"): a row, or a column when
    /// <see cref="CommandBarOptions.Vertical"/> is set, of the primary items, then a "More" button that opens a menu below it, or to
    /// its right in a column. The primary items that do not fit are hidden in the bar, the lowest
    /// <see cref="CommandBarItem.OverflowPriority"/> first (<see cref="ElementExtensions.OverflowItems"/>), and shown in the menu in
    /// the bar's order; a line follows them when there are secondary items, which the menu always shows. The "More" button shows
    /// while the menu has an item. A separator shows only between two items shown, in the bar and in the menu, and a
    /// <see cref="CommandBarContent"/> shows in the bar only. Tab stops at the bar once: at the item focused last, else at the first
    /// enabled one; the arrows along the bar (left and right, or up and down) move the focus between the buttons, the toggles, and
    /// the "More" button, past the hidden and the disabled ones and round the ends. A press on an item keeps the focus where it was,
    /// so that an item that names an action reads and dispatches it at the focused node; while the focus is in the bar, at the node
    /// the focus came to the bar from. Enter and Space choose an item; Down, Up, Enter, and Space open the menu from the "More"
    /// button, Up with its last item focused. Assistive technology reads a toolbar of buttons, toggles as buttons that can be
    /// checked, separators, and a "More" button named and described as "More" in the window's language that opens and closes; the
    /// menu's items are menu items, the toggles check items. It has no look: <paramref name="options"/> makes the items' looks.
    /// </summary>
    /// <param name="primary">The primary items, in the bar's order.</param>
    /// <param name="secondary">The secondary items, which the "More" menu always shows; <see langword="null"/> for none. A
    /// <see cref="CommandBarContent"/> is not one.</param>
    /// <param name="options">The orientation, the end the items are hidden from, and the looks; a row with the labels as text when
    /// <see langword="null"/>.</param>
    /// <returns>The command bar.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>, a secondary item is a <see cref="CommandBarContent"/>, or
    /// a content is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="CommandBarOptions.From"/> is not a value of
    /// <see cref="OverflowFrom"/>.</exception>
    public static Element CommandBar(
        IReadOnlyList<CommandBarItem> primary,
        IReadOnlyList<CommandBarItem>? secondary = null,
        CommandBarOptions? options = null
    ) => CommandBar(primary, secondary, options, dress: null);

    /// <summary>
    /// Makes a command bar and gives its nodes to <paramref name="dress"/> once they are made: the theme lays its look on the nodes
    /// that take the states (design §13.1, "The menu and toolbar group", "Theme").
    /// </summary>
    /// <param name="primary">The primary items.</param>
    /// <param name="secondary">The secondary items.</param>
    /// <param name="options">The settings.</param>
    /// <param name="dress">Takes the nodes; <see langword="null"/> for none.</param>
    /// <returns>The command bar.</returns>
    internal static Element CommandBar(
        IReadOnlyList<CommandBarItem> primary,
        IReadOnlyList<CommandBarItem>? secondary,
        CommandBarOptions? options,
        CommandBarDress? dress
    )
    {
        IReadOnlyList<CommandBarItem> second = CheckCommandBarItems(primary, secondary);
        CommandBarOptions settings = options ?? new CommandBarOptions();
        if ((uint)settings.From > (uint)OverflowFrom.Start)
        {
            throw new ArgumentOutOfRangeException(nameof(options), settings.From, "The end is a value of OverflowFrom.");
        }

        RequireScope(nameof(CommandBar));
        return new CommandBarState(primary, second, settings, dress).Build();
    }

    // Checks the items of a command bar or a command bar flyout; returns the secondary ones, none for null.
    private static IReadOnlyList<CommandBarItem> CheckCommandBarItems(IReadOnlyList<CommandBarItem> primary, IReadOnlyList<CommandBarItem>? secondary)
    {
        ArgumentNullException.ThrowIfNull(primary);
        IReadOnlyList<CommandBarItem> second = secondary ?? [];
        for (int i = 0; i < primary.Count; i++)
        {
            if (primary[i] is null)
            {
                throw new ArgumentException("A command bar's items are not null.", nameof(primary));
            }
        }

        for (int i = 0; i < second.Count; i++)
        {
            if (second[i] is null or CommandBarContent)
            {
                throw new ArgumentException("A command bar's secondary items are buttons, toggles, and separators.", nameof(secondary));
            }
        }

        return second;
    }

    // The look of an item when the options give none: the icon, when it has one, and the label, in a row.
    private static Element PlainLook(CommandBarView view) =>
        view.Icon is { } icon ? Row(icon(), Elements.Text(view.Label)) : Row(Elements.Text(view.Label));

    // Shows or hides a node by its layout style.
    private static void SetHidden(UiTree tree, NodeHandle node, bool hidden)
    {
        if (!tree.Nodes.IsAlive(node))
        {
            return;
        }

        LayoutStyle style = tree.WrittenStyleOf(node);
        if (style.Hidden != hidden)
        {
            tree.SetStyle(node, style with { Hidden = hidden });
        }
    }

    // Whether a node is the other node or below it.
    private static bool IsWithin(UiTree tree, NodeHandle node, NodeHandle ancestor)
    {
        for (NodeHandle at = node; !at.IsNone && tree.Nodes.IsAlive(at); at = tree.Nodes.GetRef(at).Parent)
        {
            if (at == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // One command bar: its nodes, the stops of its arrows, the node its actions start from, and its "More" menu; or the bar and the
    // list of one opening of a command bar flyout (CommandBarFlyout.cs).
    private sealed partial class CommandBarState
    {
        private readonly IReadOnlyList<CommandBarItem> _primary;
        private readonly IReadOnlyList<CommandBarItem> _secondary;
        private readonly CommandBarOptions _options;
        private readonly CommandBarDress? _dress;
        private readonly OverflowItemState[] _hidden;

        // The parts of a command bar flyout's opening; null for a command bar.
        private readonly FlyoutParts? _flyout;

        // The buttons and the toggles of the bar, in its order, and the "More" button last: the stops of the arrows.
        private readonly List<NodeHandle> _stops = [];

        // The stop focused last: Tab stops there (APG's toolbar; Fluent v9's memorizeCurrent).
        private readonly Signal<int> _lastFocused = Signal.Create(-1);
        private readonly Signal<bool> _menuOpen = Signal.Create(false);
        private readonly IReadOnlySignal<PrimitiveStrings> _strings = PrimitiveStrings.Use();
        private UiTree _tree = null!;
        private NodeHandle _bar;
        private NodeHandle _more;
        private PopupBlock _menu = null!;
        private NodeHandle _panel;
        private bool _openLast;

        // The look the options made last, which the theme's dress takes with its node.
        private Element _look;

        // The node the focus came to the bar from, where the actions of the items are read and dispatched while the focus is in it.
        private NodeHandle _context;

        public CommandBarState(
            IReadOnlyList<CommandBarItem> primary,
            IReadOnlyList<CommandBarItem> secondary,
            CommandBarOptions options,
            CommandBarDress? dress,
            FlyoutParts? flyout = null
        )
        {
            (_primary, _secondary, _options, _dress, _flyout) = (primary, secondary, options, dress, flyout);
            _hidden = new OverflowItemState[primary.Count];
        }

        // Where a button of the bar is made.
        private CommandBarPlace BarPlace => _flyout is null ? CommandBarPlace.Bar : CommandBarPlace.FlyoutBar;

        // The window of the bar. Its items read it while they are made, before the bar's node is: a flyout's are in the window of its
        // anchor then, and a bar's in the window being built.
        private UiWindow Window =>
            !_bar.IsNone ? _tree.WindowOf(_bar)
            : _flyout is { } flyout ? _tree.WindowOf(flyout.Anchor)
            : _tree.MainWindow;

        public Element Build()
        {
            // The tree first: the items that name an action read their context while they are made.
            _tree = UiTree.Current
                ?? throw new InvalidOperationException("CommandBar is made while a window's root function runs; no tree is current.");

            // A flyout's items start their actions from the node focused when it opens, which a standard flyout takes the focus from
            // only once its content is made; the items read it while they are made.
            if (_flyout is not null)
            {
                _context = Window.Focus.Focused;
            }

            var children = new Element[_primary.Count + 1];
            for (int i = 0; i < _primary.Count; i++)
            {
                CommandBarItem item = _primary[i];
                Element node = item switch
                {
                    CommandBarButton button => BarButton(button),
                    CommandBarToggle toggle => BarToggle(toggle),
                    CommandBarSeparator => BarSeparator(),
                    CommandBarContent content => Box(content.Content()),
                    _ => throw new ArgumentException("The item is not one of the four kinds of CommandBarItem.", nameof(item)),
                };

                _hidden[i] = new OverflowItemState();
                node = node.OverflowPriority(item.OverflowPriority).OverflowItem(_hidden[i]);
                if (item.OverflowKeep is { } keep)
                {
                    node = node.OverflowKeep(keep);
                }

                if (item is not (CommandBarSeparator or CommandBarContent))
                {
                    _dress?.Bar?.Invoke(node, _look, item);
                }

                children[i] = node;
            }

            // A flyout's bar hides the items that do not fit from its end and its list shows them, as WinUI's flyout bar overflows
            // dynamically (CommandBarFlyout_themeresources.xaml line 641, IsDynamicOverflowEnabled True).
            if (_flyout is not null)
            {
                children[^1] = FlyoutMoreButton();
                return FlyoutContent(Row(children).OverflowItems(new OverflowState(), OverflowFrom.End));
            }

            children[^1] = MoreButton();
            Element bar = (_options.Vertical ? Column(children) : Row(children)).OverflowItems(new OverflowState(), _options.From);
            _bar = bar.Node;
            _tree.SetPartAccessibility(_bar, _options.Vertical ? Roles.VerticalToolbar : Roles.HorizontalToolbar);
            _ = Effect.Create(() => ShowStops(_stops, _lastFocused));
            return bar.PartKeyContext(_options.Vertical ? PrimitiveKeyBindings.VerticalCommandBarContext : PrimitiveKeyBindings.CommandBarContext)
                .OnActionsOf<CommandBarAction>(Act)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn);
        }

        // The node an item's action starts from: the focused node, or, while the focus is in the bar, the node it came from; in a
        // flyout, the node the focus was on when it opened.
        private NodeHandle Context()
        {
            if (_flyout is not null)
            {
                return _tree.Nodes.IsAlive(_context) ? _context : Window.Focus.NoFocusTarget;
            }

            NodeHandle focused = Window.Focus.Focused;
            if (!_tree.Nodes.IsAlive(focused) || !IsWithin(_tree, focused, _bar))
            {
                return Window.Focus.KeyTarget;
            }

            return _tree.Nodes.IsAlive(_context) ? _context : Window.Focus.NoFocusTarget;
        }

        // A button of the bar: it takes the focus from the keys only, and runs or dispatches on a click.
        private Element BarButton(CommandBarButton item)
        {
            _look = (_options.Button ?? PlainLook)(new CommandBarView(BarPlace, item.Label, item.Icon, null, null));
            Element button = Box(_look);
            UiTree tree = button.Tree!;
            if (item.Action is { } action)
            {
                var bar = new BarAction(this, action);
                _ = button.Disabled(Computed.Create(bar.Unavailable)).OnClick(bar.Dispatch);
            }
            else
            {
                _ = button.OnClick(item.OnInvoke!);
                if (item.Enabled is { } enabled)
                {
                    _ = button.Disabled(Computed.Create(() => !enabled.Get()));
                }
            }

            NodeHandle node = button.Node;
            Func<string> label = item.Label;
            _ = Effect.Create(() => tree.SetPartAccessibility(node, Roles.Button with { Name = label() }));
            return Stop(button);
        }

        // A toggle of the bar: a click turns its value over or dispatches its action; it has the checked pseudo-state while on.
        private Element BarToggle(CommandBarToggle item)
        {
            var view = new CommandBarView(BarPlace, item.Label, item.Icon, null, item.IsChecked);
            _look = (_options.Button ?? PlainLook)(view);
            Element button = Box(_look);
            UiTree tree = button.Tree!;
            if (item.Action is { } action)
            {
                var bar = new BarAction(this, action);
                _ = button.Disabled(Computed.Create(bar.Unavailable)).OnClick(bar.Dispatch);
            }
            else
            {
                Signal<bool> value = item.Value!;
                _ = button.OnClick(() => value.Set(!value.Peek()));
                if (item.Enabled is { } enabled)
                {
                    _ = button.Disabled(Computed.Create(() => !enabled.Get()));
                }
            }

            NodeHandle node = button.Node;
            IReadOnlySignal<bool> isChecked = item.IsChecked;
            Func<string> label = item.Label;
            _ = Effect.Create(() =>
            {
                bool on = isChecked.Get();
                tree.SetPseudoState(node, PseudoState.Checked, on);
                tree.SetPartAccessibility(node, (on ? Roles.CheckedToggleButton : Roles.ToggleButton) with { Name = label() });
            });
            return Stop(button);
        }

        // A stop of the arrows: it takes the focus, keeps it where it was on a press, takes a button's keys and its access text's
        // key, and notes when it is focused, for Tab.
        private Element Stop(Element button)
        {
            int index = _stops.Count;
            NodeHandle node = button.Node;
            _stops.Add(node);
            RegisterHost(button.Tree!, node, ButtonHost.Instance);
            button = button
                .Focusable()
                .KeepsFocusOnPress()
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) =>
                {
                    if (e.TargetNode == node)
                    {
                        _lastFocused.Set(index);
                    }
                });
            return WithButtonKeys(button, acceptsEnter: true);
        }

        private Element BarSeparator()
        {
            Element separator = _options.Separator?.Invoke(BarPlace) ?? Box();
            UiTree tree = separator.TreeOrThrow();
            tree.SetPartAccessibility(separator.Node, Roles.Separator);
            tree.SetOverflowSeparator(separator.Node);
            return separator;
        }

        // The "More" button: the bar's overflow button, kept while there are secondary items, which opens the menu.
        private Element MoreButton()
        {
            Element look = _options.MoreButton?.Invoke() ?? Elements.Text("…");
            Element more = Box(look);
            _more = more.Node;
            _menu = OpenMenu(
                _tree,
                _more,
                _menuOpen,
                Panel,
                new PopupOptions
                {
                    Placement = _options.Vertical ? PopupPlacement.Right : PopupPlacement.Below,
                    Motion = _options.Motion,
                    ConsumeOutsidePress = true,
                },
                Opened,
                context: Context
            );
            more = more.OverflowButton();
            if (_secondary.Count > 0)
            {
                more = more.OverflowKeep(Signal.Create(true));
            }

            UiTree tree = _tree;
            NodeHandle node = _more;
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            _ = Effect.Create(() => tree.SetPartAccessibility(node, Roles.Button with { Name = strings.Get().MoreButtonTooltip }));
            more = Stop(more)
                .On(PointerEventKind.Click, EventPhase.Bubble, Toggle)
                .PartKeyContext(PrimitiveKeyBindings.DropDownButtonContext)
                .OnAction<DropDownButtonActions.Open>(OpenFromArrow)
                .Tooltip(() => Elements.Text(() => strings.Get().MoreButtonTooltip));
            _dress?.More?.Invoke(more, look);
            return more;
        }

        // A click opens the menu, or closes it when it is open.
        private void Toggle(in PointerEvent e)
        {
            if (_menu.Popup is { Closing: false })
            {
                _menu.Dismiss();
                return;
            }

            _openLast = false;
            _menuOpen.Set(true);
        }

        // Down and Up on the "More" button open the menu with its first or its last item focused.
        private void OpenFromArrow(in ActionEvent<DropDownButtonActions.Open> e)
        {
            if (e.TargetNode != _more)
            {
                e.Propagate();
                return;
            }

            if (_menu.Popup is { Closing: false })
            {
                FocusMenu(_tree, _panel, e.Action.Last);
                return;
            }

            _openLast = e.Action.Last;
            _menuOpen.Set(true);
        }

        private void Opened(NodeHandle panel)
        {
            _panel = panel;
            FocusMenu(_tree, panel, _openLast);
        }

        // The menu's panel, made each time it opens: the primary items, shown while the bar hides them, a line, and the secondary
        // items. The separators show only between two items shown.
        private Element Panel()
        {
            Element[] items = [.. MenuEntries(stop: null)];
            return _options.Panel?.Invoke(items) ?? Column(items);
        }

        // The entries of the "More" menu or of a flyout's list: the primary items, shown while the bar hides them, a line, and the
        // secondary items; the separators show only between two items shown. Each entry that is no separator goes to stop.
        private List<Element> MenuEntries(Action<Element>? stop)
        {
            var entries = new List<Element>(_primary.Count + _secondary.Count + 1);
            var primary = new List<(NodeHandle Node, int Index)>(_primary.Count);
            for (int i = 0; i < _primary.Count; i++)
            {
                if (_primary[i] is not CommandBarContent)
                {
                    Element entry = MenuEntry(_primary[i]);
                    entries.Add(entry);
                    primary.Add((entry.Node, i));
                    if (_primary[i] is not CommandBarSeparator)
                    {
                        stop?.Invoke(entry);
                    }
                }
            }

            Element group = _options.Separator?.Invoke(CommandBarPlace.Menu) ?? Box();
            _tree.SetPartAccessibility(group.Node, Roles.Separator);
            entries.Add(group);
            var secondary = new List<(NodeHandle Node, bool Separator)>(_secondary.Count);
            for (int i = 0; i < _secondary.Count; i++)
            {
                Element entry = MenuEntry(_secondary[i]);
                entries.Add(entry);
                bool separator = _secondary[i] is CommandBarSeparator;
                secondary.Add((entry.Node, separator));
                if (!separator)
                {
                    stop?.Invoke(entry);
                }
            }

            UiTree tree = _tree;
            NodeHandle groupNode = group.Node;
            _ = Effect.Create(() =>
            {
                bool any = false;
                int pending = -1;
                for (int k = 0; k < primary.Count; k++)
                {
                    (NodeHandle node, int index) = primary[k];
                    if (_primary[index] is CommandBarSeparator)
                    {
                        SetHidden(tree, node, true);
                        if (any && pending < 0)
                        {
                            pending = k;
                        }

                        continue;
                    }

                    bool inMenu = _hidden[index].IsHidden.Get();
                    SetHidden(tree, node, !inMenu);
                    if (inMenu)
                    {
                        if (pending >= 0)
                        {
                            SetHidden(tree, primary[pending].Node, false);
                            pending = -1;
                        }

                        any = true;
                    }
                }

                bool anySecondary = TrimSeparators(tree, secondary);
                SetHidden(tree, groupNode, !(any && anySecondary));
            });
            return entries;
        }

        // Hides the secondary separators at the ends and after another one; returns whether there is a secondary item.
        private static bool TrimSeparators(UiTree tree, List<(NodeHandle Node, bool Separator)> entries)
        {
            bool any = false;
            int pending = -1;
            for (int k = 0; k < entries.Count; k++)
            {
                (NodeHandle node, bool separator) = entries[k];
                if (separator)
                {
                    SetHidden(tree, node, true);
                    if (any && pending < 0)
                    {
                        pending = k;
                    }

                    continue;
                }

                if (pending >= 0)
                {
                    SetHidden(tree, entries[pending].Node, false);
                    pending = -1;
                }

                any = true;
            }

            return any;
        }

        // An item of the menu: a menu item, a check item, or a separator, as the item is.
        private Element MenuEntry(CommandBarItem item)
        {
            Func<CommandBarView, Element> made = _options.MenuItem ?? PlainLook;
            Element Look(CommandBarView view) => _look = made(view);

            Element entry;
            switch (item)
            {
                case CommandBarButton { Action: { } action } button:
                    entry = MenuItem(action, keys => Look(new CommandBarView(CommandBarPlace.Menu, button.Label, button.Icon, keys, null)));
                    break;
                case CommandBarButton button:
                    entry = MenuItem(Look(new CommandBarView(CommandBarPlace.Menu, button.Label, button.Icon, null, null)), button.OnInvoke!);
                    if (button.Enabled is { } enabled)
                    {
                        _ = entry.Disabled(Computed.Create(() => !enabled.Get()));
                    }

                    break;
                case CommandBarToggle { Action: { } action } toggle:
                    entry = MenuCheckboxItem(action, toggle.IsChecked, keys =>
                        Look(new CommandBarView(CommandBarPlace.Menu, toggle.Label, toggle.Icon, keys, toggle.IsChecked))
                    );
                    break;
                case CommandBarToggle toggle:
                    entry = MenuCheckboxItem(
                        toggle.Value!,
                        Look(new CommandBarView(CommandBarPlace.Menu, toggle.Label, toggle.Icon, null, toggle.IsChecked))
                    );
                    if (toggle.Enabled is { } on)
                    {
                        _ = entry.Disabled(Computed.Create(() => !on.Get()));
                    }

                    break;
                default:
                    Element separator = _options.Separator?.Invoke(CommandBarPlace.Menu) ?? Box();
                    _tree.SetPartAccessibility(separator.Node, Roles.Separator);
                    return separator;
            }

            _dress?.Menu?.Invoke(entry, _look, item);
            return entry;
        }

        // Where the focus came to the bar from: a node outside the bar and outside its menu.
        private void FocusIn(in FocusEvent e)
        {
            NodeHandle previous = Window.Focus.PreviousFocused;
            if (!_tree.Nodes.IsAlive(previous) || IsWithin(_tree, previous, _bar))
            {
                return;
            }

            if (Window.Popups.PopupContaining(previous) is { } popup && popup.Anchor == _more)
            {
                return;
            }

            _context = previous;
        }

        // The stop Tab reaches among some stops: the one focused last while it is shown and enabled; else the first such. It runs
        // again when the nodes that can take the focus change, the bar's hidden items among them.
        private void ShowStops(List<NodeHandle> stops, Signal<int> lastFocused)
        {
            int last = lastFocused.Get();
            UiTree tree = _tree;
            Window.Actions.TrackOrder();
            int stop = last >= 0 && IsStop(stops[last]) ? last : -1;
            for (int i = 0; stop < 0 && i < stops.Count; i++)
            {
                if (IsStop(stops[i]))
                {
                    stop = i;
                }
            }

            for (int i = 0; i < stops.Count; i++)
            {
                tree.SetTabStop(stops[i], i == stop || stop < 0);
            }
        }

        private bool IsStop(NodeHandle node) => IsEnabledByMarks(_tree, node) && IsShown(_tree, node);

        // The arrows, from a focused stop of this bar; a focus elsewhere in it leaves them to its ancestors.
        private void Act(in ActionEvent<CommandBarAction> e)
        {
            int at = _stops.IndexOf(e.TargetNode);
            if (at < 0)
            {
                e.Propagate();
                return;
            }

            int count = _stops.Count;
            int by = e.Action.Forward ? 1 : -1;

            // A flyout's bar stops at its ends: its up and down arrows go round through the bar and the list (design §13.1,
            // "CommandBarFlyout", "Keys"; WinUI's CommandBarFlyoutCommandBar.cpp line 1219).
            if (_flyout is not null)
            {
                for (int next = at + by; next >= 0 && next < count; next += by)
                {
                    if (Window.Focus.CanFocus(_stops[next]))
                    {
                        _ = Window.Focus.Focus(_stops[next]);
                        return;
                    }
                }

                return;
            }

            for (int step = 1; step < count; step++)
            {
                NodeHandle next = _stops[(((at + (by * step)) % count) + count) % count];
                if (Window.Focus.CanFocus(next))
                {
                    _ = Window.Focus.Focus(next);
                    return;
                }
            }
        }

        // An action of an item of the bar, read and dispatched at the bar's context node (Context); the computation reads again when
        // the focus moves.
        private sealed class BarAction(CommandBarState bar, IAction action)
        {
            public bool Unavailable()
            {
                NodeHandle start = bar.Context();
                bar.Window.Actions.TrackAvailability(start, atFocus: bar._flyout is null);
                return !bar.Window.Actions.IsAvailable(start, action);
            }

            public void Dispatch() => _ = bar.Window.Actions.Dispatch(bar.Context(), action);
        }
    }
}
