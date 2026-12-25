using XylemUI.Text.LineBreak;

namespace XylemUI.Text.Tests;

// The font runs of a line, which give its height (design §3.2, Issue #1688): they are found by a search, and are those that a walk of
// all the text's runs finds. The runs are ranges of three sizes, and a break may be in any of them.
[Collection(UiThreadGroup.Name)]
public sealed class LineFontRunTests(UiThreadFixture ui) : IDisposable
{
    private static readonly string[] Pieces = ["a", "the ", "quick brown ", " ", "\n", "\n\n", "\r\n", "\u2028", "wwwwwwwwwwwwwwwwwwwwwwww"];
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// Each line of a text of many font runs is as high as the largest of the runs that a walk of all of them finds on it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text 120 px wide of 120 random pieces, words, spaces, hard line breaks, and a word wider than the line, each in a range of
    ///   12, 20, or 28 px, from a random generator with the seed given; it ends with a hard line break in a range of 28 px.
    ///
    /// Steps:
    /// - Lay it out; take each line's height, and the run of each character and of the text's end.
    ///
    /// Expected:
    /// - Each height is that of the largest run that overlaps the line, or for the last line, which is empty, of the break before it.
    /// - Some line starts inside a run, some at a run's start, and some takes more than one run.
    /// - Each run is the last that starts at the character or before it.
    /// </remarks>
    /// <param name="seed">The seed of the random generator.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ALinesHeight_IsOfTheRunsOnIt(int seed) =>
        ui.Invoke(() =>
        {
            var random = new Random(seed);
            (string Piece, float Size)[] parts =
            [
                .. Enumerable.Range(0, 120).Select(_ => (Pieces[random.Next(Pieces.Length)], 12f + (8 * random.Next(3)))),
                ("a", 12f),
                ("\n", 28f),
            ];
            TextLeaf leaf = LayOut(parts, out TextScene scene);
            using (scene)
            {
                ShapingResult result = leaf.Shaped!.Result!;
                FontRun[] runs = result.Runs.ToArray();
                RunStyle[] styles = result.Styles.ToArray();
                LaidLine[] lines = leaf.LineBreaks![leaf.LineBreaks.Committed].Layout.Lines.ToArray();
                Assert.True(runs.Length > 40);
                Assert.Equal(new LineSpan(result.Length, result.Length, false, true, false), lines[^1].Span);
                (bool inside, bool atStart, bool several) = (false, false, false);
                foreach (LaidLine line in lines)
                {
                    int start = line.Span.End > line.Span.Start ? line.Span.Start : line.Span.Start - 1;
                    int end = Math.Max(line.Span.End, start + 1);
                    int[] on = [.. Enumerable.Range(0, runs.Length).Where(r => runs[r].Start < end && runs[r].Start + runs[r].Length > start)];
                    float size = on.Max(r => styles[r].Size);
                    Assert.Equal(
                        (_font.Ascent + _font.Descent + _font.LineGap) * size / _font.UnitsPerEm,
                        LayoutEngine.TextLine(leaf, result, line.Span).Height,
                        3
                    );
                    inside |= runs[on[0]].Start < start;
                    atStart |= runs[on[0]].Start == start;
                    several |= on.Length > 1;
                }

                Assert.Equal((true, true, true), (inside, atStart, several));
                for (int position = 0; position <= result.Length; position++)
                {
                    Assert.Equal(Array.FindLastIndex(runs, r => r.Start <= position), result.RunAt(position));
                }
            }
        });

    private TextLeaf LayOut((string Piece, float Size)[] parts, out TextScene scene)
    {
        scene = new TextScene(_font);
        Element text = default;
        scene.Mount(() =>
            text = Elements
                .Text(
                    (ref w) =>
                    {
                        foreach ((string piece, float size) in parts)
                        {
                            using (w.Style(new SpanStyle(Size: size)))
                            {
                                w.Write(piece.AsSpan());
                            }
                        }
                    }
                )
                .Width(120)
        );
        return scene.Leaf(text);
    }
}
