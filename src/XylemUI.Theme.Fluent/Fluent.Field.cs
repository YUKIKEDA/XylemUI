using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent field (design §13.1, "文字の入力の組", "テーマ", questions 61, 78, and 79). The values are Fluent v9's at
// microsoft/fluentui 1f59fc2: F is react-field's Field/useFieldStyles.styles.ts, FI is its Field/useField.tsx, and L is react-label's
// Label/useLabelStyles.styles.ts.
public static partial class Fluent
{
    /// <summary>
    /// Makes a field (<see cref="Primitive.Field(Element, Func{Element}, FieldOptions?)"/>) laid out as Fluent v9's: the parts of
    /// <see cref="FieldLayout(FieldOrientation, FieldSize)"/> when the options give no <see cref="FieldOptions.Layout"/>. The Fluent
    /// text fields and password fields made in the control that name no size take the field's.
    /// </summary>
    /// <param name="label">The label; <c>default</c> for a field with no label.</param>
    /// <param name="control">Makes the control, in which a part finds the field with <see cref="FieldContext.Current"/>.</param>
    /// <param name="options">What the field holds besides its label and its control; <see langword="null"/> for none.</param>
    /// <param name="orientation">Where the label goes.</param>
    /// <param name="size">The size of the label, and of the text fields inside that name none.</param>
    /// <returns>The field, laid out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="control"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; no window's root function is running, there is no
    /// current scope, the calling thread is not the UI thread, or the validation is given to another field.</exception>
    /// <exception cref="ArgumentException">The control is no node, or the node a part attached is of another window; or the label is the
    /// control's node, of another window, or removed.</exception>
    [UiThreadOnly]
    public static Element Field(
        Element label,
        Func<Element> control,
        FieldOptions? options = null,
        FieldOrientation orientation = FieldOrientation.Vertical,
        FieldSize size = FieldSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(control);
        Func<FieldParts, Element> layout = FieldLayout(orientation, size);
        options ??= new FieldOptions();
        InputSize inside = size switch
        {
            FieldSize.Small => InputSize.Small,
            FieldSize.Large => InputSize.Large,
            _ => InputSize.Medium,
        };
        return Primitive.Field(
            label,
            () => FieldInputSize.Provide(inside, control),
            options.Layout is null ? options with { Layout = layout } : options
        );
    }

    /// <summary>
    /// Returns the function that lays out a field's parts as Fluent v9's Field does (design §13.1, "`Layout` を上書きするアプリへの口"),
    /// which <see cref="Field(Element, Func{Element}, FieldOptions?, FieldOrientation, FieldSize)"/> uses and an app's own
    /// <see cref="FieldOptions.Layout"/> can call to wrap or add to. Vertical, the label is above the control, 2 below it (4 when
    /// large), with 2 above and below its text (1 when large). Horizontal, the label is in a column of 33 % of the field's width, 12
    /// before the control, with 6 above and below its text (4 when small, 9 when large); with no label the column stays empty. The
    /// label is in <see cref="FluentTypography.Caption1"/>, <see cref="FluentTypography.Body1"/>, or
    /// <see cref="FluentTypography.Subtitle2"/> for the three sizes, in <see cref="FluentColors.ColorNeutralForeground1"/>, and a
    /// required field's label ends with an asterisk in <see cref="FluentColors.ColorPaletteRedForeground3"/>, 4 after it, which
    /// assistive technology does not read. The message and the help are below the control, 2 apart, in
    /// <see cref="FluentTypography.Caption1"/> and <see cref="FluentColors.ColorNeutralForeground3"/>; an error's text is
    /// <see cref="FluentColors.ColorPaletteRedForeground1"/>, and an error, a warning, and a success start with an icon of 12, 4
    /// before the text, in <see cref="FluentColors.ColorPaletteRedForeground1"/>,
    /// <see cref="FluentColors.ColorPaletteDarkOrangeForeground1"/>, and <see cref="FluentColors.ColorPaletteGreenForeground1"/>. The
    /// message takes no room while the field shows none.
    /// </summary>
    /// <param name="orientation">Where the label goes.</param>
    /// <param name="size">The size of the label.</param>
    /// <returns>The function, which runs where the field is made, under a Fluent theme.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    public static Func<FieldParts, Element> FieldLayout(FieldOrientation orientation, FieldSize size)
    {
        if (orientation > FieldOrientation.Horizontal)
        {
            throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "The orientation is not a value of FieldOrientation.");
        }

        if (size > FieldSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of FieldSize.");
        }

        return parts => new FieldDress(FluentTheme.UseForControl(), parts, orientation, size).Root;
    }

    // The layout of one field and its colors: the label (F lines 42 to 79, L lines 16 to 53), the message with its icon (F lines 16
    // to 17 and 81 to 120, FI lines 11 to 16), and the help (F lines 81 to 85). The colors and the icon follow the theme and the kind
    // of the message; the room follows the theme's spacing.
    private sealed class FieldDress
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly bool _horizontal;
        private readonly FieldSize _size;
        private readonly Element _label;
        private readonly Element _star;
        private readonly Element _message;
        private readonly Element _icon;
        private readonly Element _help;
        private readonly GlyphText _error = new(FluentIcons.DiamondDismiss12Filled, 12);
        private readonly GlyphText _warning = new(FluentIcons.Warning12Filled, 12);
        private readonly GlyphText _success = new(FluentIcons.CheckmarkCircle12Filled, 12);
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private FieldMessageKind _kind;
        private FluentTheme? _drawn;
        private bool _flip;

        public FieldDress(IReadOnlySignal<FluentTheme> theme, FieldParts parts, FieldOrientation orientation, FieldSize size)
        {
            (_theme, _horizontal, _size) = (theme, orientation == FieldOrientation.Horizontal, size);
            _one = Draw;
            _other = DrawAgain;

            // The label, and a required field's asterisk after it (L lines 29 to 32; react-label's Label/useLabel.tsx hides it from
            // assistive technology).
            _star = parts.Required ? Elements.Text("*").Accessible(new AccessibilityInfo { Excluded = true }) : default;
            _label =
                parts.Label is { } label ? (_star.IsNone ? Elements.Row(label) : Elements.Row(label, _star))
                : _horizontal ? Elements.Box()
                : default;

            // The message: its icon in a gutter of 12 before the text, which lines up a text of many lines after it (F lines 92 to
            // 108), and its text. The help below it.
            if (parts.Message is { } text)
            {
                _icon = Elements.Box().Width(12).FlexShrink(0).Draw(_one).Accessible(new AccessibilityInfo { Excluded = true });
                _message = Elements.Row(_icon, text).AlignItems(AlignItems.Start);
            }

            _help = parts.Help is { } help ? Elements.Box(help) : default;
            Element column = Stack(_horizontal ? default : _label, parts.Control);
            Root = _horizontal ? Elements.Row(_label.WidthFraction(0.33f), column.WidthFraction(0.67f)) : column;
            _ = Effect.Create(() => Apply(_theme.Get(), parts.MessageKind.Get(), parts.Showing?.Get() == true));
        }

        public Element Root { get; }

        // The label when it goes above, the control, the message, and the help, in a column.
        private Element Stack(Element label, Element control)
        {
            var children = new Element[4];
            int count = 0;
            if (!label.IsNone)
            {
                children[count++] = label;
            }

            children[count++] = control;
            if (!_message.IsNone)
            {
                children[count++] = _message;
            }

            if (!_help.IsNone)
            {
                children[count++] = _help;
            }

            return Elements.Column(children.AsSpan(0, count));
        }

        private void Apply(FluentTheme theme, FieldMessageKind kind, bool showing)
        {
            FluentColors c = theme.Colors;
            FluentSpacing s = theme.Spacing;
            FluentTypography type = theme.Typography;

            // The label's text: Caption1, Body1, or Subtitle2 (L lines 34 to 48), colorNeutralForeground1 (L line 19).
            FluentTextStyle text = _size switch
            {
                FieldSize.Small => type.Caption1,
                FieldSize.Large => type.Subtitle2,
                _ => type.Body1,
            };
            if (!_label.IsNone)
            {
                _ = _label.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight).Foreground(c.ColorNeutralForeground1);
            }

            if (!_star.IsNone)
            {
                _ = _star.Foreground(c.ColorPaletteRedForeground3).Padding(s.SpacingHorizontalXS, 0, 0, 0);
            }

            if (_horizontal)
            {
                // F lines 60 to 78: spacingVerticalSNudge above and below, XS when small, 9 when large to center the text of Body2's
                // line in the large field's 40; spacingHorizontalM before the control.
                float room = _size switch
                {
                    FieldSize.Small => s.SpacingVerticalXS,
                    FieldSize.Large => 9,
                    _ => s.SpacingVerticalSNudge,
                };
                _ = _label.Padding(0, room, s.SpacingHorizontalM, room);
            }
            else if (!_label.IsNone)
            {
                // F lines 48 to 58: spacingVerticalXXS above and below and XXS under, 1 and XS when large.
                (float room, float under) = _size == FieldSize.Large ? (1f, s.SpacingVerticalXS) : (s.SpacingVerticalXXS, s.SpacingVerticalXXS);
                _ = _label.Padding(0, room, 0, room).Margin(0, 0, 0, under);
            }

            // The message and the help: spacingVerticalXXS above, Caption1, colorNeutralForeground3; an error's text
            // colorPaletteRedForeground1 (F lines 81 to 96). The icon: the kind's, 4 before the text (F lines 98 to 120).
            FluentTextStyle small = type.Caption1;
            if (!_message.IsNone)
            {
                _ = _message
                    .FontSize(small.FontSize)
                    .LineHeight(small.LineHeight)
                    .FontWeight(small.Weight)
                    .Foreground(kind == FieldMessageKind.Error ? c.ColorPaletteRedForeground1 : c.ColorNeutralForeground3)
                    .Margin(0, s.SpacingVerticalXXS, 0, 0);
                _ = _icon.Height(small.LineHeight).Margin(0, 0, s.SpacingHorizontalXS, 0);
                _ = ThemeLayout.Show(_icon, kind is FieldMessageKind.Error or FieldMessageKind.Warning or FieldMessageKind.Success);
                _ = ThemeLayout.Show(_message, showing);
            }

            if (!_help.IsNone)
            {
                _ = _help
                    .FontSize(small.FontSize)
                    .LineHeight(small.LineHeight)
                    .FontWeight(small.Weight)
                    .Foreground(c.ColorNeutralForeground3)
                    .Margin(0, s.SpacingVerticalXXS, 0, 0);
            }

            if (!_icon.IsNone && (!ReferenceEquals(theme, _drawn) || kind != _kind))
            {
                (_drawn, _kind) = (theme, kind);
                _flip = !_flip;
                _ = _icon.Draw(_flip ? _other : _one);
            }
        }

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        // The icon of 12 at the top of the message's first line, centered in its height (F lines 98 to 108 shift it down to the
        // text: in Caption1's line of 16 that is 2 below the line's top).
        private void Paint(DrawingContext context, Rect box)
        {
            if (_drawn is not { } theme)
            {
                return;
            }

            FluentColors c = theme.Colors;
            (GlyphText? glyph, Color color) = _kind switch
            {
                FieldMessageKind.Error => (_error, c.ColorPaletteRedForeground1),
                FieldMessageKind.Warning => (_warning, c.ColorPaletteDarkOrangeForeground1),
                FieldMessageKind.Success => (_success, c.ColorPaletteGreenForeground1),
                _ => ((GlyphText?)null, c.ColorTransparentBackground),
            };
            glyph?.Draw(context, box.X, box.Y, 12, box.Height, color);
        }
    }
}
