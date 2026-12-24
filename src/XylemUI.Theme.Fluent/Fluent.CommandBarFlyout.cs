using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent command bar flyout (design §13.1, "The menu and toolbar group", "Theme"). Fluent v9 has no command bar flyout: it is
// made of Fluent's toolbar and menu, which Fluent.CommandBar's bar and "More" menu copy. It is called as Fluent.CommandBarFlyout(anchor,
// ...), not on the anchor, for the same reason as Fluent.Flyout (CS0121).
public static partial class Fluent
{
    /// <summary>
    /// Opens a command bar flyout against the anchor
    /// (<see cref="Primitive.CommandBarFlyout(Element, Signal{bool}, IReadOnlyList{CommandBarItem}, IReadOnlyList{CommandBarItem}?, CommandBarFlyoutOptions?)"/>)
    /// drawn with Fluent v9's toolbar and menu (design §13.1, "Theme"): the bar and the list in a column 4 apart on the menu's
    /// surface (<see cref="MenuList"/>'s, at least 138 wide and at most 440, WinUI's flyout bar's), the list's items 2 apart. The bar's buttons and toggles are those of
    /// <see cref="CommandBar"/>, the label placed by <paramref name="labelPosition"/>; its separators the toolbar's divider; its
    /// "More" button a subtle button holding MoreHorizontal20Filled. The list's items are those of <see cref="MenuItem(Element, Action, bool)"/>, the
    /// toggles with the checkmark of <see cref="MenuCheckboxItem(Signal{bool}, Element, bool)"/>, and its separators
    /// <see cref="MenuSeparator"/>. It fades in and slides as <see cref="Flyout"/> does.
    /// </summary>
    /// <param name="anchor">The node the flyout is placed against.</param>
    /// <param name="isOpen">Whether the flyout is open, written both ways.</param>
    /// <param name="primary">The primary items, in the bar's order.</param>
    /// <param name="secondary">The secondary items, in the list's order; <see langword="null"/> for none.</param>
    /// <param name="labelPosition">Where the bar's buttons show their labels; the icon alone by default, as WinUI's flyout bar.</param>
    /// <param name="options">How it shows and where; its looks, where they are <see langword="null"/>, and its motion, where it is
    /// <see langword="null"/>, are the theme's.</param>
    /// <returns>The anchor.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>, or a secondary item is a
    /// <see cref="CommandBarContent"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element CommandBarFlyout(
        Element anchor,
        Signal<bool> isOpen,
        IReadOnlyList<CommandBarItem> primary,
        IReadOnlyList<CommandBarItem>? secondary = null,
        CommandBarLabelPosition labelPosition = CommandBarLabelPosition.Collapsed,
        CommandBarFlyoutOptions? options = null
    )
    {
        if (labelPosition is < CommandBarLabelPosition.Right or > CommandBarLabelPosition.Collapsed)
        {
            throw new ArgumentOutOfRangeException(nameof(labelPosition), labelPosition, "The position is not a value of CommandBarLabelPosition.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        CommandBarFlyoutOptions given = options ?? new CommandBarFlyoutOptions();

        // WinUI's flyout bar shows the icons alone (CommandBarFlyout_themeresources.xaml line 639, DefaultLabelPosition Collapsed),
        // and is at most 440 wide (line 640): the bar hides what does not fit.
        CommandBarFlyoutOptions settings = given with
        {
            Button = given.Button ?? (view => BarLook(view, labelPosition)),
            MenuItem = given.MenuItem ?? MenuLook,
            Separator = given.Separator ?? (place => ToolbarSeparator(theme, place, vertical: false)),
            MoreButton = given.MoreButton ?? (() => Centered(Primitive.Icon(FluentIcons.MoreHorizontal20Filled, 20))),
            List = given.List ?? (items => Elements.Column(items).Gap(2)),
            Panel = given.Panel ?? (column => MenuSurface(theme, column.Gap(4), maxWidth: 440)),
            Motion = given.Motion ?? PopoverMotion(given.Placement),
        };
        var dress = new CommandBarDress(
            (node, look, item) => DressBarItem(theme, node, look, item, labelPosition),
            (node, look, item) => DressItem(theme, node),
            (more, look) =>
                ButtonDress.Dress(
                    theme,
                    more,
                    look,
                    ButtonAppearance.Subtle,
                    null,
                    ButtonSize.Medium,
                    ButtonShape.Rounded,
                    ButtonKind.IconOnly,
                    joinable: false
                )
        );
        return Primitive.CommandBarFlyout(anchor, isOpen, primary, secondary, settings, dress);
    }
}
