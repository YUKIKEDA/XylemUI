namespace XylemUI.Primitives;

/// <summary>
/// The ASCII letters that Latin letters with marks are read as in a search (design §13.1, "The fuzzy search", "The marks"). The tables
/// are generated: <see cref="string.Normalize()"/> does not decompose under <c>InvariantGlobalization</c>.
/// </summary>
internal static partial class LatinLetters
{
    /// <summary>
    /// Gets the lower-case ASCII letter a character is read as: <c>e</c> for é, <c>o</c> for ø, <c>s</c> for ß.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns>The letter, or the character itself when it is not a Latin letter the tables read as an ASCII one.</returns>
    internal static char Plain(char c)
    {
        if (c < BasicFirst)
        {
            return c;
        }

        byte letter = 0;
        if (c - BasicFirst < Basic.Length)
        {
            letter = Basic[c - BasicFirst];
        }
        else if ((uint)(c - AdditionalFirst) < (uint)Additional.Length)
        {
            letter = Additional[c - AdditionalFirst];
        }

        return letter == 0 ? c : (char)letter;
    }
}
