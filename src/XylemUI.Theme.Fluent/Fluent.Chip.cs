using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent chip (design §13.1, "Chip"): Fluent v9's tag that cannot be dismissed, a look alone.
public static partial class Fluent
{
    /// <summary>
    /// Makes a chip drawn as Fluent v9's tag that cannot be dismissed (design §13.1, "Chip"): the content in a box of the size's
    /// height (32, 24, or 20) with a border of <see cref="FluentStrokeWidths.StrokeWidthThin"/>, an icon or a media node such as an
    /// avatar before it, and a secondary text under it. A chip takes no input; a tooltip is the app's
    /// (<see cref="Primitive.Tooltip(Element, Func{Element}, TooltipOptions?)"/>). It adds no role: assistive technology reads its
    /// text. Marked disabled (<see cref="ElementExtensions.Disabled(Element, bool)"/>), it takes Fluent's disabled look, as a tag
    /// given <c>disabled</c> does.
    /// </summary>
    /// <param name="content">The primary text: a node of the current tree with no parent.</param>
    /// <param name="appearance">The look.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <param name="icon">The icon before the content, drawn at the size's icon size; <see langword="null"/> for none.</param>
    /// <param name="media">A node before the content, such as an avatar, with no parent; <see langword="null"/> for none.</param>
    /// <param name="secondary">The text under the content; <see langword="null"/> for none.</param>
    /// <returns>The chip.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">Both an icon and a media node are given; or the content or the media node is no node,
    /// is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Chip(
        Element content,
        ChipAppearance appearance = ChipAppearance.Filled,
        ChipSize size = ChipSize.Medium,
        ChipShape shape = ChipShape.Rounded,
        IconGlyph? icon = null,
        Element? media = null,
        string? secondary = null
    )
    {
        CheckChip(appearance, size, shape);
        if (icon is not null && media is not null)
        {
            throw new ArgumentException("A chip has an icon or a media node, not both.", nameof(media));
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // Fluent's tag is a grid of the media, the primary text, and the secondary text under it (useTagStyles.styles.ts lines 37 to
        // 42), its items centered across. A row of the lead and a column of the texts lays them out the same.
        Element primary = Elements.Box(content);
        Element? second = secondary is null ? null : Elements.Text(secondary);
        Element texts = second is { } under ? Elements.Column(primary, under) : Elements.Column(primary);
        Element? lead =
            icon is { } glyph ? Elements.Box(Primitive.Icon(glyph, ChipIconSize(size)))
            : media is { } node ? Elements.Box(node)
            : null;
        Element root = (lead is { } first ? Elements.Row(first, texts) : Elements.Row(texts)).AlignItems(AlignItems.Center);
        _ = root.Height(
            size switch
            {
                ChipSize.Small => 24,
                ChipSize.ExtraSmall => 20,
                _ => 32,
            }
        );

        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            FluentSpacing spacing = current.Spacing;
            FluentTypography type = current.Typography;
            float stroke = current.Sizes.StrokeWidths.StrokeWidthThin;

            // The inner room at the ends (useTagStyles.styles.ts lines 22 to 24): before the content when nothing leads, and always
            // after it, since a chip has no dismiss icon (lines 181 to 205).
            float side = size == ChipSize.Medium ? 7 : 5;
            (Color background, Color text, Color border) = appearance switch
            {
                ChipAppearance.Outline => (c.ColorSubtleBackground, c.ColorNeutralForeground2, c.ColorNeutralStroke1),
                ChipAppearance.Brand => (c.ColorBrandBackground2, c.ColorBrandForeground2, c.ColorTransparentStroke),
                _ => (c.ColorNeutralBackground3, c.ColorNeutralForeground2, c.ColorTransparentStroke),
            };

            // The disabled looks (lines 157 to 176).
            PaintStyle disabled =
                appearance == ChipAppearance.Outline
                    ? new PaintStyle
                    {
                        Background = c.ColorSubtleBackground,
                        Foreground = c.ColorNeutralForegroundDisabled,
                        BorderPaint = c.ColorNeutralStrokeDisabled,
                    }
                    : new PaintStyle
                    {
                        Background = c.ColorNeutralBackgroundDisabled,
                        Foreground = c.ColorNeutralForegroundDisabled,
                        BorderPaint = c.ColorTransparentStrokeDisabled,
                    };
            _ = root.Background(background)
                .Foreground(text)
                .Border(stroke, border)
                .CornerRadius(shape == ChipShape.Circular ? current.Radii.BorderRadiusCircular : current.Radii.BorderRadiusMedium)
                .Disabled(disabled)
                .Padding(lead is null ? side : 0, 0, side, 0);

            // The icon (lines 207 to 231): the inner room before it, spacingHorizontalXS (medium) or XXS after it. The media (lines
            // 233 to 249): 1 before it, spacingHorizontalS (medium) or SNudge after it.
            if (lead is { } leading)
            {
                _ = icon is not null
                    ? leading.Padding(side, 0, size == ChipSize.Medium ? spacing.SpacingHorizontalXS : spacing.SpacingHorizontalXXS, 0)
                    : leading.Padding(1, 0, size == ChipSize.Medium ? spacing.SpacingHorizontalS : spacing.SpacingHorizontalSNudge, 0);
            }

            // The primary text (lines 320 to 349): spacingHorizontalXXS at its sides, Body1 when medium and Caption1 when smaller; with
            // a secondary text, Caption1 moved up by 2, and the secondary text in Caption2 (lines 351 to 357); without one,
            // spacingHorizontalXXS below it.
            float xxs = spacing.SpacingHorizontalXXS;
            FluentTextStyle first = second is not null || size != ChipSize.Medium ? type.Caption1 : type.Body1;
            _ = primary.FontSize(first.FontSize).LineHeight(first.LineHeight).FontWeight(first.Weight);
            if (second is { } below)
            {
                FluentTextStyle caption2 = type.Caption2;
                _ = primary.Padding(xxs, 0).Margin(0, -2, 0, 0);
                _ = below.Padding(xxs, 0).FontSize(caption2.FontSize).LineHeight(caption2.LineHeight).FontWeight(caption2.Weight);
            }
            else
            {
                _ = primary.Padding(xxs, 0, xxs, xxs);
            }
        });
        return root;
    }

    // The icon's size of each size (useTagStyles.styles.ts lines 26 to 28).
    private static float ChipIconSize(ChipSize size) =>
        size switch
        {
            ChipSize.Small => 16,
            ChipSize.ExtraSmall => 12,
            _ => 20,
        };

    private static void CheckChip(ChipAppearance appearance, ChipSize size, ChipShape shape)
    {
        if (appearance is < ChipAppearance.Filled or > ChipAppearance.Brand)
        {
            throw new ArgumentOutOfRangeException(nameof(appearance), appearance, "The appearance is not a value of ChipAppearance.");
        }

        if (size is < ChipSize.Medium or > ChipSize.ExtraSmall)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of ChipSize.");
        }

        if (shape is < ChipShape.Rounded or > ChipShape.Circular)
        {
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "The shape is not a value of ChipShape.");
        }
    }
}
