using System.Globalization;
using System.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Writes the keys a menu or a tooltip shows in the names of the primitives' strings (design §7, "キーの表示"): the modifiers in
/// the order Ctrl, Alt, Win, Shift, each followed by <c>+</c>, then the key, as WinUI's
/// <c>KeyboardAccelerator::GetStringRepresentation</c> writes them, and the steps of keys pressed one after another with a space
/// between them.
/// </summary>
/// <remarks>
/// A key with a name (Enter, the arrows, Page Up, the number pad's digits and operators, …) takes it from the strings, so an
/// override of the strings (design §4.11, "差し替え") changes it too. Letters, the digits of the top row, and the function keys
/// are written as they are printed (<c>A</c>, <c>1</c>, <c>F5</c>), and a step written as a character (<c>ctrl-?</c>) as that
/// character. Any other key is written as the character it types in the keyboard layout now, which the host reads from the OS
/// when the text is composed; a key that types none keeps its English name (<see cref="Key"/>'s name), as Flutter falls back to
/// a key's English label (design §7, "名前の無いキー").
/// </remarks>
public static class KeyDisplayExtensions
{
    /// <summary>
    /// Returns the text a menu or a tooltip shows for the keys of a row: each step as
    /// <see cref="ToDisplayString(Keystroke, PrimitiveStrings)"/> writes it, with a space between the steps.
    /// </summary>
    /// <param name="binding">The row.</param>
    /// <param name="strings">The strings whose names the keys take: those of the window's locale, from
    /// <see cref="PrimitiveStrings.Use"/>.</param>
    /// <returns>The text, as <c>Ctrl+K Ctrl+S</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="binding"/> or <paramref name="strings"/> is
    /// <see langword="null"/>.</exception>
    public static string ToDisplayString(this KeyBinding binding, PrimitiveStrings strings)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(strings);
        var text = new StringBuilder();
        IReadOnlyList<Keystroke> steps = binding.Keystrokes;
        for (int i = 0; i < steps.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append(' ');
            }

            Append(text, steps[i], strings);
        }

        return text.ToString();
    }

    /// <summary>
    /// Returns the text a menu or a tooltip shows for one step: the modifiers in the order Ctrl, Alt, Win, Shift, each followed by
    /// <c>+</c>, then the key.
    /// </summary>
    /// <param name="keystroke">The step.</param>
    /// <param name="strings">The strings whose names the keys take: those of the window's locale, from
    /// <see cref="PrimitiveStrings.Use"/>.</param>
    /// <returns>The text, as <c>Ctrl+Shift+P</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="strings"/> is <see langword="null"/>.</exception>
    public static string ToDisplayString(this Keystroke keystroke, PrimitiveStrings strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var text = new StringBuilder();
        Append(text, keystroke, strings);
        return text.ToString();
    }

    /// <summary>
    /// Adds the names of a step's keys in the order <see cref="ToDisplayString(Keystroke, PrimitiveStrings)"/> writes them: each
    /// modifier in the order Ctrl, Alt, Win, Shift, then the key. A theme that shows each key on its own (design §13.1, "キーの表記")
    /// takes them from here, so that its keys and the text never differ.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="strings">The strings whose names the keys take.</param>
    /// <param name="names">The list the names are added to.</param>
    internal static void AddKeyNames(Keystroke step, PrimitiveStrings strings, List<string> names)
    {
        AddModifierNames(step.Modifiers, strings, names);
        names.Add(KeyName(step, strings));
    }

    /// <summary>
    /// Adds the names of modifier keys, in the order <see cref="AddKeyNames"/> adds those of a step.
    /// </summary>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="strings">The strings whose names the keys take.</param>
    /// <param name="names">The list the names are added to.</param>
    internal static void AddModifierNames(KeyModifiers modifiers, PrimitiveStrings strings, List<string> names)
    {
        foreach (KeyModifiers modifier in ModifierOrder)
        {
            if ((modifiers & modifier) != 0)
            {
                names.Add(ModifierName(modifier, strings));
            }
        }
    }

    private static void Append(StringBuilder text, Keystroke step, PrimitiveStrings strings)
    {
        foreach (KeyModifiers modifier in ModifierOrder)
        {
            if ((step.Modifiers & modifier) != 0)
            {
                _ = text.Append(ModifierName(modifier, strings)).Append('+');
            }
        }

        _ = text.Append(KeyName(step, strings));
    }

    // The modifiers in the order they are written.
    private static ReadOnlySpan<KeyModifiers> ModifierOrder => [KeyModifiers.Control, KeyModifiers.Alt, KeyModifiers.Meta, KeyModifiers.Shift];

    private static string ModifierName(KeyModifiers modifier, PrimitiveStrings strings) =>
        modifier switch
        {
            KeyModifiers.Control => strings.KeyboardKeyControl,
            KeyModifiers.Alt => strings.KeyboardKeyAlt,
            KeyModifiers.Meta => strings.KeyboardKeyMetaWindows,
            _ => strings.KeyboardKeyShift,
        };

    // The name of a step's key, without its modifiers.
    private static string KeyName(Keystroke step, PrimitiveStrings strings)
    {
        // The default step is a character step with no character; it is written as Key.None's name below, not as U+0000.
        if (step.IsCharacter && step.Character.Value != 0)
        {
            return step.Character.ToString();
        }

        Key key = step.Key;
        if (Name(key, strings) is { } name)
        {
            return name;
        }

        if (key is >= Key.A and <= Key.Z)
        {
            return ((char)('A' + (key - Key.A))).ToString();
        }

        if (key is >= Key.D0 and <= Key.D9)
        {
            return ((char)('0' + (key - Key.D0))).ToString();
        }

        if (key is >= Key.F1 and <= Key.F24)
        {
            return "F" + (key - Key.F1 + 1).ToString(CultureInfo.InvariantCulture);
        }

        return KeyCharacters.Of(key) is { Value: not 0 } character ? character.ToString() : key.ToString();
    }

    // The keys whose names are messages (design §7, "名前"): those Flutter's material strings name, the number pad's digits and
    // operators among them, and Enter, Tab, the arrows, and the Application key with WinUI's English.
    private static string? Name(Key key, PrimitiveStrings strings) =>
        key switch
        {
            Key.Escape => strings.KeyboardKeyEscape,
            Key.Space => strings.KeyboardKeySpace,
            Key.Back => strings.KeyboardKeyBackspace,
            Key.Delete => strings.KeyboardKeyDelete,
            Key.Insert => strings.KeyboardKeyInsert,
            Key.Home => strings.KeyboardKeyHome,
            Key.End => strings.KeyboardKeyEnd,
            Key.PageUp => strings.KeyboardKeyPageUp,
            Key.PageDown => strings.KeyboardKeyPageDown,
            Key.Enter => strings.KeyboardKeyEnter,
            Key.Tab => strings.KeyboardKeyTab,
            Key.Left => strings.KeyboardKeyArrowLeft,
            Key.Right => strings.KeyboardKeyArrowRight,
            Key.Up => strings.KeyboardKeyArrowUp,
            Key.Down => strings.KeyboardKeyArrowDown,
            Key.Apps => strings.KeyboardKeyContextMenu,
            Key.NumPad0 => strings.KeyboardKeyNumpad0,
            Key.NumPad1 => strings.KeyboardKeyNumpad1,
            Key.NumPad2 => strings.KeyboardKeyNumpad2,
            Key.NumPad3 => strings.KeyboardKeyNumpad3,
            Key.NumPad4 => strings.KeyboardKeyNumpad4,
            Key.NumPad5 => strings.KeyboardKeyNumpad5,
            Key.NumPad6 => strings.KeyboardKeyNumpad6,
            Key.NumPad7 => strings.KeyboardKeyNumpad7,
            Key.NumPad8 => strings.KeyboardKeyNumpad8,
            Key.NumPad9 => strings.KeyboardKeyNumpad9,
            Key.Add => strings.KeyboardKeyNumpadAdd,
            Key.Subtract => strings.KeyboardKeyNumpadSubtract,
            Key.Multiply => strings.KeyboardKeyNumpadMultiply,
            Key.Divide => strings.KeyboardKeyNumpadDivide,
            Key.Decimal => strings.KeyboardKeyNumpadDecimal,
            _ => null,
        };
}
