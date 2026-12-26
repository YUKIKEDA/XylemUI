using System.Text;
using XylemUI.Text.LineBreak;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// Justified text (row T19, design §4.12, "Justified text"): the gaps that widen, the lines that are filled and the ones that are not,
// the caret, the point, the selection, the underline, and the inline objects on a widened line, the lines after the width or the
// alignment changes back, a draw function's text, and the allocations. The text is 14 px of the test font: a kanji or a kana advances
// 14 px, "n" 8.54 px, and a space 3.136 px. "日本語のテキスト" 52 px wide breaks into "日本語", "のテキ", and "スト": the first two have
// 10 px of room and two gaps, 5 px each.
[Collection(UiThreadGroup.Name)]
public sealed class TextJustifyTests(UiThreadFixture ui) : IDisposable
{
    private const string Japanese = "日本語のテキスト";
    private const float N = 0.61f * 14;
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// The gaps that widen are after a word space and where a line may break next to a Japanese character. Small kana and iteration
    /// marks widen on both sides, the middle dot, the colon, and the wave dash on neither, and a word, Hangul, and a pair of
    /// brackets with what they hold stay together.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line breaker.
    ///
    /// Steps:
    /// - Find the gaps of the text with its bars taken out.
    ///
    /// Expected:
    /// - A gap before exactly the characters that follow a bar.
    /// </remarks>
    /// <param name="expected">The text, a bar at each gap.</param>
    [Theory]
    [InlineData("漢|字|か|な")]
    [InlineData("キ|ャ|ッ|シ|ュ|ー|を")]
    [InlineData("人|々。")]
    [InlineData("い|す|ゞ|の")]
    [InlineData("ア・イ：ウ；エ〜オ")]
    [InlineData("「ア」、|イ。|ウ")]
    [InlineData("あ|「い")]
    [InlineData("あ……|い")]
    [InlineData("a |b\u00A0|c")]
    [InlineData("a | |b")]
    [InlineData("well-known")]
    [InlineData("日|本|abc|語|10％")]
    [InlineData("한국 |어")]
    [InlineData("あ\u3000|い")]
    [InlineData("か\u3099|き")]
    [InlineData("😀|😀")]
    [InlineData("日|🇯🇵|🇺🇸|本")]
    [InlineData("n")]
    public void Gaps_AreAfterSpaces_AndBetweenJapaneseCharacters(string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        string text = expected.Replace("|", string.Empty, StringComparison.Ordinal);
        ReadOnlySpan<bool> gaps = new LineBreaker().FindGaps(text);

        var actual = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            _ = actual.Append(gaps[i] ? "|" : string.Empty).Append(text[i]);
        }

        Assert.Equal(expected, actual.ToString());
    }

    /// <summary>
    /// A wrapped line of Japanese with no space fills its box, each gap by the same amount; the last line stays as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Japanese text 52 px wide, justified.
    ///
    /// Steps:
    /// - Read the caret of each position of the first line and of the last one, and the leaf's size.
    ///
    /// Expected:
    /// - The first line's at 0, 19, 38, and, at its end, 52; the last line's at 0, 14, and 28. The leaf has three lines.
    /// </remarks>
    [Fact]
    public void JapaneseLine_FillsTheBox_AndTheLastLineDoesNot() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            TextLeaf leaf = Mount(scene, Japanese, 52);

            Assert.Equal([0f, 19f, 38f], [Caret(leaf, 0), Caret(leaf, 1), Caret(leaf, 2)]);
            Assert.Equal(52f, Caret(leaf, 3, Affinity.Upstream));
            Assert.Equal([0f, 14f, 28f], [Caret(leaf, 6), Caret(leaf, 7), Caret(leaf, 8, Affinity.Upstream)]);
            Assert.Equal(3, Lines(leaf).Length);
        });

    /// <summary>
    /// Under a right-to-left language too, a widened line fills the box from its left edge, and is not moved by the room it had
    /// before; the last line and a line with no gap are placed at the right edge, where lines start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Under "ar": the Japanese text 52 px wide, and "nn nnnn" 40 px wide, whose first line has no gap; both justified.
    ///
    /// Steps:
    /// - Read the carets of the first and the last Japanese line, the position under a point in the first line's first gap, and the
    ///   start of each line of the words. Select the whole Japanese text in red, draw, and read the red rectangles.
    ///
    /// Expected:
    /// - The first line's at 0, 19, 38, and 52, as left to right; the point at 18 is position 1; the last line's at 24, 38, and 52.
    ///   The words' lines start at 22.92 and 5.84: the room, all of it on the left. The rectangles of the two widened lines start
    ///   at 0 and are 52 wide, and the last line's starts at 24 and is 28 wide.
    /// </remarks>
    [Fact]
    public void RightToLeft_WidenedLineStartsAtTheLeftEdge_AndTheLastLineIsAtTheRight() =>
        ui.Invoke(() =>
        {
            Color red = Color.FromRgb(0xFF0000);
            using var scene = new TextScene(_font) { UiLocale = Locale.Parse("ar") };
            Element text = default;
            scene.Mount(() => text = Elements.Text(Japanese).Width(52).TextAlignment(TextAlignment.Justify));
            TextLeaf leaf = scene.Leaf(text);

            Assert.True(leaf.RightToLeft);
            Assert.Equal([0f, 19f, 38f], [Caret(leaf, 0), Caret(leaf, 1), Caret(leaf, 2)]);
            Assert.Equal(52f, Caret(leaf, 3, Affinity.Upstream));
            Assert.Equal(1, TextCaret.HitTestText(leaf, 0, 18).TextOffset);
            Assert.Equal([24f, 38f, 52f], [Caret(leaf, 6), Caret(leaf, 7), Caret(leaf, 8, Affinity.Upstream)]);

            scene.Tree.SetTextSelection(text.Node, 0, Japanese.Length, red, red);
            scene.Draw();
            Assert.Equal(
                [(0f, 52f), (0f, 52f), (24f, 28f)],
                scene.Commands().Where(c => c.Tag == CommandTag.FillRect && c.Color == red).Select(c => (c.A, c.C))
            );

            using var words = new TextScene(_font) { UiLocale = Locale.Parse("ar") };
            TextLeaf wordLeaf = Mount(words, "nn nnnn", 40);
            Assert.Equal([Round(40 - (2 * N)), Round(40 - (4 * N))], [Caret(wordLeaf, 0), Caret(wordLeaf, 3)]);
        });

    /// <summary>
    /// A line of words widens after its spaces alone, and the space it wraps at takes none of the room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn nn nnnn" 50 px wide, justified: "nn nn " and "nnnn".
    ///
    /// Steps:
    /// - Read the carets of 1, 3, and 5, and the one after the trailing space.
    ///
    /// Expected:
    /// - 8.54; 32.92, the box's 50 less the second word's 17.08; 50; and 50 too, the caret kept inside the box.
    /// </remarks>
    [Fact]
    public void WordLine_WidensAfterItsSpaces() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            TextLeaf leaf = Mount(scene, "nn nn nnnn", 50);

            Assert.Equal(Round(N), Caret(leaf, 1));
            Assert.Equal(Round(50 - (2 * N)), Caret(leaf, 3));
            Assert.Equal(50f, Caret(leaf, 5));
            Assert.Equal(50f, Caret(leaf, 6, Affinity.Upstream));
        });

    /// <summary>
    /// The lines that are not filled start at the start edge: one a line break ends, one with no gap, one cut inside a word, and in a
    /// text that runs right to left the last line at the right edge. A line's indent does not widen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Justified texts: "日本\n日本" 52 px wide; "nnn nnnn" 40 px wide, whose first line is one word; "nnnnnnnn" 40 px wide; the
    ///   Japanese text 52 px wide under "ar"; three spaces and the Japanese text 52 px wide.
    ///
    /// Steps:
    /// - Read the carets of the lines.
    ///
    /// Expected:
    /// - 14 for the second character of "日本"; the first words at their own advances; right to left, the first line from 0 to 52 and
    ///   the last at 24; after the indent, the first kanji at the three spaces' own 9.408.
    /// </remarks>
    [Fact]
    public void OtherLines_StayAtTheStart() =>
        ui.Invoke(() =>
        {
            using var hard = new TextScene(_font);
            Assert.Equal(14f, Caret(Mount(hard, "日本\n日本", 52), 1));

            using var word = new TextScene(_font);
            Assert.Equal(Round(2 * N), Caret(Mount(word, "nnn nnnn", 40), 2));

            using var cut = new TextScene(_font);
            Assert.Equal(Round(2 * N), Caret(Mount(cut, "nnnnnnnn", 40), 2));

            using var right = new TextScene(_font) { UiLocale = Locale.Parse("ar") };
            TextLeaf leaf = Mount(right, Japanese, 52);
            Assert.Equal([0f, 52f, 24f], [Caret(leaf, 0), Caret(leaf, 3, Affinity.Upstream), Caret(leaf, 6)]);

            using var indent = new TextScene(_font);
            Assert.Equal(Round(3 * 0.224f * 14), Caret(Mount(indent, "   " + Japanese, 52), 3));
        });

    /// <summary>
    /// The point and the cluster follow the widened characters: a gap belongs to the character before it, and the middle of the two
    /// together splits the carets.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Japanese text 52 px wide, justified: the first character and its gap reach from 0 to 19.
    ///
    /// Steps:
    /// - Hit-test the first line at 9 and at 10, and find the cluster at 16 and at 20.
    ///
    /// Expected:
    /// - The carets 0 and 1; the clusters 0 and 1.
    /// </remarks>
    [Fact]
    public void Points_FollowTheWidenedCharacters() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            TextLeaf leaf = Mount(scene, Japanese, 52);

            Assert.Equal((0, 1), (TextCaret.HitTestText(leaf, 0, 9).TextOffset, TextCaret.HitTestText(leaf, 0, 10).TextOffset));
            Assert.Equal((0, 1), (TextCaret.ClusterAt(leaf, 16, 5), TextCaret.ClusterAt(leaf, 20, 5)));
        });

    /// <summary>
    /// The background of a selection and an underline run over the gaps with no break.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a column 52 px wide, justified: the Japanese text underlined in blue over its first line, and the same text selected in
    ///   red over its first two characters.
    ///
    /// Steps:
    /// - Draw; read the red rectangle and the blue line.
    ///
    /// Expected:
    /// - One red rectangle from 0 to 38, the third character's start; one blue line from 0 to 52.
    /// </remarks>
    [Fact]
    public void SelectionAndUnderline_CoverTheGaps() =>
        ui.Invoke(() =>
        {
            Color blue = Color.FromRgb(0x0000FF);
            Color red = Color.FromRgb(0xFF0000);
            using var scene = new TextScene(_font);
            Element selected = default;
            scene.Mount(() =>
                Column(
                        Elements.Text(
                            (ref w) =>
                            {
                                using (w.Style(new SpanStyle(Decoration: new TextDecoration(DecorationLines.Underline, Color: blue))))
                                {
                                    w.Write(Japanese.AsSpan(0, 3));
                                }

                                w.Write(Japanese.AsSpan(3));
                            }
                        ),
                        selected = Elements.Text(Japanese)
                    )
                    .Width(52)
                    .TextAlignment(TextAlignment.Justify)
            );
            scene.Tree.SetTextSelection(selected.Node, 0, 2, red, blue);
            scene.Draw();

            List<TextScene.Drawn> commands = scene.Commands();
            TextScene.Drawn selection = Assert.Single(commands, c => c.Tag == CommandTag.FillRect && c.Color == red);
            TextScene.Drawn underline = Assert.Single(commands, c => c.Tag == CommandTag.Line);
            Assert.Equal((0f, 38f), (selection.A, selection.C));
            Assert.Equal((0f, 52f), (Round(underline.A), Round(underline.C)));
        });

    /// <summary>
    /// An inline object on a widened line is placed after the room of the gaps before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A justified text 48 px wide of "日", a box 10 px wide, "本語", and "のテキスト": the first line is "日", the box, and "本", 38 px
    ///   and two gaps, with 10 px of room.
    ///
    /// Steps:
    /// - Read the box's left edge.
    ///
    /// Expected:
    /// - 19: the character's 14 and a gap of 5.
    /// </remarks>
    [Fact]
    public void InlineObject_IsPlacedAfterTheGapsBeforeIt() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element inline = default;
            scene.Mount(() =>
                Elements
                    .Text(
                        (ref w) =>
                        {
                            w.Write("日".AsSpan());
                            w.Inline(inline = Box().Width(10).Height(10));
                            w.Write("本語のテキスト".AsSpan());
                        }
                    )
                    .Width(48)
                    .TextAlignment(TextAlignment.Justify)
            );

            Assert.Equal(19f, Round(scene.Tree.GetRect(inline.Node).X));
        });

    /// <summary>
    /// The lines filled again after another width, and the lines of a leaf that is justified no longer, are the ones made first to
    /// the last bit, and the breaks stay those of Start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of words and Japanese 100.3 px wide, of Start.
    ///
    /// Steps:
    /// - Keep its lines and glyphs. Justify it and keep them. Fill 110.7 px with the same lines, and 100.3 px again. Set Start again.
    ///
    /// Expected:
    /// - Filled again, the glyphs equal the first justified ones; of Start again, the first ones. The spans never change.
    /// </remarks>
    [Fact]
    public void AnotherWidth_AndStartAgain_GiveTheFirstLinesBack() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Elements.Text("nn n 日本語 nnn のテキスト nnnn n 日本 nn").Width(100.3f));
            TextLeaf leaf = scene.Leaf(text);
            LaidGlyph[] start = Glyphs(leaf);
            LineSpan[] spans = Spans(leaf);

            _ = text.TextAlignment(TextAlignment.Justify);
            scene.Draw();
            LaidGlyph[] justified = Glyphs(leaf);
            Assert.NotEqual(start, justified);
            Assert.Equal(spans, Spans(leaf));

            float width = leaf.ContentWidth;
            leaf.ContentWidth = 110.7f;
            LayoutEngine.JustifyLines(scene.Tree.Text!, leaf);
            Assert.NotEqual(justified, Glyphs(leaf));
            leaf.ContentWidth = width;
            LayoutEngine.JustifyLines(scene.Tree.Text!, leaf);
            Assert.Equal(justified, Glyphs(leaf));

            _ = text.TextAlignment(TextAlignment.Start);
            scene.Draw();
            Assert.Equal(start, Glyphs(leaf));
            Assert.Equal(spans, Spans(leaf));
        });

    /// <summary>
    /// A line cut with an ellipsis is not widened, while the wrapped lines before it are, and a trimmed text justified no longer gets
    /// its first lines back, the ellipsis with them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A trimmed text "nn nn nnnn nn" 50 px wide, of Start: with two lines, "nn nn " and a cut one; with one line, a cut one, at its
    ///   end, start, or middle.
    ///
    /// Steps:
    /// - Keep its lines and glyphs. Justify it and read them. Set Start again and read them.
    ///
    /// Expected:
    /// - Justified, the lines before the last are 50 px wide, and the last line and its glyphs' advances are the first ones.
    /// - Of Start again, all glyphs are the first ones. The text is trimmed throughout.
    /// </remarks>
    /// <param name="trimming">Where the text is trimmed.</param>
    /// <param name="lines">The most lines shown.</param>
    [Theory]
    [InlineData(TextTrimming.End, 2)]
    [InlineData(TextTrimming.End, 1)]
    [InlineData(TextTrimming.Start, 1)]
    [InlineData(TextTrimming.Middle, 1)]
    public void CutLine_IsNotWidened(TextTrimming trimming, int lines) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Elements.Text("nn nn nnnn nn").Width(50).TextTrimming(trimming, lines));
            TextLeaf leaf = scene.Leaf(text);
            LaidGlyph[] start = Glyphs(leaf);
            LaidLine last = Lines(leaf)[^1];
            Assert.Equal(lines, Lines(leaf).Length);
            Assert.True(leaf.IsTrimmed);
            Assert.True(last.Width < 50);

            _ = text.TextAlignment(TextAlignment.Justify);
            scene.Draw();
            Assert.All(Lines(leaf)[..^1], line => Assert.Equal(50f, line.Width));
            Assert.Equal(last, Lines(leaf)[^1]);
            Assert.Equal(start[last.GlyphStart..], Glyphs(leaf)[last.GlyphStart..]);
            Assert.True(leaf.IsTrimmed);

            _ = text.TextAlignment(TextAlignment.Start);
            scene.Draw();
            Assert.Equal(start, Glyphs(leaf));
            Assert.True(leaf.IsTrimmed);
        });

    /// <summary>
    /// A draw function's text is filled in the box LayoutText returned, also when it is justified after it was laid out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <see cref="TextLayout"/> of "日本 nnnn" laid out 45 px wide: "日本 " is 28 px and "nnnn" 34.16 px, the box's width.
    ///
    /// Steps:
    /// - Draw it at Start; justify it and draw it again; read the x of the first line's second glyph in both.
    ///
    /// Expected:
    /// - The second glyph is 6.16 px further right, within a pixel's rounding.
    /// </remarks>
    [Fact]
    public void TextLayout_IsFilledInTheReturnedBox() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            var layout = new TextLayout("日本 nnnn", new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN));
            Size size = default;
            scene.Mount(() =>
                Box()
                    .Width(200)
                    .Height(100)
                    .Draw(
                        (DrawingContext context, Rect box) =>
                        {
                            layout.SetAlignment(TextAlignment.Start, Direction.Ltr);
                            size = context.LayoutText(layout, 45);
                            context.DrawText(layout, 10, 5, Color.FromRgb(0x000000));
                            layout.SetAlignment(TextAlignment.Justify, Direction.Ltr);
                            context.DrawText(layout, 10, 5, Color.FromRgb(0x000000));
                        }
                    )
            );

            List<GlyphInstance[]> runs = scene.GlyphRuns();
            Assert.Equal(Round(4 * N), Round(size.Width));
            Assert.InRange(runs[2][1].X - runs[0][1].X, (4 * N) - 28 - 1, (4 * N) - 28 + 1);
        });

    /// <summary>
    /// Changing a leaf to justified and back, and the frames that asks for, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Japanese text 52 px wide in a column; the iteration run four times with the frame each asked for.
    ///
    /// Steps:
    /// - 1,000 runs in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, each after the frame the run before asked for: set the
    ///   column's alignment to Justify or Start, by the run's index, even or odd.
    ///
    /// Expected:
    /// - 0 bytes in every window; at the end the alignment is Start (index 999 is odd).
    /// </remarks>
    [Fact]
    public void Change_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            Element text = default;
            scene.Mount(() => column = Column(text = Elements.Text(Japanese).Width(52)));

            void Iteration(int index) => _ = column.TextAlignment((index & 1) == 0 ? TextAlignment.Justify : TextAlignment.Start);

            for (int i = 0; i < 4; i++)
            {
                scene.Draw();
                Iteration(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => scene.Draw(), Iteration);

            Assert.Equal(TextAlignment.Start, scene.Leaf(text).Alignment);
        });

    private static TextLeaf Mount(TextScene scene, string content, float width)
    {
        Element text = default;
        scene.Mount(() => text = Elements.Text(content).Width(width).TextAlignment(TextAlignment.Justify));
        return scene.Leaf(text);
    }

    private static float Caret(TextLeaf leaf, int offset, Affinity affinity = Affinity.Downstream) =>
        Round(TextCaret.CaretGeometry(leaf, offset, affinity).Rect.X);

    private static LineLayoutResult Layout(TextLeaf leaf) => leaf.LineBreaks![leaf.LineBreaks.Committed].Layout;

    private static LaidLine[] Lines(TextLeaf leaf) => Layout(leaf).Lines.ToArray();

    private static LaidGlyph[] Glyphs(TextLeaf leaf) => Layout(leaf).Glyphs.ToArray();

    private static LineSpan[] Spans(TextLeaf leaf) => [.. Lines(leaf).Select(line => line.Span)];

    private static float Round(float value) => MathF.Round(value, 3);
}
