using System.Globalization;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent stepper.
public static partial class Fluent
{
    /// <summary>
    /// Makes a stepper (<see cref="Primitive.Stepper{T, TKey}"/>) drawn from Fluent 2's tokens (design §13.1, "Stepper と区切りの値";
    /// the owner's decision of question 7 on Issue #1089): each step is a numbered circle of 24 (Flutter's <c>_kStepSize</c>) beside
    /// the name <paramref name="label"/> makes, and a line joins each step to the next. A step that is done shows a check mark, and a
    /// step in error an exclamation mark on the danger color; the selected step and the steps that are done fill the circle with the
    /// brand's color, and the line after a step that is done takes it too. Every name is body1; the selected one changes only its
    /// color. The line is 16 long, 8 from the step's box, which has a
    /// padding of 4 and the focus ring around the circle and the name alone (the owner's answers to questions a and d on Issue #1089).
    /// The density changes none of the sizes.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the steps apart.</typeparam>
    /// <param name="items">The items, one step and one content for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected step, written both ways.</param>
    /// <param name="label">Makes the name of a step, once for each step: a node of the current tree with no parent.</param>
    /// <param name="content">Makes the content of a step from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">Which way the stepper runs, the steps' states, which steps can be chosen, and whether they are taken in
    /// order; the defaults when <see langword="null"/>.</param>
    /// <param name="stack">The content's settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The stepper's root, which holds the steps and the content.</returns>
    /// <exception cref="ArgumentNullException">An argument other than the options is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Stepper<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<StepLook<T>, Element> label,
        Func<IReadOnlySignal<T>, Element> content,
        StepperOptions<T>? options = null,
        StackOptions? stack = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(label);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        bool vertical = options?.Orientation == SemanticsOrientation.Vertical;
        return Primitive.Stepper(
            items,
            key,
            selected,
            look =>
            {
                IReadOnlySignal<int> index = look.Index;
                Computed<bool> last = Computed.Create(() => index.Get() == items.Get().Count - 1);
                var dress = new StepDress(vertical, index, look.State, label(look));
                _ = Effect.Create(() => dress.Apply(theme.Get(), look.State.Get(), look.IsSelected.Get(), look.IsEnabled.Get(), last.Get()));
                return dress.Step;
            },
            content,
            options,
            stack
        );
    }

    // One step's look: the circle with its number, check mark, and exclamation mark, the name beside it, and the line to the next
    // step, which lies in the step's margin outside its box, so that the focus ring goes around the circle and the name alone. The
    // colors are written at each run from looks made once for each theme, which allocates nothing; the layout's values only when
    // they change (as SwitchDress does).
    private sealed class StepDress
    {
        // The circle's diameter: Flutter's _kStepSize (material/stepper.dart line 122).
        private const float Circle = 24;

        // The line's length: Flutter's connector (_buildLine, material/stepper.dart lines 480 to 484).
        private const float LineLength = 16;

        private readonly bool _vertical;
        private readonly Element _circle;
        private readonly Element _name;
        private readonly Element _line;
        private bool _laid;
        private bool _laidLast;
        private float _laidPad;
        private float _laidGap;
        private float _laidStroke;
        private float _laidNameLine;

        public StepDress(bool vertical, IReadOnlySignal<int> index, IReadOnlySignal<StepState> state, Element name)
        {
            _vertical = vertical;

            // The circle shows the number while the step is neither done nor in error, else the check mark (ic_fluent_checkmark_12)
            // or the exclamation mark (ic_fluent_important_12); a change of the state makes the mark again. The number is left out
            // of the accessibility tree as the marks are, so that the step's name is its label alone in every state; its place is
            // PositionInSet (MUI's StepIcon hides its number the same way: SvgIcon.js line 139).
            Element mark = Elements.Show(
                Computed.Create(() => state.Get() == StepState.None),
                () =>
                    Elements
                        .Text(() => (index.Get() + 1).ToString(CultureInfo.InvariantCulture))
                        .Accessible(new AccessibilityInfo { Excluded = true }),
                () =>
                    Elements.Show(
                        Computed.Create(() => state.Get() == StepState.Completed),
                        () => Primitive.Icon(FluentIcons.Checkmark12Filled, 12),
                        () => Primitive.Icon(FluentIcons.Important12Filled, 12)
                    )
            );
            _circle = Elements.Row(mark).Width(Circle).Height(Circle).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
            _name = Elements.Box(name);
            _line = Elements.Box().HitTestVisible(false);
            Step = Elements.Row(_circle, _name, _line).AlignItems(AlignItems.FlexStart);
        }

        // The node the primitive makes the focusable step.
        public Element Step { get; }

        public void Apply(FluentTheme theme, StepState state, bool selected, bool enabled, bool last)
        {
            StepLooks looks = StepLooks.Of(theme);
            StepLooks.Kind kind = StepLooks.KindOf(state, selected, enabled);
            _ = _circle
                .Background(looks.Fill[(int)kind])
                .BorderPaint(looks.Border[(int)kind])
                .Foreground(looks.Glyph[(int)kind])
                .CornerRadius(theme.Radii.BorderRadiusCircular);
            FluentTextStyle number = theme.Typography.Caption1Strong;
            _ = _circle.FontWeight(number.Weight).FontSize(number.FontSize).LineHeight(number.LineHeight);

            // Every name is body1, the selected one too, so that a change of the selection lays nothing out (the owner's answer to
            // question S1 on Issue #1089; Flutter's _titleStyle, material/stepper.dart lines 680 to 693).
            FluentTextStyle name = theme.Typography.Body1;
            _ = _name
                .FontWeight(name.Weight)
                .FontSize(name.FontSize)
                .LineHeight(name.LineHeight)
                .Foreground(
                    !enabled ? looks.NameDisabled
                    : state == StepState.Error ? looks.NameError
                    : selected ? looks.NameSelected
                    : looks.Name
                );
            _ = _line.Background(state == StepState.Completed ? looks.LineDone : looks.Line);
            _ = Step.CornerRadius(theme.Radii.BorderRadiusMedium).FocusVisible(looks.Focus);

            float pad = theme.Spacing.SpacingHorizontalXS;
            float gap = theme.Spacing.SpacingHorizontalS;
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;

            // The name's first line is centered on the circle, so that the circle and the line stay at the top of a long name.
            if (!_laid || _laidPad != pad || _laidGap != gap || _laidNameLine != name.LineHeight)
            {
                _ = Step.Padding(pad);
                _ = _name.Margin(gap, (Circle - name.LineHeight) / 2, 0, 0);
            }

            // The line lies in the step's margin, a gap away from the step's box on each side, across the circle's center; the last
            // step has neither.
            if (!_laid || _laidLast != last || _laidPad != pad || _laidGap != gap || _laidStroke != stroke)
            {
                _ = _circle.Border(stroke, looks.Border[(int)kind]);
                float margin = last ? 0 : gap + LineLength + gap;
                float length = last ? 0 : LineLength;
                float across = pad + MathF.Floor((Circle - stroke) / 2);
                if (_vertical)
                {
                    _ = Step.Margin(0, 0, 0, margin);
                    _ = _line.Width(stroke).Height(length).Absolute(left: across, bottom: -(gap + LineLength));
                }
                else
                {
                    _ = Step.Margin(0, 0, margin, 0);
                    _ = _line.Width(length).Height(stroke).Absolute(top: across, right: -(gap + LineLength));
                }
            }

            (_laid, _laidLast, _laidPad, _laidGap, _laidStroke, _laidNameLine) = (true, last, pad, gap, stroke, name.LineHeight);
        }
    }

    // The colors of a stepper's steps (design §13.1, "Stepper と区切りの値"): the selected step and a step that is done fill the
    // circle with colorCompoundBrandBackground and draw its mark in colorNeutralForegroundOnBrand; a step in error fills it with
    // colorStatusDangerBackground3; the others draw a border of colorNeutralStrokeAccessible and a number of
    // colorNeutralForeground2; a disabled step draws its border, number, and name in colorNeutralStrokeDisabled and
    // colorNeutralForegroundDisabled. The line is colorNeutralStroke1, and colorCompoundBrandStroke after a step that is done. In
    // high contrast the filled circles are Highlight with HighlightText, the lines and borders ButtonText, and a step in error a
    // Canvas circle with a ButtonText border and mark, as forced colors draw Fluent's danger badge (the owner's answer to question b
    // on Issue #1089). The looks are made once for each
    // theme, so that a step's effect allocates nothing when the theme or the state changes.
    private sealed class StepLooks
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, StepLooks> _made = new();

        private StepLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            bool highContrast = theme.Variant == ThemeVariant.HighContrast;

            // In high contrast ButtonText is colorNeutralForegroundOnBrand, Highlight colorCompoundBrandBackground, HighlightText
            // colorNeutralForeground1Hover, and Canvas colorNeutralBackground1 (FluentTokens.g.cs, FluentColors.HighContrast).
            Color buttonText = c.ColorNeutralForegroundOnBrand;
            Color brand = c.ColorCompoundBrandBackground;
            Color onBrand = highContrast ? c.ColorNeutralForeground1Hover : c.ColorNeutralForegroundOnBrand;
            Color danger = highContrast ? c.ColorNeutralBackground1 : c.ColorStatusDangerBackground3;
            Color onDanger = c.ColorNeutralForegroundOnBrand;
            Color outline = highContrast ? buttonText : c.ColorNeutralStrokeAccessible;
            Fill = [c.ColorTransparentBackground, brand, brand, danger, c.ColorTransparentBackground];
            Border =
            [
                outline,
                highContrast ? buttonText : brand,
                highContrast ? buttonText : brand,
                highContrast ? buttonText : danger,
                c.ColorNeutralStrokeDisabled,
            ];
            Glyph = [c.ColorNeutralForeground2, onBrand, onBrand, onDanger, c.ColorNeutralForegroundDisabled];
            Name = c.ColorNeutralForeground2;
            NameSelected = c.ColorNeutralForeground1;
            NameError = c.ColorStatusDangerForeground1;
            NameDisabled = c.ColorNeutralForegroundDisabled;
            Line = highContrast ? buttonText : c.ColorNeutralStroke1;
            LineDone = highContrast ? buttonText : c.ColorCompoundBrandStroke;
            Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
        }

        // The kinds of a step's circle, which index the arrays.
        public enum Kind
        {
            Plain,
            Selected,
            Completed,
            Error,
            Disabled,
        }

        public Paint[] Fill { get; }

        public Paint[] Border { get; }

        public Color[] Glyph { get; }

        public Color Name { get; }

        public Color NameSelected { get; }

        public Color NameError { get; }

        public Color NameDisabled { get; }

        public Paint Line { get; }

        public Paint LineDone { get; }

        public PaintStyle Focus { get; }

        public static StepLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out StepLooks? made))
            {
                made = new StepLooks(theme);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }

        public static Kind KindOf(StepState state, bool selected, bool enabled) =>
            !enabled ? Kind.Disabled
            : state == StepState.Error ? Kind.Error
            : state == StepState.Completed ? Kind.Completed
            : selected ? Kind.Selected
            : Kind.Plain;
    }
}
