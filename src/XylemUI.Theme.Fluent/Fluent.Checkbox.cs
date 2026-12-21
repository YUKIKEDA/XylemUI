using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent check box and radio (design §13.1, "選ぶ組", "テーマ").
public static partial class Fluent
{
    /// <summary>
    /// Makes a check box of two states (<see cref="Primitive.Checkbox(Element, Signal{bool})"/>) drawn as Fluent v9's: a box of 16
    /// (20 when large) with a border of <see cref="FluentStrokeWidths.StrokeWidthThin"/>, filled with the brand's background and a
    /// check mark while checked, and the content beside it in <see cref="FluentTypography.Body1"/>.
    /// </summary>
    /// <param name="content">The label: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether the box is checked, which a press turns.</param>
    /// <param name="size">The size of the box.</param>
    /// <param name="shape">The shape of the box.</param>
    /// <param name="style">The values of the box's look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The check box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isChecked"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Checkbox(
        Element content,
        Signal<bool> isChecked,
        CheckboxSize size = CheckboxSize.Medium,
        CheckboxShape shape = CheckboxShape.Square,
        CheckStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        CheckCheckbox(size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var dress = new CheckDress(content, size == CheckboxSize.Large, shape == CheckboxShape.Circular, radio: false, style);
        Element root = Primitive.Checkbox(dress.Row, isChecked);
        dress.Start(theme, root, () => isChecked.Get());
        return root;
    }

    /// <summary>
    /// Makes a check box of two or three states
    /// (<see cref="Primitive.Checkbox(Element, Signal{bool?}, CheckboxOptions?)"/>) drawn as Fluent v9's, as
    /// <see cref="Checkbox(Element, Signal{bool}, CheckboxSize, CheckboxShape, CheckStyle?)"/>; mixed (<see langword="null"/>) is
    /// an empty box with the brand's border and a square of the brand's color inside (a circle when circular).
    /// </summary>
    /// <param name="content">The label: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether the box is checked; <see langword="null"/> for mixed.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size of the box.</param>
    /// <param name="shape">The shape of the box.</param>
    /// <param name="style">The values of the box's look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The check box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isChecked"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Checkbox(
        Element content,
        Signal<bool?> isChecked,
        CheckboxOptions? options = null,
        CheckboxSize size = CheckboxSize.Medium,
        CheckboxShape shape = CheckboxShape.Square,
        CheckStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        CheckCheckbox(size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var dress = new CheckDress(content, size == CheckboxSize.Large, shape == CheckboxShape.Circular, radio: false, style);
        Element root = Primitive.Checkbox(dress.Row, isChecked, options);
        dress.Start(theme, root, isChecked.Get);
        return root;
    }

    /// <summary>
    /// Makes a radio of the nearest radio group of <typeparamref name="T"/> (<see cref="Primitive.Radio{T}(T, Element, bool)"/>)
    /// drawn as Fluent v9's: a ring of 16 with a border of <see cref="FluentStrokeWidths.StrokeWidthThin"/>, a dot of 10 in the
    /// brand's color while chosen, and the content beside it in <see cref="FluentTypography.Body1"/>. The group is
    /// <see cref="Primitive.RadioGroup{T}(Signal{T}, Func{Element}, RadioGroupOptions?)"/> itself, which has no look.
    /// </summary>
    /// <typeparam name="T">The type of the group's values.</typeparam>
    /// <param name="value">The value it chooses.</param>
    /// <param name="content">The label: a node of the current tree with no parent.</param>
    /// <param name="enabled">Whether it can be chosen.</param>
    /// <param name="style">The values of the ring's look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The radio.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No radio group of <typeparamref name="T"/> is made around it, no theme is provided
    /// here, no window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Radio<T>(T value, Element content, bool enabled = true, CheckStyle? style = null)
        where T : notnull
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var dress = new CheckDress(content, large: false, circular: true, radio: true, style);
        Element root = Primitive.Radio(value, dress.Row, enabled);
        Func<bool> chosen = Primitive.RadioChosen(value);
        dress.Start(theme, root, () => chosen());
        return root;
    }

    private static void CheckCheckbox(CheckboxSize size, CheckboxShape shape)
    {
        if (size is not (CheckboxSize.Medium or CheckboxSize.Large))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of CheckboxSize.");
        }

        if (shape is not (CheckboxShape.Square or CheckboxShape.Circular))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "The shape is not a value of CheckboxShape.");
        }
    }

    // The look of a check box or a radio (useCheckboxStyles.styles.ts and useRadioStyles.styles.ts): the box (or ring) in a place
    // with the margin spacingVerticalS and spacingHorizontalS, the label's padding spacingVerticalS and spacingHorizontalS with
    // spacingHorizontalXS on the box's side, less half the label's line beyond the box on the top and the bottom (Fluent's negative
    // margin), and its text Body1. The colors are written at each run, which allocates nothing; the layout's values only when they
    // change, as SwitchDress does. The box's hovered and pressed looks follow the whole part's hover and press, the label's too, as
    // Fluent's root :hover and :active write them (useCheckboxStyles.styles.ts lines 39 to 80, useRadioStyles.styles.ts lines 61 to
    // 110): the root is a state group's mark (design §2.13, "親の状態に従う子の見た目"). The mark is drawn by the box's draw function,
    // which reads the root's pseudo-states.
    private sealed class CheckDress
    {
        private readonly Element _box;
        private readonly Element _place;
        private readonly Element _label;
        private readonly bool _large;
        private readonly bool _circular;
        private readonly bool _radio;
        private readonly CheckStyle? _style;
        private readonly GlyphText _check;
        private readonly GlyphText _dash;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private readonly StateGroup _group = new();
        private Element _root;
        private bool _flip;
        private FluentTheme? _theme;

        // The value drawn: true, false, or null for mixed.
        private bool? _value;
        private bool _laid;
        private float _laidX;
        private float _laidY;
        private float _laidXs;
        private float _laidLine;
        private float _laidStroke;

        public CheckDress(Element content, bool large, bool circular, bool radio, CheckStyle? style)
        {
            (_large, _circular, _radio, _style) = (large, circular, radio, style);
            float side = large ? 20 : 16;
            float glyph = large ? 16 : 12;
            _check = new GlyphText(large ? FluentIcons.Checkmark16Filled : FluentIcons.Checkmark12Filled, glyph);
            _dash = circular
                ? new GlyphText(large ? FluentIcons.Circle16Filled : FluentIcons.Circle12Filled, glyph)
                : new GlyphText(large ? FluentIcons.Square16Filled : FluentIcons.Square12Filled, glyph);
            _one = Draw;
            _other = DrawAgain;
            _box = Elements.Box().Width(side).Height(side).Draw(_one);
            _place = Elements.Box(_box);
            _label = Elements.Box(content);
            Row = Elements.Row(_place, _label).AlignItems(AlignItems.Center);
        }

        // The row the primitive holds: the place of the box, then the label.
        public Element Row { get; }

        public void Start(IReadOnlySignal<FluentTheme> theme, Element root, Func<bool?> value)
        {
            _root = root.StateGroup(_group);
            _ = Effect.Create(() => Apply(theme.Get(), value()));
        }

        private void Apply(FluentTheme theme, bool? value)
        {
            FluentColors c = theme.Colors;
            FluentSpacing spacing = theme.Spacing;
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
            FluentTextStyle text = theme.Typography.Body1;
            bool on = value != false;

            // The label's color: colorNeutralForeground3, 2 on hover, and 1 pressed while not checked; 1 while checked or mixed.
            _ = Row.FontWeight(text.Weight).FontSize(text.FontSize).LineHeight(text.LineHeight);
            _ = _root
                .Foreground(on ? c.ColorNeutralForeground1 : c.ColorNeutralForeground3)
                .Hovered(new PaintStyle { Foreground = on ? c.ColorNeutralForeground1 : c.ColorNeutralForeground2 })
                .Pressed(new PaintStyle { Foreground = c.ColorNeutralForeground1 })
                .Disabled(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled })
                .CornerRadius(theme.Radii.BorderRadiusMedium)
                .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, stroke * 2) });

            CheckLooks looks = CheckLooks.Of(theme, _radio, value);
            CheckStyle? style = _style;
            PaintStyle? chosen = on ? style?.Checked : null;
            Paint? appBackground = on ? chosen?.Background : style?.Background;
            Paint? appBorder = on ? chosen?.BorderPaint : style?.Border;
            Paint background = appBackground ?? looks.Background;
            Paint border = appBorder ?? looks.Border;
            _ = _box.Background(background)
                .BorderPaint(border)
                .CornerRadius(_circular ? theme.Radii.BorderRadiusCircular : theme.Radii.BorderRadiusSmall)
                .GroupHovered(_group, style?.Hovered ?? Keep(looks.Hovered, appBackground, appBorder))
                .GroupPressed(_group, style?.Pressed ?? Keep(looks.Pressed, appBackground, appBorder))
                .Disabled(style?.Disabled ?? looks.Disabled);

            float x = spacing.SpacingHorizontalS;
            float y = spacing.SpacingVerticalS;
            float xs = spacing.SpacingHorizontalXS;
            if (!_laid || _laidX != x || _laidY != y || _laidXs != xs || _laidLine != text.LineHeight)
            {
                // The label's line is centered on the box: Fluent's margin of half the box less half the line on each side.
                float side = _large ? 20 : 16;
                float down = Math.Max(0, y + ((side - text.LineHeight) / 2));
                _ = _place.Padding(x, y);
                _ = _label.Padding(xs, down, x, down);
            }

            if (!_laid || _laidStroke != stroke)
            {
                _ = _box.Border(stroke, border);
            }

            (_laid, _laidX, _laidY, _laidXs, _laidLine, _laidStroke) = (true, x, y, xs, text.LineHeight, stroke);

            // The mark: the box is drawn again when its draw function changes.
            if (!ReferenceEquals(theme, _theme) || value != _value)
            {
                (_theme, _value) = (theme, value);
                _flip = !_flip;
                _ = _box.Draw(_flip ? _other : _one);
            }
        }

        // The theme's hovered or pressed look, less the background and the border the app set: a value the app set wins (CheckStyle),
        // also while the pointer is over the box (PR #1143's review).
        private static PaintStyle Keep(PaintStyle look, Paint? appBackground, Paint? appBorder) =>
            look with
            {
                Background = appBackground is null ? look.Background : null,
                BorderPaint = appBorder is null ? look.BorderPaint : null,
            };

        private void Draw(DrawingContext context, Rect box) => Mark(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Mark(context, box);

        // The mark in the color of the part's state: the check, the dash of mixed (a circle when circular), or the radio's dot of
        // 0.625 of the ring (useRadioStyles.styles.ts, the indicator's ::after).
        private void Mark(DrawingContext context, Rect box)
        {
            if (_theme is not { } theme || _value == false)
            {
                return;
            }

            PartStates states = Primitive.StatesOf(_root) | Primitive.StatesOf(_box);
            CheckLooks looks = CheckLooks.Of(theme, _radio, _value);
            Color color =
                (states & PartStates.Disabled) != 0 ? looks.DisabledMark
                : (states & PartStates.Pressed) != 0 ? looks.PressedMark
                : (states & PartStates.Hovered) != 0 ? looks.HoveredMark
                : looks.Mark;
            if ((states & PartStates.Disabled) == 0)
            {
                color = (_value == true ? _style?.Checked?.Foreground : null) ?? _style?.Mark ?? color;
            }

            if (_radio)
            {
                float radius = box.Width * 0.625f / 2;
                context.FillEllipse(box.X + (box.Width / 2), box.Y + (box.Height / 2), radius, radius, color);
                return;
            }

            (_value == true ? _check : _dash).Draw(context, box.X, box.Y, box.Width, box.Height, color);
        }
    }

    // The colors of a check box's box or a radio's ring for its value, made once for each theme and value so that an effect
    // allocates nothing when the theme or the value changes. A check box (useCheckboxStyles.styles.ts): not checked, a border of
    // colorNeutralStrokeAccessible and its hover and pressed; checked, a box and a border of colorCompoundBrandBackground and its
    // hover and pressed with a mark of colorNeutralForegroundInverted; mixed, a border of colorCompoundBrandStroke and a mark of
    // colorCompoundBrandForeground1, each with its hover and pressed; disabled, a border of colorNeutralStrokeDisabled and a mark of
    // colorNeutralForegroundDisabled with no background (GrayText in forced colors, the token's value in high contrast). A radio
    // (useRadioStyles.styles.ts): not chosen, the check box's border; chosen, a border of colorCompoundBrandStroke and a dot of
    // colorCompoundBrandForeground1 with their hover and pressed (Highlight in forced colors, the tokens' value in high contrast);
    // disabled, colorNeutralStrokeDisabled and colorNeutralForegroundDisabled.
    private sealed class CheckLooks(
        Paint background,
        Paint border,
        PaintStyle hovered,
        PaintStyle pressed,
        PaintStyle disabled,
        Color mark,
        Color hoveredMark,
        Color pressedMark,
        Color disabledMark
    )
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, CheckLooks[]> _made = new();

        public Paint Background => background;

        public Paint Border => border;

        public PaintStyle Hovered => hovered;

        public PaintStyle Pressed => pressed;

        public PaintStyle Disabled => disabled;

        public Color Mark => mark;

        public Color HoveredMark => hoveredMark;

        public Color PressedMark => pressedMark;

        public Color DisabledMark => disabledMark;

        public static CheckLooks Of(FluentTheme theme, bool radio, bool? value)
        {
            if (!_made.TryGetValue(theme, out CheckLooks[]? made))
            {
                FluentColors c = theme.Colors;
                made = [Unchecked(c), Make(c, false, true), Make(c, false, null), Unchecked(c), Make(c, true, true), Make(c, true, null)];
                _made.AddOrUpdate(theme, made);
            }

            int at = value switch
            {
                false => 0,
                true => 1,
                null => 2,
            };
            return made[(radio ? 3 : 0) + at];
        }

        private static CheckLooks Unchecked(FluentColors c)
        {
            Color none = c.ColorTransparentBackground;
            return new(
                none,
                c.ColorNeutralStrokeAccessible,
                new PaintStyle { BorderPaint = c.ColorNeutralStrokeAccessibleHover },
                new PaintStyle { BorderPaint = c.ColorNeutralStrokeAccessiblePressed },
                new PaintStyle { BorderPaint = c.ColorNeutralStrokeDisabled },
                none,
                none,
                none,
                none
            );
        }

        private static CheckLooks Make(FluentColors c, bool radio, bool? value)
        {
            Color none = c.ColorTransparentBackground;
            var disabled = new PaintStyle { Background = none, BorderPaint = c.ColorNeutralStrokeDisabled };
            if (radio || value is null)
            {
                return new(
                    none,
                    c.ColorCompoundBrandStroke,
                    new PaintStyle { BorderPaint = c.ColorCompoundBrandStrokeHover },
                    new PaintStyle { BorderPaint = c.ColorCompoundBrandStrokePressed },
                    disabled,
                    c.ColorCompoundBrandForeground1,
                    c.ColorCompoundBrandForeground1Hover,
                    c.ColorCompoundBrandForeground1Pressed,
                    c.ColorNeutralForegroundDisabled
                );
            }

            return new(
                c.ColorCompoundBrandBackground,
                c.ColorCompoundBrandBackground,
                new PaintStyle { Background = c.ColorCompoundBrandBackgroundHover, BorderPaint = c.ColorCompoundBrandBackgroundHover },
                new PaintStyle { Background = c.ColorCompoundBrandBackgroundPressed, BorderPaint = c.ColorCompoundBrandBackgroundPressed },
                disabled,
                c.ColorNeutralForegroundInverted,
                c.ColorNeutralForegroundInverted,
                c.ColorNeutralForegroundInverted,
                c.ColorNeutralForegroundDisabled
            );
        }
    }
}
