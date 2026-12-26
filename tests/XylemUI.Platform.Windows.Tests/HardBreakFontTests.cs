using XylemUI.Text;
using XylemUI.Text.LineBreak;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Platform.Windows.Tests;

// The hard line breaks of a text drawn with the fonts of Windows (Issue #2079): the Gallery's code card, Consolas at 13 px with a
// line 20 px high, drew a box at the end of each line but the last, and moved the baselines of those lines.
[Collection(UiThreadGroup.Name)]
public sealed class HardBreakFontTests(UiThreadFixture ui)
{
    private const float Size = 13;
    private const float LineHeight = 20;

    private static readonly TextLanguage English = TextLanguage.FromTag("en");

    // The hard line breaks of UAX #14 (LB4, LB5), CR LF as one.
    private static readonly string[] HardBreaks = ["\n", "\r\n", "\r", "\u000B", "\u000C", "\u0085", "\u2028", "\u2029"];

    /// <summary>
    /// A text in Consolas with hard line breaks is one run of Consolas, draws no .notdef, and its lines are all as high as the
    /// line height with the baseline in the same place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with the system's fonts: a column 2000 wide and a text leaf in Consolas at 13 px with a line height of 20 px, in
    ///   English. Consolas's cmap maps none of LF, VT, FF, NEL, U+2028, and U+2029.
    ///
    /// Steps:
    /// - For each hard line break (LF, CR LF, CR, VT, FF, NEL, U+2028, U+2029), set the text "var x;" + break + "y();" + break +
    ///   "z" and lay out.
    ///
    /// Expected:
    /// - The shaped text has one font run, of Consolas; no laid glyph is glyph 0 (Consolas's .notdef, a box); three lines, each
    ///   20 high with the last line's baseline; the leaf 60 high.
    /// </remarks>
    [Fact]
    public void HardBreaks_InConsolas_DrawNoBoxAndKeepTheLines() =>
        ui.Invoke(() =>
        {
            using var fonts = new DirectWriteFontProvider();
            using var context = new TextContext(fonts);
            var tree = new UiTree(context);
            NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
            var request = new FontRequest("Consolas", FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);
            NodeHandle leaf = tree.CreateTextNode(new LayoutStyle(), new TextStyle(request, Size, English, LineHeight / Size), TextStyleFields.None);
            tree.AppendChild(root, leaf);
            foreach (string hard in HardBreaks)
            {
                tree.SetText(leaf, "var x;" + hard + "y();" + hard + "z");
                Invalidation.NotifyWindowResized(tree, root, new Size(2000, 1000));
                LayoutEngine.RunLayoutPass(tree);
                TextLeaf text = tree.Nodes.GetRef(leaf).Text!;
                ShapingResult result = text.Shaped!.Result!;
                LineBreakCache cache = text.LineBreaks!;
                LineLayoutResult layout = cache[cache.Committed].Layout;

                Assert.Equal(["Consolas"], result.Runs.ToArray().Select(static run => run.Font.FamilyName));
                Assert.DoesNotContain(layout.Glyphs.ToArray(), static glyph => glyph.GlyphId == 0);
                Assert.Equal(3, layout.Lines.Length);
                float last = LayoutEngine.TextLine(text, result, layout.Lines[^1].Span).Baseline;
                foreach (LaidLine line in layout.Lines)
                {
                    (float height, float baseline) = LayoutEngine.TextLine(text, result, line.Span);
                    Assert.Equal(LineHeight, height, 3);
                    Assert.Equal(last, baseline, 3);
                }

                Assert.Equal(3 * LineHeight, tree.GetRect(leaf).Height, 3);
            }
        });
}
