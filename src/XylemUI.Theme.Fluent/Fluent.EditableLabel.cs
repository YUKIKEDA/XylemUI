using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent editable label (row B9, design §13.1, "文字の入力の組", "その場で編集できるラベル"). Fluent v9 and WinUI have no such part:
// the owner chose a subtle button's look while it shows the text and the outline text field while it is edited, the text at the same
// place in both (https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7909185994).
public static partial class Fluent
{
    /// <summary>
    /// Makes an editable label (<see cref="Primitive.EditableLabel"/>) drawn as a Fluent subtle button while it shows the text and
    /// as an outline <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/> while it is edited: the
    /// button is as high as the field, with a border of 1 in the subtle button's border color, corners of
    /// <see cref="FluentRadii.BorderRadiusMedium"/>, the subtle button's colors at rest, under the pointer, and pressed, and its text
    /// as far from its start as the field's, in the field's text, so that the text does not move when the editing starts.
    /// </summary>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="options">The button's look, the field's settings, and whether the label is being edited; the app's button look
    /// takes the button the theme dressed.</param>
    /// <param name="size">The size of the field and the button.</param>
    /// <returns>The column that holds the button and the field, one of them shown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of <see cref="InputSize"/>.</exception>
    /// <exception cref="ArgumentException">The options' field is a field of many lines.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element EditableLabel(Signal<string> text, EditableLabelOptions? options = null, InputSize size = InputSize.Medium)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (size > InputSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of InputSize.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        options ??= new EditableLabelOptions();
        TextFieldOptions field = options.Field ?? new TextFieldOptions();
        var dress = new InputDress(
            theme,
            InputAppearance.Outline,
            InputDress.Shape.Line,
            size,
            field.Leading is not null,
            field.Trailing is not null,
            FieldContext.Current.Use(),
            invalid: null
        );
        Func<Element, Element>? app = options.Button;
        return Primitive.EditableLabel(
            text,
            options with
            {
                Field = field with { Dress = dress.Dress },
                Button = button =>
                {
                    Element dressed = LabelButton(theme, button, size);
                    return app?.Invoke(dressed) ?? dressed;
                },
            }
        );
    }

    // The button that shows the text: the subtle button's colors (react-button's Button/useButtonStyles.styles.ts lines 190 to 240,
    // through ButtonLooks), the field's height, border, corners, text, and room before the text (InputDress).
    private static Element LabelButton(IReadOnlySignal<FluentTheme> theme, Element button, InputSize size)
    {
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            ButtonLooks looks = ButtonLooks.Of(t, ButtonAppearance.Subtle);
            FluentTextStyle type = InputDress.TextOf(t.Typography, size);
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;

            // The field's line of text sits in the middle of its height inside the border.
            float above = (InputDress.LineHeight(t, size) - (2 * stroke) - type.LineHeight) / 2;
            _ = button
                .Padding(InputDress.LineTextInset(t, size), above)
                .Border(stroke, looks.Border)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .Background(looks.Background)
                .Foreground(looks.Foreground)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .FocusVisible(looks.FocusVisible)
                .FontWeight(type.Weight)
                .FontSize(type.FontSize)
                .LineHeight(type.LineHeight);
        });
        return button;
    }
}
