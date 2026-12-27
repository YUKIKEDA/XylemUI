namespace XylemUI.Text.Bidi;

/// <summary>
/// The characters that can put a part of a text on a level written right to left (UAX #9). The generator of the message dictionaries
/// compiles this file too, so it uses netstandard2.0 alone.
/// </summary>
internal static class BidiTurns
{
    /// <summary>
    /// Returns whether a code unit is, or is the first half of, a character written right to left or a mark that turns the text: all of
    /// those, and a few characters near them.
    /// </summary>
    /// <remarks>
    /// U+D802, U+D803, U+D83A, and U+D83B are the first halves of U+10800 to U+10FFF and of U+1E800 to U+1EFFF.
    /// </remarks>
    /// <param name="unit">The code unit.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool CanTurn(char unit) =>
        unit
            is (>= '\u0590' and <= '\u08FF')
                or '\u200F'
                or '\u202B'
                or '\u202E'
                or '\u2067'
                or (>= '\uFB1D' and <= '\uFDFF')
                or (>= '\uFE70' and <= '\uFEFE')
                or '\uD802'
                or '\uD803'
                or '\uD83A'
                or '\uD83B';
}
