using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent info badge (row B6, design §13.1, "The status and notification group", "Theme"): a look alone, Fluent v9's CounterBadge
// at 1f59fc2 (react-badge).
public static partial class Fluent
{
    /// <summary>
    /// Makes an info badge drawn as Fluent v9's CounterBadge (design §13.1, "Theme"): the count in a circle at least as wide as it is
    /// high, with a padding across of 6 (4 when small, 8 when extra large) and the text caption1Strong (caption2Strong when small),
    /// in the color's fill (useBadgeStyles.styles.ts lines 18 to 126). A count above the overflow count shows as that count and "+";
    /// a count of 0 hides the badge unless <see cref="InfoBadgeOptions.ShowZero"/> (useCounterBadge.ts lines 39 to 50); a dot is 6
    /// with no text (useCounterBadgeStyles.styles.ts lines 15 to 20), and so are the tiny and extra small sizes, at 6 and 10. Its
    /// border of colorTransparentStroke shows in high contrast, where the fill is Canvas and the text CanvasText. It is a look alone,
    /// with no role (the owner's decision of question 11, 2026-12-21): assistive technology reads its text where the app puts it.
    /// </summary>
    /// <param name="count">The count.</param>
    /// <param name="options">The color, the size, and how the count shows; the defaults when <see langword="null"/>.</param>
    /// <returns>The badge.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="count"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options' color or size is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element InfoBadge(IReadOnlySignal<int> count, InfoBadgeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(count);
        InfoBadgeOptions given = options ?? new InfoBadgeOptions();
        if (given.Color > InfoBadgeColor.Informative || given.Size > InfoBadgeSize.ExtraLarge)
        {
            throw new ArgumentOutOfRangeException(nameof(options), given, "An info badge's color and size are values of their enums.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        InfoBadgeSize size = given.Size;
        bool dot = given.Dot || size <= InfoBadgeSize.ExtraSmall;
        float side = given.Dot
            ? 6
            : size switch
            {
                InfoBadgeSize.Tiny => 6,
                InfoBadgeSize.ExtraSmall => 10,
                InfoBadgeSize.Small => 16,
                InfoBadgeSize.Large => 24,
                InfoBadgeSize.ExtraLarge => 32,
                _ => 20,
            };
        Element badge;
        if (dot)
        {
            badge = Elements.Box().Width(side).Height(side).FlexShrink(0);
        }
        else
        {
            int overflow = given.OverflowCount;
            Element text = Elements.Text(
                (ref text) =>
                {
                    int value = count.Get();
                    if (value > overflow)
                    {
                        text.Write(overflow);
                        text.Write("+");
                    }
                    else
                    {
                        text.Write(value);
                    }
                }
            );
            badge = Elements.Row(text).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center).Height(side).MinWidth(side).FlexShrink(0);
            _ = Effect.Create(() => ThemeLayout.Show(badge, count.Get() != 0 || given.ShowZero));
        }

        // The border of colorTransparentStroke that Badge draws over its box so that it shows in high contrast (lines 28 to 43): here a
        // border of strokeWidthThin inside the box, taken from the padding across so that the text sits where Fluent v9's does. The
        // padding and the border's width are compared with those the part wrote last, not with the node's: the badge is the element
        // the app receives, so a padding or a border the app chained on it stays at a light and dark switch (PR #1573's review).
        float padding = -1;
        float border = -1;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;

            // Forced colors make every fill Canvas and every text CanvasText; the transparent stroke is CanvasText there.
            (Color back, Color fore) =
                t.Variant == ThemeVariant.HighContrast
                    ? (c.ColorNeutralBackground1, c.ColorNeutralForeground1)
                    : given.Color switch
                    {
                        InfoBadgeColor.Danger => (c.ColorPaletteRedBackground3, c.ColorNeutralForegroundOnBrand),
                        InfoBadgeColor.Important => (c.ColorNeutralForeground1, c.ColorNeutralBackground1),
                        InfoBadgeColor.Informative => (c.ColorNeutralBackground5, c.ColorNeutralForeground3),
                        _ => (c.ColorBrandBackground, c.ColorNeutralForegroundOnBrand),
                    };
            float thin = t.Sizes.StrokeWidths.StrokeWidthThin;
            if (thin != border)
            {
                border = thin;
                _ = badge.Border(thin, c.ColorTransparentStroke);
            }

            _ = badge.Background(back).Foreground(fore).BorderPaint(c.ColorTransparentStroke).CornerRadius(t.Radii.BorderRadiusCircular);
            if (!dot)
            {
                FluentSpacing s = t.Spacing;
                float across = size switch
                {
                    InfoBadgeSize.Small => s.SpacingHorizontalXXS + s.SpacingHorizontalXXS,
                    InfoBadgeSize.ExtraLarge => s.SpacingHorizontalSNudge + s.SpacingHorizontalXXS,
                    _ => s.SpacingHorizontalXS + s.SpacingHorizontalXXS,
                };
                FluentTextStyle style = size == InfoBadgeSize.Small ? t.Typography.Caption2Strong : t.Typography.Caption1Strong;
                if (across - thin != padding)
                {
                    padding = across - thin;
                    _ = badge.Padding(padding, 0);
                }

                _ = badge.FontWeight(style.Weight).FontSize(style.FontSize).LineHeight(style.LineHeight);
            }
        });
        return badge;
    }
}
