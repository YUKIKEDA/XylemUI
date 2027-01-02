using System.Numerics;
using System.Text;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// How a menu is placed and moves (design §13.1, "Menu and Dialog").
/// </summary>
public sealed record MenuOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MenuOptions";
        }

        var text = RecordText.Begin("MenuOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets where the menu goes against its anchor; below it from the left edge by default.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets how the menu comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }
}

/// <content>
/// The menus (design §13.1, "Menu and Dialog").
/// </content>
public static partial class Primitive
{
    // The owner of a menu's popup: a chosen item closes its popup and the menus it was opened from with it, up to the first popup
    // that is not a menu.
    private static readonly object MenuMark = new();

    // A menu's context node, provided around its panel (design §2.13): the items made in the panel find it, also those a Show or
    // a For of the panel makes while the menu is open, and so does a submenu made in it. Providing allocates nothing, which a
    // menu bar needs: its menu is made on each frame that moves between its menus (row KM2c).
    private static readonly Context<NodeHandle> MenuContext = new();

    /// <summary>
    /// Opens a menu against the node while the signal is true (design §13.1, "Menu and Dialog"): a popup that holds the panel and
    /// focuses its first enabled item when it opens. Up and Down move the focus between the panel's items, round at the ends; Home
    /// and End move it to the first and the last; Esc closes the menu, and a press outside it, Esc, or the window's deactivation
    /// write false to the signal. The menu has no look of its own: the panel's node is its look.
    /// </summary>
    /// <param name="anchor">The node the menu is placed against.</param>
    /// <param name="isOpen">Whether the menu is open.</param>
    /// <param name="panel">The menu's panel: its look, with its items (<see cref="MenuItem(Element, Action, bool)"/>, <see cref="SubmenuItem"/>).</param>
    /// <param name="options">Where the menu goes and how it moves; below the node, at once, when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope. A panel that throws, or that returns no node of the tree
    /// with no parent, is reported to <see cref="ErrorReporting"/>, and the menu shows the error node.</exception>
    public static Element Menu(this Element anchor, Signal<bool> isOpen, Func<Element> panel, MenuOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(panel);
        UiTree tree = anchor.TreeOrThrow();
        RequireScope(nameof(Menu));
        MenuOptions menu = options ?? new MenuOptions();
        _ = OpenMenu(tree, anchor.Node, isOpen, panel, new PopupOptions { Placement = menu.Placement, Motion = menu.Motion }, FocusFirst(tree));
        return anchor;
    }

    /// <summary>
    /// Makes a menu's item (design §13.1, "Menu and Dialog"): a box that holds the content and takes the focus. A press on it, Enter,
    /// or Space chooses it: the menus it is in close and give the focus back to where they were opened from, and then the action
    /// runs. The pointer coming over it gives it the focus and closes a submenu open beside it. A disabled item is not chosen and is
    /// passed over by the keys.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onSelect">What choosing the item runs, after the menus closed.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuItem(Element content, Action onSelect, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(onSelect);
        Element item = Box(content).Focusable().Disabled(!enabled);
        var state = new MenuItemState(item.Tree!, item.Node, onSelect, submenu: null);
        return state.Attach(item);
    }

    /// <summary>
    /// Makes a menu's item that names an action (design §7, "Menu items that name actions"): choosing it closes the menus it is in
    /// and dispatches the action from the node the focus was on before the outermost of them opened, its context node; for a
    /// <see cref="ContextMenu"/> whose node the focus was not in, that is the menu's node. The item is disabled while the action
    /// would not be handled from there (<see cref="ElementExtensions.CanDispatch(Element, IAction, Element?)"/>), and its content
    /// is given the keys that ask for the action there (<see cref="ElementExtensions.KeyBindingFor(Element, IAction, Element?)"/>),
    /// to show: the app draws them, since the item has no look of its own. An item made outside a menu's panel reads and
    /// dispatches from the focused node.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="content">
    /// Makes the content, a node of the current tree with no parent, from the row of the keymap whose keys ask for the action; the
    /// row is <see langword="null"/> when no keys do, and changes when the keymap's rows do.
    /// </param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuItem(IAction action, Func<Computed<KeyBinding?>, Element> content)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(content);
        UiTree tree = UiWindow.Current?.Tree
            ?? throw new InvalidOperationException("MenuItem is made while a window's root function runs; no window is current.");
        RequireScope(nameof(MenuItem));
        bool inMenu = MenuContext.TryUseInside(out NodeHandle context);
        var named = new NamedAction(tree.CurrentWindow, action, inMenu, context);
        Computed<KeyBinding?> keys = Computed.Create(named.Keys);
        Element item = Box(content(keys)).Focusable().Disabled(Computed.Create(named.Unavailable));
        var state = new MenuItemState(tree, item.Node, named.Dispatch, submenu: null);
        item = state.Attach(item);

        // The keys it shows are its node's shortcut too, in the same words (design §4.4.1, "The shape of AX4", questions 4 and 5),
        // written again when the keymap or the language changes.
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        NodeHandle node = item.Node;
        _ = Effect.Create(() =>
            tree.SetPartAccessibility(
                node,
                keys.Get() is { } bound ? Roles.MenuItem with { KeyboardShortcut = bound.ToDisplayString(strings.Get()) } : Roles.MenuItem
            )
        );
        return item;
    }

    /// <summary>
    /// Makes an item that opens a submenu to its right (design §13.1, "SubmenuItem"): the pointer coming over it, a press on it, the
    /// Right key, Enter, or Space opens the submenu, and the keys also focus the submenu's first item. In the submenu, Left and Esc
    /// close it and give the focus back to this item. The pointer coming over another item of this item's menu closes it.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="panel">The submenu's panel, as for <see cref="Menu"/>.</param>
    /// <param name="enabled">Whether the item can open its submenu.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element SubmenuItem(Element content, Func<Element> panel, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(panel);
        Element item = Box(content).Focusable().Disabled(!enabled);
        UiTree tree = item.Tree!;
        var state = new MenuItemState(tree, item.Node, onSelect: null, new Submenu(tree, item.Node, panel));
        return state.Attach(item);
    }

    /// <summary>
    /// Opens a menu from the node (design §13.1, "ContextMenu"): at the pointer on the up of the right button over the node, at the
    /// point of a touch's or a pen's long press of it (design §7, "Gestures"), and below the node on the down of Shift+F10 or the up
    /// of the application key while the focus is in it. The menu is a <see cref="Menu"/> in all else.
    /// </summary>
    /// <param name="target">The node the menu opens from.</param>
    /// <param name="panel">The menu's panel, as for <see cref="Menu"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element ContextMenu(this Element target, Func<Element> panel) => AttachContextMenu(target, panel, leavesState: false);

    /// <summary>
    /// Opens a menu from a node that may have an open state of its own, as a folded tool's button of a dock has.
    /// </summary>
    /// <param name="target">The node the menu opens from.</param>
    /// <param name="panel">The menu's panel.</param>
    /// <param name="leavesState">Whether assistive technology reads and changes the node's own open state, not the menu's; the menu then
    /// opens from the pointer and its keys alone.</param>
    /// <returns>The same node.</returns>
    internal static Element AttachContextMenu(Element target, Func<Element> panel, bool leavesState)
    {
        ArgumentNullException.ThrowIfNull(panel);
        UiTree tree = target.TreeOrThrow();
        RequireScope(nameof(ContextMenu));
        var trigger = new ContextTrigger(new ContextMenuHost(tree, target.Node, panel, leavesState));
        return target
            .On(PointerEventKind.Up, EventPhase.Bubble, trigger.Up)
            .On(PointerEventKind.LongPress, EventPhase.Bubble, trigger.LongPress)
            .OnAction<MenuActions.OpenContextMenu>(trigger.Ask)
            .On(KeyEventKind.Up, EventPhase.Bubble, trigger.KeyUp);
    }

    // Whether a touch's or a pen's long press of a node opens a context menu: the node or an ancestor has one, and no hold button
    // on the way up takes the press first (design §7, "Gestures", decisions 16 and 17). A tooltip then waits for no long press.
    private static bool UnderContextMenu(UiTree tree, NodeHandle node)
    {
        HoldButtons.TryGetValue(tree, out HoldButtonTable? holds);
        for (NodeHandle at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (holds is not null && holds.Buttons.ContainsKey(at))
            {
                return false;
            }

            if (tree.Nodes.GetRef(at).Input is { } input)
            {
                foreach (HandlerEntry entry in input.Handlers)
                {
                    if (entry.Kind == PointerEventKind.LongPress && entry.Handler.Target is ContextTrigger)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // Whether the up of a key asks for the context menu: the application key's (WM_CONTEXTMENU's keys). The other key, the down of
    // Shift+F10, is a row of the keymap that asks for MenuActions.OpenContextMenu.
    private static bool IsMenuKeyUp(in KeyEvent e) => e.Key == Key.Apps && e.Modifiers == KeyModifiers.None;

    private static void RequireScope(string name)
    {
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException($"{name} is made inside a scope, which owns its handlers and effects; there is no current scope.");
        }
    }

    // A menu's popup: its panel, which takes the keys that move between its items, in a popup marked as a menu's.
    private static PopupBlock OpenMenu(
        UiTree tree,
        NodeHandle anchor,
        Signal<bool> isOpen,
        Func<Element> panel,
        PopupOptions options,
        Action<NodeHandle>? opened,
        bool contextMenu = false,
        Func<NodeHandle>? context = null
    )
    {
        // A submenu is made in its menu's panel and has that menu's context; a menu made elsewhere finds its own each time it opens.
        bool inherits = MenuContext.TryUseInside(out NodeHandle inherited);

        // A menu opened from the keys shows the access keys while it is open (design §13.1, "Access keys"): its part's scope, which
        // goes when the menu closes, ends what it began.
        MenuCues? cues = null;
        NodeHandle made = default;
        return PopupBlock.Create(
            tree,
            anchor,
            isOpen,
            () =>
            {
                cues = new MenuCues(tree.WindowOfPart(anchor));
                Scope.OnCleanup(cues.Release);
                Element menuPanel = MenuContext.Provide(
                    inherits ? inherited
                        : context is not null ? context()
                        : ContextNode(tree, anchor, contextMenu),
                    panel
                );
                made = menuPanel.Node;
                tree.SetPartAccessibility(made, Roles.Menu);
                TrackPlaces(tree, made);
                return menuPanel
                    .PartKeyContext(PrimitiveKeyBindings.MenuContext)
                    .On(KeyEventKind.Down, EventPhase.Bubble, PanelKeys)
                    .OnActionsOf<MenuAction>(PanelAction);
            },
            options,
            root =>
            {
                cues?.Hold();

                // A panel that threw made no node, and a menu opened before has taken its own away: the popup's root, which holds the error
                // node, takes the focus in place of the panel.
                opened?.Invoke(tree.Nodes.IsAlive(made) ? made : root);
            },
            MenuMark
        );
    }

    // The context node of a menu that opens (design §7, "Menu items that name actions"): the node the focus is on, which the menu
    // has not taken yet; for a menu of a selected menu bar, whose item has the focus, the node the bar gives the focus back to.
    // A context menu whose node the focus is not in has that node.
    private static NodeHandle ContextNode(UiTree tree, NodeHandle anchor, bool contextMenu)
    {
        NodeHandle before = BarItemOf(tree, anchor) is { Bar: { Selected: true } bar } ? bar.Restore : tree.WindowOfPart(anchor).Focus.Focused;
        if (!contextMenu)
        {
            return before;
        }

        for (NodeHandle at = before; !at.IsNone && tree.Nodes.IsAlive(at); at = tree.KeyParent(at))
        {
            if (at == anchor)
            {
                return before;
            }
        }

        return anchor;
    }

    // A menu that opens focuses its first enabled item (Avalonia's flyout focuses its first tab stop, PopupFlyoutBase.cs lines 315
    // to 326). The popup's scope is the top one there, so the order of Tab is the panel's.
    private static Action<NodeHandle> FocusFirst(UiTree tree) => panel => FocusMenu(tree, panel, last: false);

    // The first or the last enabled item of the front menu takes the focus, or, with none, its panel, so that the menu's keys work
    // and none goes to a node behind it (Issue #1191).
    private static void FocusMenu(UiTree tree, NodeHandle panel, bool last)
    {
        if (!tree.WindowOfPart(panel).Focus.MoveToTabEnd(last))
        {
            FocusSurface(tree, panel);
        }
    }

    // Gives the focus to the box of a popup's content in which nothing takes it. Tab does not stop at the box, which takes the focus
    // only here.
    private static void FocusSurface(UiTree tree, NodeHandle surface)
    {
        _ = new Element(tree, surface).Focusable().TabStop(false);
        _ = tree.WindowOfPart(surface).Focus.Focus(surface);
    }

    // The access keys of a panel's items (design §13.1, "Access keys"); the other keys of a panel are rows of the keymap.
    private static void PanelKeys(in KeyEvent e)
    {
        UiTree tree = e.Input.Tree;

        // A letter or a digit, with Alt or Shift or neither (either case), is an access key of the panel's items.
        if (
            (e.Modifiers & ~(KeyModifiers.Alt | KeyModifiers.Shift)) == 0
            && Rune.IsLetterOrDigit(e.KeyChar)
            && e.KeyChar.IsBmp
            && ChooseByKey(tree, e.CurrentNode, (char)e.KeyChar.Value)
        )
        {
            e.StopPropagation();
        }
    }

    // The actions of a panel, from its focused item (design §13.1, "Keys"; §7, "The default keys and actions"). The items are the
    // focusable nodes of the panel's popup, in the order of Tab, which passes over the disabled ones; a submenu open beside them
    // closes first, so that its scope is not the one moved in. A panel handles a move also when the focus does not change, and
    // an arrow it has no use for: the keys of a menu do not go on to the page under it. A menu open from a menu bar leaves such an
    // arrow to the bar, which opens the menu before or after.
    private static void PanelAction(in ActionEvent<MenuAction> e)
    {
        UiTree tree = e.CurrentTarget.Tree!;
        PopupHandle? popup = tree.WindowOfPart(e.CurrentNode).Popups.PopupContaining(e.CurrentNode);
        switch (e.Action.Step)
        {
            case MenuStep.SelectPrevious or MenuStep.SelectNext:
                CloseSubmenus(tree, popup, except: default);
                _ = tree.WindowOfPart(e.CurrentNode).Focus.MoveInTabOrder(backward: e.Action.Step == MenuStep.SelectPrevious);
                break;
            case MenuStep.SelectFirst or MenuStep.SelectLast:
                CloseSubmenus(tree, popup, except: default);
                _ = tree.WindowOfPart(e.CurrentNode).Focus.MoveToTabEnd(last: e.Action.Step == MenuStep.SelectLast);
                break;
            case MenuStep.Confirm:
                // Enter and Space on an item do what its access key does: a submenu opens with its first item focused; an item
                // is chosen.
                // With no item to choose, the focus is on the panel, whose keys end here.
                if (!ActivateItem(tree, e.TargetNode) && e.TargetNode != e.CurrentNode)
                {
                    e.Propagate();
                }

                break;
            case MenuStep.CloseSubmenu when popup is { Parent: { } parent } && IsMenu(parent):
                // A submenu closes, and its scope gives the focus back to the item that opened it.
                popup.Block.Dismiss();
                break;
            default:
                // The left arrow in a menu that is no submenu, and the right arrow on an item with no submenu (an item with one
                // took the action before the panel).
                if (IsOpenFromBar(tree, popup))
                {
                    e.Propagate();
                }

                break;
        }
    }

    // Whether the outermost menu of a menu's popup was opened from an item of a menu bar.
    private static bool IsOpenFromBar(UiTree tree, PopupHandle? popup)
    {
        PopupHandle? outer = null;
        for (; popup is not null && IsMenu(popup); popup = popup.Parent)
        {
            outer = popup;
        }

        return outer is not null && BarItemOf(tree, outer.Anchor) is not null;
    }

    private static bool IsMenu(PopupHandle popup) => ReferenceEquals(popup.Block.Owner, MenuMark);

    // Closes the submenus open from a popup, but the one of the item given; a popup of Transient stays (design §7.3, "Siblings and
    // parent").
    private static void CloseSubmenus(UiTree tree, PopupHandle? popup, NodeHandle except)
    {
        if (popup is null)
        {
            return;
        }

        IReadOnlyList<PopupHandle> open = tree.WindowOfPart(popup.Root).Popups.Opened;
        for (int i = open.Count - 1; i >= 0; i--)
        {
            if (
                i < open.Count
                && open[i] is { Closing: false } child
                && child.Parent == popup
                && child.Anchor != except
                && !child.Options.IsTransientShow
            )
            {
                child.Block.Dismiss();
            }
        }
    }

    // Closes the menus a chosen item is in: its popup and the menus it was opened from, as one (GPUI's context menu dismisses
    // before it dispatches, ui/src/components/context_menu.rs lines 717 to 720). The outer one gives the focus back; a menu bar's
    // menu also leaves the bar, which gives the focus back to where it was before the bar was selected.
    private static void CloseMenus(UiTree tree, NodeHandle item)
    {
        PopupHandle? outer = null;
        for (PopupHandle? popup = tree.WindowOfPart(item).Popups.PopupContaining(item); popup is not null && IsMenu(popup); popup = popup.Parent)
        {
            outer = popup;
        }

        if (outer is null)
        {
            return;
        }

        outer.Block.Dismiss();
        if (BarItemOf(tree, outer.Anchor) is { } barItem)
        {
            barItem.Bar?.Leave(restore: true);
        }
    }

    // An item's action, read and dispatched at its menu's context node; with no menu, at the focused node. With a context node that
    // has gone, or none, the route starts where it does with no focus (FocusManager.KeyTarget).
    private sealed class NamedAction(UiWindow window, IAction action, bool inMenu, NodeHandle context)
    {
        private NodeHandle Start =>
            !inMenu ? window.Focus.KeyTarget
            : window.Tree.Nodes.IsAlive(context) ? context
            : window.Focus.NoFocusTarget;

        public KeyBinding? Keys()
        {
            window.Keymap.TrackChanges();
            Track();
            return KeymapLookup.BindingFor(window, Start, action.GetType(), action);
        }

        public bool Unavailable()
        {
            Track();
            return !window.Actions.IsAvailable(Start, action);
        }

        // An item of a menu reads at a node that a move of the focus does not change, so it does not read again for one.
        private void Track() => window.Actions.TrackAvailability(Start, atFocus: !inMenu);

        public void Dispatch() => _ = window.Actions.Dispatch(Start, action);
    }

    // One item of a menu: what choosing it does, and the submenu it opens, if any.
    private sealed class MenuItemState(UiTree tree, NodeHandle node, Action? onSelect, Submenu? submenu)
    {
        public Element Attach(Element item) => Attach(item, Roles.MenuItem);

        public Element Attach(Element item, AccessibilityInfo role)
        {
            RegisterItem(tree, node, Activate);
            tree.SetPartAccessibility(item.Node, role);
            item = item.OnClick(Click).On(PointerEventKind.Enter, EventPhase.Bubble, Enter);

            // The panel takes the item's other actions; only an item with a submenu has a handler of its own.
            return submenu is null ? item : item.OnAction<MenuActions.OpenSubmenu>(OpenSubmenu);
        }

        // Its access key typed in its menu: a submenu opens with its first item focused; an item is chosen.
        public void Activate()
        {
            if (submenu is not null)
            {
                _ = tree.WindowOfPart(node).Focus.Focus(node);
                submenu.Open(focusFirst: true);
                return;
            }

            CloseMenus(tree, node);
            onSelect!();
        }

        // A press: a submenu opens and keeps the focus where it is; an item is chosen.
        private void Click()
        {
            if (submenu is not null)
            {
                submenu.Open(focusFirst: false);
                return;
            }

            CloseMenus(tree, node);
            onSelect!();
        }

        // The right arrow on the item opens its submenu.
        private void OpenSubmenu(in ActionEvent<MenuActions.OpenSubmenu> e)
        {
            if (e.TargetNode != node)
            {
                e.Propagate();
                return;
            }

            submenu!.Open(focusFirst: true);
        }

        // The pointer over the item gives it the focus, closes the submenu of another item beside it, and opens its own.
        private void Enter(in PointerEvent e)
        {
            if (!tree.WindowOfPart(node).Focus.CanFocus(node))
            {
                return;
            }

            CloseSubmenus(tree, tree.WindowOfPart(node).Popups.PopupContaining(node), except: node);
            _ = tree.WindowOfPart(node).Focus.Focus(node);
            submenu?.Open(focusFirst: false);
        }
    }

    // The access keys a menu opened from the keys shows while it is open.
    private sealed class MenuCues(UiWindow window)
    {
        private bool _held;

        public void Hold()
        {
            if (!_held && window.Focus.LastInputWasKeyboard)
            {
                _held = true;
                window.HoldMenuCues();
            }
        }

        public void Release()
        {
            if (_held)
            {
                _held = false;
                window.ReleaseMenuCues();
            }
        }
    }

    // The submenu of an item: a menu to its right, open while its signal is true.
    private sealed class Submenu
    {
        private readonly UiTree _tree;
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly PopupBlock _block;
        private NodeHandle _panel;
        private bool _focusFirst;

        public Submenu(UiTree tree, NodeHandle item, Func<Element> panel)
        {
            _tree = tree;
            _block = OpenMenu(tree, item, _open, panel, new PopupOptions { Placement = PopupPlacement.Right }, Opened);
        }

        // Opens the submenu; the keys also focus its first item, there or in a submenu open already.
        public void Open(bool focusFirst)
        {
            if (_block.Popup is { Closing: false } popup)
            {
                // A submenu open from this one closes first, so that its scope is not the top one the focus moves in.
                if (focusFirst)
                {
                    CloseSubmenus(_tree, popup, except: default);
                    FocusMenu(_tree, _panel, last: false);
                }

                return;
            }

            _focusFirst = focusFirst;
            _open.Set(true);
        }

        private void Opened(NodeHandle panel)
        {
            _panel = panel;
            if (_focusFirst)
            {
                FocusMenu(_tree, panel, last: false);
            }
        }
    }

    // What ContextMenu takes: the right button's up over the node, and the keys that ask for the menu while the focus is in it.
    private sealed class ContextTrigger(ContextMenuHost host)
    {
        public void Up(in PointerEvent e)
        {
            if (e.Button == PointerButton.Right)
            {
                e.StopPropagation();
                host.OpenAt(e.Position);
            }
        }

        public void LongPress(in PointerEvent e)
        {
            e.StopPropagation();
            host.OpenAt(e.Position);
        }

        public void Ask(in ActionEvent<MenuActions.OpenContextMenu> e) => host.OpenBelow();

        public void KeyUp(in KeyEvent e)
        {
            if (IsMenuKeyUp(e))
            {
                e.StopPropagation();
                host.OpenBelow();
            }
        }
    }

    // A context menu's popup: a menu opened at a point, or below its node, each time it is asked for (design §13.1, "ContextMenu").
    // The text field and the selection area open theirs with it.
    private sealed class ContextMenuHost
    {
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly PopupBlock _block;

        public ContextMenuHost(UiTree tree, NodeHandle target, Func<Element> panel, bool leavesState = false) =>
            _block = OpenMenu(tree, target, _open, panel, new PopupOptions { LeavesAnchorState = leavesState }, FocusFirst(tree), contextMenu: true);

        // Whether the menu is open or leaving: while it closes, it gives the focus back to its node.
        public bool IsOpen => _block.Popup is not null;

        // At a point of the window, in logical pixels: the pointer's, or the caret's.
        public void OpenAt(Vector2 point) => Open(PopupPlacement.AtPoint(point));

        // Below the node, from its left edge.
        public void OpenBelow() => Open(PopupPlacement.Below);

        // A menu open already is closed first, so that it opens again at the new place.
        private void Open(PopupPlacement placement)
        {
            if (_block.Popup is { Closing: false })
            {
                _block.Dismiss();
            }

            _block.Options = _block.Options with { Placement = placement };
            _open.Set(true);
        }
    }
}
