using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent command bar (design §13.1, "The menu and toolbar group", "Theme").
public static partial class Fluent
{
    /// <summary>
    /// Makes a command bar (<see cref="Primitive.CommandBar(IReadOnlyList{CommandBarItem}, IReadOnlyList{CommandBarItem}?, CommandBarOptions?)"/>)
    /// drawn as Fluent v9's toolbar (design §13.1, "The menu and toolbar group", "Theme"): its items in the middle of its cross axis,
    /// with a padding of 4 8, 0 4, or 4 20 (above and below, at the sides) for a medium, small, or large bar, in a row or a column;
    /// its buttons and toggles the medium subtle buttons of <see cref="Button"/> and
    /// <see cref="ToggleButton"/>, the label placed by <paramref name="labelPosition"/>; its separators a line of strokeWidthThin in
    /// colorNeutralStroke2 with 12 on each side; its "More" button a subtle button holding MoreHorizontal20Filled, as Fluent v9's
    /// overflowing toolbar shows; and its "More" menu the panel and the items of <see cref="MenuList"/> and <see cref="MenuItem(Element, Action, bool)"/>,
    /// the toggles with the checkmark of <see cref="MenuCheckboxItem(Signal{bool}, Element, bool)"/>. The icons are the items' own,
    /// at the size they make them.
    /// </summary>
    /// <param name="primary">The primary items, in the bar's order.</param>
    /// <param name="secondary">The secondary items, which the "More" menu always shows; <see langword="null"/> for none.</param>
    /// <param name="labelPosition">Where the bar's buttons show their labels.</param>
    /// <param name="vertical">Whether the bar is a column.</param>
    /// <param name="from">The end the items of the same priority are moved to the menu from.</param>
    /// <param name="size">The bar's size, which sets its padding; the buttons are medium in every size, as Fluent's.</param>
    /// <returns>The command bar.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>, a secondary item is a <see cref="CommandBarContent"/>,
    /// or a content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element CommandBar(
        IReadOnlyList<CommandBarItem> primary,
        IReadOnlyList<CommandBarItem>? secondary = null,
        CommandBarLabelPosition labelPosition = CommandBarLabelPosition.Right,
        bool vertical = false,
        OverflowFrom from = OverflowFrom.End,
        ButtonSize size = ButtonSize.Medium
    )
    {
        if (labelPosition is < CommandBarLabelPosition.Right or > CommandBarLabelPosition.Collapsed)
        {
            throw new ArgumentOutOfRangeException(nameof(labelPosition), labelPosition, "The position is not a value of CommandBarLabelPosition.");
        }

        Check(ButtonAppearance.Subtle, size, ButtonShape.Rounded);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var options = new CommandBarOptions
        {
            Vertical = vertical,
            From = from,
            Button = view => BarLook(view, labelPosition),
            MenuItem = MenuLook,
            Separator = place => ToolbarSeparator(theme, place, vertical),
            MoreButton = () => Centered(Primitive.Icon(FluentIcons.MoreHorizontal20Filled, 20)),
            Panel = MenuList,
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
                    opens: true,
                    joinable: false
                )
        );
        Element bar = Primitive.CommandBar(primary, secondary, options, dress).AlignItems(AlignItems.Center);

        // Fluent's toolbar (useToolbarStyles.styles.ts lines 15 to 26): a padding of 4 8 that the size changes, in a row or a column.
        return size switch
        {
            ButtonSize.Small => bar.Padding(4, 0),
            ButtonSize.Large => bar.Padding(20, 4),
            _ => bar.Padding(8, 4),
        };
    }

    // The look of a button of the bar: the icon and the label in a row, the label under the icon, or the icon alone, centered
    // (useToolbarButtonStyles.styles.ts lines 7 to 15: the vertical button is a column with no margin at its icon; its icon of 24
    // is not applied, the icon being the item's own).
    // The label's node is made only where it shows: a node made and left out of the tree is a root of its own, whose layout builds
    // the window's list again (an icon alone opened the command bar flyout with the window's 1,000 buttons drawn again).
    private static Element BarLook(CommandBarView view, CommandBarLabelPosition position)
    {
        if (view.Icon is not { } icon)
        {
            return Centered(Elements.Text(view.Label));
        }

        return position switch
        {
            CommandBarLabelPosition.Bottom => Elements
                .Column(IconSlot(icon()), Elements.Text(view.Label))
                .JustifyContent(JustifyContent.Center)
                .AlignItems(AlignItems.Center),
            CommandBarLabelPosition.Collapsed => Centered(IconSlot(icon())),
            _ => Centered(IconSlot(icon()), Elements.Text(view.Label)),
        };
    }

    // The place of an item's icon: at least 20 each way, as the icon slots of Fluent's button (useButtonStyles.styles.ts lines 126 to
    // 133) and of its menu item (useMenuItemStyles.styles.ts lines 110 to 119), with the app's icon in the middle at its own size.
    private static Element IconSlot(Element icon) =>
        Elements.Row(icon).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center).MinWidth(20).MinHeight(20);

    // The button's look on a node of the bar: Fluent's medium subtle button (useToolbarButton.ts: appearance 'subtle', size
    // 'medium'), the toggles with its checked look (useToolbarToggleButtonStyles.styles.ts: colorSubtleBackgroundSelected and
    // colorNeutralForeground2Selected, the subtle toggle button's). A button that shows no label has it as its tooltip.
    private static void DressBarItem(
        IReadOnlySignal<FluentTheme> theme,
        Element node,
        Element look,
        CommandBarItem item,
        CommandBarLabelPosition position
    )
    {
        (Func<string> label, bool hasIcon, bool checks) = item switch
        {
            CommandBarButton b => (b.Label, b.Icon is not null, false),
            CommandBarToggle t => (t.Label, t.Icon is not null, true),
            _ => throw new ArgumentException("The item is a button or a toggle.", nameof(item)),
        };
        ButtonKind kind =
            !hasIcon ? ButtonKind.Content
            : position == CommandBarLabelPosition.Collapsed ? ButtonKind.IconOnly
            : position == CommandBarLabelPosition.Bottom ? ButtonKind.Content
            : ButtonKind.ContentWithIcon;
        ButtonDress.Dress(theme, node, look, ButtonAppearance.Subtle, null, ButtonSize.Medium, ButtonShape.Rounded, kind, checks, joinable: false);
        if (kind == ButtonKind.IconOnly)
        {
            _ = Tooltip(node, () => Elements.Text(label));
        }
    }

    // The look of an item of the "More" menu: the content of a menu item, with a checkmark for a toggle.
    private static Element MenuLook(CommandBarView view)
    {
        Element label = Elements.Text(view.Label);
        Element content = view.Icon is { } icon ? Elements.Row(IconSlot(icon()), label).Gap(4).AlignItems(AlignItems.Center) : label;
        if (view.IsChecked is not { } isChecked)
        {
            return ItemContent(null, content);
        }

        Element mark = Checkmark();
        _ = Effect.Create(() => mark.Opacity(isChecked.Get() ? 1 : 0));
        return ItemContent(mark, content);
    }

    // A separator: in the bar, Fluent's toolbar divider, a line of strokeWidthThin in colorNeutralStroke2, at least 20 long, with 12 on
    // each side (useToolbarDividerStyles.styles.ts line 12; useDividerStyles.styles.ts line 193); in the menu, Fluent's menu divider
    // (MenuSeparator's look).
    private static Element ToolbarSeparator(IReadOnlySignal<FluentTheme> theme, CommandBarPlace place, bool vertical)
    {
        if (place == CommandBarPlace.Menu)
        {
            return MenuSeparator();
        }

        // The divider runs across the bar: a vertical line in a row, a horizontal one in a column, 12 from the items on each side of
        // its root either way.
        Element line = vertical ? Elements.Box().MinWidth(20) : Elements.Box().MinHeight(20);
        _ = line.PixelThickness(vertical ? LineAxis.Height : LineAxis.Width);
        Element root = Elements.Box(line).Padding(12, 0);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            _ = (vertical ? line.Height(stroke) : line.Width(stroke)).Background(DividerLine(t.Colors, DividerAppearance.Default));
        });
        return root;
    }
}
