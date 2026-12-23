using System.Text;

namespace XylemUI.Testing;

/// <summary>
/// The characters a headless app gives for the keys (design §7, "名前の無いキー"; §12): those of the US keyboard layout, as
/// Windows gives them for the layout <c>00000409</c>: without Shift for the menus, and with it for a key press. Only the keys a menu reads
/// a character for are listed: the keys without a name that are neither letters, digits of the top row, nor function keys, which
/// the menus write without reading the layout. Every other key gives the default rune.
/// </summary>
internal static class HeadlessKeyCharacters
{
    /// <summary>
    /// Returns the character <paramref name="key"/> types in the US layout.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="shift">Whether Shift is held.</param>
    /// <returns>The character; the default rune when the key types none.</returns>
    public static Rune Of(Key key, bool shift = false) =>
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
}
