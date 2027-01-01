using System.Text;
using XylemUI.Text.LineBreak;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// Text with parts that run right to left (roadmap row P03a, design §4.2): the order of a line's glyphs, the paragraphs' direction,
// the tabs, the lines, the ellipsis, justified lines, the caret, the point, the selection, a link's box, an inline object, and the allocations.
// The Hebrew and Arabic fonts of the tests also hold printable ASCII, so that a text of two directions has one font. In the texts below
// the Hebrew is written by its code points' names: A, B, and G are alef, bet, and gimel.
[Collection(UiThreadGroup.Name)]
public sealed class BidiTextTests(UiThreadFixture ui) : IDisposable
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);
    private readonly Font _hebrew = Open("XylemUITestHebrew.ttf");
    private readonly Font _arabic = Open("XylemUITestArabic.ttf");

    public void Dispose()
    {
        _hebrew.Dispose();
        _arabic.Dispose();
    }

    /// <summary>
    /// The glyphs of a line are in the order they are drawn: a right-to-left word from its last letter to its first, a number in it from
    /// left to right, and the parts in the order of the paragraph's direction, which is that of its first strong character.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of Latin and Hebrew letters, written with A, B, and G for alef, bet, and gimel, in a leaf that runs left to right.
    ///
    /// Steps:
    /// - Lay it out and read the characters of each line's glyphs from left to right.
    ///
    /// Expected:
    /// - The order UAX #9 gives, worked out by hand; "_" is a space.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="shown">Its lines as drawn, a "|" between two.</param>
    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("ABG", "GBA")]
    [InlineData("ab ABG cd", "ab_GBA_cd")]
    [InlineData("ABG ab BA", "AB_ab_GBA")]
    [InlineData("ABG.", ".GBA")]
    [InlineData("ab ABG.", "ab_GBA.")]
    [InlineData("AB 12 G", "G_12_BA")]
    [InlineData("AB (G)", ")G(_BA")]
    [InlineData("AB  ", "__BA")]
    [InlineData("ab AB  ", "ab_BA__")]
    [InlineData("ab AB\nAB cd", "ab_BA|cd_BA")]
    [InlineData("12.", "12.")]
    [InlineData("ab \u2067cd AB\u2069 ef", "ab_BA_cd_ef")]
    public void Line_IsInTheOrderItIsDrawn(string text, string shown) =>
        ui.Invoke(() =>
        {
            TextLeaf leaf = Mount(_hebrew, Hebrew(text), out TextScene scene);
            using (scene)
            {
                Assert.Equal(shown, Shown(leaf));
            }
        });

    /// <summary>
    /// A tab divides a line: the parts between the tabs follow one another from the side its paragraph starts at, each ordered by
    /// itself, and each tab ends at a stop counted from that side, the right one of a paragraph that runs right to left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 14 px, whose stops are 56 apart, with tabs between Latin and Hebrew parts; whole, wrapped, justified, and trimmed.
    ///
    /// Steps:
    /// - Lay it out; read its lines from left to right, and where each tab ends from the side its line starts at.
    ///
    /// Expected:
    /// - The order UAX #9 gives, a tab having its paragraph's level. Each tab ends at a multiple of 56, in a wrapped line from that line's
    ///   own start, and in a line trimmed before the tab with the ellipsis counted. A justified line fills its box.
    /// </remarks>
    [Theory]
    [InlineData("AB\tab\t12", 400, TextTrimming.None, false, "12\tab\tBA")]
    [InlineData("AB\tG ab\tBA", 400, TextTrimming.None, false, "AB\tab_G\tBA")]
    [InlineData("ab\tAB cd\tG", 400, TextTrimming.None, false, "ab\tBA_cd\tG")]
    [InlineData("ab\tAB\tG", 400, TextTrimming.None, false, "ab\tBA\tG")]
    [InlineData("AB AB AB\tab AB\tG", 80, TextTrimming.None, false, null)]
    [InlineData("AB\tab AB ab AB", 100, TextTrimming.None, true, null)]
    [InlineData("ABGABG\tab\tG", 110, TextTrimming.Start, false, null)]
    [InlineData("ABGABGABGABGABG\tab", 150, TextTrimming.Middle, false, null)]
    [InlineData("AB\tabababababab", 90, TextTrimming.End, false, null)]
    public void Tab_GoesToAStopFromTheParagraphsStart(string text, float width, TextTrimming trimming, bool justified, string? shown) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            Element node = default;
            scene.Mount(() =>
            {
                node = Elements.Text(Hebrew(text)).Width(width);
                _ = trimming == TextTrimming.None ? node : node.TextTrimming(trimming);
                return Column(justified ? node.TextAlignment(TextAlignment.Justify) : node);
            });
            TextLeaf leaf = scene.Leaf(node);
            LineLayoutResult layout = Layout(leaf);
            int tabs = 0;
            foreach (LaidLine line in layout.Lines)
            {
                float start = leaf.FirstPen(line) + (line.Span.RightToLeft ? line.WidthWithSpaces : 0);
                foreach (LaidGlyph glyph in layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount))
                {
                    if (!leaf.Shaped!.Result!.IsEllipsis(glyph) && leaf.Text[glyph.Cluster] == '\t')
                    {
                        (float left, float right) = Box(leaf, glyph.Cluster);
                        float stops = (line.Span.RightToLeft ? start - left : right - start) / 56;
                        Assert.True(
                            stops > 0.9f && Math.Abs(stops - MathF.Round(stops)) < 0.001f,
                            $"The tab at {glyph.Cluster} ends at {stops} stops."
                        );
                        tabs++;
                    }
                }
            }

            Assert.InRange(tabs, 1, text.Count(c => c == '\t'));
            Assert.Equal(trimming != TextTrimming.None, Shown(leaf).Contains('…'));
            if (shown is not null)
            {
                Assert.Equal(shown, Shown(leaf));
            }

            if (justified)
            {
                Assert.True(layout.Lines.Length > 1);
                Assert.Equal(width, layout.Lines[0].Width, 3);
            }
        });

    /// <summary>
    /// A paragraph with no strong character runs in the layout's direction, and one with a strong character does not follow it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text under the locale "ar", whose lines are placed at the right edge of a leaf 200 px wide.
    ///
    /// Steps:
    /// - Lay it out and read its line from left to right.
    ///
    /// Expected:
    /// - "12." has its full stop on the left; "ab." on the right. The line's last pixel is at 200 for both.
    /// </remarks>
    [Theory]
    [InlineData("12.", ".12")]
    [InlineData("ab.", "ab.")]
    public void Paragraph_WithNoStrongCharacter_RunsInTheLayoutsDirection(string text, string shown) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew) { UiLocale = Locale.Parse("ar") };
            Element node = default;
            scene.Mount(() => node = Elements.Text(text).Width(200));
            TextLeaf leaf = scene.Leaf(node);
            Assert.True(leaf.RightToLeft);
            Assert.Equal(shown, Shown(leaf));
            LaidLine line = Layout(leaf).Lines[0];
            Assert.Equal(200, leaf.FirstPen(line) + line.Width, 3);
        });

    /// <summary>
    /// The brackets of a right-to-left part are the mirrored glyphs, and Arabic letters take the forms that join them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Hebrew "(A)", and the Arabic word meem, reh, hah, beh, alef.
    ///
    /// Steps:
    /// - Lay them out and read the glyphs' ids.
    ///
    /// Expected:
    /// - The Hebrew line's first glyph, which is the closing bracket's, has the id of "(", and its last the id of ")".
    /// - The hah and the beh between other letters have other glyphs than those of the letters alone.
    /// </remarks>
    [Fact]
    public void RightToLeftPart_IsShapedRightToLeft() =>
        ui.Invoke(() =>
        {
            TextLeaf plain = Mount(_hebrew, "a()", out TextScene scene);
            uint open;
            uint close;
            using (scene)
            {
                open = Layout(plain).Glyphs[1].GlyphId;
                close = Layout(plain).Glyphs[2].GlyphId;
            }

            TextLeaf brackets = Mount(_hebrew, Hebrew("(A)"), out scene);
            using (scene)
            {
                ReadOnlySpan<LaidGlyph> glyphs = Layout(brackets).Glyphs;
                Assert.Equal((open, 2), (glyphs[0].GlyphId, glyphs[0].Cluster));
                Assert.Equal((close, 0), (glyphs[2].GlyphId, glyphs[2].Cluster));
            }

            const string Word = "\u0645\u0631\u062D\u0628\u0627";
            TextLeaf word = Mount(_arabic, Word, out scene);
            using (scene)
            {
                Assert.Equal("\u0627\u0628\u062D\u0631\u0645", Shown(word));
                Assert.NotEqual(Alone(Word[2]), GlyphsOf(word, 2));
                Assert.NotEqual(Alone(Word[3]), GlyphsOf(word, 3));
            }

            static uint[] GlyphsOf(TextLeaf leaf, int cluster) =>
                [.. Layout(leaf).Glyphs.ToArray().Where(g => g.Cluster == cluster).Select(g => g.GlyphId)];

            uint[] Alone(char letter)
            {
                TextLeaf leaf = Mount(_arabic, letter.ToString(), out TextScene other);
                using (other)
                {
                    return GlyphsOf(leaf, 0);
                }
            }
        });

    /// <summary>
    /// A text wraps in the order it is read: the first line holds its first words, each line ordered by itself, and the spaces where a
    /// line of a right-to-left paragraph ends hang on its left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "AB ab BA cd" 60 px wide, in a leaf that runs left to right.
    ///
    /// Steps:
    /// - Lay it out; read the lines and the first line's pen.
    ///
    /// Expected:
    /// - Every line but the last has its space on the left, left of the line's left edge 0; the lines hold the text's clusters in rising
    ///   ranges.
    /// </remarks>
    [Fact]
    public void Wrapped_EachLineIsOrderedByItself() =>
        ui.Invoke(() =>
        {
            TextLeaf leaf = Mount(_hebrew, Hebrew("AB ab BA cd"), out TextScene scene, 46);
            using (scene)
            {
                Assert.Equal("_ab_BA|cd_AB", Shown(leaf));
                LaidLine first = Layout(leaf).Lines[0];
                Assert.Equal(-(first.WidthWithSpaces - first.Width), leaf.FirstPen(first), 3);
                Assert.True(first.WidthWithSpaces > first.Width);
            }
        });

    /// <summary>
    /// The ellipsis of a trimmed line is where its paragraph ends, at the paragraph's level, and the spaces before it stay between it
    /// and the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text trimmed at a side, 60 px wide.
    ///
    /// Steps:
    /// - Lay it out and read its line from left to right.
    ///
    /// Expected:
    /// - Trimmed at its end, a Hebrew paragraph has the ellipsis at its left and a Latin one that ends in Hebrew at its right; at its
    ///   start, a Hebrew one at its right.
    /// </remarks>
    [Theory]
    [InlineData(TextTrimming.End, "ABGABGABG", true)]
    [InlineData(TextTrimming.End, "a ABGABGABG", false)]
    [InlineData(TextTrimming.Start, "ABGABGABG", false)]
    [InlineData(TextTrimming.Start, "a ABGABGABG", true)]
    public void Ellipsis_IsAtTheParagraphsEnd(TextTrimming trimming, string text, bool left) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            Element node = default;
            scene.Mount(() => Column(node = Elements.Text(Hebrew(text)).Width(60).TextTrimming(trimming)));
            string shown = Shown(scene.Leaf(node));
            Assert.Equal(1, shown.Count(c => c == '…'));
            Assert.Equal('…', left ? shown[0] : shown[^1]);
        });

    /// <summary>
    /// A text joined into one line is one paragraph, of the direction of the first one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "AB\ncd", first untrimmed, then trimmed in the middle with room for all of it.
    ///
    /// Steps:
    /// - Lay it out; then set the trimming, and lay it out again.
    ///
    /// Expected:
    /// - Two lines, "BA" and "cd"; then one, "cd_BA".
    /// </remarks>
    [Fact]
    public void Joined_IsOneParagraph() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            Element node = default;
            scene.Mount(() => Column(node = Elements.Text(Hebrew("AB\ncd")).Width(200)));
            Assert.Equal("BA|cd", Shown(scene.Leaf(node)));

            _ = node.TextTrimming(TextTrimming.Middle);
            scene.Draw();
            Assert.Equal("cd_BA", Shown(scene.Leaf(node)));
        });

    /// <summary>
    /// A justified line fills its width, its room at the gaps of the text, also after the width changes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "AB ab BA cd AB" justified, 60 px wide; then 80, then 60.
    ///
    /// Steps:
    /// - Lay it out at each width and read the first line's glyphs.
    ///
    /// Expected:
    /// - The first line is as wide as the box, and the glyphs of the first and the last layout are equal.
    /// </remarks>
    [Fact]
    public void Justified_FillsTheLine() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            Element node = default;
            scene.Mount(() => node = Elements.Text(Hebrew("AB ab BA cd AB")).Width(60).TextAlignment(TextAlignment.Justify));
            TextLeaf leaf = scene.Leaf(node);
            Assert.Equal(60, Layout(leaf).Lines[0].Width, 3);
            LaidGlyph[] before = Layout(leaf).Glyphs.ToArray();
            string shown = Shown(leaf);

            _ = node.Width(80);
            scene.Draw();
            Assert.Equal(80, Layout(leaf).Lines[0].Width, 3);
            _ = node.Width(60);
            scene.Draw();
            Assert.Equal(before, Layout(leaf).Glyphs.ToArray());
            Assert.Equal(shown, Shown(leaf));
        });

    /// <summary>
    /// The caret where the direction changes is next to the character before it upstream and next to the one after it downstream, and at
    /// a line's end it is where the reading ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "abAB" and "ABab" in a leaf 200 px wide that runs left to right.
    ///
    /// Steps:
    /// - Ask for the caret between the two directions, at the start, and at the end.
    ///
    /// Expected:
    /// - "abAB" at 2: upstream at the right of "b", downstream at the line's right, the right of alef; at 4, the line's right.
    /// - "ABab", which runs right to left: at 0 the line's right; at 2 upstream at the left of bet, downstream at the left of "a", the
    ///   line's left; at 4 the line's left.
    /// </remarks>
    [Fact]
    public void Caret_WhereTheDirectionChanges_IsNextToOneOfTheCharacters() =>
        ui.Invoke(() =>
        {
            TextLeaf leaf = Mount(_hebrew, Hebrew("abAB"), out TextScene scene, 200);
            using (scene)
            {
                (float _, float b) = Box(leaf, 1);
                float right = Layout(leaf).Lines[0].Width;
                Assert.Equal(b, X(leaf, 2, Affinity.Upstream), 3);
                Assert.Equal(right, X(leaf, 2, Affinity.Downstream), 3);
                Assert.Equal(right, X(leaf, 4, Affinity.Upstream), 3);
            }

            leaf = Mount(_hebrew, Hebrew("ABab"), out scene, 200);
            using (scene)
            {
                (float bet, float _) = Box(leaf, 1);
                float right = Layout(leaf).Lines[0].Width;
                Assert.Equal(right, X(leaf, 0, Affinity.Downstream), 3);
                Assert.Equal(bet, X(leaf, 2, Affinity.Upstream), 3);
                Assert.Equal(0, X(leaf, 2, Affinity.Downstream), 3);
                Assert.Equal(0, X(leaf, 4, Affinity.Upstream), 3);
            }
        });

    /// <summary>
    /// A point in a character's box gives the caret on the side of the half it is in, and that caret is where the position's caret is;
    /// the caret of every position the point gives is found again by a point next to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of both directions, at a width it wraps at or not.
    ///
    /// Steps:
    /// - For each character's box on each line, but those of a hard line break and of the spaces a line ends with, hit-test a quarter and
    ///   three quarters of its width.
    ///
    /// Expected:
    /// - The caret is at the box's near side, or at the end where the line's reading ends when the position is the line's end. Its
    ///   position is the character's start or the next one's. CaretGeometry of the position and side is the same caret.
    /// </remarks>
    [Theory]
    [InlineData("ab ABG cd", 400)]
    [InlineData("ABG ab BA", 400)]
    [InlineData("AB 12 (G) ab.", 400)]
    [InlineData("AB ab BA cd AB 34 ef", 50)]
    [InlineData("ab\nAB cd\n12 AB\n", 400)]
    [InlineData("AB\tab 12\tG\nab\tAB cd", 400)]
    public void Point_AndCaret_GoBackToEachOther(string text, float width) =>
        ui.Invoke(() =>
        {
            TextLeaf leaf = Mount(_hebrew, Hebrew(text), out TextScene scene, width);
            using (scene)
            {
                int checkedBoxes = 0;
                for (int l = 0; l < Layout(leaf).Lines.Length; l++)
                {
                    LaidLine line = Layout(leaf).Lines[l];
                    int end = line.Span.End;
                    while (end > line.Span.Start && char.IsWhiteSpace(leaf.Text[end - 1]))
                    {
                        end--;
                    }

                    for (int c = line.Span.Start; c < end; c++)
                    {
                        (float left, float right) = Box(leaf, c);
                        foreach (
                            (float x, float side) in ((float, float)[])[(left + ((right - left) / 4), left), (right - ((right - left) / 4), right)]
                        )
                        {
                            CaretPosition caret = TextCaret.HitTestText(leaf, l, x);
                            Assert.Contains(caret.TextOffset, (int[])[c, c + 1]);
                            Assert.Equal(caret, TextCaret.CaretGeometry(leaf, caret.TextOffset, caret.Affinity));
                            bool lineEnd = caret.TextOffset == line.Span.End || leaf.Text[caret.TextOffset] == '\n';
                            Assert.True(lineEnd || Math.Abs(caret.Rect.X - side) < 0.001f, $"{c} at {x}: {caret.Rect.X}, not {side}");
                            checkedBoxes++;
                        }
                    }
                }

                Assert.InRange(checkedBoxes, 1, int.MaxValue);
            }
        });

    /// <summary>
    /// A point beside a line is at the end of the line that is read there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "ABG\nabA", 200 px wide, in a leaf that runs left to right.
    ///
    /// Steps:
    /// - Hit-test -10 and 300 on both lines.
    ///
    /// Expected:
    /// - The first line, which runs right to left: its end 3 at the left, its start 0 at the right. The second: 4 and 7.
    /// </remarks>
    [Fact]
    public void Point_BesideALine_IsTheEndReadThere() =>
        ui.Invoke(() =>
        {
            TextLeaf leaf = Mount(_hebrew, Hebrew("ABG\nabA"), out TextScene scene, 200);
            using (scene)
            {
                Assert.Equal(3, TextCaret.HitTestText(leaf, 0, -10).TextOffset);
                Assert.Equal(0, TextCaret.HitTestText(leaf, 0, 300).TextOffset);
                Assert.Equal(4, TextCaret.HitTestText(leaf, 1, -10).TextOffset);
                Assert.Equal(7, TextCaret.HitTestText(leaf, 1, 300).TextOffset);
            }
        });

    /// <summary>
    /// A selection over the place where the direction changes is drawn in two parts, and a link there has a box around all its parts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "abABG", its 1 to 3 ("b" and alef) selected in blue on red.
    ///
    /// Steps:
    /// - Draw; ask for the range's sides.
    ///
    /// Expected:
    /// - Two red rectangles, at the boxes of "b" and of alef, their edges on the nearest pixels; the sides are the left of "b" and the
    ///   right of alef.
    /// </remarks>
    [Fact]
    public void Selection_OverBothDirections_IsDrawnInParts() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            Element node = default;
            scene.Mount(() => node = Elements.Text(Hebrew("abABG")));
            scene.Tree.SetTextSelection(node.Node, 1, 3, Red, Blue);
            scene.Draw();
            TextLeaf leaf = scene.Leaf(node);
            (float Left, float Right) b = Box(leaf, 1);
            (float Left, float Right) alef = Box(leaf, 2);

            TextScene.Drawn[] rects = [.. scene.Commands().Where(c => c.Tag == CommandTag.FillRect)];
            Assert.Equal([MathF.Round(b.Left), MathF.Round(alef.Left)], rects.Select(r => r.A));
            Assert.Equal([MathF.Round(b.Right), MathF.Round(alef.Right)], rects.Select(r => r.A + r.C));
            Assert.Equal((b.Left, alef.Right), TextCaret.TurnedExtent(leaf, 1, 3));
        });

    /// <summary>
    /// The background of a range that is in two parts on the screen is drawn at both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a", then "bA" with a background, then "BG".
    ///
    /// Steps:
    /// - Draw.
    ///
    /// Expected:
    /// - Two rectangles, at the boxes of "b" and of alef.
    /// </remarks>
    [Fact]
    public void Range_OverBothDirections_IsDrawnInParts() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            Element node = default;
            scene.Mount(() =>
                node = Elements.Text(
                    (ref w) =>
                    {
                        w.Write("a");
                        using (w.Style(new SpanStyle(Background: Red)))
                        {
                            w.Write(Hebrew("bA"));
                        }

                        w.Write(Hebrew("BG"));
                    }
                )
            );
            TextLeaf leaf = scene.Leaf(node);
            TextScene.Drawn[] rects = [.. scene.Commands().Where(c => c.Tag == CommandTag.FillRect)];
            Assert.Equal([MathF.Round(Box(leaf, 1).Left), MathF.Round(Box(leaf, 2).Left)], rects.Select(r => r.A));
        });

    /// <summary>
    /// An inline object is in the room its place in the line's order gives it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "AB", a box 30 px wide, "G", a box 20 px wide: a paragraph that runs right to left.
    ///
    /// Steps:
    /// - Lay it out.
    ///
    /// Expected:
    /// - The second box is at the line's left, gimel after it, and the first box between gimel and bet.
    /// </remarks>
    [Fact]
    public void InlineObject_IsInItsRoomOfTheOrder() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            Element first = default;
            Element second = default;
            Element node = default;
            scene.Mount(() =>
            {
                first = Elements.Box().Width(30).Height(10);
                second = Elements.Box().Width(20).Height(10);
                node = Elements.Text(
                    (ref w) =>
                    {
                        w.Write(Hebrew("AB"));
                        w.Inline(first);
                        w.Write(Hebrew("G"));
                        w.Inline(second);
                    }
                );
                return Elements.Row(node);
            });
            TextLeaf leaf = scene.Leaf(node);
            Assert.Equal(0, scene.Tree.GetRect(second.Node).X, 3);
            Assert.Equal(Box(leaf, 3).Right, scene.Tree.GetRect(first.Node).X, 3);
            Assert.Equal(Box(leaf, 1).Left, scene.Tree.GetRect(first.Node).X + 30, 3);
        });

    /// <summary>
    /// A draw function's text with no strong character is in the order of the direction set after it was laid out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A layout of "12.", laid out left to right.
    ///
    /// Steps:
    /// - Set its direction right to left and draw it.
    ///
    /// Expected:
    /// - Its line is ".12".
    /// </remarks>
    [Fact]
    public void TextLayout_TakesTheDirectionSetLast() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            var layout = new TextLayout("12.", new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN));
            scene.Mount(() =>
                Elements
                    .Box()
                    .Width(200)
                    .Height(100)
                    .Draw(
                        (DrawingContext context, Rect box) =>
                        {
                            context.LayoutText(layout, float.PositiveInfinity);
                            layout.SetAlignment(TextAlignment.Start, Direction.Rtl);
                            context.DrawText(layout, 10, 5, Color.FromRgb(0x000000));
                        }
                    )
            );
            Assert.Equal(".12", Shown(layout.Leaf));
            Assert.Single(scene.GlyphRuns());
        });

    /// <summary>
    /// After each of many random edits, a text's lines are those of the same text laid out anew.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Text of both directions with digits, brackets, isolates, spaces, tabs, and line feeds, 90 px wide.
    ///
    /// Steps:
    /// - 300 times, from a random generator with a seed: put a random piece in a random place, or take a part out.
    ///
    /// Expected:
    /// - The glyphs and the lines are equal to those of a new leaf, and hold each character's cluster once.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void RandomEdits_GiveTheLinesOfAWholeLayout(int seed) =>
        ui.Invoke(() =>
        {
            string[] pieces = ["AB", "G ", "ab", "cd ", "12", "(", ")", "\n", ". ", "\u2067", "\u2069", "BA G", "\t"];
            var random = new Random(seed);
            string text = Hebrew("AB ab\ncd BA");
            using var scene = new TextScene(_hebrew);
            Signal<string> shown = Signal.Create(text);
            Signal<string> anew = Signal.Create(string.Empty);
            Element node = default;
            Element other = default;
            scene.Mount(() => Column(node = Elements.Text(() => shown.Get()).Width(90), other = Elements.Text(() => anew.Get()).Width(90)));
            for (int step = 0; step < 300; step++)
            {
                int at = random.Next(text.Length + 1);
                text =
                    text.Length > 60 || (text.Length > 4 && random.Next(3) == 0)
                        ? text.Remove(Math.Min(at, text.Length - 3), 3)
                        : text.Insert(at, Hebrew(pieces[random.Next(pieces.Length)]));
                shown.Set(text);
                anew.Set("x");
                scene.Draw();
                scene.Leaf(other).DropCaches();
                anew.Set(text);
                scene.Draw();
                LineLayoutResult edited = Layout(scene.Leaf(node));
                LineLayoutResult whole = Layout(scene.Leaf(other));
                Assert.Equal(whole.Glyphs.ToArray(), edited.Glyphs.ToArray());
                Assert.Equal(whole.Lines.ToArray(), edited.Lines.ToArray());
            }
        });

    /// <summary>
    /// Laying a text of both directions out again, at new widths and with new text, allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A leaf of a text of both directions, laid out at two widths and with two texts of one length.
    ///
    /// Steps:
    /// - 100 times: write the other text, and lay out at one width and the other.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void LaidOutAgain_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var context = new TextContext(new TestFontProvider(_hebrew));
            string one = Hebrew("AB ab (12) BA cd AB G");
            string two = Hebrew("ab AB (12) cd BA ab G");
            var leaf = new TextLeaf(new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN));
            for (int i = 0; i < 4; i++)
            {
                Lay(i);
            }

            PerformanceAssert.EndBackgroundGc();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                Lay(i);
            }

            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

            void Lay(int i)
            {
                _ = leaf.SetContent(i % 2 == 0 ? one : two);
                _ = LayoutEngine.LayOutText(context, leaf, 50);
                _ = LayoutEngine.LayOutText(context, leaf, 90);
            }
        });

    /// <summary>
    /// A line is given to accessibility as a run for each part of one direction, in the text's order, and each run's box and places are
    /// those drawn (design §4.4.1, question 14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Capitals are Hebrew letters. One line of the text of each row, and "ab ABG 12 GA cd" 60 px wide, on several lines.
    ///
    /// Steps:
    /// - Build the leaf's text runs.
    ///
    /// Expected:
    /// - The runs' texts and directions of the row (&lt; is right to left); the runs of a line but its last continue on the next. The
    ///   places of a run right to left rise from its box's right, and those of another from its left; each character's sides are its
    ///   glyph's. Every place in the text is found again from its run and character.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="width">The leaf's width.</param>
    /// <param name="runs">The runs expected, divided by bars; none to check the places alone.</param>
    [Theory]
    [InlineData("ab ABG cd", 1000, ">ab |<ABG|> cd")]
    [InlineData("ABG ab 12", 1000, "<ABG |>ab 12")]
    [InlineData("ABG 12 GA ", 1000, "<ABG |>12|< GA ")]
    [InlineData("ab ABG\ncd", 1000, ">ab |<ABG|>\n|>cd")]
    [InlineData("ab ABG 12 GA cd ABG", 60, null)]
    public void AccessibilityRuns_AreOfOneDirection_AndHaveThePlacesDrawn(string text, float width, string? runs) =>
        ui.Invoke(() =>
        {
            TextLeaf leaf = Mount(_hebrew, Hebrew(text), out TextScene scene, width);
            using (scene)
            {
                var built = new TextRuns();
                built.Build(leaf, words: true);
                var seen = new List<string>();
                for (int i = 0; i < built.Count; i++)
                {
                    TextRuns.Run run = built[i];
                    seen.Add((run.RightToLeft ? "<" : ">") + text[run.Start..run.End]);
                    Assert.Equal(run.ContinuesOnNext, i + 1 < built.Count && built[i + 1].Top == run.Top);
                    ReadOnlySpan<float> positions = built.CharacterPositions(run);
                    ReadOnlySpan<float> widths = built.CharacterWidths(run);
                    for (int c = 0; c < run.CharacterCount; c++)
                    {
                        (float left, float right) = Box(leaf, run.Start + c);
                        Assert.Equal(right - left, widths[c], 3);
                        Assert.Equal(
                            left,
                            run.RightToLeft ? run.Bounds.X + run.Bounds.Width - positions[c] - widths[c] : run.Bounds.X + positions[c],
                            3
                        );
                        Assert.True(c == 0 || positions[c] >= positions[c - 1]);
                        Assert.Equal((i, c), built.Locate(run.Start + c));
                        Assert.Equal(run.Start + c, built.OffsetOf(i, c));
                    }
                }

                if (runs is not null)
                {
                    Assert.Equal(runs.Split('|'), seen);
                }
                else
                {
                    Assert.True(Layout(leaf).Lines.Length > 2);
                }
            }
        });

    /// <summary>
    /// Building the runs of a text of both directions again allocates nothing once the buffers are large enough.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Twenty times "ab ABG 12 GA cd " (capitals are Hebrew letters) 90 px wide, whose runs were built twice.
    ///
    /// Steps:
    /// - Build them 100 times.
    ///
    /// Expected:
    /// - No allocation; more than one run right to left.
    /// </remarks>
    [Fact]
    public void AccessibilityRuns_BuiltAgain_AllocateNothing() =>
        ui.Invoke(() =>
        {
            TextLeaf leaf = Mount(_hebrew, Hebrew(string.Concat(Enumerable.Repeat("ab ABG 12 GA cd ", 20))), out TextScene scene, 90);
            using (scene)
            {
                var runs = new TextRuns();
                runs.Build(leaf, words: true);
                runs.Build(leaf, words: true);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    runs.Build(leaf, words: true);
                }

                Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
                Assert.True(Enumerable.Range(0, runs.Count).Count(i => runs[i].RightToLeft) > 1);
            }
        });

    private static Font Open(string name) => new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", name)));

    /// <summary>
    /// With the reading order Layout a paragraph runs in the layout's direction whatever its characters are; the value nearest the text
    /// wins, and a new value shapes the text again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "AB cd." with no value, with Layout around it, and with Content of its own inside that, in a layout that runs left to right.
    ///
    /// Steps:
    /// - Lay them out and read their lines; set Content around them, lay out, and read the second again. Give a value that is none.
    ///
    /// Expected:
    /// - ".cd_BA", "BA_cd.", and ".cd_BA"; then ".cd_BA". The value that is none throws.
    /// </remarks>
    [Fact]
    public void ReadingOrder_IsInherited_AndDecidesTheParagraphsDirection() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_hebrew);
            string text = Hebrew("AB cd.");
            Element alone = default;
            Element around = default;
            Element inherits = default;
            Element own = default;
            scene.Mount(() =>
            {
                alone = Elements.Text(text);
                inherits = Elements.Text(text);
                own = Elements.Text(text).ReadingOrder(TextReadingOrder.Content);
                around = Column(inherits, own).ReadingOrder(TextReadingOrder.Layout);
                return Column(alone, around);
            });
            Assert.Equal((".cd_BA", "BA_cd.", ".cd_BA"), (Shown(scene.Leaf(alone)), Shown(scene.Leaf(inherits)), Shown(scene.Leaf(own))));

            _ = around.ReadingOrder(TextReadingOrder.Content);
            scene.Draw();
            Assert.Equal(".cd_BA", Shown(scene.Leaf(inherits)));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => around.ReadingOrder((TextReadingOrder)2));
        });

    /// <summary>
    /// A draw function's text follows the reading order it is given, and is laid out again for a new one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text layout of "AB cd." of the direction left to right, laid out.
    ///
    /// Steps:
    /// - Set Content, which it has; set Layout; give a value that is none.
    ///
    /// Expected:
    /// - The lines stay laid out after the first and not after the second, whose value the text has. The value that is none throws.
    /// </remarks>
    [Fact]
    public void TextLayout_SetReadingOrder_LaysTheTextOutAgain()
    {
        var layout = new TextLayout(Hebrew("AB cd."), new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN)) { Laid = true };
        layout.SetReadingOrder(TextReadingOrder.Content);
        Assert.True(layout.Laid);
        layout.SetReadingOrder(TextReadingOrder.Layout);
        Assert.False(layout.Laid);
        Assert.Equal(TextReadingOrder.Layout, layout.Leaf.ReadingOrder);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => layout.SetReadingOrder((TextReadingOrder)2));
    }

    private static string Hebrew(string text) => text.Replace('A', '\u05D0').Replace('B', '\u05D1').Replace('G', '\u05D2');

    private static TextLeaf Mount(Font font, string text, out TextScene scene, float width = float.NaN)
    {
        scene = new TextScene(font);
        Element node = default;
        scene.Mount(() => node = float.IsNaN(width) ? Elements.Text(text) : Elements.Text(text).Width(width));
        return scene.Leaf(node);
    }

    private static LineLayoutResult Layout(TextLeaf leaf) => TextCaret.CommittedLayout(leaf)!;

    private static float X(TextLeaf leaf, int offset, Affinity affinity) => TextCaret.CaretGeometry(leaf, offset, affinity).Rect.X;

    // The left and the right of a character's glyph, from the content box's left.
    private static (float Left, float Right) Box(TextLeaf leaf, int cluster)
    {
        LineLayoutResult layout = Layout(leaf);
        foreach (LaidLine line in layout.Lines)
        {
            float pen = leaf.FirstPen(line);
            foreach (LaidGlyph glyph in layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount))
            {
                if (glyph.Cluster == cluster)
                {
                    return (pen, pen + glyph.Advance);
                }

                pen += glyph.Advance;
            }
        }

        throw new InvalidOperationException($"No glyph of {cluster}.");
    }

    // The characters of the lines' glyphs from left to right, a "|" between two lines, a "_" for a space, and no glyph of a line break or
    // of a formatting character.
    private static string Shown(TextLeaf leaf)
    {
        LineLayoutResult layout = Layout(leaf);
        ShapingResult result = leaf.Shaped!.Result!;
        var text = new StringBuilder();
        for (int l = 0; l < layout.Lines.Length; l++)
        {
            LaidLine line = layout.Lines[l];
            _ = text.Append(l > 0 ? "|" : string.Empty);
            int last = -1;
            foreach (LaidGlyph glyph in layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount))
            {
                // A letter of the Arabic font may be two glyphs, its dots apart.
                if (glyph.Cluster == last && !result.IsEllipsis(glyph))
                {
                    continue;
                }

                last = glyph.Cluster;
                char shown = result.IsEllipsis(glyph) ? '…' : leaf.Text[glyph.Cluster];
                if (shown == '\n' && leaf.JoinsLines)
                {
                    shown = ' ';
                }

                if (shown is not ('\n' or (>= '\u2066' and <= '\u2069')))
                {
                    _ = text.Append(
                        shown switch
                        {
                            ' ' => '_',
                            '\u05D0' => 'A',
                            '\u05D1' => 'B',
                            '\u05D2' => 'G',
                            _ => shown,
                        }
                    );
                }
            }
        }

        return text.ToString();
    }
}
