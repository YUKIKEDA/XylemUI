using System.Text;

namespace XylemUI.Testing;

/// <summary>
/// The characters a headless app gives for the keys (design §7, "名前の無いキー"; §12): those of the US keyboard layout, without
/// Shift, as Windows' <c>MapVirtualKeyW(MAPVK_VK_TO_CHAR)</c> gives them for the layout <c>00000409</c>. Keys that type no character
/// there give the default rune.
/// </summary>
internal static class HeadlessKeyCharacters
{
    /// <summary>
    /// Returns the character <paramref name="key"/> types in the US layout, without Shift.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The character; the default rune when the key types none.</returns>
    public static Rune Of(Key key) =>
        key switch
        {
            >= Key.A and <= Key.Z => new Rune('A' + (key - Key.A)),
            >= Key.D0 and <= Key.D9 => new Rune('0' + (key - Key.D0)),
            >= Key.NumPad0 and <= Key.NumPad9 => new Rune('0' + (key - Key.NumPad0)),
            Key.Space => new Rune(' '),
            Key.Multiply => new Rune('*'),
            Key.Add => new Rune('+'),
            Key.Subtract => new Rune('-'),
            Key.Decimal => new Rune('.'),
            Key.Divide => new Rune('/'),
            Key.OemSemicolon => new Rune(';'),
            Key.OemPlus => new Rune('='),
            Key.OemComma => new Rune(','),
            Key.OemMinus => new Rune('-'),
            Key.OemPeriod => new Rune('.'),
            Key.OemQuestion => new Rune('/'),
            Key.OemTilde => new Rune('`'),
            Key.OemOpenBrackets => new Rune('['),
            Key.OemPipe => new Rune('\\'),
            Key.OemCloseBrackets => new Rune(']'),
            Key.OemQuotes => new Rune('\''),
            Key.OemBackslash => new Rune('\\'),
            _ => default,
        };
}
