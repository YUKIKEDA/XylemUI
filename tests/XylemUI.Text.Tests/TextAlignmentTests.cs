using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The alignment of a text leaf's lines (row T18, design §4.12): each line's left edge for the three values in both directions,
// the width it is aligned in, a line wider than the box, trailing spaces, the caret, the point, and the cluster on the moved lines,
// the inline objects, the drawing, the inheritance, the mark a change makes, the locale's direction, a draw function's text, the
// argument checks, and the allocations. The text is 14 px of the test font: "n" advances 8.54 px, a space 3.136 px, and a line is
// 20.272 px high. "nn nnnn" 50 px wide breaks into "nn " (17.08 wide, its space left out) and "nnnn" (34.16).
[Collection(UiThreadGroup.Name)]
public sealed class TextAlignmentTests(UiThreadFixture ui) : IDisposable
{
    private const float N = 0.61f * 14;
    private const float Space = 0.224f * 14;
    private const float Line = 1.448f * 14;
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// Each wrapped line's left edge is 0, half the room, or all the room in the content box, by the alignment and the direction:
    /// Start is the left edge left to right and the right edge right to left, End the other, and Center the middle in both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn nnnn" 50 px wide, of the given alignment, made under no locale (left to right) or under "ar" (right to left).
    ///
    /// Steps:
    /// - Read the caret of 0 and of 3 downstream: the starts of the two lines.
    ///
    /// Expected:
    /// - The x of each line's start: the room is 50 less 17.08 on the first line and 50 less 34.16 on the second.
    /// </remarks>
    [Theory]
    [InlineData(TextAlignment.Start, false, 0f, 0f)]
    [InlineData(TextAlignment.Center, false, (50 - (2 * N)) / 2, (50 - (4 * N)) / 2)]
    [InlineData(TextAlignment.End, false, 50 - (2 * N), 50 - (4 * N))]
    [InlineData(TextAlignment.Start, true, 50 - (2 * N), 50 - (4 * N))]
    [InlineData(TextAlignment.Center, true, (50 - (2 * N)) / 2, (50 - (4 * N)) / 2)]
    [InlineData(TextAlignment.End, true, 0f, 0f)]
    public void Lines_ArePlacedByTheAlignment_AndTheDirection(TextAlignment alignment, bool rightToLeft, float first, float second) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font) { UiLocale = rightToLeft ? Locale.Parse("ar") : null };
            Element text = default;
            scene.Mount(() => text = Elements.Text("nn nnnn").Width(50).TextAlignment(alignment));
            TextLeaf leaf = scene.Leaf(text);

            Assert.Equal(rightToLeft, leaf.RightToLeft);
            Assert.Equal(Round(first), Round(TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X));
            Assert.Equal(Round(second), Round(TextCaret.CaretGeometry(leaf, 3, Affinity.Downstream).Rect.X));
        });

    /// <summary>
    /// A text follows a direction written on it or above it rather than its locale's, and its locale's again once it is taken away
    /// (design §3.5, "途中の段").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a text "nn nnnn", made under no locale (left to right) or under "ar" (right to left).
    ///
    /// Steps:
    /// - Write the other direction on the box; read the text's. Write the locale's on the text itself; read it. Take both away; read it.
    ///
    /// Expected:
    /// - The box's direction, the text's own, and the locale's.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_FollowsAWrittenDirection_BeforeTheLocale(bool rightToLeft) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font) { UiLocale = rightToLeft ? Locale.Parse("ar") : null };
            Element text = default;
            Element box = default;
            scene.Mount(() => box = Box(text = Elements.Text("nn nnnn")));
            TextLeaf leaf = scene.Leaf(text);

            _ = box.Direction(rightToLeft ? Direction.Ltr : Direction.Rtl);
            bool byBox = leaf.RightToLeft;
            _ = text.Direction(rightToLeft ? Direction.Rtl : Direction.Ltr);
            bool byText = leaf.RightToLeft;
            _ = text.Direction(null);
            _ = box.Direction(null);

            Assert.Equal((!rightToLeft, rightToLeft, rightToLeft), (byBox, byText, leaf.RightToLeft));
        });

    /// <summary>
    /// The width the lines are aligned in is the content box's, the border box less its padding: positions stay from the content
    /// box, and the glyphs are drawn at the padding plus the line's left edge. A leaf measured at max-content is as wide as its
    /// widest line, so the lines a hard break splits are aligned with each other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn nnnn" 70 px wide with a padding of 10 on every side, at Start and at End; a text "nn\nnnnn" in a row, at its
    ///   max-content width, at Center.
    ///
    /// Steps:
    /// - Read the padded leaves' content widths, the x of the caret of 0, and the x of the first glyph drawn; read the row's leaf's
    ///   width and the x of its two lines' starts.
    ///
    /// Expected:
    /// - Both padded leaves have a content width of 50; the caret of 0 at 0 and at 32.92; the first glyph of End drawn 32.92 px
    ///   (within a pixel's rounding) right of Start's. The row's leaf is 34.16 wide; its lines start at 8.54 and 0.
    /// </remarks>
    [Fact]
    public void Width_IsTheContentBox_AndAMaxContentLeafAlignsItsLines() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element start = default;
            Element end = default;
            Element hard = default;
            scene.Mount(() =>
            {
                start = Elements.Text("nn nnnn").Width(70).Padding(10);
                end = Elements.Text("nn nnnn").Width(70).Padding(10).TextAlignment(TextAlignment.End);
                hard = Elements.Text("nn\nnnnn").TextAlignment(TextAlignment.Center);
                return Column(start, end, Row(hard));
            });
            scene.Draw();
            List<GlyphInstance[]> runs = scene.GlyphRuns();

            Assert.Equal((50f, 50f), (scene.Leaf(start).ContentWidth, scene.Leaf(end).ContentWidth));
            Assert.Equal(0f, TextCaret.CaretGeometry(scene.Leaf(start), 0, Affinity.Downstream).Rect.X);
            Assert.Equal(Round(50 - (2 * N)), Round(TextCaret.CaretGeometry(scene.Leaf(end), 0, Affinity.Downstream).Rect.X));

            // The runs are drawn in the tree's order, one for each line: start's two, then end's two.
            Assert.InRange(runs[2][0].X - runs[0][0].X, 50 - (2 * N) - 1, 50 - (2 * N) + 1);
            Assert.Equal(Round(4 * N), Round(scene.Tree.GetRect(hard.Node).Width));
            Assert.Equal(Round(N), Round(TextCaret.CaretGeometry(scene.Leaf(hard), 0, Affinity.Downstream).Rect.X));
            Assert.Equal(Round(0), Round(TextCaret.CaretGeometry(scene.Leaf(hard), 3, Affinity.Downstream).Rect.X));
        });

    /// <summary>
    /// A leaf stretched across its column, with no width of its own, aligns its lines in the column's width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 100 px wide holding a text "nn" at End, which the column stretches.
    ///
    /// Steps:
    /// - Read the leaf's width and content width, and the caret of 0.
    ///
    /// Expected:
    /// - 100 and 100; the caret of 0 at 100 less the text's 17.08.
    /// </remarks>
    [Fact]
    public void StretchedLeaf_AlignsItsLinesInTheStretchedWidth() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nn").TextAlignment(TextAlignment.End)).Width(100));

            Assert.Equal((100f, 100f), (scene.Tree.GetRect(text.Node).Width, scene.Leaf(text).ContentWidth));
            Assert.Equal(Round(100 - (2 * N)), Round(TextCaret.CaretGeometry(scene.Leaf(text), 0, Affinity.Downstream).Rect.X));
        });

    /// <summary>
    /// A range's background, its decoration line, and a selection's background are drawn from the line's left edge, as its glyphs
    /// are.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three texts 100 px wide at End in a column: "nn" then "nn" on blue; "nn" then "nn" underlined in blue; "nnnn" selected from 2
    ///   to 4 in red. Each line is 34.16 wide, so its left edge is at 65.84.
    ///
    /// Steps:
    /// - Mount, select, and draw; read the two rectangles and the line.
    ///
    /// Expected:
    /// - The blue rectangle and the red one start at the pixel nearest 65.84 + 17.08; the underline starts within a pixel of it.
    /// </remarks>
    [Fact]
    public void RangesAndSelection_AreDrawnFromTheLinesLeftEdge() =>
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
                                w.Write("nn".AsSpan());
                                using (w.Style(new SpanStyle(Background: blue)))
                                {
                                    w.Write("nn".AsSpan());
                                }
                            }
                        ),
                        Elements.Text(
                            (ref w) =>
                            {
                                w.Write("nn".AsSpan());
                                using (w.Style(new SpanStyle(Decoration: new TextDecoration(DecorationLines.Underline, Color: blue))))
                                {
                                    w.Write("nn".AsSpan());
                                }
                            }
                        ),
                        selected = Elements.Text("nnnn")
                    )
                    .Width(100)
                    .TextAlignment(TextAlignment.End)
            );
            scene.Tree.SetTextSelection(selected.Node, 2, 4, red, blue);
            scene.Draw();

            List<TextScene.Drawn> commands = scene.Commands();
            float left = 100 - (4 * N);
            TextScene.Drawn background = Assert.Single(commands, c => c.Tag == CommandTag.FillRect && c.Color == blue);
            TextScene.Drawn selection = Assert.Single(commands, c => c.Tag == CommandTag.FillRect && c.Color == red);
            TextScene.Drawn underline = Assert.Single(commands, c => c.Tag == CommandTag.Line);

            Assert.Equal(MathF.Round(left + (2 * N)), background.A);
            Assert.Equal(MathF.Round(left + (2 * N)), selection.A);
            Assert.InRange(underline.A, left + (2 * N) - 1, left + (2 * N) + 1);
        });

    /// <summary>
    /// A line wider than the box is placed at its start edge whatever the alignment: at 0 left to right, and past the left edge by
    /// its overflow right to left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "n" (8.54 wide, one grapheme, which no break splits) 5 px wide, of each alignment, left to right and under "ar".
    ///
    /// Steps:
    /// - Read the caret of 0 of each.
    ///
    /// Expected:
    /// - 0 for the three left to right; 5 less 8.54 for the three right to left.
    /// </remarks>
    [Theory]
    [InlineData(false, 0f)]
    [InlineData(true, 5 - N)]
    public void WiderLine_IsPlacedAtItsStartEdge(bool rightToLeft, float expected) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font) { UiLocale = rightToLeft ? Locale.Parse("ar") : null };
            var leaves = new Element[3];
            scene.Mount(() =>
            {
                leaves[0] = Elements.Text("n").Width(5).TextAlignment(TextAlignment.Start);
                leaves[1] = Elements.Text("n").Width(5).TextAlignment(TextAlignment.Center);
                leaves[2] = Elements.Text("n").Width(5).TextAlignment(TextAlignment.End);
                return Column(leaves);
            });

            float[] starts = Array.ConvertAll(leaves, leaf => Round(TextCaret.CaretGeometry(scene.Leaf(leaf), 0, Affinity.Downstream).Rect.X));

            Assert.Equal([Round(expected), Round(expected), Round(expected)], starts);
        });

    /// <summary>
    /// Trailing spaces stay out of the width a line is aligned by, and overflow it; on a line placed off the left edge, the caret
    /// after them is kept inside the content box, and on a line at the left edge it is not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn   " (17.08 wide, three spaces after) 50 px wide at End, the same under "ar" at Start, and the same 20 px wide at
    ///   Start left to right.
    ///
    /// Steps:
    /// - Read the caret of 0 and 5 upstream of each; hit-test the first two at 60.
    ///
    /// Expected:
    /// - End and right-to-left Start: 0 at 32.92 and 5 at 50 (not 59.408); the hit at 60 is 5 upstream at 50. Start in 20 px: 0 at
    ///   0 and 5 at 26.488, past the box.
    /// </remarks>
    [Fact]
    public void TrailingSpaces_Overflow_AndTheCaretAfterThemStaysInsideOffTheLeftEdge() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            using var arabic = new TextScene(_font) { UiLocale = Locale.Parse("ar") };
            Element end = default;
            Element narrow = default;
            Element rtl = default;
            scene.Mount(() =>
            {
                end = Elements.Text("nn   ").Width(50).TextAlignment(TextAlignment.End);
                narrow = Elements.Text("nn   ").Width(20);
                return Column(end, narrow);
            });
            arabic.Mount(() => rtl = Elements.Text("nn   ").Width(50));

            foreach (TextLeaf leaf in new[] { scene.Leaf(end), arabic.Leaf(rtl) })
            {
                Assert.Equal(Round(50 - (2 * N)), Round(TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X));
                Assert.Equal(50f, TextCaret.CaretGeometry(leaf, 5, Affinity.Upstream).Rect.X);
                CaretPosition hit = TextCaret.HitTestText(leaf, 0, 60);
                Assert.Equal((5, Affinity.Upstream, 50f), (hit.TextOffset, hit.Affinity, hit.Rect.X));
            }

            Assert.Equal(0f, TextCaret.CaretGeometry(scene.Leaf(narrow), 0, Affinity.Downstream).Rect.X);
            Assert.Equal(Round((2 * N) + (3 * Space)), Round(TextCaret.CaretGeometry(scene.Leaf(narrow), 5, Affinity.Upstream).Rect.X));
        });

    /// <summary>
    /// A point is hit-tested from its line's left edge, and the cluster under a point is found from it: a point left of the line
    /// holds no cluster, and a point on a trailing space holds that space, as before the alignment.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn nnnn" 50 px wide at End: its first line starts at 32.92, its second at 15.84; a text "nn  " 50 px wide at Start.
    ///
    /// Steps:
    /// - Hit-test line 0 at 0, 34, and 40, and line 1 at 20; find the cluster at (31, 5), (34, 5), and (20, 25); on the Start
    ///   text, find the cluster at (18, 5) and (30, 5).
    ///
    /// Expected:
    /// - 0 downstream at 32.92; 0 downstream at 32.92; 1 downstream at 41.46; 3 downstream at 15.84. Clusters -1, 0, and 3; on the
    ///   Start text 2 (the first space) and -1 (past the spaces' glyphs).
    /// </remarks>
    [Fact]
    public void Points_AreFoundFromTheLinesLeftEdge() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element end = default;
            Element start = default;
            scene.Mount(() =>
            {
                end = Elements.Text("nn nnnn").Width(50).TextAlignment(TextAlignment.End);
                start = Elements.Text("nn  ").Width(50);
                return Column(end, start);
            });
            TextLeaf leaf = scene.Leaf(end);
            float first = 50 - (2 * N);
            float second = 50 - (4 * N);

            Assert.Equal((0, Round(first)), Hit(leaf, 0, 0));
            Assert.Equal((0, Round(first)), Hit(leaf, 0, 34));
            Assert.Equal((1, Round(first + N)), Hit(leaf, 0, 40));
            Assert.Equal((3, Round(second)), Hit(leaf, 1, 20));
            Assert.Equal(-1, TextCaret.ClusterAt(leaf, first - 1, 5));
            Assert.Equal(0, TextCaret.ClusterAt(leaf, first + 1, 5));
            Assert.Equal(3, TextCaret.ClusterAt(leaf, second + 4, Line + 5));
            Assert.Equal(2, TextCaret.ClusterAt(scene.Leaf(start), (2 * N) + 1, 5));
            Assert.Equal(-1, TextCaret.ClusterAt(scene.Leaf(start), 30, 5));
        });

    /// <summary>
    /// An inline object is laid out in its room from its line's left edge, and moves with it when the alignment changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text 100 px wide of "nn", a box of 30 x 10, and "nn": one line 64.16 wide.
    ///
    /// Steps:
    /// - Read the box's x; set the text's alignment to End; draw; read the box's x.
    ///
    /// Expected:
    /// - 17.08 at Start; 100 less 64.16 plus 17.08 at End.
    /// </remarks>
    [Fact]
    public void InlineObject_IsPlacedFromTheLinesLeftEdge() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element box = default;
            Element text = default;
            scene.Mount(() =>
            {
                box = Box().Width(30).Height(10);
                text = Elements
                    .Text(
                        (ref w) =>
                        {
                            w.Write("nn".AsSpan());
                            w.Inline(box);
                            w.Write("nn".AsSpan());
                        }
                    )
                    .Width(100);
                return Column(text);
            });
            float before = scene.Tree.GetRect(box.Node).X;

            _ = text.TextAlignment(TextAlignment.End);
            scene.Draw();
            float after = scene.Tree.GetRect(box.Node).X;

            Assert.Equal(Round(2 * N), Round(before));
            Assert.Equal(Round(100 - ((4 * N) + 30) + (2 * N)), Round(after));
        });

    /// <summary>
    /// A leaf takes its own alignment, else the nearest container's, else a farther one's, else Start; a whole text style written
    /// to a leaf keeps the alignment it took or set.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column (far) at Center around a row (near) at End around a text with none of its own (a) and a text of its own Start (b),
    ///   and around a text (d); beside the column, a text outside both (c).
    ///
    /// Steps:
    /// - Mount; read the four alignments. Write a whole style to a and to b; set near to Center; read a's and b's.
    ///
    /// Expected:
    /// - a End, b Start, c Start, d Center; after the styles and near's Center, a Center and b Start.
    /// </remarks>
    [Fact]
    public void Leaf_TakesItsOwn_ThenTheNearest_ThenAFarther_ThenStart() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            var leaves = new Element[4];
            Element near = default;
            scene.Mount(() =>
            {
                leaves[0] = Elements.Text("a");
                leaves[1] = Elements.Text("b").TextAlignment(TextAlignment.Start);
                leaves[3] = Elements.Text("d");
                near = Row(leaves[0], leaves[1]).TextAlignment(TextAlignment.End);
                Element far = Column(near, leaves[3]).TextAlignment(TextAlignment.Center);
                leaves[2] = Elements.Text("c");
                return Column(far, leaves[2]);
            });
            TextAlignment[] first = Array.ConvertAll(leaves, leaf => scene.Leaf(leaf).Alignment);

            scene.Tree.SetTextStyle(leaves[0].Node, scene.Tree.TextStyleOf(leaves[0].Node));
            scene.Tree.SetTextStyle(leaves[1].Node, scene.Tree.TextStyleOf(leaves[1].Node));
            _ = near.TextAlignment(TextAlignment.Center);

            Assert.Equal([TextAlignment.End, TextAlignment.Start, TextAlignment.Start, TextAlignment.Center], first);
            Assert.Equal((TextAlignment.Center, TextAlignment.Start), (scene.Leaf(leaves[0]).Alignment, scene.Leaf(leaves[1]).Alignment));
        });

    /// <summary>
    /// A change of alignment marks only the leaves whose alignment changed, as a change of layout and not of text, and lays them out
    /// again alone from their caches: the lines are not broken again and the parent is not laid out. The same value marks none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column around a text with none of its own (taken) and a text of its own End (own), 50 px wide each, "nn nnnn"; mounted
    ///   and drawn.
    ///
    /// Steps:
    /// - Set the column's alignment to Start, the default; read the marks. Set it to Center; read the marks of both texts and of the
    ///   column, the widths and the committed entry of taken's line cache; draw; read the same and taken's first line's start.
    ///
    /// Expected:
    /// - Start: none marked. Center: taken marked for layout and not for text, own not marked, the column marked for no layout.
    ///   After the frame, the line cache holds the same widths and entry, and taken's first line starts at 16.46.
    /// </remarks>
    [Fact]
    public void Change_MarksTheLeafForLayoutAlone_AndKeepsItsLines() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            Element taken = default;
            Element own = default;
            scene.Mount(() =>
            {
                taken = Elements.Text("nn nnnn").Width(50);
                own = Elements.Text("nn nnnn").Width(50).TextAlignment(TextAlignment.End);
                return column = Column(taken, own);
            });
            scene.Draw();
            TextLeaf leaf = scene.Leaf(taken);
            (int Count, int Committed) cacheBefore = (leaf.LineBreaks!.Count, leaf.LineBreaks.Committed);

            _ = column.TextAlignment(TextAlignment.Start);
            (bool, bool) same = (Laid(scene, taken), Laid(scene, own));
            _ = column.TextAlignment(TextAlignment.Center);
            (bool Layout, bool Text, bool Own) changed = (Laid(scene, taken), Shaped(scene, taken), Laid(scene, own));
            bool columnLaid = Laid(scene, column);
            scene.Draw();

            Assert.Equal((false, false), same);
            Assert.Equal((true, false, false), changed);
            Assert.False(columnLaid);
            Assert.True(leaf.Shaped!.Valid);
            Assert.Equal(cacheBefore, (leaf.LineBreaks.Count, leaf.LineBreaks.Committed));
            Assert.Equal(Round((50 - (2 * N)) / 2), Round(TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X));
        });

    /// <summary>
    /// The leaves made under a locale follow its direction when it changes, a leaf of its own language too: Start and End change
    /// places.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Under a locale "en" in a signal, a text "nn nnnn" 50 px wide (plain) and the same given the language "en" (own); mounted
    ///   and drawn.
    ///
    /// Steps:
    /// - Read both directions and plain's first line's start; set the locale to "ar"; read both directions and marks; draw; read
    ///   plain's first line's start and own's language.
    ///
    /// Expected:
    /// - Left to right and 0 first; right to left and both marked after "ar"; then 32.92, and own's language still "en".
    /// </remarks>
    [Fact]
    public void LocaleChange_SwapsStartAndEnd_ForEveryLeafMadeUnderIt() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            TextLanguage english = TextLanguage.FromTag("en");
            Signal<Locale> locale = Signal.Create(Locale.Parse("en"));
            Element plain = default;
            Element own = default;
            scene.Mount(() => Localization.Locale.Provide(locale, () =>
                {
                    plain = Elements.Text("nn nnnn").Width(50);
                    own = Elements.Text("nn nnnn").Width(50).Language(english);
                    return Column(plain, own);
                }));
            scene.Draw();
            (bool, bool) before = (scene.Leaf(plain).RightToLeft, scene.Leaf(own).RightToLeft);
            float startBefore = TextCaret.CaretGeometry(scene.Leaf(plain), 0, Affinity.Downstream).Rect.X;

            locale.Set(Locale.Parse("ar"));
            (bool, bool) after = (scene.Leaf(plain).RightToLeft, scene.Leaf(own).RightToLeft);
            bool marked = Laid(scene, plain) && Laid(scene, own);
            scene.Draw();

            Assert.Equal((false, false), before);
            Assert.Equal(0f, startBefore);
            Assert.Equal((true, true), after);
            Assert.True(marked);
            Assert.Equal(Round(50 - (2 * N)), Round(TextCaret.CaretGeometry(scene.Leaf(plain), 0, Affinity.Downstream).Rect.X));
            Assert.Equal(english, scene.Leaf(own).Style.Language);
        });

    /// <summary>
    /// A draw function's text aligns its lines in the box <c>LayoutText</c> returns, as wide as its widest line, and is drawn from
    /// each line's left edge; the alignment needs no layout again; out-of-range values throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose draw function lays out "nn\nnnnn" at no width limit and draws it at (10, 5), Start and then Center left to
    ///   right, and Start right to left.
    ///
    /// Steps:
    /// - Draw Start; draw Center after <c>SetAlignment</c> with no new layout; draw Start right to left; read the first glyph of the
    ///   first line of each; set an alignment and a direction out of range.
    ///
    /// Expected:
    /// - The box is 34.16 wide; the first line's first glyph is drawn 8.54 px right of Start's at Center and 17.08 right at Start right
    ///   to left (each within a pixel's rounding); the second line does not move. The values out of range throw
    ///   <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    [Fact]
    public void TextLayout_AlignsItsLinesInTheReturnedBox() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            var layout = new TextLayout("nn\nnnnn", new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN));
            Size size = default;
            scene.Mount(() =>
                Box()
                    .Width(200)
                    .Height(100)
                    .Draw(
                        (DrawingContext context, Rect box) =>
                        {
                            size = context.LayoutText(layout, float.PositiveInfinity);
                            context.DrawText(layout, 10, 5, Color.FromRgb(0x000000));
                            layout.SetAlignment(TextAlignment.Center, Direction.Ltr);
                            context.DrawText(layout, 10, 5, Color.FromRgb(0x000000));
                            layout.SetAlignment(TextAlignment.Start, Direction.Rtl);
                            context.DrawText(layout, 10, 5, Color.FromRgb(0x000000));
                            layout.SetAlignment(TextAlignment.Start, Direction.Ltr);
                        }
                    )
            );

            List<GlyphInstance[]> runs = scene.GlyphRuns();
            Assert.Equal(Round(4 * N), Round(size.Width));
            Assert.Equal(6, runs.Count);
            Assert.InRange(runs[2][0].X - runs[0][0].X, N - 1, N + 1);
            Assert.InRange(runs[4][0].X - runs[0][0].X, (2 * N) - 1, (2 * N) + 1);
            Assert.Equal(runs[1][0].X, runs[3][0].X);
            Assert.Equal(runs[1][0].X, runs[5][0].X);
            Assert.Throws<ArgumentOutOfRangeException>(() => layout.SetAlignment((TextAlignment)4, Direction.Ltr));
            Assert.Throws<ArgumentOutOfRangeException>(() => layout.SetAlignment(TextAlignment.Start, (Direction)2));
        });

    /// <summary>
    /// The setter refuses a value outside the enum, and changes nothing then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text, mounted.
    ///
    /// Steps:
    /// - Set the alignment 4; read the leaf's alignment.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/>; the alignment is still Start.
    /// </remarks>
    [Fact]
    public void Setter_OutOfRange_Throws() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Elements.Text("nn"));

            Assert.Throws<ArgumentOutOfRangeException>(() => text.TextAlignment((TextAlignment)4));
            Assert.Equal(TextAlignment.Start, scene.Leaf(text).Alignment);
        });

    /// <summary>
    /// A change of alignment, the frame it asks for, and the caret, the point, and the cluster on the moved lines allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column around a text "nn nnnn" 50 px wide with none of its own; the iteration run four times with the frame each asked
    ///   for.
    ///
    /// Steps:
    /// - 1,000 runs in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, each after the frame the run before asked for: by
    ///   the run's index, even or odd, set the column's alignment to Center or End, then read the caret of 3, hit-test line 1 at 20,
    ///   and find the cluster at (40, 5).
    ///
    /// Expected:
    /// - 0 bytes in every window; at the end the text's alignment is End (index 999 is odd).
    /// </remarks>
    [Fact]
    public void Change_AndTheQueries_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            Element text = default;
            scene.Mount(() => column = Column(text = Elements.Text("nn nnnn").Width(50)));
            TextLeaf leaf = scene.Leaf(text);

            void Iteration(int index)
            {
                _ = column.TextAlignment((index & 1) == 0 ? TextAlignment.Center : TextAlignment.End);
                _ = TextCaret.CaretGeometry(leaf, 3, Affinity.Downstream);
                _ = TextCaret.HitTestText(leaf, 1, 20);
                _ = TextCaret.ClusterAt(leaf, 40, 5);
            }

            for (int i = 0; i < 4; i++)
            {
                scene.Draw();
                Iteration(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => scene.Draw(), Iteration);

            Assert.Equal(TextAlignment.End, leaf.Alignment);
        });

    private static (int Offset, float X) Hit(TextLeaf leaf, int line, float x)
    {
        CaretPosition caret = TextCaret.HitTestText(leaf, line, x);
        return (caret.TextOffset, Round(caret.Rect.X));
    }

    // Whether a node is marked to be laid out: on itself or its subtree, where a leaf laid out alone carries it (Invalidation's
    // TryMarkContentChange).
    private static bool Laid(TextScene scene, Element node)
    {
        DirtyState dirty = scene.Tree.Nodes.GetRef(node.Node).Dirty;
        return ((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) != 0;
    }

    // Whether a text is marked for a change of its text or style, which drops its caches: ChangeKind.Font sets DirtyFlags.Text,
    // which nothing else sets on a leaf whose text stays.
    private static bool Shaped(TextScene scene, Element node) => (scene.Tree.Nodes.GetRef(node.Node).Dirty.SelfDirty & DirtyFlags.Text) != 0;

    private static float Round(float value) => MathF.Round(value, 3);
}
