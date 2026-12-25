using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent breadcrumb bar (design §13.1, "The navigation group", "Theme"; row B5's Q22 and the owner's answer to question 8, Issue
// #1258, comment 7947844816): Fluent v9's react-breadcrumb at microsoft/fluentui f9720c35. B is
// react-breadcrumb/library/src/components/BreadcrumbButton/useBreadcrumbButtonStyles.styles.ts; the button is a subtle Button
// (useBreadcrumbButton.ts lines 28 to 33). The "…" list, which Fluent v9 has not,
// is the menu of Fluent.MenuList.
public static partial class Fluent
{
    /// <summary>
    /// Makes a breadcrumb bar (<see cref="Primitive.BreadcrumbBar{T}(IReadOnlySignal{IReadOnlyList{T}}, Func{BreadcrumbItemLook{T}, Element}, Action{T, int}, BreadcrumbBarOptions?)"/>) drawn as Fluent v9's <c>Breadcrumb</c> (design §13.1, "The
    /// navigation group", "Theme"): each item is <paramref name="label"/>'s content in a subtle button 24, 32, or 40 high, in Caption1,
    /// Body1, or Body2 text; the current one is strong and keeps its look while hovered and pressed. An icon in the content made by
    /// <see cref="Primitive.Icon"/> is 12, 16, or 20 wide, 4 before the text. A chevron of the same width lies between the items. The
    /// "…" button is an icon in a button of the bar's size, and its list is the panel of <see cref="MenuList"/> with the look of
    /// <see cref="MenuItem(Element, Action, bool)"/>. The density changes none of the sizes.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items, the root first and the current page last.</param>
    /// <param name="label">Makes the content of an item, in the bar and in the "…" button's list.</param>
    /// <param name="onItemClick">What a click of an item runs, with the item and its place from 0.</param>
    /// <param name="options">The "…" button's content and the separators; Fluent's icons where they are <see langword="null"/>.</param>
    /// <param name="size">The size of the items.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="ArgumentNullException">An argument but <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element BreadcrumbBar<T>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<BreadcrumbItemLook<T>, Element> label,
        Action<T, int> onItemClick,
        BreadcrumbBarOptions? options = null,
        BreadcrumbSize size = BreadcrumbSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        if (size > BreadcrumbSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of BreadcrumbSize.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        float icon = IconOf(size);
        BreadcrumbBarOptions given = options ?? new BreadcrumbBarOptions();
        ButtonSize button = size switch
        {
            BreadcrumbSize.Small => ButtonSize.Small,
            BreadcrumbSize.Medium => ButtonSize.Medium,
            _ => ButtonSize.Large,
        };
        return Primitive.BreadcrumbBar(
            items,
            look => BreadcrumbItem(theme, look, label(look), size),
            onItemClick,
            given with
            {
                EllipsisIcon = given.EllipsisIcon ?? (() => Centered(Primitive.Icon(FluentIcons.MoreHorizontal20Regular, IconSizeOf(button)))),
                Separator = given.Separator ?? (() => Chevron(theme, size, icon)),
            },
            new BreadcrumbBarDress<T>(
                more =>
                    ButtonDress.Dress(
                        theme,
                        more,
                        default,
                        ButtonAppearance.Subtle,
                        null,
                        button,
                        ButtonShape.Rounded,
                        ButtonKind.IconOnly,
                        joinable: false
                    ),
                look =>
                {
                    Element item = Elements.Box(ItemContent(null, label(look)));
                    DressItem(theme, item);

                    // The label is the bar's, so the gap after its icon is the bar's too.
                    _ = Effect.Create(() =>
                    {
                        _ = Primitive.IconsMade(item);
                        Primitive.GapIcons(item, theme.Get().Spacing.SpacingHorizontalXS);
                    });
                    return item;
                },
                list => BreadcrumbList(theme, list),
                panel =>
                    _ = Effect.Create(() =>
                    {
                        FluentTheme t = theme.Get();
                        _ = panel.CornerRadius(t.Radii.BorderRadiusMedium).Shadow(t.Shadows.Shadow16.Ambient);
                    })
            )
        );
    }

    // The width of the icons and the chevrons (B lines 34 to 45; react-breadcrumb's BreadcrumbDivider icons).
    private static float IconOf(BreadcrumbSize size) =>
        size switch
        {
            BreadcrumbSize.Small => 12,
            BreadcrumbSize.Medium => 16,
            _ => 20,
        };

    // An item (B lines 72 to 106): the size's height, text, and padding, on the subtle button's grounds; the current item's strong
    // text, and its look at rest while hovered and pressed.
    private static Element BreadcrumbItem<T>(IReadOnlySignal<FluentTheme> theme, BreadcrumbItemLook<T> look, Element content, BreadcrumbSize size)
    {
        var group = new StateGroup();
        Element item = Elements.Row(content).AlignItems(AlignItems.Center).Unselectable().StateGroup(group);
        IReadOnlySignal<bool> isCurrent = look.IsCurrent;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            bool current = isCurrent.Get();
            FluentTypography type = t.Typography;
            FluentTextStyle text = (size, current) switch
            {
                (BreadcrumbSize.Small, false) => type.Caption1,
                (BreadcrumbSize.Small, true) => type.Caption1Strong,
                (BreadcrumbSize.Medium, false) => type.Body1,
                (BreadcrumbSize.Medium, true) => type.Body1Strong,
                (_, false) => type.Body2,
                _ => type.Subtitle2,
            };
            ButtonLooks looks = ButtonLooks.Of(t, ButtonAppearance.Subtle);
            var rest = new PaintStyle { Background = looks.Background, Foreground = t.Colors.ColorNeutralForeground2 };
            Color clear = t.Colors.ColorTransparentBackground;

            // The subtle button's border: clear at rest, and Highlight in high contrast while the item is hovered and pressed (the
            // owner's decision, Issue #1258, comment 7957714676). It lies in the padding, so that the items keep their widths.
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            _ = item.Border(stroke, clear)
                .Background(looks.Background)
                .Foreground(t.Colors.ColorNeutralForeground2)
                .Hovered(current ? rest : looks.Hovered)
                .Pressed(current ? rest : looks.Pressed)
                .FocusVisible(looks.FocusVisible)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .FontWeight(text.Weight)
                .FontSize(text.FontSize)
                .LineHeight(text.LineHeight);
            _ = item.Height(
                    size switch
                    {
                        BreadcrumbSize.Small => 24,
                        BreadcrumbSize.Medium => 32,
                        _ => 40,
                    }
                )
                .Padding((size == BreadcrumbSize.Large ? t.Spacing.SpacingHorizontalS : t.Spacing.SpacingHorizontalSNudge) - stroke, 0);
        });
        _ = Effect.Create(() =>
        {
            _ = Primitive.IconsMade(item);
            FluentTheme t = theme.Get();
            bool current = isCurrent.Get();
            ButtonLooks looks = ButtonLooks.Of(t, ButtonAppearance.Subtle);
            Primitive.SizeIcons(item, IconOf(size));
            Primitive.GapIcons(item, t.Spacing.SpacingHorizontalXS);
            Primitive.GroupColorIcons(item, group, current ? null : looks.IconHovered, current ? null : looks.IconPressed);
        });
        return item;
    }

    // The chevron between two items, with no room around it (react-breadcrumb's useBreadcrumbDivider.tsx lines 73 to 74 and
    // useBreadcrumbStyles.styles.ts lines 16 to 17). The divider sets no color (useBreadcrumbDividerStyles.styles.ts lines 14 to 28):
    // it takes the provider's, colorNeutralForeground1.
    private static Element Chevron(IReadOnlySignal<FluentTheme> theme, BreadcrumbSize size, float width)
    {
        Element chevron = Primitive.Icon(
            size switch
            {
                BreadcrumbSize.Small => FluentIcons.ChevronRight12Regular,
                BreadcrumbSize.Medium => FluentIcons.ChevronRight16Regular,
                _ => FluentIcons.ChevronRight20Regular,
            },
            width
        );
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = chevron.Foreground(t.Colors.ColorNeutralForeground1);
        });
        return Centered(chevron).HitTestVisible(false);
    }

    // The "…" button's list, the surface of MenuList; the flyout's box casts the ambient shadow around it.
    private static void BreadcrumbList(IReadOnlySignal<FluentTheme> theme, Element list)
    {
        _ = list.Gap(2).Padding(4).MinWidth(138).MaxWidth(300).Border(1, default(Color));
        _ = Effect.Create(() => PaintMenu(theme.Get(), list));
    }
}
