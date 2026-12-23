using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent shortcut input (design §13.1, "ショートカットの入力", "ショートカットの入力の Fluent の値"). Fluent v9 has no such part: the
// box is its Input's, as the search field's, and the keys are the key boxes of Fluent.Keys.
public static partial class Fluent
{
    /// <summary>
    /// Makes a shortcut input (<see cref="Primitive.ShortcutInput(Signal{IReadOnlyList{Keystroke}}, ShortcutInputOptions?)"/>) in the box
    /// of <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>: the keys recorded and the modifiers
    /// held are the boxes of <see cref="Keys(Keystroke)"/>, and after them, in the placeholder's color, stands a hint while the field is
    /// empty and how to end it while it records. The button at the end is the search field's, with
    /// <see cref="FluentIcons.RecordStop20Regular"/> while the field records and <see cref="FluentIcons.Dismiss20Regular"/> while it holds
    /// keys (16 and 24 for the small and large sizes).
    /// </summary>
    /// <param name="value">The steps, written both ways, on each key.</param>
    /// <param name="options">The length and the looks; the defaults when <see langword="null"/>. A look or a button's content the app
    /// gives takes the place of the theme's, and the button's look the app gives takes the button the theme dressed.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ShortcutInput(
        Signal<IReadOnlyList<Keystroke>> value,
        ShortcutInputOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        InputSize at = InputSizeOf(appearance, size);
        ShortcutInputOptions given = options ?? new ShortcutInputOptions();
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        var dress = new InputDress(
            theme,
            appearance,
            InputDress.Shape.Line,
            at,
            leading: false,
            trailing: true,
            FieldContext.Current.Use(),
            invalid: null
        );
        Element words = default;
        return Primitive.ShortcutInput(
            value,
            given with
            {
                Look = given.Look ?? Look,
                StopContent = given.StopContent ?? (() => Primitive.Icon(StopGlyph(at))),
                ClearContent = given.ClearContent ?? (() => Primitive.Icon(DismissGlyph(at))),
                Button = button =>
                {
                    Element dressed = dress.IconButton(button);
                    return given.Button?.Invoke(dressed) ?? dressed;
                },
                Dress = (frame, field, _) => dress.Dress(frame, field, words),
            }
        );

        // The boxes, then the words, spacingHorizontalS after them.
        Element Look(ShortcutInputView view)
        {
            words = Elements.Text(() =>
                view.IsRecording.Get() ? strings.Get().ShortcutInputRecording
                : view.Keystrokes.Get().Count == 0 ? strings.Get().ShortcutInputHint
                : string.Empty
            );
            Element row = Elements.Row(KeyBoxes(_ => [.. view.Keystrokes.Get()], view.HeldModifiers), words).AlignItems(AlignItems.Center);
            _ = Effect.Create(() =>
            {
                bool keys = view.Keystrokes.Get().Count > 0 || view.HeldModifiers.Get() != KeyModifiers.None;
                _ = row.Gap(keys ? theme.Get().Spacing.SpacingHorizontalS : 0);
            });
            return row;
        }
    }

    private static IconGlyph StopGlyph(InputSize size) =>
        size switch
        {
            InputSize.Small => FluentIcons.RecordStop16Regular,
            InputSize.Large => FluentIcons.RecordStop24Regular,
            _ => FluentIcons.RecordStop20Regular,
        };
}
