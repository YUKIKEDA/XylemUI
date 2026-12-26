using System.Text;

namespace XylemUI;

/// <summary>
/// The keys of the US keyboard layout, as Windows gives them for the layout <c>00000409</c>: what the test harness and the developer
/// tools (design §12) type with, whatever the layout of the machine is.
/// </summary>
internal static class UsKeyboard
{
    private static readonly Key[] UnnamedKeys =
    [
        Key.OemSemicolon,
        Key.OemPlus,
        Key.OemComma,
        Key.OemMinus,
        Key.OemPeriod,
        Key.OemQuestion,
        Key.OemTilde,
        Key.OemOpenBrackets,
        Key.OemPipe,
        Key.OemCloseBrackets,
        Key.OemQuotes,
        Key.OemBackslash,
    ];

    /// <summary>
    /// Returns the character a key without a name types (design §7, "名前の無いキー"): the keys that are neither letters, digits of the
    /// top row, nor function keys, which the menus write without reading the layout. Every other key gives the default rune.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="shift">Whether Shift is held.</param>
    /// <returns>The character; the default rune for another key.</returns>
    public static Rune UnnamedCharOf(Key key, bool shift = false) =>
        key switch
        {
            Key.OemSemicolon => new Rune(shift ? ':' : ';'),
            Key.OemPlus => new Rune(shift ? '+' : '='),
            Key.OemComma => new Rune(shift ? '<' : ','),
            Key.OemMinus => new Rune(shift ? '_' : '-'),
            Key.OemPeriod => new Rune(shift ? '>' : '.'),
            Key.OemQuestion => new Rune(shift ? '?' : '/'),
            Key.OemTilde => new Rune(shift ? '~' : '`'),
            Key.OemOpenBrackets => new Rune(shift ? '{' : '['),
            Key.OemPipe => new Rune(shift ? '|' : '\\'),
            Key.OemCloseBrackets => new Rune(shift ? '}' : ']'),
            Key.OemQuotes => new Rune(shift ? '"' : '\''),
            Key.OemBackslash => new Rune(shift ? '|' : '\\'),
            _ => default,
        };

    /// <summary>
    /// Returns the character a key press carries: that of a letter, a digit of the top row, the space bar, a key without a name, or
    /// the keypad's add and subtract; none for the other keys. Shift and a digit of the top row gives none too.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="shift">Whether Shift is held.</param>
    /// <returns>The character; the default rune for none.</returns>
    public static Rune CharOf(Key key, bool shift)
    {
        if (key is >= Key.A and <= Key.Z)
        {
            char letter = (char)('a' + (key - Key.A));
            return new Rune(shift ? char.ToUpperInvariant(letter) : letter);
        }

        // The space bar types a space with or without Shift, as ToUnicodeEx says for it (row KM1b: the keymap reads the character).
        if (key == Key.Space)
        {
            return new Rune(' ');
        }

        if (key is >= Key.D0 and <= Key.D9)
        {
            return shift ? default : new Rune((char)('0' + (key - Key.D0)));
        }

        return key switch
        {
            Key.Add => new Rune('+'),
            Key.Subtract => new Rune('-'),
            _ => UnnamedCharOf(key, shift),
        };
    }

    /// <summary>
    /// Returns the key without a name that types a character: the inverse of <see cref="UnnamedCharOf"/>, for the first key that types
    /// it.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="shift">Whether the key types it with Shift.</param>
    /// <returns>The key; <see cref="Key.None"/> when no such key types it.</returns>
    public static Key KeyOf(Rune character, out bool shift)
    {
        shift = false;
        if (character == default)
        {
            return Key.None;
        }

        foreach (Key key in UnnamedKeys)
        {
            if (UnnamedCharOf(key) == character)
            {
                return key;
            }

            if (UnnamedCharOf(key, shift: true) == character)
            {
                shift = true;
                return key;
            }
        }

        return Key.None;
    }

    /// <summary>
    /// Makes the input of a key pressed or released, as Windows' key messages give it: with Control no key types a character, as
    /// ToUnicodeEx says, and the keymap still reads the symbol (<see cref="KeyInput.CharWithoutModifiers"/>).
    /// </summary>
    /// <param name="kind">Whether the key goes down or up.</param>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <param name="isRepeat">Whether the press repeats a key that is held.</param>
    /// <param name="time">The time of the input, on the window's clock.</param>
    /// <returns>The input.</returns>
    public static KeyInput MakeKey(KeyEventKind kind, Key key, KeyModifiers modifiers, bool isRepeat, TimeSpan time)
    {
        Rune typed = CharOf(key, (modifiers & KeyModifiers.Shift) != 0);
        bool control = (modifiers & KeyModifiers.Control) != 0;
        return new KeyInput(
            kind,
            key,
            PhysicalKey.None,
            control ? default : typed,
            modifiers,
            isRepeat,
            time,
            CharWithoutModifiers: control ? typed : default
        );
    }

    /// <summary>
    /// Returns whether a code point of a text to type is sent: control characters are not text (design §4.9, "Text input on Windows").
    /// </summary>
    /// <param name="rune">The code point.</param>
    /// <returns><see langword="false"/> for a control character.</returns>
    public static bool IsTyped(Rune rune) => rune.Value is not (< 0x20 or 0x7F);
}
