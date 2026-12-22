using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Primitives.Tests;

// The icon's arguments (design §5.0.4, "Icons", row IC1), and its alignment (design §4.12, "Inheritance"). A bad argument is refused
// before any node is made, so no tree is needed. The drawn icon is tested with the Fluent fonts in XylemUI.Theme.Fluent.Tests.
public sealed class IconTests
{
    /// <summary>
    /// A glyph with no family, a code point that is not a Unicode scalar value, and a size that is not a finite number greater than
    /// 0 are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No window's root function runs.
    ///
    /// Steps:
    /// - Make an icon of a glyph with an empty family; of U+D800 (a surrogate); of U+110000; of a size of 0 in the glyph; of a size
    ///   of NaN given.
    ///
    /// Expected:
    /// - <see cref="ArgumentException"/> three times, then <see cref="ArgumentOutOfRangeException"/> twice: each before the missing
    ///   root function is noticed.
    /// </remarks>
    [Fact]
    public void Icon_BadGlyphOrSize_IsRefused()
    {
        _ = Assert.Throws<ArgumentException>(() => Primitive.Icon(new IconGlyph(string.Empty, 0xF10A, 24)));
        _ = Assert.Throws<ArgumentException>(() => Primitive.Icon(new IconGlyph("Icons", 0xD800, 24)));
        _ = Assert.Throws<ArgumentException>(() => Primitive.Icon(new IconGlyph("Icons", 0x110000, 24)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Primitive.Icon(new IconGlyph("Icons", 0xF10A, 0)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Primitive.Icon(new IconGlyph("Icons", 0xF10A, 24), float.NaN));
    }

    /// <summary>
    /// An icon in a box wider than its glyph draws the glyph in the middle, whatever alignment its container gives and in a locale
    /// written right to left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An icon of "A" 100 wide, in a column aligned at the start, at the end, or at the start under the locale "ar".
    ///
    /// Steps:
    /// - Pump; read the leaf's alignment, and the carets before and after the glyph.
    ///
    /// Expected:
    /// - Center each time, and the glyph's two edges as far from the box's edges.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <param name="locale">The locale the icon is made under.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Start, "en-US")]
    [InlineData(TextAlignment.End, "en-US")]
    [InlineData(TextAlignment.Start, "ar")]
    public async Task Icon_InAWiderBox_IsCentered_WhateverTheAlignmentAndTheDirection(TextAlignment alignment, string locale)
    {
        Element icon = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Localization.Locale.Provide(Signal.Create(Locale.Parse(locale)), () =>
                Column(icon = Primitive.Icon(new IconGlyph("Segoe UI", 'A', 16)).Width(100)).TextAlignment(alignment)
            )
        );
        _ = app.PumpAndSettle();

        TextLeaf leaf = app.Tree.Nodes.GetRef(icon.Node).Text!;
        float left = TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X;
        float right = TextCaret.CaretGeometry(leaf, leaf.Length, Affinity.Upstream).Rect.X;

        Assert.Equal(TextAlignment.Center, leaf.Alignment);
        Assert.Equal(100, leaf.ContentWidth);
        Assert.True(right - left > 0);
        Assert.Equal(leaf.ContentWidth, left + right, 3);
    }
}
