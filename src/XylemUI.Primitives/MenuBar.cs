using System.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The menu bar (design §13.1, "The window's access keys, the label, and the menu bar").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a menu bar (design §13.1, "The menu bar"): a row of <see cref="MenuBarItem"/>s with no look of its own. Alt alone (down
    /// and up with no other key between) or F10 selects it: the first item takes the focus, and no menu opens. While it is selected,
    /// Left and Right move between the items, round at the ends; Down, Enter, and Space open the item's menu with its first item
    /// focused, and Up with its last; a letter is an item's access key without Alt. Alt's down and F10 leave it, closing a menu open,
    /// and give the focus back to where it was, and so does Esc while no menu is open; Esc while a menu is open closes the menu only.
    /// Choosing a menu's item leaves it too, before the item's action runs; the focus moving out of the bar and its menus leaves it
    /// with no focus given back. While a menu is open, Left and Right that the menu does not take open the next item's menu. Alt
    /// alone and F10 do not select it while another popup is open, a tooltip apart. The items take no focus while the bar is not
    /// selected, so Tab does not stop at them.
    /// </summary>
    /// <param name="items">The items, each made by <see cref="MenuBarItem"/>.</param>
    /// <returns>The menu bar.</returns>
    /// <exception cref="ArgumentException">An item is not made by <see cref="MenuBarItem"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuBar(params ReadOnlySpan<Element> items)
    {
        Element bar = Row(items);
        UiTree tree = bar.Tree!;
        tree.SetPartAccessibility(bar.Node, Roles.MenuBar);
        RequireScope(nameof(MenuBar));
        var state = new MenuBarState(tree, bar.Node);
        foreach (Element item in items)
        {
            MenuBarItemState barItem = BarItemOf(tree, item.Node)
                ?? throw new ArgumentException("A menu bar takes the items MenuBarItem makes.", nameof(items));
            barItem.Bar = state;
            state.Items.Add(barItem);
        }

        UiWindow window = tree.WindowOf(bar.Node);
        MenuBars bars = BarsOf.GetValue(window, static _ => new MenuBars());
        bars.All.Add(state);
        window.MenuBarKeys ??= MenuBarKeyOf;
        Scope.OnCleanup(() =>
        {
            _ = bars.All.Remove(state);
            state.Removed();
        });
        return bar.On(FocusEventKind.FocusOut, EventPhase.Bubble, state.FocusOut);
    }

    /// <summary>
    /// Makes an item of a <see cref="MenuBar(ReadOnlySpan{Element})"/> (design §13.1, "The menu bar"): a box that holds the content and opens the menu of
    /// the panel below it. A press on it opens the menu, and a press while it is open closes it; the pointer coming over it while
    /// another item's menu is open opens its menu in place of that one. The access key of an <see cref="AccessText"/> in the content
    /// (Alt and its letter, from anywhere in the window) selects the bar and opens the menu with its first item focused.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent, usually an <see cref="AccessText"/>.</param>
    /// <param name="panel">The menu's panel, as for <see cref="Menu"/>.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuBarItem(Element content, Func<Element> panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        Element item = Box(content);
        UiTree tree = item.Tree!;
        RequireScope(nameof(MenuBarItem));
        var state = new MenuBarItemState(tree, item.Node, panel);
        RegisterHost(tree, item.Node, new MenuBarItemHost(state));
        RegisterItem(tree, item.Node, state.OpenFromKey);
        item.Tree!.SetPartAccessibility(item.Node, Roles.MenuItem);
        return item.OnClick(state.Click)
            .PartKeyContext(PrimitiveKeyBindings.MenuBarContext)
            .On(KeyEventKind.Down, EventPhase.Bubble, state.KeyDown)
            .OnActionsOf<MenuBarAction>(state.Act)
            .On(PointerEventKind.Enter, EventPhase.Bubble, state.Enter);
    }

    // The menu bar item a node is, if it is one.
    private static MenuBarItemState? BarItemOf(UiTree tree, NodeHandle node) =>
        AccessKeys.TryGetValue(tree, out AccessKeyRegistry? registry)
        && registry.Hosts.TryGetValue(node, out AccessKeyHost? host)
        && host is MenuBarItemHost barItem
            ? barItem.Item
            : null;

    // Alt alone and F10 (design §13.1, "The menu bar"), for the first menu bar of the window that shows. Alt's down and F10 leave a
    // bar that is selected or has a menu open; Alt's up and F10 select one, while no popup but a tooltip is open.
    private static bool MenuBarKeyOf(WindowInput input, MenuBarKey key)
    {
        UiTree tree = input.Tree;
        if (!BarsOf.TryGetValue(input.Window, out MenuBars? bars))
        {
            return false;
        }

        MenuBarState? bar = bars.All.Find(b => Shows(tree, b.Node));
        if (bar is null)
        {
            return false;
        }

        if (key != MenuBarKey.AltUp && (bar.Selected || bar.OpenItem is not null))
        {
            bar.Leave(restore: true);
            return true;
        }

        return key != MenuBarKey.AltDown && !PopupOpen(input.Window) && bar.Select();
    }

    // Whether a standard popup or a drag's preview is open that is not leaving: a tooltip and a popup that takes no focus (a
    // notification, design §7.3, "The three kinds of popup") stay open while the bar is used, and a popup that keeps the focus in its
    // field (a candidate list) closes when the bar takes the focus.
    private static bool PopupOpen(UiWindow window)
    {
        IReadOnlyList<PopupHandle> open = window.Popups.Opened;
        for (int i = 0; i < open.Count; i++)
        {
            if (!open[i].Closing && !open[i].Options.IsTooltip && !open[i].Options.IsTransientShow && !open[i].Options.IsAttachedShow)
            {
                return true;
            }
        }

        return false;
    }

    // A menu bar: its items, whether it is selected, and where the focus was before.
    private sealed class MenuBarState(UiTree tree, NodeHandle node)
    {
        private NodeHandle _restore;

        // The window whose access keys a selected bar holds.
        private UiWindow? _cues;

        // Where the focus was before the bar was selected: the context node of the bar's menus.
        public NodeHandle Restore => _restore;

        public NodeHandle Node => node;

        public List<MenuBarItemState> Items { get; } = [];

        public bool Selected { get; private set; }

        // The item whose menu is open, if any.
        public MenuBarItemState? OpenItem
        {
            get
            {
                foreach (MenuBarItemState item in Items)
                {
                    if (item.IsOpen)
                    {
                        return item;
                    }
                }

                return null;
            }
        }

        // Selects the bar: its items take the focus, and the first that shows, or the one given, takes it. The bar shows the access
        // keys while it is selected (design §13.1, "Access keys").
        public bool Select(MenuBarItemState? item = null)
        {
            if (Selected)
            {
                return item is null || tree.WindowOfPart(node).Focus.Focus(item.Node);
            }

            NodeHandle before = tree.WindowOfPart(node).Focus.Focused;
            SetFocusable(true);
            MenuBarItemState? target = item ?? Items.Find(i => tree.WindowOfPart(node).Focus.CanFocus(i.Node));
            if (target is null || !tree.WindowOfPart(node).Focus.Focus(target.Node))
            {
                SetFocusable(false);
                return false;
            }

            Selected = true;
            _restore = before;
            _cues = tree.WindowOfPart(node);
            _cues.HoldMenuCues();
            return true;
        }

        // Leaves the bar: its menu closes, and the focus goes back to where it was before the bar was selected, when it is asked and
        // that node can take it; the items take no focus again.
        public void Leave(bool restore)
        {
            OpenItem?.Close();
            if (!Selected)
            {
                return;
            }

            Selected = false;
            NodeHandle back = _restore;
            _restore = default;
            if (restore && tree.WindowOfPart(node).Focus.CanFocus(back))
            {
                _ = tree.WindowOfPart(node).Focus.Focus(back);
            }

            SetFocusable(false);
            ReleaseCues();
        }

        private void ReleaseCues()
        {
            _cues?.ReleaseMenuCues();
            _cues = null;
        }

        // The bar is gone: its hold on the access keys ends. Its menus close and the focus moves with the nodes that go.
        public void Removed()
        {
            if (Selected)
            {
                Selected = false;
                ReleaseCues();
            }
        }

        // Opens an item's menu, closing another one open; a selected bar gives the item the focus first, so that the menu gives it
        // back when it closes.
        public void Open(MenuBarItemState item, bool last)
        {
            MenuBarItemState? open = OpenItem;
            if (open is not null && open != item)
            {
                open.Close();
            }

            if (Selected)
            {
                _ = tree.WindowOfPart(node).Focus.Focus(item.Node);
            }

            item.Open(last);
        }

        // The next item that shows, round the ends: its menu opens in place of the one open, or it takes the focus.
        public void Move(MenuBarItemState from, int step, bool openMenu)
        {
            int at = Items.IndexOf(from);
            for (int i = 1; i < Items.Count; i++)
            {
                MenuBarItemState next = Items[(((at + (step * i)) % Items.Count) + Items.Count) % Items.Count];
                if (!Shows(tree, next.Node))
                {
                    continue;
                }

                if (openMenu)
                {
                    Open(next, last: false);
                }
                else
                {
                    _ = tree.WindowOfPart(node).Focus.Focus(next.Node);
                }

                return;
            }
        }

        // The focus moving out of the bar and its menus leaves it, with no focus given back.
        public void FocusOut(in FocusEvent e)
        {
            if (Selected && !Inside(tree.WindowOfPart(node).Focus.Focused))
            {
                Leave(restore: false);
            }
        }

        // Whether a node is in the bar or in a popup opened from it.
        private bool Inside(NodeHandle at)
        {
            for (; !at.IsNone && tree.Nodes.IsAlive(at); at = tree.KeyParent(at))
            {
                if (at == node)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetFocusable(bool focusable)
        {
            foreach (MenuBarItemState item in Items)
            {
                if (tree.Nodes.IsAlive(item.Node))
                {
                    tree.SetFocusable(item.Node, focusable);
                }
            }
        }
    }

    // One item of a menu bar: its menu, below it.
    private sealed class MenuBarItemState
    {
        private readonly UiTree _tree;
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly PopupBlock _block;
        private NodeHandle _panel;
        private bool _last;

        public MenuBarItemState(UiTree tree, NodeHandle node, Func<Element> panel)
        {
            _tree = tree;
            Node = node;

            // A press outside the menu, on this item included, closes it and goes no further, as a Win32 menu does: a press on the
            // item while its menu is open closes the menu, and does not open it again.
            _block = OpenMenu(tree, node, _open, panel, new PopupOptions { ConsumeOutsidePress = true }, Opened);
        }

        public NodeHandle Node { get; }

        public MenuBarState? Bar { get; set; }

        public bool IsOpen => _block.Popup is { Closing: false };

        // Opens the menu with its first or its last item focused, there or in the menu open already.
        public void Open(bool last)
        {
            if (IsOpen)
            {
                FocusMenu(_tree, _panel, last);
                return;
            }

            _last = last;
            _open.Set(true);
        }

        public void Close()
        {
            if (IsOpen)
            {
                _block.Dismiss();
            }
        }

        // Its access key: the bar is selected with this item, and its menu opens with its first item focused.
        public void OpenFromKey()
        {
            if (Bar is not null && Bar.Select(this))
            {
                Bar.Open(this, last: false);
            }
        }

        public void Click()
        {
            if (Bar is not null)
            {
                Bar.Open(this, last: false);
            }
        }

        // The item's actions. The left and the right arrow on the item while the bar is selected move to the item before or
        // after; those its open menu did not take open the menu before or after. The other arrows, Enter, and Space on the item
        // open its menu, the up arrow with the last item focused.
        public void Act(in ActionEvent<MenuBarAction> e)
        {
            bool inMenu = e.TargetNode != Node;
            if (Bar is not { } bar || (inMenu && (e.Action.Step == MenuBarStep.Open || !IsOpen)))
            {
                e.Propagate();
                return;
            }

            switch (e.Action.Step)
            {
                case MenuBarStep.Previous:
                    bar.Move(this, -1, openMenu: inMenu);
                    break;
                case MenuBarStep.Next:
                    bar.Move(this, 1, openMenu: inMenu);
                    break;
                default:
                    bar.Open(this, last: ((MenuBarActions.Open)e.Action).Last);
                    break;
            }
        }

        // The access keys of the items and Esc, while the bar is selected with the focus on the item. Esc is a key here and no
        // row: with no popup open its default action is not handled, and the key comes here.
        public void KeyDown(in KeyEvent e)
        {
            if (Bar is not { } bar || e.TargetNode != Node)
            {
                return;
            }

            // A letter or a digit, with Alt or Shift or neither, is an item's access key in the selected bar.
            if (
                (e.Modifiers & ~(KeyModifiers.Alt | KeyModifiers.Shift)) == 0
                && Rune.IsLetterOrDigit(e.KeyChar)
                && e.KeyChar.IsBmp
                && ChooseByKey(_tree, bar.Node, (char)e.KeyChar.Value)
            )
            {
                e.StopPropagation();
                return;
            }

            if (e.Modifiers == KeyModifiers.None && e.Key == Key.Escape)
            {
                bar.Leave(restore: true);
                e.StopPropagation();
            }
        }

        // The pointer over the item while another item's menu is open opens this one's in its place.
        public void Enter(in PointerEvent e)
        {
            if (Bar is { } bar && bar.OpenItem is { } open && open != this && Shows(_tree, Node))
            {
                bar.Open(this, last: false);
            }
        }

        private void Opened(NodeHandle panel)
        {
            _panel = panel;
            FocusMenu(_tree, panel, _last);
        }
    }

    // A menu bar item's access key, from anywhere in the window: it selects the bar and opens the menu, while the item shows and no
    // modal popup is open.
    private sealed class MenuBarItemHost(MenuBarItemState item) : AccessKeyHost
    {
        public MenuBarItemState Item => item;

        public override AccessKeyTarget? TargetOf(UiTree tree, NodeHandle node) =>
            Shows(tree, node) && !ModalOpen(tree.WindowOfPart(node)) ? new AccessKeyTarget(node, node, (_, _, _) => item.OpenFromKey()) : null;

        private static bool ModalOpen(UiWindow window)
        {
            IReadOnlyList<PopupHandle> open = window.Popups.Opened;
            for (int i = 0; i < open.Count; i++)
            {
                if (!open[i].Closing && open[i].Options.IsModal)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
