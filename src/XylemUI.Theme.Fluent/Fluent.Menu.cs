using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent menu: its panel and its items (design §13.1, "The menu and toolbar group", "Theme").
public static partial class Fluent
{
    /// <summary>
    /// Makes a menu's panel drawn as Fluent v9's menu popover and menu list (design §13.1, "The menu and toolbar group"): a surface
    /// of colorNeutralBackground1 with a border of colorTransparentStroke, the corners borderRadiusMedium, a padding of 4, Body1 text,
    /// shadow16, and a width of 138 to 300, holding the items in a column 2 apart. Pass it as the panel of
    /// <see cref="Primitive.Menu"/>, <see cref="Primitive.ContextMenu"/>, or <see cref="Primitive.SubmenuItem"/>.
    /// </summary>
    /// <param name="items">The items: nodes of the current tree with no parent, such as <see cref="MenuItem(Element, Action, bool)"/>.</param>
    /// <returns>The panel.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuList(params Element[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return MenuSurface(theme, Elements.Column(items).Gap(2), maxWidth: 300);
    }

    // The menu popover's surface around the content (useMenuPopoverStyles.styles.ts lines 14 to 23): at least 138 wide and at most
    // maxWidth (300 for the menu, line 19). Fluent's two shadows: a box of the surface's size casts the ambient one, and the surface
    // the key one, as the slider's tip.
    private static Element MenuSurface(IReadOnlySignal<FluentTheme> theme, Element content, float maxWidth)
    {
        Element surface = Elements.Box(content).Padding(4).MinWidth(138).MaxWidth(maxWidth).Border(1, default(Color));
        Element wrap = Elements.Box(surface);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = wrap.CornerRadius(t.Radii.BorderRadiusMedium).Shadow(t.Shadows.Shadow16.Ambient);
            PaintMenu(t, surface);
        });
        return wrap;
    }

    // The colors, the corners, the key shadow, and the text of a menu's surface.
    private static void PaintMenu(FluentTheme t, Element surface)
    {
        FluentColors c = t.Colors;
        FluentTextStyle body = t.Typography.Body1;
        _ = surface
            .Background(c.ColorNeutralBackground1)
            .Foreground(c.ColorNeutralForeground1)
            .BorderPaint(c.ColorTransparentStroke)
            .CornerRadius(t.Radii.BorderRadiusMedium)
            .Shadow(t.Shadows.Shadow16.Key)
            .FontWeight(body.Weight)
            .FontSize(body.FontSize)
            .LineHeight(body.LineHeight);
    }

    /// <summary>
    /// Makes a menu's item (<see cref="Primitive.MenuItem(Element, Action, bool)"/>) drawn as Fluent v9's: at least 32 high and at
    /// most 290 wide, a padding of 6, the corners borderRadiusMedium, colorNeutralForeground2 on colorNeutralBackground1, with
    /// Fluent's hovered, pressed, disabled, and focus-visible looks.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onSelect">What choosing the item runs, after the menus closed.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuItem(Element content, Action onSelect, bool enabled = true)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element item = Primitive.MenuItem(ItemContent(null, content), onSelect, enabled);
        DressItem(theme, item);
        return item;
    }

    /// <summary>
    /// Makes a menu's check item (<see cref="Primitive.MenuCheckboxItem(Signal{bool}, Element, bool)"/>) drawn as Fluent v9's: the
    /// look of <see cref="MenuItem(Element, Action, bool)"/>, with a checkmark of 16 before the content that shows while the value is true and keeps its
    /// place while it is false.
    /// </summary>
    /// <param name="value">The value the item shows and turns over.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuCheckboxItem(Signal<bool> value, Element content, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element mark = Checkmark();
        Element item = Primitive.MenuCheckboxItem(value, ItemContent(mark, content), enabled);
        DressItem(theme, item);
        _ = Effect.Create(() => mark.Opacity(value.Get() ? 1 : 0));
        return item;
    }

    /// <summary>
    /// Makes a menu's check item that names an action
    /// (<see cref="Primitive.MenuCheckboxItem(IAction, IReadOnlySignal{bool}, Func{Computed{KeyBinding?}, Element})"/>) drawn as
    /// <see cref="MenuCheckboxItem(Signal{bool}, Element, bool)"/> is.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="isChecked">Whether the item shows as checked.</param>
    /// <param name="content">Makes the content from the row of the keymap whose keys ask for the action.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuCheckboxItem(IAction action, IReadOnlySignal<bool> isChecked, Func<Computed<KeyBinding?>, Element> content)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element mark = default;
        Element item = Primitive.MenuCheckboxItem(action, isChecked, keys =>
        {
            mark = Checkmark();
            return ItemContent(mark, content(keys));
        });
        DressItem(theme, item);
        Element shown = mark;
        _ = Effect.Create(() => shown.Opacity(isChecked.Get() ? 1 : 0));
        return item;
    }

    /// <summary>
    /// Makes a menu's radio item (<see cref="Primitive.MenuRadioItem{T}(Signal{T}, T, Element, bool)"/>) drawn as Fluent v9's: the
    /// look of <see cref="MenuCheckboxItem(Signal{bool}, Element, bool)"/>, its checkmark showing while the group has its value.
    /// </summary>
    /// <typeparam name="T">The type of the group's value.</typeparam>
    /// <param name="group">The group's value, which the items of the group share.</param>
    /// <param name="value">The value this item chooses.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuRadioItem<T>(Signal<T> group, T value, Element content, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(group);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element mark = Checkmark();
        Element item = Primitive.MenuRadioItem(group, value, ItemContent(mark, content), enabled);
        DressItem(theme, item);
        _ = Effect.Create(() => mark.Opacity(EqualityComparer<T>.Default.Equals(group.Get(), value) ? 1 : 0));
        return item;
    }

    /// <summary>
    /// Makes a line between a menu's items (<see cref="Primitive.MenuSeparator"/>) drawn as Fluent v9's menu divider: a line of
    /// strokeWidthThin in colorNeutralStroke2, 4 from the items above and below, reaching 5 past the panel's padding on each side.
    /// </summary>
    /// <returns>The separator.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuSeparator()
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element separator = Primitive.MenuSeparator().Margin(-5, 4, -5, 4).PixelThickness(LineAxis.Height);

        // The height is compared with the one the part wrote last, not with the node's: the separator is the element the app
        // receives, so a height the app chained on it stays at a light and dark switch (PR #1573's review).
        float laid = -1;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            _ = separator.Background(t.Colors.ColorNeutralStroke2);
            if (laid != stroke)
            {
                laid = stroke;
                _ = separator.Height(stroke);
            }
        });
        return separator;
    }

    /// <summary>
    /// Makes the heading of a group of a menu's items (<see cref="Primitive.MenuGroupHeader"/>) drawn as Fluent v9's: 32 high with
    /// the content in its middle, a padding of 8 on each side, and Caption1Strong text in colorNeutralForeground3.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <returns>The heading.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MenuGroupHeader(Element content)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // The heading's box is the primitive's, which is no row: a row inside it centers the content in the 32.
        Element row = Elements.Row(content).Height(32).Padding(8, 0).AlignItems(AlignItems.Center);
        Element header = Primitive.MenuGroupHeader(row);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle text = t.Typography.Caption1Strong;
            _ = header.Foreground(t.Colors.ColorNeutralForeground3).FontWeight(text.Weight).FontSize(text.FontSize).LineHeight(text.LineHeight);
        });
        return header;
    }

    // Fluent's checkmark slot (selectable/useCheckmarkStyles.styles.ts): Checkmark16Filled in a box of 16, 2 down from the item's
    // top (useMenuItemStyles.styles.ts, the checkmark's marginTop), hidden but keeping its place while unchecked.
    private static Element Checkmark() => Primitive.Icon(FluentIcons.Checkmark16Filled, 16).Width(16).Height(16).Margin(0, 2, 0, 0).Opacity(0);

    // The mark of every item, whose state the parts in an item follow: a submenu's chevron and an action's keys (Fluent.MenuBar).
    // The walk from a part ends at its popup's root, so the nearest item is the part's own.
    private static readonly StateGroup MenuItemGroup = new();

    // An item's row, as wide as the item: the checkmark, when it has one, and the content with 2 on each side, 4 apart
    // (useMenuItemStyles.styles.ts, the root's gap and the content's padding). The content takes the rest of the row (the content's
    // flexGrow 1), so that an action entry's keys end at the item's end.
    private static Element ItemContent(Element? mark, Element content)
    {
        Element box = Elements.Box(content).Padding(2, 0).FlexGrow(1);
        Element row = mark is { } m ? Elements.Row(m, box) : Elements.Row(box);
        return row.Gap(4).AlignItems(AlignItems.FlexStart);
    }

    // Writes an item's look (useMenuItemStyles.styles.ts, the root's base styles and the disabled ones). The looks are made once for
    // each theme, so that the effect allocates nothing when the theme changes.
    private static void DressItem(IReadOnlySignal<FluentTheme> theme, Element item)
    {
        _ = item.MinHeight(32).MaxWidth(290).Padding(6).StateGroup(MenuItemGroup);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            MenuItemLooks looks = MenuItemLooks.Of(t);
            _ = item.Background(t.Colors.ColorNeutralBackground1)
                .Foreground(t.Colors.ColorNeutralForeground2)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .FontSize(t.Typography.Body1.FontSize)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .Disabled(looks.Disabled)
                .FocusVisible(looks.Focus);
        });
    }

    // The states of a menu item (useMenuItemStyles.styles.ts): hovered, colorNeutralBackground1Hover with
    // colorNeutralForeground2Hover; pressed, colorNeutralBackground1Pressed with colorNeutralForeground2Pressed; disabled,
    // colorNeutralForegroundDisabled on colorNeutralBackground1; focus-visible, the focus ring of the buttons. In high contrast
    // (forced colors), hovered and pressed are Highlight with HighlightText, and disabled is GrayText on Canvas.
    private sealed class MenuItemLooks(PaintStyle hovered, PaintStyle pressed, PaintStyle disabled, PaintStyle focus)
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, MenuItemLooks> _made = new();

        public PaintStyle Hovered => hovered;

        public PaintStyle Pressed => pressed;

        public PaintStyle Disabled => disabled;

        public PaintStyle Focus => focus;

        public static MenuItemLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out MenuItemLooks? made))
            {
                made = Make(theme);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }

        private static MenuItemLooks Make(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            var focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
            var disabled = new PaintStyle { Background = c.ColorNeutralBackground1, Foreground = c.ColorNeutralForegroundDisabled };
            if (theme.Variant == ThemeVariant.HighContrast)
            {
                // Highlight is colorBrandBackgroundHover and HighlightText colorNeutralForeground1Hover (ButtonLooks.HighContrast).
                var highlight = new PaintStyle { Background = c.ColorBrandBackgroundHover, Foreground = c.ColorNeutralForeground1Hover };
                return new(highlight, highlight, disabled, focus);
            }

            return new(
                new PaintStyle { Background = c.ColorNeutralBackground1Hover, Foreground = c.ColorNeutralForeground2Hover },
                new PaintStyle { Background = c.ColorNeutralBackground1Pressed, Foreground = c.ColorNeutralForeground2Pressed },
                disabled,
                focus
            );
        }
    }
}
