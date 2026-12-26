using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace XylemUI.Text.Bidi;

/// <summary>
/// The bidirectional classes and paired brackets of the Unicode Character Database, from the tables tools/UnicodeTableGen
/// generates (UAX #9). A code point's value is its class in the low five bits and whether it is a paired bracket in the next two.
/// </summary>
internal static partial class BidiData
{
    /// <summary>
    /// The bits of a value that hold its <see cref="BidiClass"/>.
    /// </summary>
    public const int ClassMask = 0x1F;

    /// <summary>
    /// The bits of a value that say whether it is a paired bracket.
    /// </summary>
    public const int BracketMask = 0x60;

    /// <summary>
    /// The value of <see cref="BracketMask"/>'s bits for an opening bracket.
    /// </summary>
    public const int Opener = 0x20;

    /// <summary>
    /// The value of <see cref="BracketMask"/>'s bits for a closing bracket.
    /// </summary>
    public const int Closer = 0x40;

    /// <summary>
    /// Returns the packed value of a code point.
    /// </summary>
    /// <param name="codePoint">The code point, from 0 to 0x10FFFF; a lone surrogate is read as its own code point.</param>
    /// <returns>The value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte Of(int codePoint) => Stage2[(Stage1[codePoint >> Shift] << Shift) | (codePoint & ((1 << Shift) - 1))];

    /// <summary>
    /// Returns the closing bracket that pairs with an opening one, as <see cref="Canonical"/> gives it.
    /// </summary>
    /// <param name="opener">The opening bracket.</param>
    /// <returns>The closing bracket.</returns>
    public static char CloserOf(char opener)
    {
        // Pairs of an opening and a closing bracket, two bytes each, in the order of the opening ones.
        ReadOnlySpan<byte> pairs = Brackets;
        int low = 0;
        int high = (pairs.Length / 4) - 1;
        while (low < high)
        {
            int middle = (low + high) >> 1;
            if (BinaryPrimitives.ReadUInt16LittleEndian(pairs[(middle * 4)..]) < opener)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return Canonical((char)BinaryPrimitives.ReadUInt16LittleEndian(pairs[((low * 4) + 2)..]));
    }

    /// <summary>
    /// Returns a closing bracket, U+232A as U+3009: they are canonically equivalent, and no other bracket has an equivalent (BD16).
    /// </summary>
    /// <param name="closer">The closing bracket.</param>
    /// <returns>The bracket to compare.</returns>
    public static char Canonical(char closer) => closer == '\u232A' ? '\u3009' : closer;
}
