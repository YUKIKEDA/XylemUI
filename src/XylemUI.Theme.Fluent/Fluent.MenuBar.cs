using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent menu bar (design §13.1, "The menu and toolbar group", "The menu bar's look"): Fluent v9 has no menu bar, so the bar and
// its items are WinUI's MenuBar (controls/dev/MenuBar at 3f2cbed9), with WinUI's colors read from the Fluent 2 tokens of the same
// role; the menus that open below are the Fluent menu (MenuList and its items).
public static partial class Fluent
{
    // The kit the data menu bar is made of: the bar and its items below, and the Fluent menu's panel and items.
    private static readonly AppMenuKit MenuBarKit = new()
    {
        Bar = static items => MenuBar(items),
        BarItem = MenuBarItem,
        Panel = static items => MenuList(items),
        ActionItem = MenuItem,
        ActionCheckItem = MenuCheckboxItem,
        Item = MenuItem,
        CheckItem = CommandCheckItem,
        Submenu = SubmenuItem,
        Separator = MenuSeparator,
        ActionContent = ActionItemContent,
    };

    /// <summary>
    /// Makes a <see cref="Primitive.MenuBar(IReadOnlyList{AppSubmenu})"/> from an app's menu written as data, drawn as Fluent's:
    /// the bar and its items as <see cref="MenuBar(ReadOnlySpan{Element})"/> and <see cref="MenuBarItem"/> draw them, and each
    /// menu as <see cref="MenuList"/> with Fluent's items, an action's keys at the end of its entry.
    /// </summary>
    /// <param name="menus">The menus of the bar, in its order.</param>
    /// <returns>The menu bar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="menus"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A menu is <see langword="null"/>; or, when a menu opens, an entry is
    /// <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuBar(IReadOnlyList<AppSubmenu> menus) => Primitive.MenuBar(menus, MenuBarKit);

    /// <summary>
    /// Makes a <see cref="Primitive.MenuBar(ReadOnlySpan{Element})"/> drawn as WinUI's: at least 40 high, on no fill, its items
    /// from the left.
    /// </summary>
    /// <param name="items">The items, each made by <see cref="MenuBarItem"/>.</param>
    /// <returns>The menu bar.</returns>
    /// <exception cref="ArgumentException">An item is not made by <see cref="Primitive.MenuBarItem"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuBar(params ReadOnlySpan<Element> items)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element bar = Primitive.MenuBar(items).MinHeight(MenuBarSizes.Height);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = bar.Background(t.Colors.ColorSubtleBackground);
        });
        return bar;
    }

    /// <summary>
    /// Makes an item of a menu bar (<see cref="Primitive.MenuBarItem"/>) drawn as WinUI's: 4 from its neighbors and from the bar's
    /// edges, 32 high, 10 inside on the left and the right, the corners borderRadiusMedium, and Body1 text. It is colorNeutralForeground1
    /// on no fill; colorSubtleBackgroundHover under the pointer, colorSubtleBackgroundPressed with colorNeutralForeground2 pressed,
    /// colorSubtleBackgroundPressed while its menu is open, and colorNeutralForegroundDisabled when disabled, with the focus ring of
    /// Fluent's buttons. In high contrast it has a frame of 2.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent, usually an <see cref="Primitive.AccessText"/>.</param>
    /// <param name="panel">The menu's panel, usually made by <see cref="MenuList"/>.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuBarItem(Element content, Func<Element> panel)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element item = Primitive.MenuBarItem(content, panel).Margin(MenuBarSizes.ItemMargin).MinHeight(MenuBarSizes.ItemHeight);
        float laid = -1;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            MenuBarItemLooks looks = MenuBarItemLooks.Of(t);
            FluentTextStyle body = t.Typography.Body1;
            _ = item.Background(looks.Fill)
                .Border(looks.FrameWidth, looks.Frame)
                .Foreground(looks.Text)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .FontWeight(body.Weight)
                .FontSize(body.FontSize)
                .LineHeight(body.LineHeight)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .Open(looks.Open)
                .Disabled(looks.Disabled)
                .FocusVisible(looks.Focus);

            // WinUI's frame is drawn behind the item's button, which keeps its padding (MBI line 55 to 56): the padding inside the
            // frame is the rest.
            if (laid != looks.FrameWidth)
            {
                laid = looks.FrameWidth;
                _ = item.Padding(MenuBarSizes.PaddingX - laid, MenuBarSizes.PaddingY - laid);
            }
        });
        return item;
    }

    /// <summary>
    /// Makes a menu's item that names an action
    /// (<see cref="Primitive.MenuItem(IAction, Func{Computed{KeyBinding?}, Element})"/>) drawn as <see cref="MenuItem(Element, Action, bool)"/>
    /// is.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="content">Makes the content from the row of the keymap whose keys ask for the action.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuItem(IAction action, Func<Computed<KeyBinding?>, Element> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element item = Primitive.MenuItem(action, keys => ItemContent(null, content(keys)));
        DressItem(theme, item);
        return item;
    }

    /// <summary>
    /// Makes a menu's item that opens a submenu (<see cref="Primitive.SubmenuItem"/>) drawn as Fluent v9's: the look of
    /// <see cref="MenuItem(Element, Action, bool)"/>, with ChevronRight20Regular at its end in a box of 20, and the hovered look
    /// while the submenu is open.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="panel">The submenu's panel, usually made by <see cref="MenuList"/>.</param>
    /// <param name="enabled">Whether the item can open its submenu.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SubmenuItem(Element content, Func<Element> panel, bool enabled = true)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // The chevron is the item's last slot, after the content with 2 on each side, 4 apart (MI lines 121 to 129): Regular, and
        // Filled while the pointer is over the item or its submenu is open (MI lines 47 to 52; useMenuItem.tsx lines 16 and 27 to
        // 28). The two lie on each other, and the item's state shows one of them. A disabled item keeps Regular (MI lines 190 to
        // 195). Both take the item's text color, as Fluent's indicator does, also in high contrast.
        Element regular = Primitive.Icon(FluentIcons.ChevronRight20Regular, 20).Width(20).Height(20);
        Element filled = Primitive.Icon(FluentIcons.ChevronRight20Filled, 20).Width(20).Height(20).Absolute(left: 0, top: 0).Opacity(0);
        if (enabled)
        {
            var shown = new PaintStyle { Opacity = 1 };
            var hidden = new PaintStyle { Opacity = 0 };
            _ = filled.GroupHovered(MenuItemGroup, shown).GroupOpen(MenuItemGroup, shown);
            _ = regular.GroupHovered(MenuItemGroup, hidden).GroupOpen(MenuItemGroup, hidden);
        }

        Element chevron = Elements.Row(regular, filled).Width(20).Height(20);
        Element row = Elements.Row(Elements.Box(content).Padding(2, 0).FlexGrow(1), chevron).Gap(4).AlignItems(AlignItems.FlexStart);
        Element item = Primitive.SubmenuItem(row, panel, enabled);
        DressItem(theme, item);

        // While the submenu is open, the item looks hovered (MI lines 156 to 183, submenuOpen).
        _ = Effect.Create(() => item.Open(MenuItemLooks.Of(theme.Get()).Hovered));
        return item;
    }

    // A check entry with a callback (Primitive.MenuCheckItem): the look of MenuCheckboxItem, its checkmark following the signal.
    private static Element CommandCheckItem(IReadOnlySignal<bool> isChecked, Element content, Action onSelect, bool enabled)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element mark = Checkmark();
        Element item = Primitive.MenuCheckItem(isChecked, ItemContent(mark, content), onSelect, enabled);
        DressItem(theme, item);
        _ = Effect.Create(() => mark.Opacity(isChecked.Get() ? 1 : 0));
        return item;
    }

    // An action entry's content: the title, which takes the room left, then the keys in caption1 of colorNeutralForeground3, on the
    // title's line (useMenuItemStyles.styles.ts lines 96 to 108, the secondary content: its line height is the item's). Fluent puts
    // the content and the keys side by side, each with 2 on each side, 4 apart; here the keys are in the content's box, which has
    // its 2 already, so the title keeps 2 on its right and the keys 2 on their left: the keys end 2 inside the item's padding.
    // Under the pointer the keys are colorNeutralForeground3Hover (MI lines 101 to 104); in high contrast, while the item is
    // hovered, HighlightText, as Fluent's slots (MI lines 78 to 80). A disabled item's keys keep their color, as Fluent's at rest.
    private static Element ActionItemContent(Element title, Element keys)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element shown = Elements.Box(keys).Padding(2, 0, 0, 0);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle caption = t.Typography.Caption1;
            Color itemHovered = t.Variant == ThemeVariant.HighContrast ? c.ColorNeutralForeground1Hover : c.ColorNeutralForeground3;
            _ = shown
                .Foreground(c.ColorNeutralForeground3)
                .FontSize(caption.FontSize)
                .FontWeight(caption.Weight)
                .LineHeight(t.Typography.Body1.LineHeight)
                .Hovered(new PaintStyle { Foreground = c.ColorNeutralForeground3Hover })
                .GroupHovered(MenuItemGroup, new PaintStyle { Foreground = itemHovered });
        });
        return Elements.Row(Elements.Box(title).Padding(0, 0, 2, 0).FlexGrow(1), shown).Gap(4).AlignItems(AlignItems.FlexStart);
    }

    // The menu bar's sizes (MBT lines 44 to 46; MBI lines 8 and 56).
    private static class MenuBarSizes
    {
        public const float Height = 40;
        public const float ItemMargin = 4;
        public const float ItemHeight = Height - (2 * ItemMargin);
        public const float PaddingX = 10;

        // The button's padding is 4 above and below, and its text is centered in the 32: a line of 20 sits 6 from the edges.
        public const float PaddingY = (ItemHeight - 20) / 2;
    }

    // The looks of a menu bar's item (MenuBar_themeresources.xaml; the text's colors are the item's Button's,
    // Button_themeresources.xaml). Light and dark: no fill and colorNeutralForeground1; hovered colorSubtleBackgroundHover;
    // pressed colorSubtleBackgroundPressed with colorNeutralForeground2; open colorSubtleBackgroundPressed; disabled
    // colorNeutralForegroundDisabled. High contrast, with the OS's colors read from the tokens that hold them (ButtonFace is
    // colorBrandBackground, ButtonText colorNeutralForegroundOnBrand, Highlight colorBrandBackgroundHover, and GrayText
    // colorNeutralForegroundDisabled; FluentColors.HighContrast): ButtonText with a frame of 2 of ButtonText on no fill; hovered and
    // pressed ButtonFace with Highlight's frame and text; open ButtonFace with Highlight's frame; disabled GrayText. The open look
    // writes no text color, so that the hovered and pressed ones show through it. They are made once for each theme.
    private sealed class MenuBarItemLooks
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, MenuBarItemLooks> _made = new();

        private MenuBarItemLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
            Fill = c.ColorSubtleBackground;
            if (theme.Variant == ThemeVariant.HighContrast)
            {
                Color buttonFace = c.ColorBrandBackground;
                Color buttonText = c.ColorNeutralForegroundOnBrand;
                Color highlight = c.ColorBrandBackgroundHover;
                Text = buttonText;
                Frame = buttonText;
                FrameWidth = 2;
                Hovered = new PaintStyle
                {
                    Background = buttonFace,
                    BorderPaint = highlight,
                    Foreground = highlight,
                };
                Pressed = Hovered;
                Open = new PaintStyle { Background = buttonFace, BorderPaint = highlight };
                Disabled = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled };
                return;
            }

            Text = c.ColorNeutralForeground1;
            Frame = default;
            FrameWidth = 0;
            Hovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground1 };
            Pressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground2 };
            Open = new PaintStyle { Background = c.ColorSubtleBackgroundPressed };
            Disabled = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled };
        }

        public Color Fill { get; }

        public Color Text { get; }

        public Color Frame { get; }

        public float FrameWidth { get; }

        public PaintStyle Hovered { get; }

        public PaintStyle Pressed { get; }

        public PaintStyle Open { get; }

        public PaintStyle Disabled { get; }

        public PaintStyle Focus { get; }

        public static MenuBarItemLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out MenuBarItemLooks? made))
            {
                made = new MenuBarItemLooks(theme);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }
    }
}
