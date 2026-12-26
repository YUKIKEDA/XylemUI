using XylemUI.Text.LineBreak;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The tab stops of a text leaf (Issue #2097, design §4.12, "Tab stops"): four times the leaf's font size apart, the leaf's size
// even in a range of another, and the same stops in a line trimmed with an ellipsis. The text is 14 px of the test font, so the
// stops are 56 apart: "n" advances 8.54 px, and the ellipsis is 14 px wide.
[Collection(UiThreadGroup.Name)]
public sealed class TabStopLeafTests(UiThreadFixture ui) : IDisposable
{
    private const float Stop = 56;
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// The stops are four times the leaf's size apart, also when the text before the tab is in a range of another size.
    /// </summary>
    /// <remarks>
    /// Steps:
    /// - Mount "n\tn", and then "nn" in a range at 28 px followed by "\tn", and lay out.
    ///
    /// Expected:
    /// - The glyph after the tab starts at 56 in both: the range's size does not change the interval.
    /// </remarks>
    [Fact]
    public void Stops_AreFourTimesTheLeafsSize() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element plain = default;
            Element ranged = default;
            scene.Mount(() =>
            {
                plain = Elements.Text("n\tn");
                ranged = Elements.Text(
                    (ref w) =>
                    {
                        using (w.Style(new SpanStyle(Size: 28)))
                        {
                            w.Write("nn".AsSpan());
                        }

                        w.Write("\tn".AsSpan());
                    }
                );
                return Column(plain, ranged);
            });
            scene.Draw();

            Assert.Equal(Stop, StartOf(scene.Leaf(plain), 2), 3);
            Assert.Equal(Stop, StartOf(scene.Leaf(ranged), 3), 3);
        });

    /// <summary>
    /// A line trimmed at its end keeps its tabs at the stops of the line untrimmed; trimmed in the middle, a tab after the ellipsis
    /// is counted from the line's start, the part before and the ellipsis included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - End: "n\tnnnnnnnnnn" 100 wide. Middle: 25 "n" and "\tn", 220 wide: the room of 206 keeps 16 "n" (136.64) before the
    ///   ellipsis and "\tn" after it, whose width from the part's start (64.54) fits the 69 left.
    ///
    /// Steps:
    /// - Lay each out.
    ///
    /// Expected:
    /// - End: the second "n" starts at 56, and the line ends with the ellipsis. Middle: the text hidden ends at the tab, and the last
    ///   "n" starts at 168, the stop after the 150.64 of the part before and the ellipsis.
    /// </remarks>
    [Fact]
    public void Trimmed_KeepsTheStopsOfTheLine() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element end = default;
            Element middle = default;
            scene.Mount(() =>
                Column(
                    end = Elements.Text("n\tnnnnnnnnnn").Width(100).TextTrimming(TextTrimming.End),
                    middle = Elements.Text(new string('n', 25) + "\tn").Width(220).TextTrimming(TextTrimming.Middle)
                )
            );
            scene.Draw();

            TextLeaf endLeaf = scene.Leaf(end);
            Assert.Equal(Stop, StartOf(endLeaf, 2), 3);
            LineLayoutResult layout = Committed(endLeaf).Layout;
            Assert.True(endLeaf.Shaped!.Result!.IsEllipsis(layout.Glyphs[layout.Glyphs.Length - 1]));

            TextLeaf middleLeaf = scene.Leaf(middle);
            Assert.Equal(25, Committed(middleLeaf).Trim.HiddenEnd);
            Assert.Equal(3 * Stop, StartOf(middleLeaf, 26), 3);
        });

    private static LineBreakEntry Committed(TextLeaf leaf) => leaf.LineBreaks![leaf.LineBreaks.Committed];

    // Where the glyph of a cluster starts on the committed first line, from its start.
    private static float StartOf(TextLeaf leaf, int cluster)
    {
        LineLayoutResult layout = Committed(leaf).Layout;
        ShapingResult result = leaf.Shaped!.Result!;
        float x = 0;
        foreach (LaidGlyph glyph in layout.Glyphs)
        {
            if (glyph.Cluster == cluster && !result.IsEllipsis(glyph))
            {
                return x;
            }

            x += glyph.Advance;
        }

        throw new InvalidOperationException("No glyph of the cluster.");
    }
}
