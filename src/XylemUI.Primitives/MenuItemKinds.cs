using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The kinds of a menu's items beside the plain one (design §13.1, "The menu and toolbar group", "The kinds of menu items").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a menu's item that checks and unchecks a value (design §13.1, "The kinds of menu items"): choosing it, as for
    /// <see cref="MenuItem(Element, Action, bool)"/>, closes the menus it is in and then turns the value over. The item has the
    /// checked pseudo-state while the value is true, and assistive technology reads it as a check item of a menu.
    /// </summary>
    /// <param name="value">The value the item shows and turns over.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuCheckboxItem(Signal<bool> value, Element content, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(value);
        Element item = Box(content).Focusable().Disabled(!enabled);
        UiTree tree = item.Tree!;
        RequireScope(nameof(MenuCheckboxItem));
        var state = new MenuItemState(tree, item.Node, () => value.Set(!value.Peek()), submenu: null);
        item = state.Attach(item, Roles.MenuItemCheckBox);
        var check = new CheckMark(tree, item.Node, value, keys: null, Roles.MenuItemCheckBox, Roles.CheckedMenuItemCheckBox);
        _ = Effect.Create(check.Show);
        return item;
    }

    /// <summary>
    /// Makes a menu's check item that names an action (design §13.1, "The kinds of menu items"): it is chosen, disabled, and given
    /// its keys as <see cref="MenuItem(IAction, Func{Computed{KeyBinding?}, Element})"/> is, and the app's signal says whether it
    /// is checked; the action, not the item, changes what the signal reads.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="isChecked">Whether the item shows as checked.</param>
    /// <param name="content">Makes the content from the row of the keymap whose keys ask for the action, as for
    /// <see cref="MenuItem(IAction, Func{Computed{KeyBinding?}, Element})"/>.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuCheckboxItem(IAction action, IReadOnlySignal<bool> isChecked, Func<Computed<KeyBinding?>, Element> content)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(isChecked);
        ArgumentNullException.ThrowIfNull(content);
        UiTree tree = UiWindow.Current?.Tree
            ?? throw new InvalidOperationException("MenuCheckboxItem is made while a window's root function runs; no window is current.");
        RequireScope(nameof(MenuCheckboxItem));
        bool inMenu = MenuContext.TryUseInside(out NodeHandle context);
        var named = new NamedAction(tree.CurrentWindow, action, inMenu, context);
        Computed<KeyBinding?> keys = Computed.Create(named.Keys);
        Element item = Box(content(keys)).Focusable().Disabled(Computed.Create(named.Unavailable));
        var state = new MenuItemState(tree, item.Node, named.Dispatch, submenu: null);
        item = state.Attach(item, Roles.MenuItemCheckBox);
        var check = new CheckMark(tree, item.Node, isChecked, keys, Roles.MenuItemCheckBox, Roles.CheckedMenuItemCheckBox);
        _ = Effect.Create(check.Show);
        return item;
    }

    /// <summary>
    /// Makes a menu's check item that runs a callback (design §13.1, "The app's menu as data"): it is chosen as
    /// <see cref="MenuItem(Element, Action, bool)"/> is, and the app's signal says whether it is checked; the callback, not the
    /// item, changes what the signal reads.
    /// </summary>
    /// <param name="isChecked">Whether the item shows as checked.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onSelect">What choosing the item runs, after the menus closed.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    internal static Element MenuCheckItem(IReadOnlySignal<bool> isChecked, Element content, Action onSelect, bool enabled)
    {
        Element item = Box(content).Focusable().Disabled(!enabled);
        UiTree tree = item.Tree!;
        RequireScope(nameof(MenuCheckItem));
        var state = new MenuItemState(tree, item.Node, onSelect, submenu: null);
        item = state.Attach(item, Roles.MenuItemCheckBox);
        var check = new CheckMark(tree, item.Node, isChecked, keys: null, Roles.MenuItemCheckBox, Roles.CheckedMenuItemCheckBox);
        _ = Effect.Create(check.Show);
        return item;
    }

    /// <summary>
    /// Makes a menu's item that chooses one value of a group (design §13.1, "The kinds of menu items"): choosing it closes the
    /// menus it is in and then writes its value to the group's signal. The item has the checked pseudo-state while the group's
    /// value equals its own (<see cref="EqualityComparer{T}.Default"/>), and assistive technology reads it as a radio item of a menu.
    /// </summary>
    /// <typeparam name="T">The type of the group's value.</typeparam>
    /// <param name="group">The group's value, which the items of the group share.</param>
    /// <param name="value">The value this item chooses.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuRadioItem<T>(Signal<T> group, T value, Element content, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(group);
        Element item = Box(content).Focusable().Disabled(!enabled);
        UiTree tree = item.Tree!;
        RequireScope(nameof(MenuRadioItem));
        var state = new MenuItemState(tree, item.Node, () => group.Set(value), submenu: null);
        item = state.Attach(item, Roles.MenuItemRadio);
        var chosen = Computed.Create(() => EqualityComparer<T>.Default.Equals(group.Get(), value));
        var check = new CheckMark(tree, item.Node, chosen, keys: null, Roles.MenuItemRadio, Roles.CheckedMenuItemRadio);
        _ = Effect.Create(check.Show);
        return item;
    }

    /// <summary>
    /// Makes a line between a menu's items (design §13.1, "The kinds of menu items"): a box that takes no focus, so the keys pass
    /// over it, and that assistive technology reads as a separator. Its look is the app's or the theme's.
    /// </summary>
    /// <returns>The separator.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running.</exception>
    public static Element MenuSeparator()
    {
        Element separator = Box();
        separator.Tree!.SetPartAccessibility(separator.Node, Roles.Separator);
        return separator;
    }

    /// <summary>
    /// Makes the heading of a group of a menu's items (design §13.1, "The kinds of menu items"): a box that holds the content and
    /// takes no focus, so the keys pass over it.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <returns>The heading.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running.</exception>
    public static Element MenuGroupHeader(Element content) => Box(content);

    // The checked state of a check or radio item: the pseudo-state for its look, and its role with the state and the keys it shows
    // (design §4.4.1, "The shape of AX4") to assistive technology, written again when the value, the keymap, or the language changes.
    private sealed class CheckMark(
        UiTree tree,
        NodeHandle node,
        IReadOnlySignal<bool> isChecked,
        Computed<KeyBinding?>? keys,
        AccessibilityInfo off,
        AccessibilityInfo checkedRole
    )
    {
        private readonly IReadOnlySignal<PrimitiveStrings>? _strings = keys is null ? null : PrimitiveStrings.Use();

        public void Show()
        {
            bool on = isChecked.Get();
            KeyBinding? bound = keys?.Get();
            if (!tree.Nodes.IsAlive(node))
            {
                return;
            }

            tree.SetPseudoState(node, PseudoState.Checked, on);
            AccessibilityInfo role = on ? checkedRole : off;
            tree.SetPartAccessibility(node, bound is null ? role : role with { KeyboardShortcut = bound.ToDisplayString(_strings!.Get()) });
        }
    }
}
