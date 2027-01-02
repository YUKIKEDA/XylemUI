using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The command bar flyout (design §13.1, "The menu and toolbar group", "CommandBarFlyout").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Opens a command bar flyout against the node while the signal is true (design §13.1, "The menu and toolbar group",
    /// "CommandBarFlyout"; WinUI's <c>CommandBarFlyout</c>): a <see cref="Flyout"/> that holds a bar of the primary items, then a
    /// "More" button, and under it a list of the secondary items. Opened as <see cref="FlyoutShowMode.Standard"/>, a context menu, it
    /// shows the list open and focuses the bar's first enabled item; opened as <see cref="FlyoutShowMode.Transient"/>, beside a
    /// selection, it shows the bar alone and leaves the focus where it is, and turns standard once its list opens. The primary items
    /// that do not fit the width the surface gives the bar are hidden there, the lowest <see cref="CommandBarItem.OverflowPriority"/>
    /// first and else from the end, and shown first in the list, a line between them and the secondary items. The "More" button
    /// opens and closes the list, and shows while the list has an item and can close
    /// (<see cref="CommandBarFlyoutOptions.AlwaysExpanded"/>). Tab stops at the bar once and at the list once, at the item focused
    /// last there, else at its first enabled one;
    /// Tab or Shift+Tab from the bar while the list is closed opens it and focuses its first item. Left and Right move along the bar
    /// and its "More" button and stop at the ends; Up and Down go through the bar, the "More" button, and the list, round the ends,
    /// and open the list when they reach it; Home and End in the list go to its first and last item. The items' actions are read and
    /// dispatched at the node the focus was on when the flyout opened; a press on an item of the bar keeps the focus where it was. A
    /// chosen item of the list closes the flyout first; an item of the bar leaves it open. Assistive technology reads the flyout's
    /// dialog, a toolbar of the bar's buttons, toggles that can be checked, and separators, a "More" button named "More" in the
    /// window's language that is expanded while the list is open, and a menu of the list's items, the toggles check items. It has no
    /// look: <paramref name="options"/> makes the items' looks and the surface.
    /// </summary>
    /// <param name="anchor">The node the flyout is placed against.</param>
    /// <param name="isOpen">Whether the flyout is open, written both ways.</param>
    /// <param name="primary">The primary items, in the bar's order.</param>
    /// <param name="secondary">The secondary items, in the list's order; <see langword="null"/> for none. A
    /// <see cref="CommandBarContent"/> is not one.</param>
    /// <param name="options">How it shows and the looks; a standard flyout below the node with the labels as text when
    /// <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>, or a secondary item is a
    /// <see cref="CommandBarContent"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="CommandBarFlyoutOptions.ShowMode"/> is not a value of
    /// <see cref="FlyoutShowMode"/>.</exception>
    public static Element CommandBarFlyout(
        this Element anchor,
        Signal<bool> isOpen,
        IReadOnlyList<CommandBarItem> primary,
        IReadOnlyList<CommandBarItem>? secondary = null,
        CommandBarFlyoutOptions? options = null
    ) => CommandBarFlyout(anchor, isOpen, primary, secondary, options, dress: null);

    /// <summary>
    /// Opens a command bar flyout and gives the nodes of each opening to <paramref name="dress"/> once they are made: the theme lays
    /// its look on the nodes that take the states (design §13.1, "The menu and toolbar group", "Theme").
    /// </summary>
    /// <param name="anchor">The node the flyout is placed against.</param>
    /// <param name="isOpen">Whether the flyout is open.</param>
    /// <param name="primary">The primary items.</param>
    /// <param name="secondary">The secondary items.</param>
    /// <param name="options">How it shows and the looks.</param>
    /// <param name="dress">Takes the nodes; <see langword="null"/> for none.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    internal static Element CommandBarFlyout(
        Element anchor,
        Signal<bool> isOpen,
        IReadOnlyList<CommandBarItem> primary,
        IReadOnlyList<CommandBarItem>? secondary,
        CommandBarFlyoutOptions? options,
        CommandBarDress? dress
    )
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        IReadOnlyList<CommandBarItem> second = CheckCommandBarItems(primary, secondary);
        CommandBarFlyoutOptions settings = options ?? new CommandBarFlyoutOptions();
        if ((uint)settings.ShowMode > (uint)FlyoutShowMode.Transient)
        {
            throw new ArgumentOutOfRangeException(nameof(options), settings.ShowMode, "The show mode is a value of FlyoutShowMode.");
        }

        _ = anchor.TreeOrThrow();
        RequireScope(nameof(CommandBarFlyout));
        var looks = new CommandBarOptions
        {
            Button = settings.Button,
            MenuItem = settings.MenuItem,
            Separator = settings.Separator,
            MoreButton = settings.MoreButton,
        };

        // An always expanded flyout opens as a standard one (WinUI's CommandBarFlyout.cpp lines 173 to 177); a standard flyout opens
        // with its list open (lines 194 to 197).
        bool standard = settings.AlwaysExpanded || settings.ShowMode == FlyoutShowMode.Standard;
        CommandBarState? made = null;

        // A transient flyout turns standard when its list opens: the user means to work in it now (WinUI's CommandBarFlyout.cpp
        // lines 345 to 352). It then takes the press outside it and gives the focus back when it closes, as a standard flyout does;
        // the options are a standard flyout's (OpenFlyout), made once.
        PopupBlock? block = null;
        Action? turn = null;
        if (!standard)
        {
            var turned = new PopupOptions
            {
                Placement = settings.Placement,
                Motion = settings.Motion,
                ConsumeOutsidePress = true,
            };
            turn = () => _ = block?.ShowStandard(turned);
        }

        Element Content()
        {
            made = new CommandBarState(
                primary,
                second,
                looks,
                dress,
                new CommandBarState.FlyoutParts(anchor.Node, standard, settings.AlwaysExpanded, settings.List, settings.Panel, turn)
            );
            return made.Build();
        }

        var flyout = new FlyoutOptions
        {
            ShowMode = standard ? FlyoutShowMode.Standard : FlyoutShowMode.Transient,
            Placement = settings.Placement,
            Motion = settings.Motion,
        };

        // The flyout's popup is a menu's: a chosen item of its list closes it (MenuItem's CloseMenus), as WinUI closes the flyout on
        // a click of a secondary button and a check of a secondary toggle (CommandBarFlyout.cpp lines 398 to 422).
        return OwnedFlyout(anchor, isOpen, Content, flyout, MenuMark, () => made?.FocusOpened() == true, popup => block = popup);
    }

    private sealed partial class CommandBarState
    {
        // Builds the flyout's content around its bar: the bar, the list under it, and the surface the options make around them.
        private Element FlyoutContent(Element bar)
        {
            FlyoutParts flyout = _flyout!;
            _bar = bar.Node;
            _tree.SetPartAccessibility(_bar, Roles.HorizontalToolbar);
            _ = Effect.Create(() => ShowStops(_stops, _lastFocused));
            bar = bar.PartKeyContext(PrimitiveKeyBindings.CommandBarContext)
                .OnActionsOf<CommandBarAction>(Act)
                .OnAction<FocusActions.Next>(TabForward)
                .OnAction<FocusActions.Previous>(TabBackward);
            Element list = MenuContext.Provide(_context, List);
            flyout.ListNode = list.Node;
            SetHidden(_tree, list.Node, !flyout.Expanded.Peek());
            Element column = Column(bar, list)
                .PartKeyContext(PrimitiveKeyBindings.CommandBarFlyoutContext)
                .OnActionsOf<CommandBarFlyoutAction>(Vertical);
            return flyout.Panel?.Invoke(column) ?? column;
        }

        // The "More" button of a flyout: it opens and closes the list, also for assistive technology's Expand and Collapse. It is the
        // bar's overflow button, kept while there are secondary items, and hidden while the list cannot close (WinUI's
        // CommandBarFlyout.cpp lines 173 to 181, CommandBarOverflowButtonVisibility Auto and Collapsed).
        private Element FlyoutMoreButton()
        {
            FlyoutParts flyout = _flyout!;
            Element look = _options.MoreButton?.Invoke() ?? Elements.Text("…");
            Element more = Box(look).OverflowButton();
            if (_secondary.Count > 0)
            {
                more = more.OverflowKeep(Signal.Create(true));
            }

            _more = more.Node;
            UiTree tree = _tree;
            NodeHandle node = _more;
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            Signal<bool> expanded = flyout.Expanded;

            // The two states' information is made once per name, so that opening and closing the list allocates nothing.
            string? named = null;
            AccessibilityInfo open = Roles.Button;
            AccessibilityInfo closed = Roles.Button;
            _ = Effect.Create(() =>
            {
                string name = strings.Get().MoreButtonTooltip;
                if (!ReferenceEquals(name, named))
                {
                    named = name;
                    closed = Roles.Button with { Name = name, States = SemanticsStates.Expandable };
                    open = closed with { States = SemanticsStates.Expandable | SemanticsStates.Expanded };
                }

                tree.SetPartAccessibility(node, expanded.Get() ? open : closed);
            });
            more = Stop(more)
                .On(PointerEventKind.Click, EventPhase.Bubble, ToggleList)
                .OnExpand(() => SetExpanded(true))
                .OnCollapse(() => SetExpanded(false))
                .Tooltip(() => Elements.Text(() => strings.Get().MoreButtonTooltip));
            _dress?.More?.Invoke(more, look);
            if (flyout.AlwaysExpanded)
            {
                SetHidden(tree, node, true);
            }

            return more;
        }

        // The list under the bar: a menu's items, the primary ones the bar hides, a line, and the secondary ones, as the "More" menu
        // of a command bar (MenuEntries).
        private Element List()
        {
            FlyoutParts flyout = _flyout!;
            Element[] entries = [.. MenuEntries(ListStop)];
            _ = Effect.Create(() => ShowStops(flyout.ListStops, flyout.ListLast));
            Element list = flyout.List?.Invoke(entries) ?? Column(entries);
            _tree.SetPartAccessibility(list.Node, Roles.Menu);
            TrackPlaces(_tree, list.Node);
            return list.PartKeyContext(PrimitiveKeyBindings.MenuContext)
                .On(KeyEventKind.Down, EventPhase.Bubble, PanelKeys)
                .OnActionsOf<MenuAction>(ListAction);
        }

        // An item of the list that takes the focus, noted when it is focused, for Tab.
        private void ListStop(Element entry)
        {
            FlyoutParts flyout = _flyout!;
            int index = flyout.ListStops.Count;
            NodeHandle node = entry.Node;
            flyout.ListStops.Add(node);
            _ = entry.On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) =>
            {
                if (e.TargetNode == node)
                {
                    flyout.ListLast.Set(index);
                }
            });
        }

        // A click on the "More" button opens the list, or closes it.
        private void ToggleList(in PointerEvent e) => SetExpanded(!_flyout!.Expanded.Peek());

        // Opens or closes the list at once, so that its items take the focus in the same handler; a list that closes with the focus in
        // it gives the focus to the "More" button first.
        private void SetExpanded(bool open)
        {
            FlyoutParts flyout = _flyout!;
            if (!open && flyout.AlwaysExpanded)
            {
                return;
            }

            if (!open && IsWithin(_tree, _tree.WindowOfPart(_bar).Focus.Focused, flyout.ListNode))
            {
                _ = _tree.WindowOfPart(_bar).Focus.Focus(_more);
            }

            SetHidden(_tree, flyout.ListNode, !open);
            flyout.Expanded.Set(open);
            if (open)
            {
                flyout.TurnStandard?.Invoke();
            }
        }

        private void TabForward(in ActionEvent<FocusActions.Next> e)
        {
            if (!TabToList())
            {
                e.Propagate();
            }
        }

        private void TabBackward(in ActionEvent<FocusActions.Previous> e)
        {
            if (!TabToList())
            {
                e.Propagate();
            }
        }

        // Tab and Shift+Tab from the bar while the list is closed open it and focus its first item (WinUI's
        // CommandBarFlyoutCommandBar.cpp lines 1172 to 1188).
        private bool TabToList()
        {
            if (_flyout!.Expanded.Peek() || !IsWithin(_tree, _tree.WindowOfPart(_bar).Focus.Focused, _bar) || !HasListStop())
            {
                return false;
            }

            SetExpanded(true);
            return FocusListEnd(last: false);
        }

        // The first focus of a standard flyout with no primary item: the list's first item that takes it, as WinUI focuses the first
        // secondary command when there is no primary one (CommandBarFlyoutCommandBar.cpp lines 32 to 35). With primary items, the
        // flyout focuses the bar's tab stop: the first enabled item, or "More" when none is (WinUI's FocusCommand, lines 1380 to 1414,
        // focuses none of them and leaves the focus to the flyout).
        public bool FocusOpened() => _primary.Count == 0 && FocusListEnd(last: false);

        // Whether the list has an item that can take the focus once it is open.
        private bool HasListStop()
        {
            foreach (NodeHandle stop in _flyout!.ListStops)
            {
                if (IsInList(stop))
                {
                    return true;
                }
            }

            return false;
        }

        // Whether an item of the list is enabled and shown in it: a primary item shows there only while the bar hides it.
        private bool IsInList(NodeHandle stop) => IsEnabledByMarks(_tree, stop) && !_tree.Nodes.GetRef(stop).Layout.Style.Hidden;

        // Focuses the first or the last item of the list that can take the focus.
        private bool FocusListEnd(bool last)
        {
            List<NodeHandle> stops = _flyout!.ListStops;
            for (int k = 0; k < stops.Count; k++)
            {
                NodeHandle stop = stops[last ? stops.Count - 1 - k : k];
                if (_tree.WindowOfPart(_bar).Focus.CanFocus(stop))
                {
                    return _tree.WindowOfPart(_bar).Focus.Focus(stop);
                }
            }

            return false;
        }

        // Up and Down from the bar.
        private void Vertical(in ActionEvent<CommandBarFlyoutAction> e)
        {
            if (!MoveVertical(e.TargetNode, e.Action.Forward))
            {
                e.Propagate();
            }
        }

        // The keys of the list: Up and Down go through the bar and the list, Home and End to the list's ends, Enter and Space choose
        // the item; Left and Right do nothing there (WinUI's CommandBarFlyoutCommandBar.cpp lines 1285 to 1289).
        private void ListAction(in ActionEvent<MenuAction> e)
        {
            switch (e.Action.Step)
            {
                case MenuStep.SelectPrevious or MenuStep.SelectNext:
                    if (!MoveVertical(e.TargetNode, e.Action.Step == MenuStep.SelectNext))
                    {
                        e.Propagate();
                    }

                    break;
                case MenuStep.SelectFirst or MenuStep.SelectLast:
                    _ = FocusListEnd(last: e.Action.Step == MenuStep.SelectLast);
                    break;
                case MenuStep.Confirm:
                    if (!ActivateItem(_tree, e.TargetNode))
                    {
                        e.Propagate();
                    }

                    break;
            }
        }

        // Moves the focus from a stop to the next one along the bar's stops, the "More" button among them when the bar has items,
        // and then the list's, round the ends; one of the list opens it first. Returns false when the node is no such stop. It does
        // not move when no other stop can take the focus (WinUI's CommandBarFlyoutCommandBar.cpp lines 1200 to 1295).
        private bool MoveVertical(NodeHandle from, bool forward)
        {
            FlyoutParts flyout = _flyout!;
            List<NodeHandle> list = flyout.ListStops;
            int bar = _primary.Count > 0 ? _stops.Count : 0;
            int at = _stops.IndexOf(from);
            if (at < 0 || at >= bar)
            {
                int inList = list.IndexOf(from);
                if (inList < 0)
                {
                    return at >= 0;
                }

                at = bar + inList;
            }

            int count = bar + list.Count;
            int by = forward ? 1 : -1;
            for (int step = 1; step < count; step++)
            {
                int i = (((at + (by * step)) % count) + count) % count;
                NodeHandle next = i < bar ? _stops[i] : list[i - bar];
                if (i >= bar && !flyout.Expanded.Peek())
                {
                    if (!IsInList(next))
                    {
                        continue;
                    }

                    SetExpanded(true);
                }

                if (_tree.WindowOfPart(_bar).Focus.CanFocus(next))
                {
                    _ = _tree.WindowOfPart(_bar).Focus.Focus(next);
                    return true;
                }
            }

            return true;
        }

        // What one opening of a command bar flyout keeps: whether its list is open, the list's stops, the looks of its list and
        // surface, and what turns a transient flyout standard when its list opens.
        public sealed class FlyoutParts(
            NodeHandle anchor,
            bool expanded,
            bool alwaysExpanded,
            Func<Element[], Element>? list,
            Func<Element, Element>? panel,
            Action? turnStandard
        )
        {
            public NodeHandle Anchor => anchor;

            public Action? TurnStandard => turnStandard;

            public Signal<bool> Expanded { get; } = Signal.Create(expanded);

            public bool AlwaysExpanded => alwaysExpanded;

            public Func<Element[], Element>? List => list;

            public Func<Element, Element>? Panel => panel;

            // The items of the list that take the focus, in its order, and the one focused last: the list's stop of Tab.
            public List<NodeHandle> ListStops { get; } = [];

            public Signal<int> ListLast { get; } = Signal.Create(-1);

            public NodeHandle ListNode { get; set; }
        }
    }
}
