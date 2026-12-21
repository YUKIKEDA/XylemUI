using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent switch.
public static partial class Fluent
{
    /// <summary>
    /// Makes a switch (<see cref="Primitive.Switch(Element, Signal{bool}, Action?)"/>) drawn as Fluent v9's (question 1 of row B1's
    /// fifth PR): a track of 40 by 20 (32 by 16 when small) with round ends and a 1 wide border, its thumb a filled circle at a size
    /// of the track's height less 2, on the left while off and on the right, in the inverted color on the brand's background, while
    /// on, and the content beside the track. Only the style and the size change its look; a switch has no appearance or shape.
    /// </summary>
    /// <param name="content">The label: a node of the current tree with no parent.</param>
    /// <param name="isOn">Whether the switch is on, which a press turns.</param>
    /// <param name="onClick">What a click runs after the value turns; <see langword="null"/> for nothing.</param>
    /// <param name="style">The values of the track's look the app sets: <see cref="ButtonStyle.Background"/> and
    /// <see cref="ButtonStyle.Border"/> while off, <see cref="ButtonStyle.Checked"/> while on, <see cref="ButtonStyle.IconColor"/> for
    /// the thumb, and the hovered, pressed, and disabled looks; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size: <see cref="ButtonSize.Medium"/> or <see cref="ButtonSize.Small"/>.</param>
    /// <returns>The switch.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOn"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is neither medium nor small.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Switch(
        Element content,
        Signal<bool> isOn,
        Action? onClick = null,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(isOn);
        if (size is not (ButtonSize.Medium or ButtonSize.Small))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "A switch is medium or small.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        bool small = size == ButtonSize.Small;
        float trackWidth = small ? 32 : 40;
        float trackHeight = small ? 16 : 20;

        // The thumb is the glyph CircleFilled at the track's height less 2 (useSwitchStyles.styles.ts, the indicator's fontSize),
        // and the track's content box is the track less its border: the thumb's left and right places are the box's two ends.
        Element thumb = Primitive.Icon(FluentIcons.Circle20Filled, trackHeight - 2);
        Element track = Elements.Row(thumb).Width(trackWidth).Height(trackHeight).AlignItems(AlignItems.Center);
        Element label = Elements.Box(content);
        Element place = Elements.Box(track);
        Element row = Elements.Row(place, label).AlignItems(AlignItems.Center);
        Element root = Primitive.Switch(row, isOn, onClick);
        var dress = new SwitchDress(root, place, track, row, label, style);
        _ = Effect.Create(() => dress.Apply(theme.Get(), isOn.Get()));
        return root;
    }

    // Writes the switch's look (useSwitchStyles.styles.ts): the track's margin spacingVerticalS and spacingHorizontalS, the label's
    // padding spacingVerticalS and spacingHorizontalS with spacingHorizontalXS on its left, its text Body1, and the colors of the
    // track for the value; the focus ring goes around the whole switch, as Fluent's outline on focus-within. The colors are written
    // at each run, which allocates nothing; the layout's values only when they change, as ButtonDress does: the padding and the
    // border's width go through a setter that takes a closure, and a change of the colors alone then lays nothing out (PR #1072's
    // review, O1). A turn of the value writes the thumb's place, a layout value that changes with it. The track's hovered and
    // pressed looks follow the whole switch's hover and press, the label's too (design §2.13, "親の状態に従う子の見た目"): Fluent's
    // label points at the hidden input (useSwitch.tsx line 109), and HTML makes the control of a hovered or active label hovered or
    // active too.
    private sealed class SwitchDress(Element root, Element place, Element track, Element row, Element label, ButtonStyle? style)
    {
        private readonly StateGroup _group = new();
        private bool _laid;
        private bool _laidOn;
        private float _laidX;
        private float _laidY;
        private float _laidXs;
        private float _laidStroke;

        public void Apply(FluentTheme theme, bool on)
        {
            FluentColors c = theme.Colors;
            FluentSpacing spacing = theme.Spacing;
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
            FluentTextStyle text = theme.Typography.Body1;
            _ = row.FontWeight(text.Weight).FontSize(text.FontSize).LineHeight(text.LineHeight);
            _ = root.StateGroup(_group)
                .Foreground(c.ColorNeutralForeground1)
                .CornerRadius(theme.Radii.BorderRadiusMedium)
                .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, stroke * 2) })
                .Disabled(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled });

            SwitchLooks looks = SwitchLooks.Of(theme, on);
            Paint background = (on ? style?.Checked?.Background : style?.Background) ?? looks.Background;
            Paint border = (on ? style?.Checked?.BorderPaint : style?.Border) ?? looks.Border;
            _ = track
                .Background(background)
                .BorderPaint(border)
                .CornerRadius(theme.Radii.BorderRadiusCircular)
                .Foreground(style?.IconColor ?? looks.Thumb)
                .GroupHovered(_group, style?.Hovered ?? looks.Hovered)
                .GroupPressed(_group, style?.Pressed ?? looks.Pressed)
                .Disabled(style?.Disabled ?? looks.Disabled);

            float x = spacing.SpacingHorizontalS;
            float y = spacing.SpacingVerticalS;
            float xs = spacing.SpacingHorizontalXS;
            if (!_laid || _laidX != x || _laidY != y || _laidXs != xs)
            {
                _ = place.Padding(x, y);
                _ = label.Padding(xs, y, x, y);
            }

            if (!_laid || _laidStroke != stroke)
            {
                _ = track.Border(stroke, border);
            }

            if (!_laid || _laidOn != on)
            {
                _ = track.JustifyContent(on ? JustifyContent.FlexEnd : JustifyContent.FlexStart);
            }

            (_laid, _laidOn, _laidX, _laidY, _laidXs, _laidStroke) = (true, on, x, y, xs, stroke);
        }
    }

    // The colors of a switch's track for its value (useSwitchStyles.styles.ts): off, a border and a thumb of
    // colorNeutralStrokeAccessible and its hover and pressed; on, a background of colorCompoundBrandBackground and its hover and
    // pressed with a thumb of colorNeutralForegroundInverted; disabled, colorNeutralStrokeDisabled and colorNeutralForegroundDisabled.
    // In high contrast (forced colors), on is Highlight with a thumb of Canvas, and disabled is GrayText. The looks are made once
    // for each theme and value, so that a switch's effect allocates nothing when the theme or the value changes.
    private sealed class SwitchLooks(Paint background, Paint border, Color thumb, PaintStyle hovered, PaintStyle pressed, PaintStyle disabled)
    {
        public Paint Background => background;

        public Paint Border => border;

        public Color Thumb => thumb;

        public PaintStyle Hovered => hovered;

        public PaintStyle Pressed => pressed;

        public PaintStyle Disabled => disabled;

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, SwitchLooks[]> _made = new();

        public static SwitchLooks Of(FluentTheme theme, bool on)
        {
            if (!_made.TryGetValue(theme, out SwitchLooks[]? made))
            {
                bool highContrast = theme.Variant == ThemeVariant.HighContrast;
                made = [Make(theme.Colors, false, highContrast), Make(theme.Colors, true, highContrast)];
                _made.AddOrUpdate(theme, made);
            }

            return made[on ? 1 : 0];
        }

        private static SwitchLooks Make(FluentColors c, bool on, bool highContrast)
        {
            if (on)
            {
                Color fill = highContrast ? c.ColorBrandBackgroundHover : c.ColorCompoundBrandBackground;
                Color thumb = highContrast ? c.ColorNeutralBackground1 : c.ColorNeutralForegroundInverted;
                return new(
                    fill,
                    c.ColorTransparentStroke,
                    thumb,
                    new PaintStyle { Background = highContrast ? fill : c.ColorCompoundBrandBackgroundHover },
                    new PaintStyle { Background = highContrast ? fill : c.ColorCompoundBrandBackgroundPressed },
                    new PaintStyle
                    {
                        Background = highContrast ? c.ColorNeutralForegroundDisabled : c.ColorNeutralBackgroundDisabled,
                        BorderPaint = c.ColorTransparentStrokeDisabled,
                        Foreground = highContrast ? c.ColorNeutralBackground1 : c.ColorNeutralForegroundDisabled,
                    }
                );
            }

            Color stroke = c.ColorNeutralStrokeAccessible;
            Color hover = highContrast ? c.ColorBrandBackgroundHover : c.ColorNeutralStrokeAccessibleHover;
            Color press = highContrast ? c.ColorBrandBackgroundHover : c.ColorNeutralStrokeAccessiblePressed;
            return new(
                c.ColorTransparentBackground,
                stroke,
                stroke,
                new PaintStyle { BorderPaint = hover, Foreground = hover },
                new PaintStyle { BorderPaint = press, Foreground = press },
                new PaintStyle { BorderPaint = c.ColorNeutralStrokeDisabled, Foreground = c.ColorNeutralForegroundDisabled }
            );
        }
    }
}
