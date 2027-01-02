using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent text field, password field, and number box (design §13.1, "文字の入力の組", "テーマ"). The values are Fluent v9's at
// microsoft/fluentui 1f59fc2: I is react-input's Input/useInputStyles.styles.ts, T is react-textarea's
// Textarea/useTextareaStyles.styles.ts, S is react-spinbutton's SpinButton/useSpinButtonStyles.styles.ts, and B is react-search's
// SearchBox/useSearchBoxStyles.styles.ts.
public static partial class Fluent
{
    // The size a Fluent field gives the text fields and password fields made in its control that name none (Fluent v9's Input reads
    // the field's size, react-input's Input/useInput.ts line 23).
    private static readonly Context<InputSize?> FieldInputSize = new(null);

    /// <summary>
    /// Makes a text field (<see cref="Primitive.TextField(Signal{string}, TextFieldOptions?)"/>) drawn as Fluent v9's Input, or as its
    /// Textarea with <see cref="TextFieldOptions.Multiline"/>: a box of the appearance's background and border with corners of
    /// <see cref="FluentRadii.BorderRadiusMedium"/>, a line of the brand's stroke along its bottom edge that grows from the middle
    /// while the field holds the focus, and a border of <see cref="FluentColors.ColorPaletteRedBorder2"/> while the field shows an
    /// error and does not hold the focus. The frames before and after the text take <see cref="FluentColors.ColorNeutralForeground3"/>.
    /// </summary>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="options">What the field does beyond holding text; <see langword="null"/> for a field of one line with none. A
    /// field of many lines with no <see cref="TextFieldOptions.ScrollBars"/> takes <see cref="ScrollBarOptions"/>.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TextField(
        Signal<string> text,
        TextFieldOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        InputSize at = InputSizeOf(appearance, size);
        options ??= new TextFieldOptions();
        var dress = new InputDress(
            FluentTheme.UseForControl(),
            appearance,
            options.Multiline ? InputDress.Shape.Area : InputDress.Shape.Line,
            at,
            options.Leading is not null,
            options.Trailing is not null,
            FieldContext.Current.Use(),
            invalid: null
        );
        return SettingsField.Mark(
            Primitive.TextField(
                text,
                options with
                {
                    Dress = dress.Dress,
                    ScrollBars = options.ScrollBars ?? (options.Multiline ? ScrollBarOptions() : null),
                }
            )
        );
    }

    /// <summary>
    /// Makes a password field (<see cref="Primitive.PasswordField(Signal{string}, PasswordFieldOptions?)"/>) drawn as
    /// <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>: its button that shows the text is
    /// Fluent v9's SearchBox's dismiss, an icon with no background in <see cref="FluentColors.ColorNeutralForeground3"/>, of 16, 20,
    /// or 24 for the small, medium, and large sizes, that shows <see cref="FluentIcons.Eye20Regular"/> while the text is hidden and
    /// <see cref="FluentIcons.EyeOff20Regular"/> while it shows.
    /// </summary>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="options">The placeholder, the submit, and the button's look; the defaults when <see langword="null"/>. The
    /// button's look the app gives takes the button the theme dressed.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element PasswordField(
        Signal<string> text,
        PasswordFieldOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        InputSize at = InputSizeOf(appearance, size);
        options ??= new PasswordFieldOptions();
        var dress = new InputDress(
            FluentTheme.UseForControl(),
            appearance,
            InputDress.Shape.Line,
            at,
            leading: false,
            trailing: true,
            FieldContext.Current.Use(),
            invalid: null
        );
        Func<Element, Element>? app = options.RevealButton;
        return SettingsField.Mark(
            Primitive.PasswordField(
                text,
                options with
                {
                    Dress = dress.Dress,
                    RevealContent = revealed => RevealIcons(revealed, at),
                    RevealButton = button =>
                    {
                        Element dressed = dress.IconButton(button);
                        return app?.Invoke(dressed) ?? dressed;
                    },
                }
            )
        );
    }

    /// <summary>
    /// Makes a number box (<see cref="Primitive.NumberBox(Signal{double?}, NumberBoxOptions?)"/>) drawn as Fluent v9's SpinButton: the
    /// box of <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>, with the buttons stacked at its
    /// end in a column of 24, 4 after the text, each 16 high (12 when small or in <see cref="Density.Compact"/>) with
    /// <see cref="FluentIcons.ChevronUp16Regular"/> and <see cref="FluentIcons.ChevronDown16Regular"/> in
    /// <see cref="FluentColors.ColorNeutralForeground3"/>, and the background of the appearance's subtle state under the pointer. The
    /// box shows the error's border while it reads text that is no number in its range, also outside a field.
    /// </summary>
    /// <param name="value">The value, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The range, the steps, the format, and the looks; the defaults when <see langword="null"/>. The look of
    /// a button the app gives takes the button the theme dressed.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum; or the options'
    /// <see cref="NumberBoxOptions.Min"/> is above their <see cref="NumberBoxOptions.Max"/>.</exception>
    /// <exception cref="ArgumentException">The options give <see cref="NumberBoxOptions.Range"/> with
    /// <see cref="NumberBoxOptions.Min"/> or <see cref="NumberBoxOptions.Max"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element NumberBox(
        Signal<double?> value,
        NumberBoxOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        NumberBoxSize size = NumberBoxSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return SettingsField.Mark(Primitive.NumberBox(value, DressNumberBox(options, appearance, size)));
    }

    /// <summary>
    /// Makes a number box of a <see cref="decimal"/> value (<see cref="Primitive.NumberBox(Signal{decimal?}, NumberBoxOptions?)"/>)
    /// drawn as Fluent v9's SpinButton, as
    /// <see cref="NumberBox(Signal{double?}, NumberBoxOptions?, InputAppearance, NumberBoxSize)"/> draws one of a double.
    /// </summary>
    /// <param name="value">The value, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The range, the steps, the format, and the looks; the defaults when <see langword="null"/>. The look of
    /// a button the app gives takes the button the theme dressed.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum; or the options'
    /// <see cref="NumberBoxOptions.Min"/> is above their <see cref="NumberBoxOptions.Max"/>.</exception>
    /// <exception cref="ArgumentException">The options give <see cref="NumberBoxOptions.Range"/> with
    /// <see cref="NumberBoxOptions.Min"/> or <see cref="NumberBoxOptions.Max"/>, or give <see cref="NumberBoxOptions.Parse"/> or
    /// <see cref="NumberBoxOptions.Format"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element NumberBox(
        Signal<decimal?> value,
        NumberBoxOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        NumberBoxSize size = NumberBoxSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return SettingsField.Mark(Primitive.NumberBox(value, DressNumberBox(options, appearance, size)));
    }

    // The options of a number box with the theme's look of its field and its buttons.
    private static NumberBoxOptions DressNumberBox(NumberBoxOptions? options, InputAppearance appearance, NumberBoxSize size)
    {
        CheckAppearance(appearance);
        if (size > NumberBoxSize.Medium)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of NumberBoxSize.");
        }

        options ??= new NumberBoxOptions();
        Signal<bool> invalid = Signal.Create(false);
        var dress = new InputDress(
            FluentTheme.UseForControl(),
            appearance,
            InputDress.Shape.Spin,
            size == NumberBoxSize.Small ? InputSize.Small : InputSize.Medium,
            leading: false,
            trailing: options.SpinButtons,
            FieldContext.Current.Use(),
            invalid
        );
        Func<NumberBoxButton, Element, Element>? app = options.SpinButton;
        return options with
        {
            Dress = dress.Dress,
            Invalid = invalid,
            ButtonContent = static _ => Elements.Box(),
            SpinButton = (which, button) =>
            {
                Element dressed = dress.SpinButton(which, button);
                return app?.Invoke(which, dressed) ?? dressed;
            },
        };
    }

    private static InputSize InputSizeOf(InputAppearance appearance, InputSize? size)
    {
        CheckAppearance(appearance);
        if (size > InputSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of InputSize.");
        }

        return size ?? FieldInputSize.Use() ?? InputSize.Medium;
    }

    private static void CheckAppearance(InputAppearance appearance)
    {
        if (appearance > InputAppearance.FilledLighter)
        {
            throw new ArgumentOutOfRangeException(nameof(appearance), appearance, "The appearance is not a value of InputAppearance.");
        }
    }

    // The two icons of a password field's button, one shown at a time: the eye while the text is hidden, the struck eye while it
    // shows (design §13.1, question 65), of B's dismiss's sizes (B lines 96 to 110).
    private static Element RevealIcons(IReadOnlySignal<bool> revealed, InputSize size)
    {
        (IconGlyph eye, IconGlyph off) = size switch
        {
            InputSize.Small => (FluentIcons.Eye16Regular, FluentIcons.EyeOff16Regular),
            InputSize.Large => (FluentIcons.Eye24Regular, FluentIcons.EyeOff24Regular),
            _ => (FluentIcons.Eye20Regular, FluentIcons.EyeOff20Regular),
        };
        Element hidden = Primitive.Icon(eye);
        Element shown = Primitive.Icon(off);
        _ = Effect.Create(() =>
        {
            bool now = revealed.Get();
            _ = ThemeLayout.Show(hidden, !now);
            _ = ThemeLayout.Show(shown, now);
        });
        return Elements.Box(Elements.Row(hidden, shown));
    }
}
