using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The menu bar made from an app's menu written as data (design §13.1, "The app's menu as data").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a <see cref="MenuBar(ReadOnlySpan{Element})"/> from an app's menu written as data (design §13.1, "The app's menu as
    /// data"): one <see cref="MenuBarItem"/> for each menu, its title an access text, so that Alt and the
    /// letter after the title's <c>_</c> open it. A menu's entries are made each time it opens, in a
    /// column: an <see cref="AppMenuAction"/> as <see cref="MenuItem(IAction, Func{Computed{KeyBinding?}, Element})"/>, or
    /// <see cref="MenuCheckboxItem(IAction, IReadOnlySignal{bool}, Func{Computed{KeyBinding?}, Element})"/> when it has a check,
    /// its title and then the keys that ask for its action; an <see cref="AppMenuCommand"/> as
    /// <see cref="MenuItem(Element, Action, bool)"/>, disabled when it cannot be chosen, and read as a check item when it has a
    /// check; an <see cref="AppSubmenu"/> as <see cref="SubmenuItem"/>; and an <see cref="AppMenuSeparator"/> as
    /// <see cref="MenuSeparator"/>. A menu of the bar that is not <see cref="AppSubmenu.Enabled"/> is disabled: the keys and the
    /// access keys pass over it, and it does not open. The titles are access texts, read again when the signals they read change; the title an
    /// <see cref="AppMenuAction"/> takes from its action has no key. It has no look.
    /// </summary>
    /// <param name="menus">The menus of the bar, in its order.</param>
    /// <returns>The menu bar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="menus"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A menu is <see langword="null"/>; or, when a menu opens, an entry is
    /// <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MenuBar(IReadOnlyList<AppSubmenu> menus)
    {
        ArgumentNullException.ThrowIfNull(menus);
        var items = new Element[menus.Count];
        for (int i = 0; i < items.Length; i++)
        {
            AppSubmenu menu = menus[i] ?? throw new ArgumentException("A menu bar's menu is null.", nameof(menus));
            items[i] = MenuBarItem(AccessTextOf(menu.Title), () => AppMenuPanel(menu)).Disabled(!menu.Enabled);
        }

        return MenuBar(items);
    }

    // The panel of a menu written as data: its entries, made now, in a column.
    private static Element AppMenuPanel(AppSubmenu menu)
    {
        IReadOnlyList<AppMenuItem> entries = menu.Items() ?? throw new ArgumentException("A menu's entries are null.", nameof(menu));
        var items = new Element[entries.Count];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = AppMenuEntry(entries[i] ?? throw new ArgumentException("A menu's entry is null.", nameof(menu)));
        }

        return Column(items);
    }

    private static Element AppMenuEntry(AppMenuItem entry) =>
        entry switch
        {
            AppMenuAction action => action.Checked is { } isChecked
                ? MenuCheckboxItem(action.Action, isChecked, keys => AppMenuActionContent(action, keys))
                : MenuItem(action.Action, keys => AppMenuActionContent(action, keys)),
            AppMenuCommand command => command.Checked is { } isChecked
                ? MenuCheckItem(isChecked, AccessTextOf(command.Title), command.OnSelect ?? NoSelect, command.CanChoose)
                : MenuItem(AccessTextOf(command.Title), command.OnSelect ?? NoSelect, command.CanChoose),
            AppSubmenu submenu => SubmenuItem(AccessTextOf(submenu.Title), () => AppMenuPanel(submenu), submenu.Enabled),
            _ => MenuSeparator(),
        };

    // An item that names an action: its title, then the keys that ask for the action, in the window's language. The keys' text is
    // left out of the item's name: the item gives assistive technology the keys as its keyboard shortcut (MenuItem).
    private static Element AppMenuActionContent(AppMenuAction action, Computed<KeyBinding?> keys)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        return Row(
                AccessTextOf(action.MarkedTitle),
                Elements
                    .Text(() => keys.Get() is { } bound ? bound.ToDisplayString(strings.Get()) : string.Empty)
                    .Accessible(new AccessibilityInfo { Excluded = true })
            )
            .Gap(16);
    }

    // What an entry with no callback runs: it is disabled, so it is never chosen.
    private static void NoSelect() { }
}
