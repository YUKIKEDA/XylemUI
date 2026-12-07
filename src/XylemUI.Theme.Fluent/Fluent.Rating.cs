using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent rating (design §13.1, "評価", "テーマ").
public static partial class Fluent
{
    /// <summary>
    /// Makes a rating (<see cref="Primitive.Rating(Signal{double?}, Func{IReadOnlySignal{RatingItem}, Element}, RatingOptions?)"/>)
    /// drawn as Fluent v9's filled rating: each star the glyph of Fluent's icons, of 28 (20, 16, or 12 for the smaller sizes), filled
    /// in the color up to its share of the value and in a pale tone of it beyond. The value the pointer shows and the placeholder are
    /// drawn the same way.
    /// </summary>
    /// <param name="value">The value; <see langword="null"/> for none.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size of the stars.</param>
    /// <param name="color">The color of the stars.</param>
    /// <returns>The rating.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Rating(
        Signal<double?> value,
        RatingOptions? options = null,
        RatingSize size = RatingSize.ExtraLarge,
        RatingColor color = RatingColor.Neutral
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        if (size is < RatingSize.Small or > RatingSize.ExtraLarge)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of RatingSize.");
        }

        if (color is < RatingColor.Neutral or > RatingColor.Marigold)
        {
            throw new ArgumentOutOfRangeException(nameof(color), color, "The color is not a value of RatingColor.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        float side = size switch
        {
            RatingSize.Small => 12,
            RatingSize.Medium => 16,
            RatingSize.Large => 20,
            _ => 28,
        };
        (IconGlyph filled, IconGlyph outline) = size switch
        {
            RatingSize.Small => (FluentIcons.Star12Filled, FluentIcons.Star12Regular),
            RatingSize.Medium => (FluentIcons.Star16Filled, FluentIcons.Star16Regular),
            RatingSize.Large => (FluentIcons.Star20Filled, FluentIcons.Star20Regular),
            _ => (FluentIcons.Star28Filled, FluentIcons.Star28Regular),
        };
        var star = new GlyphText(filled, side);
        var line = new GlyphText(outline, side);
        Element root = Primitive.Rating(value, item => new RatingStar(theme, item, color, star, line, side).Element, options);
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            _ = root.CornerRadius(current.Radii.BorderRadiusMedium)
                .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(current, current.Sizes.StrokeWidths.StrokeWidthThick) });
        });
        return root;
    }

    // One star in the filled appearance that design §13.1 ("テーマ", the colors) names (useRatingItemStyles.styles.ts lines 102 to
    // 115; Fluent gives it to RatingDisplay, and the outline one to a rating that takes input, useRatingItem.tsx line 51; PR #1143's
    // question 8): the filled glyph in colorNeutralBackground6
    // (colorBrandBackground2, colorPaletteMarigoldBackground2) under the filled glyph in colorNeutralForeground1
    // (colorBrandForeground1, colorPaletteMarigoldBorderActive) cut at the star's fill. In forced colors the star not filled is
    // Canvas with a CanvasText line, the outline glyph over the filled one. Disabled, the fill takes colorNeutralForegroundDisabled.
    // The star is drawn again when its signal or the theme changes, by a swap of its draw function, with no layout.
    private sealed class RatingStar
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly IReadOnlySignal<RatingItem> _item;
        private readonly RatingColor _color;
        private readonly GlyphText _star;
        private readonly GlyphText _line;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private bool _flip;

        public RatingStar(
            IReadOnlySignal<FluentTheme> theme,
            IReadOnlySignal<RatingItem> item,
            RatingColor color,
            GlyphText star,
            GlyphText line,
            float side
        )
        {
            (_theme, _item, _color, _star, _line) = (theme, item, color, star, line);
            _one = Draw;
            _other = DrawAgain;
            Element = Elements.Box().Width(side).Height(side).Draw(_one).Disabled(default(PaintStyle));
            _ = Effect.Create(() =>
            {
                _ = theme.Get();
                _ = item.Get();
                _flip = !_flip;
                _ = Element.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            FluentTheme theme = _theme.Get();
            FluentColors c = theme.Colors;
            bool highContrast = theme.Variant == ThemeVariant.HighContrast;
            double fill = Math.Clamp(_item.Get().Fill, 0, 1);
            if (fill < 1)
            {
                Color empty =
                    highContrast ? c.ColorNeutralBackground1
                    : _color == RatingColor.Brand ? c.ColorBrandBackground2
                    : _color == RatingColor.Marigold ? c.ColorPaletteMarigoldBackground2
                    : c.ColorNeutralBackground6;
                _star.Draw(context, box.X, box.Y, box.Width, box.Height, empty);
                if (highContrast)
                {
                    _line.Draw(context, box.X, box.Y, box.Width, box.Height, c.ColorNeutralForeground1);
                }
            }

            if (fill <= 0)
            {
                return;
            }

            Color full =
                (Primitive.StatesOf(Element) & PartStates.Disabled) != 0 ? c.ColorNeutralForegroundDisabled
                : _color == RatingColor.Brand ? c.ColorBrandForeground1
                : _color == RatingColor.Marigold ? c.ColorPaletteMarigoldBorderActive
                : c.ColorNeutralForeground1;
            using DrawingScope clip = context.PushClip(box.X, box.Y, (float)(box.Width * fill), box.Height, default);
            _star.Draw(context, box.X, box.Y, box.Width, box.Height, full);
        }
    }
}
