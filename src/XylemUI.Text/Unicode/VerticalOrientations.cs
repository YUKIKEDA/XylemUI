using System.Runtime.CompilerServices;

namespace XylemUI.Text.Unicode;

/// <summary>
/// The vertical orientation of the Unicode Character Database (UAX #50, design §4.16, "字の向き"), from the table
/// tools/UnicodeTableGen generates: whether a character stands upright in vertical text or lies on its side.
/// </summary>
internal static partial class VerticalOrientations
{
    /// <summary>
    /// Returns the vertical orientation of a code point.
    /// </summary>
    /// <param name="codePoint">The code point, from 0 to 0x10FFFF; a lone surrogate is read as its own code point.</param>
    /// <returns>The orientation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static VerticalOrientation Of(int codePoint) =>
        (VerticalOrientation)Stage2[(Stage1[codePoint >> Shift] << Shift) | (codePoint & ((1 << Shift) - 1))];
}
