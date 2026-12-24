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
    public static Element MenuBar(IReadOnlyList<AppSubmenu> menus) => MenuBar(menus, AppMenuKit.Plain);

    /// <summary>
    /// Makes a menu bar from an app's menu written as data, with the kit's parts: the primitives' with no look, or a theme's
    /// (Theme.Fluent's <c>Fluent.MenuBar</c>). How the entries are read is the same for both.
    /// </summary>
    /// <param name="menus">The menus of the bar, in its order.</param>
    /// <param name="kit">The parts the bar and its menus are made of.</param>
    /// <returns>The menu bar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="menus"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A menu is <see langword="null"/>.</exception>
    internal static Element MenuBar(IReadOnlyList<AppSubmenu> menus, AppMenuKit kit)
    {
        ArgumentNullException.ThrowIfNull(menus);
        var items = new Element[menus.Count];
        for (int i = 0; i < items.Length; i++)
        {
            AppSubmenu menu = menus[i] ?? throw new ArgumentException("A menu bar's menu is null.", nameof(menus));
            items[i] = kit.BarItem(AccessTextOf(menu.Title), () => AppMenuPanel(menu, kit)).Disabled(!menu.Enabled);
        }

        return kit.Bar(items);
    }

    // The panel of a menu written as data: its entries, made now, in the kit's panel.
    private static Element AppMenuPanel(AppSubmenu menu, AppMenuKit kit)
    {
        IReadOnlyList<AppMenuItem> entries = menu.Items() ?? throw new ArgumentException("A menu's entries are null.", nameof(menu));
        var items = new Element[entries.Count];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = AppMenuEntry(entries[i] ?? throw new ArgumentException("A menu's entry is null.", nameof(menu)), kit);
        }

        return kit.Panel(items);
    }

    private static Element AppMenuEntry(AppMenuItem entry, AppMenuKit kit) =>
        entry switch
        {
            AppMenuAction action => action.Checked is { } isChecked
                ? kit.ActionCheckItem(action.Action, isChecked, keys => kit.ActionContent(AccessTextOf(action.MarkedTitle), AppMenuKeys(keys)))
                : kit.ActionItem(action.Action, keys => kit.ActionContent(AccessTextOf(action.MarkedTitle), AppMenuKeys(keys))),
            AppMenuCommand command => command.Checked is { } isChecked
                ? kit.CheckItem(isChecked, AccessTextOf(command.Title), command.OnSelect ?? NoSelect, command.CanChoose)
                : kit.Item(AccessTextOf(command.Title), command.OnSelect ?? NoSelect, command.CanChoose),
            AppSubmenu submenu => kit.Submenu(AccessTextOf(submenu.Title), () => AppMenuPanel(submenu, kit), submenu.Enabled),
            _ => kit.Separator(),
        };

    // The keys that ask for an entry's action, in the window's language. The text is left out of the entry's name: the entry gives
    // assistive technology the keys as its keyboard shortcut (MenuItem).
    private static Element AppMenuKeys(Computed<KeyBinding?> keys)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        return Elements
            .Text(() => keys.Get() is { } bound ? bound.ToDisplayString(strings.Get()) : string.Empty)
            .Accessible(new AccessibilityInfo { Excluded = true });
    }

    // What an entry with no callback runs: it is disabled, so it is never chosen.
    private static void NoSelect() { }
}

/// <summary>
/// The parts a menu bar made from data is made of (design §13.1, "The app's menu as data"): the primitives' with no look, or a
/// theme's. The kit only makes the parts; which entry becomes which part is the menu bar's.
/// </summary>
internal sealed class AppMenuKit
{
    /// <summary>
    /// Gets the kit of the primitives' parts, which have no look: the panel is a column, and an action entry's content is its title
    /// and then its keys, 16 apart.
    /// </summary>
    public static AppMenuKit Plain { get; } =
        new()
        {
            Bar = static items => Primitive.MenuBar(items),
            BarItem = Primitive.MenuBarItem,
            Panel = static items => Elements.Column(items),
            ActionItem = Primitive.MenuItem,
            ActionCheckItem = Primitive.MenuCheckboxItem,
            Item = Primitive.MenuItem,
            CheckItem = Primitive.MenuCheckItem,
            Submenu = Primitive.SubmenuItem,
            Separator = Primitive.MenuSeparator,
            ActionContent = static (title, keys) => Elements.Row(title, keys).Gap(16),
        };

    /// <summary>Gets the function that makes the bar from its items.</summary>
    public required Func<Element[], Element> Bar { get; init; }

    /// <summary>Gets the function that makes an item of the bar from its title and its menu's panel.</summary>
    public required Func<Element, Func<Element>, Element> BarItem { get; init; }

    /// <summary>Gets the function that makes a menu's panel from its entries.</summary>
    public required Func<Element[], Element> Panel { get; init; }

    /// <summary>Gets the function that makes an entry that names an action.</summary>
    public required Func<IAction, Func<Computed<KeyBinding?>, Element>, Element> ActionItem { get; init; }

    /// <summary>Gets the function that makes a check entry that names an action.</summary>
    public required Func<IAction, IReadOnlySignal<bool>, Func<Computed<KeyBinding?>, Element>, Element> ActionCheckItem { get; init; }

    /// <summary>Gets the function that makes an entry with a callback.</summary>
    public required Func<Element, Action, bool, Element> Item { get; init; }

    /// <summary>Gets the function that makes a check entry with a callback.</summary>
    public required Func<IReadOnlySignal<bool>, Element, Action, bool, Element> CheckItem { get; init; }

    /// <summary>Gets the function that makes an entry that opens a submenu.</summary>
    public required Func<Element, Func<Element>, bool, Element> Submenu { get; init; }

    /// <summary>Gets the function that makes a separator.</summary>
    public required Func<Element> Separator { get; init; }

    /// <summary>Gets the function that makes an action entry's content from its title and its keys.</summary>
    public required Func<Element, Element, Element> ActionContent { get; init; }
}
