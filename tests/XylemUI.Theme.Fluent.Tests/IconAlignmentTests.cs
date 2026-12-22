using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// An icon centers its glyph by itself (row T18, design §4.12, "Inheritance"). It shapes a glyph of the Fluent icon font, so it runs
// here, where the text is shaped.
public sealed class IconAlignmentTests
{
    /// <summary>
    /// An icon in a box wider than its glyph draws the glyph in the middle, whatever alignment its container gives and in a locale
    /// written right to left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An icon of Add24Regular 100 wide, in a column aligned at the start, at the end, or at the start under the locale "ar".
    ///
    /// Steps:
    /// - Pump; read the leaf's alignment, its content width, and the carets before and after the glyph.
    ///
    /// Expected:
    /// - Center and 100 each time, and the glyph's two edges as far from the box's edges.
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
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Localization.Locale.Provide(Signal.Create(Locale.Parse(locale)), () =>
                    Column(icon = Primitive.Icon(FluentIcons.Add24Regular).Width(100)).TextAlignment(alignment)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        TextLeaf leaf = app.Tree.Nodes.GetRef(icon.Node).Text!;
        float left = TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X;
        float right = TextCaret.CaretGeometry(leaf, leaf.Length, Affinity.Upstream).Rect.X;

        Assert.Equal((TextAlignment.Center, 100f), (leaf.Alignment, leaf.ContentWidth));
        Assert.True(right - left > 0);
        Assert.Equal(leaf.ContentWidth, left + right, 3);
    }
}
