using System.Buffers.Binary;

namespace XylemUI.Text.Unicode;

/// <summary>
/// The paired brackets of the Unicode Character Database (UAX #9's BidiBrackets.txt), from the table tools/UnicodeTableGen generates.
/// </summary>
internal static partial class Brackets
{
    /// <summary>
    /// Returns the bracket that closes an opening one.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns>The closing bracket; U+0000 when the character is not an opening one.</returns>
    public static char CloserOf(char c)
    {
        if (c < 0x80)
        {
            return c switch
            {
                '(' => ')',
                '[' => ']',
                '{' => '}',
                _ => '\0',
            };
        }

        // Pairs of an opening and its closing bracket, two bytes each, in the order of the opening ones.
        ReadOnlySpan<byte> pairs = Pairs;
        int low = 0;
        int high = pairs.Length / 4;
        while (low < high)
        {
            int middle = (low + high) >> 1;
            ushort opener = BinaryPrimitives.ReadUInt16LittleEndian(pairs[(middle * 4)..]);
            if (opener == c)
            {
                return (char)BinaryPrimitives.ReadUInt16LittleEndian(pairs[((middle * 4) + 2)..]);
            }

            if (opener < c)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return '\0';
    }
}
