using System.Runtime.CompilerServices;

namespace XylemUI.Text;

/// <summary>
/// Compares glyph keys for the <see cref="GlyphAtlas"/>'s cache: the font by reference, as a font is one object for each face it
/// opened, and the other fields by value, in one pass with no call through <see cref="EqualityComparer{T}.Default"/> for each field.
/// </summary>
internal sealed class GlyphKeyComparer : IEqualityComparer<GlyphKey>
{
    /// <summary>Gets the one comparer.</summary>
    public static GlyphKeyComparer Instance { get; } = new();

    /// <inheritdoc/>
    public bool Equals(GlyphKey x, GlyphKey y) => Same(in x, in y);

    /// <summary>Returns whether two keys are the same glyph, as <see cref="Equals(GlyphKey, GlyphKey)"/> does, without copying them.</summary>
    /// <param name="x">The one key.</param>
    /// <param name="y">The other key.</param>
    /// <returns>Whether they are the same.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Same(in GlyphKey x, in GlyphKey y) =>
        ReferenceEquals(x.Font, y.Font)
        && x.GlyphId == y.GlyphId
        && x.PixelSize.Equals(y.PixelSize)
        && x.SubpixelX == y.SubpixelX
        && x.Coverage == y.Coverage
        && x.TextColor == y.TextColor
        && x.Aliased == y.Aliased;

    /// <inheritdoc/>
    public int GetHashCode(GlyphKey obj) => Hash(in obj);

    /// <summary>Returns the hash of a key, as <see cref="GetHashCode(GlyphKey)"/> does.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The hash.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Hash(in GlyphKey key)
    {
        // The glyph and the subpixel step vary most from one key to the next; the font, the size, and the rest mostly stay.
        uint hash = (uint)RuntimeHelpers.GetHashCode(key.Font);
        hash = (hash * 0x9E3779B1u) ^ key.GlyphId;
        hash = (hash * 0x9E3779B1u) ^ (uint)BitConverter.SingleToInt32Bits(key.PixelSize);
        hash = (hash * 0x9E3779B1u) ^ (uint)key.SubpixelX ^ ((uint)key.Coverage << 3) ^ (key.Aliased ? 1u << 5 : 0u);
        hash = (hash * 0x9E3779B1u) ^ key.TextColor;
        return (int)(hash ^ (hash >> 15));
    }
}
