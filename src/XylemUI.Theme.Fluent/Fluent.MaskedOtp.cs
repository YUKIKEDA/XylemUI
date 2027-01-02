using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent masked text box and the one-time code field's slots (design §13.1, "文字の入力の組", "テーマ"). Fluent v9 has neither
// part: the masked text box is its Input (react-input's Input/useInputStyles.styles.ts at microsoft/fluentui 1f59fc2), and the slots
// take its box, one for each character, as shadcn/ui's InputOTPSlot draws one box for each (apps/v4/registry/new-york-v4/ui/
// input-otp.tsx at e4734c7, lines 45 to 71).
public static partial class Fluent
{
    /// <summary>
    /// Makes a masked text box (<see cref="Primitive.MaskedTextBox(string, Signal{string}, MaskedTextBoxOptions?)"/>) drawn as
    /// <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>, the prompt in the text's color, as
    /// WinForms draws it. The box shows the error's border while it holds a mask not filled, also outside a field.
    /// </summary>
    /// <param name="mask">The mask.</param>
    /// <param name="raw">The raw text, written both ways.</param>
    /// <param name="options">The second value, the prompt, the characters taken, and the problems; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mask"/> or <paramref name="raw"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The mask has no edit position.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MaskedTextBox(
        string mask,
        Signal<string> raw,
        MaskedTextBoxOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(raw);
        InputSize at = InputSizeOf(appearance, size);
        options ??= new MaskedTextBoxOptions();
        Signal<bool> invalid = Signal.Create(false);
        var dress = new InputDress(
            FluentTheme.UseForControl(),
            appearance,
            InputDress.Shape.Line,
            at,
            leading: false,
            trailing: false,
            FieldContext.Current.Use(),
            invalid
        );
        return SettingsField.Mark(Primitive.MaskedTextBox(mask, raw, options with { Dress = dress.Dress, Invalid = invalid }));
    }

    /// <summary>
    /// Makes a slot of a one-time code field (<see cref="OtpFieldOptions.Slot"/>): a square of the height of
    /// <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/> (24, 32, or 40) with its outline's
    /// background, border, and corners and <see cref="FluentSpacing.SpacingHorizontalXXS"/> on each side, the character centered
    /// in <see cref="FluentColors.ColorNeutralForeground1"/>, or the placeholder's in <see cref="FluentColors.ColorNeutralForeground4"/>.
    /// The active slot takes the border of <see cref="FluentColors.ColorCompoundBrandStroke"/>, the focus's line of the field, and an
    /// empty active slot shows a caret of the thin stroke's width and the font's size, which blinks as a text field's caret does
    /// (shadcn/ui's InputOTPSlot, input-otp.tsx lines 53 and 59 to 63). While disabled, the slot takes the disabled text field's
    /// background, border, and text color.
    /// </summary>
    /// <param name="slot">The slot's state.</param>
    /// <param name="size">The size.</param>
    /// <returns>The slot.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of <see cref="InputSize"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element OtpSlot(OtpSlot slot, InputSize size = InputSize.Medium)
    {
        if (size > InputSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of InputSize.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        string? shown = slot.Char is { } character ? character.ToString() : slot.Placeholder;
        Element caret = slot.HasFakeCaret ? Primitive.BlinkCaret(Elements.Box()) : default;
        Element box = (shown, caret.IsNone) switch
        {
            (null, true) => Elements.Row(),
            (null, false) => Elements.Row(caret),
            (_, true) => Elements.Row(Elements.Text(shown)),
            _ => Elements.Row(caret, Elements.Text(shown)),
        };
        _ = box.JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center);

        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentSpacing s = t.Spacing;
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            float side = InputDress.FieldHeight(size);
            FluentTextStyle style = size switch
            {
                InputSize.Small => t.Typography.Caption1,
                InputSize.Large => t.Typography.Body2,
                _ => t.Typography.Body1,
            };
            _ = box.Width(side)
                .Height(side)
                .Margin(s.SpacingHorizontalXXS, 0, s.SpacingHorizontalXXS, 0)
                .Background(c.ColorNeutralBackground1)
                .Border(stroke, slot.IsActive ? c.ColorCompoundBrandStroke : c.ColorNeutralStroke1)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .FontSize(style.FontSize)
                .LineHeight(style.LineHeight)
                .FontWeight(style.Weight)
                .Foreground(slot.Char is null ? c.ColorNeutralForeground4 : c.ColorNeutralForeground1)
                .Disabled(
                    new PaintStyle
                    {
                        Background = c.ColorTransparentBackground,
                        BorderPaint = c.ColorNeutralStrokeDisabled,
                        Foreground = c.ColorNeutralForegroundDisabled,
                    }
                );
            if (!caret.IsNone)
            {
                // Over the middle of the slot, as shadcn/ui's caret is (input-otp.tsx line 60), on whole pixels: a line of 1 at a half
                // pixel would fall between two.
                float inner = side - (2 * stroke);
                _ = caret
                    .Width(stroke)
                    .PixelThickness(LineAxis.Width)
                    .Height(style.FontSize)
                    .Absolute(MathF.Floor((inner - stroke) / 2), MathF.Floor((inner - style.FontSize) / 2))
                    .Background(c.ColorNeutralForeground1);
            }
        });
        return box;
    }

    /// <summary>
    /// Makes the separator between two groups of a one-time code field's slots (<see cref="OtpFieldOptions.GroupSeparator"/>), as
    /// shadcn/ui's InputOTPSeparator is a minus (input-otp.tsx lines 68 to 71): <see cref="FluentIcons.Subtract16Regular"/>,
    /// <see cref="FluentIcons.Subtract20Regular"/>, or <see cref="FluentIcons.Subtract24Regular"/> for the small, medium, and large
    /// sizes, in <see cref="FluentColors.ColorNeutralForeground3"/>, with <see cref="FluentSpacing.SpacingHorizontalXS"/> on each side.
    /// </summary>
    /// <param name="size">The size.</param>
    /// <returns>The separator.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of <see cref="InputSize"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element OtpSeparator(InputSize size = InputSize.Medium)
    {
        IconGlyph glyph = size switch
        {
            InputSize.Small => FluentIcons.Subtract16Regular,
            InputSize.Medium => FluentIcons.Subtract20Regular,
            InputSize.Large => FluentIcons.Subtract24Regular,
            _ => throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of InputSize."),
        };
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element icon = Primitive.Icon(glyph);
        Element separator = Elements.Row(icon).AlignItems(AlignItems.Center);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = separator.Margin(t.Spacing.SpacingHorizontalXS, 0, t.Spacing.SpacingHorizontalXS, 0).Foreground(t.Colors.ColorNeutralForeground3);
        });
        return separator;
    }
}
