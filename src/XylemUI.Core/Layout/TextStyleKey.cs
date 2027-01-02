using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// What a text leaf's shaping and layout read of its style (design §3.2, "Text leaves", row T15): the fields of a
/// <see cref="TextStyle"/> but its color and its shadows. Equal keys mean equal layouts, so a change of these alone keeps a leaf's
/// caches; the leaf keeps them apart (<see cref="TextLeaf.Color"/>, <see cref="TextLeaf.Shadows"/>).
/// </summary>
/// <param name="Font">The font asked for (design §4.5).</param>
/// <param name="Size">The size in logical pixels per em; finite and greater than 0.</param>
/// <param name="Language">The language, which picks the glyphs of a Han character and the fallback fonts.</param>
/// <param name="LineHeight">
/// The line height as a multiple of <paramref name="Size"/>; <see cref="float.NaN"/> for the fonts' own. Finite and greater than 0
/// when given.
/// </param>
internal readonly record struct TextStyleKey(FontRequest Font, float Size, TextLanguage Language, float LineHeight)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextStyleKey";
        }

        var text = RecordText.Begin("TextStyleKey");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns the key of a style.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <returns>Its font, size, language, and line height.</returns>
    public static TextStyleKey Of(in TextStyle style) => new(style.Font, style.Size, style.Language, style.LineHeight);

    /// <summary>
    /// Returns whether two keys are the same, field by field as <see cref="Compare"/> reads them (design §3.2, row T15): a
    /// <see cref="float.NaN"/> size or line height is the same as another <see cref="float.NaN"/>.
    /// </summary>
    /// <param name="a">The one key.</param>
    /// <param name="b">The other key.</param>
    /// <returns><see langword="true"/> when every field is the same.</returns>
    public static bool Same(in TextStyleKey a, in TextStyleKey b) =>
        a.Font == b.Font && a.Size.Equals(b.Size) && a.Language == b.Language && a.LineHeight.Equals(b.LineHeight);

    /// <summary>
    /// Returns what writing a style over a key, a color, and shadows changes, in one comparison (design §3.2, row T15).
    /// </summary>
    /// <param name="key">The key there.</param>
    /// <param name="color">The color there; <see langword="null"/> for the color the ancestors resolve.</param>
    /// <param name="shadows">The shadows there; <see langword="null"/> for those the ancestors resolve.</param>
    /// <param name="style">The style written.</param>
    /// <returns>
    /// <see cref="TextStyleChange.Layout"/> when a field of the key differs, whatever the rest;
    /// <see cref="TextStyleChange.PaintOnly"/> when only the color or the shadows differ; otherwise <see cref="TextStyleChange.Same"/>.
    /// </returns>
    public static TextStyleChange Compare(in TextStyleKey key, Color? color, TextShadows? shadows, in TextStyle style)
    {
        // The fields are compared as the record's equality compares them (EqualityComparer<T>.Default), so NaN sizes and line
        // heights are equal, as they were when the whole style was compared; the font by the record's equality, and the language by
        // its handle. Field by field, not by the whole style's generated ==, which took 1.2 to 1.6 times as long on NativeAOT
        // (docs/benchmarks/t15-text-style-color.md).
        if (key.Font != style.Font || !key.Size.Equals(style.Size) || key.Language != style.Language || !key.LineHeight.Equals(style.LineHeight))
        {
            return TextStyleChange.Layout;
        }

        return color != style.Color || !TextShadows.Same(shadows, style.Shadows) ? TextStyleChange.PaintOnly : TextStyleChange.Same;
    }
}
