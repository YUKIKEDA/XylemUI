using XylemUI.Text.LineBreak;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// Text cut with an ellipsis (row T17, design §4.13): the graphemes kept and where the ellipsis goes for End, Start, and Middle, the
// lines shown, the hard line breaks joined, the sizes and content widths, the automatic minimum, the inheritance, the trimmed
// state, the caret, the selection, the inline objects, a draw function's text, the argument checks, and the allocations. The text
// is 14 px of the test font: "n" advances 8.54 px, a space 3.136 px, and a line is 20.272 px high. The test font has no U+2026,
// and its fallback in the tests is the test font again, so the ellipsis is its .notdef, 14 px wide.
[Collection(UiThreadGroup.Name)]
public sealed class TextTrimmingTests(UiThreadFixture ui) : IDisposable
{
    private const float N = 0.61f * 14;
    private const float Space = 0.224f * 14;
    private const float Ellipsis = 14;
    private const float Line = 1.448f * 14;
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A text too wide for its box keeps the graphemes that fit with the ellipsis: from its start for End, its end for Start, and
    /// two thirds of the room before the ellipsis and the rest after it for Middle. The ellipsis's cluster is the grapheme kept next
    /// to it, and its run is one after the text's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of ten "n" 50 px wide, trimmed at the given side.
    ///
    /// Steps:
    /// - Lay it out; read the committed line's glyphs and what was hidden.
    ///
    /// Expected:
    /// - Four "n" and the ellipsis (48.16 px) for End and Start, hiding 4 to 10 and 0 to 6; for Middle, the room 36 gives the part
    ///   before ⌊24⌋, two "n", and the 18.92 left after it two "n", hiding 2 to 8. The leaf is 50 wide and one line high.
    /// </remarks>
    [Theory]
    [InlineData(TextTrimming.End, "nnnn…", 4, 10)]
    [InlineData(TextTrimming.Start, "…nnnn", 0, 6)]
    [InlineData(TextTrimming.Middle, "nn…nn", 2, 8)]
    public void TooWide_KeepsTheGraphemesThatFit_WithTheEllipsis(TextTrimming trimming, string shown, int hiddenStart, int hiddenEnd) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(trimming)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);
            LineBreakEntry entry = Committed(leaf);

            Assert.Equal(new TrimmedText(true, hiddenStart, hiddenEnd), entry.Trim);
            Assert.Equal(shown, Shown(leaf, entry));
            Assert.Equal(Round((4 * N) + Ellipsis), Round(entry.Layout.Lines[0].Width));
            Assert.Equal((50f, Round(Line)), (scene.Tree.GetRect(text.Node).Width, Round(scene.Tree.GetRect(text.Node).Height)));
            Assert.True(leaf.IsTrimmed);
        });

    /// <summary>
    /// A text that fits is not trimmed: no ellipsis, and the trimmed bit stays clear.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nnnn" 50 px wide, at each side.
    ///
    /// Steps:
    /// - Lay it out.
    ///
    /// Expected:
    /// - Its four glyphs, nothing hidden, and the leaf not trimmed.
    /// </remarks>
    [Theory]
    [InlineData(TextTrimming.End)]
    [InlineData(TextTrimming.Start)]
    [InlineData(TextTrimming.Middle)]
    public void Fits_IsNotTrimmed(TextTrimming trimming) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnn").Width(50).TextTrimming(trimming)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);

            Assert.Equal("nnnn", Shown(leaf, Committed(leaf)));
            Assert.False(Committed(leaf).Trim.Trimmed);
            Assert.False(leaf.IsTrimmed);
        });

    /// <summary>
    /// One line of End does not wrap: the first line the hard line breaks make is shown, with the ellipsis after it when lines are
    /// hidden after it, even where it fits; its spaces before the ellipsis stay, its hard line break does not. Its content widths
    /// are both that line with the ellipsis.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn \nnn" with all the room it wants, trimmed at End, in a row.
    ///
    /// Steps:
    /// - Lay it out; read its glyphs, its width, and its content widths.
    ///
    /// Expected:
    /// - "nn " and the ellipsis, hiding 3 to 6; 2 "n", a space, and the ellipsis wide, which is both content widths.
    /// </remarks>
    [Fact]
    public void OneLine_ShowsTheFirstLine_AndTheEllipsisForTheHiddenLines() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Row(text = Elements.Text("nn \nnn").TextTrimming(TextTrimming.End)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);
            float width = (2 * N) + Space + Ellipsis;

            Assert.Equal("nn …", Shown(leaf, Committed(leaf)));
            Assert.Equal(new TrimmedText(true, 3, 6), Committed(leaf).Trim);
            Assert.Equal(Round(width), Round(scene.Tree.GetRect(text.Node).Width));
            IntrinsicWidths widths = LayoutEngine.TextIntrinsicWidths(scene.Tree.Text!, leaf);
            Assert.Equal((Round(width), Round(width)), (Round(widths.Min), Round(widths.Max)));
        });

    /// <summary>
    /// End with more lines wraps, shows the lines up to the limit, and cuts the last before the ellipsis when lines are hidden
    /// after it; the lines before it stay whole. Lines that fit the limit are not trimmed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn nn nn" 30 px wide, which wraps into three lines of "nn", trimmed at End on 2 and on 3 lines.
    ///
    /// Steps:
    /// - Lay them out.
    ///
    /// Expected:
    /// - On 2 lines: "nn " then "nn…"... the second line keeps "n" and the ellipsis (8.54 + 14 ≤ 30), and the leaf is two lines
    ///   high; on 3 lines nothing is hidden and the leaf is three lines high.
    /// </remarks>
    [Fact]
    public void MoreLines_CutTheLastLineShown() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element two = default;
            Element three = default;
            scene.Mount(() =>
                Column(
                    two = Elements.Text("nn nn nn").Width(30).TextTrimming(TextTrimming.End, 2),
                    three = Elements.Text("nn nn nn").Width(30).TextTrimming(TextTrimming.End, 3)
                )
            );
            scene.Draw();
            LineBreakEntry entry = Committed(scene.Leaf(two));

            Assert.Equal(2, entry.Layout.Lines.Length);
            Assert.Equal("nn n…", Shown(scene.Leaf(two), entry));
            Assert.Equal(new TrimmedText(true, 4, 8), entry.Trim);
            Assert.Equal(Round(2 * Line), Round(scene.Tree.GetRect(two.Node).Height));
            Assert.False(Committed(scene.Leaf(three)).Trim.Trimmed);
            Assert.Equal(Round(3 * Line), Round(scene.Tree.GetRect(three.Node).Height));
        });

    /// <summary>
    /// Start and Middle join the text into one line: each run of hard line breaks takes one space's advance, a CR LF one break, and
    /// the glyphs of the breaks are the space; the joined line's width is both content widths, and a joined line that fits shows
    /// no ellipsis. Start keeps the end of the last paragraph.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a row, a text "nn\r\n\nnn" trimmed at Start with all the room it wants; a text "nn\nnn\nnnnn" 50 px wide trimmed at
    ///   Start.
    ///
    /// Steps:
    /// - Lay them out.
    ///
    /// Expected:
    /// - The first is one line, 4 "n" and a space wide, not trimmed, its three breaks the space glyph with one advance; the second
    ///   is "…nnnn", the end of its last paragraph.
    /// </remarks>
    [Fact]
    public void StartAndMiddle_JoinTheHardLineBreaks_IntoOneSpace() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element joined = default;
            Element cut = default;
            scene.Mount(() =>
                Column(
                    Row(joined = Elements.Text("nn\r\n\nnn").TextTrimming(TextTrimming.Start)),
                    cut = Elements.Text("nn\nnn\nnnnn").Width(50).TextTrimming(TextTrimming.Start)
                )
            );
            scene.Draw();
            LineBreakEntry entry = Committed(scene.Leaf(joined));
            ReadOnlySpan<LaidGlyph> glyphs = entry.Layout.Glyphs;

            Assert.Single(entry.Layout.Lines.ToArray());
            Assert.False(entry.Trim.Trimmed);
            Assert.Equal(Round((4 * N) + Space), Round(scene.Tree.GetRect(joined.Node).Width));
            float breaks = 0;
            foreach (LaidGlyph glyph in glyphs)
            {
                if (glyph.Cluster is >= 2 and < 5)
                {
                    breaks += glyph.Advance;
                }
            }

            Assert.Equal(Round(Space), Round(breaks));
            Assert.Equal("…nnnn", Shown(scene.Leaf(cut), Committed(scene.Leaf(cut))));
        });

    /// <summary>
    /// A width narrower than the ellipsis draws nothing; one that holds the ellipsis and no grapheme draws the ellipsis alone. Both
    /// are trimmed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nnnn" trimmed at End, 10 px and 20 px wide.
    ///
    /// Steps:
    /// - Lay them out.
    ///
    /// Expected:
    /// - No glyph at 10, hiding all of it; the ellipsis alone at 20; both trimmed.
    /// </remarks>
    [Fact]
    public void Narrow_DrawsTheEllipsisAlone_OrNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element none = default;
            Element alone = default;
            scene.Mount(() =>
                Column(
                    none = Elements.Text("nnnn").Width(10).TextTrimming(TextTrimming.End),
                    alone = Elements.Text("nnnn").Width(20).TextTrimming(TextTrimming.End)
                )
            );
            scene.Draw();

            Assert.Equal(0, Committed(scene.Leaf(none)).Layout.Lines[0].GlyphCount);
            Assert.Equal(new TrimmedText(true, 0, 4), Committed(scene.Leaf(none)).Trim);
            Assert.Equal("…", Shown(scene.Leaf(alone), Committed(scene.Leaf(alone))));
            Assert.True(scene.Leaf(none).IsTrimmed && scene.Leaf(alone).IsTrimmed);
        });

    /// <summary>
    /// The graphemes kept are whole: a base and its combining mark go together.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of "n" and "e" with U+0301, five times, trimmed at End, 50 px wide.
    ///
    /// Steps:
    /// - Lay it out.
    ///
    /// Expected:
    /// - The hidden text starts at a grapheme boundary: never between an "e" and its mark.
    /// </remarks>
    [Fact]
    public void Cut_KeepsWholeGraphemes() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            string value = string.Concat(Enumerable.Repeat("ne\u0301", 5));
            scene.Mount(() => Column(text = Elements.Text(value).Width(50).TextTrimming(TextTrimming.End)));
            scene.Draw();
            int hidden = Committed(scene.Leaf(text)).Trim.HiddenStart;

            Assert.True(hidden > 0 && hidden < value.Length);
            Assert.True(Unicode.Graphemes.IsBoundary(value, hidden));
        });

    /// <summary>
    /// A trimmed text's automatic minimum width in a row and a grid is 0, so it shrinks to the room left; the box around it keeps
    /// its own automatic minimum, the text's min-content width, and does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Rows 50 px wide holding a text of ten "n": trimmed, untrimmed, and trimmed inside a box; a grid of one auto column 50 px
    ///   wide holding the trimmed text.
    ///
    /// Steps:
    /// - Lay them out.
    ///
    /// Expected:
    /// - The trimmed text is 50 wide in the row and in the grid; the untrimmed one and the box keep 85.4.
    /// </remarks>
    [Fact]
    public void AutomaticMinimum_IsZero_ForTheTrimmedTextAlone() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element trimmed = default;
            Element plain = default;
            Element box = default;
            Element cell = default;
            scene.Mount(() =>
                Column(
                    Row(trimmed = Elements.Text("nnnnnnnnnn").TextTrimming(TextTrimming.End)).Width(50),
                    Row(plain = Elements.Text("nnnnnnnnnn")).Width(50),
                    Row(box = Box(Elements.Text("nnnnnnnnnn").TextTrimming(TextTrimming.End))).Width(50),
                    Grid([Track.Auto], [], cell = Elements.Text("nnnnnnnnnn").TextTrimming(TextTrimming.End)).Width(50)
                )
            );
            scene.Draw();

            Assert.Equal(50f, scene.Tree.GetRect(trimmed.Node).Width);
            Assert.Equal(Round(10 * N), Round(scene.Tree.GetRect(plain.Node).Width));
            Assert.Equal(Round(10 * N), Round(scene.Tree.GetRect(box.Node).Width));
            Assert.Equal(50f, scene.Tree.GetRect(cell.Node).Width);
        });

    /// <summary>
    /// The trimming and the most lines are inherited as one value: the leaf's own first, then the nearest container's, then none.
    /// A change marks the leaf's layout and keeps its text shaped once; the same value again marks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column trimmed at Middle around a box trimmed at End on 2 lines around a text, and a text of its own at None.
    ///
    /// Steps:
    /// - Read the leaves' trimming; set the box's to Start; set it to Start again.
    ///
    /// Expected:
    /// - (End, 2) and (None, 1); after the change (Start, 1), the leaf marked for layout with its shaped text still valid; the
    ///   same value again leaves it unmarked.
    /// </remarks>
    [Fact]
    public void Trimming_IsInheritedWhole_AndAChangeKeepsTheShapedText() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element box = default;
            Element inner = default;
            Element own = default;
            scene.Mount(() =>
                Column(
                        box = Box(inner = Elements.Text("nnnnnnnnnn")).TextTrimming(TextTrimming.End, 2),
                        own = Elements.Text("nn").TextTrimming(TextTrimming.None)
                    )
                    .TextTrimming(TextTrimming.Middle)
            );
            scene.Draw();
            TextLeaf leaf = scene.Leaf(inner);

            Assert.Equal((TextTrimming.End, 2), (leaf.Trimming, leaf.TrimLines));
            Assert.Equal((TextTrimming.None, 1), (scene.Leaf(own).Trimming, scene.Leaf(own).TrimLines));
            _ = box.TextTrimming(TextTrimming.Start);
            Assert.Equal((TextTrimming.Start, 1), (leaf.Trimming, leaf.TrimLines));
            Assert.True(Laid(scene, inner));
            Assert.True(leaf.Shaped!.Valid);
            scene.Draw();
            _ = box.TextTrimming(TextTrimming.Start);
            Assert.False(Laid(scene, inner));
        });

    /// <summary>
    /// The arguments are checked at the call: a value out of the enum and fewer than 1 line are out of range, and more than one line
    /// at Start or Middle is not an argument the trimming takes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text.
    ///
    /// Steps:
    /// - Call TextTrimming with (End, 0), ((TextTrimming)4, 1), (Start, 2), and (Middle, 2); call TextLayout.SetTrimming with
    ///   (Start, 2).
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException, ArgumentOutOfRangeException, ArgumentException, ArgumentException, ArgumentException.
    /// </remarks>
    [Fact]
    public void Arguments_AreCheckedAtTheCall() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Elements.Text("nn"));

            _ = Assert.Throws<ArgumentOutOfRangeException>(() => text.TextTrimming(TextTrimming.End, 0));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => text.TextTrimming((TextTrimming)4));
            _ = Assert.Throws<ArgumentException>(() => text.TextTrimming(TextTrimming.Start, 2));
            _ = Assert.Throws<ArgumentException>(() => text.TextTrimming(TextTrimming.Middle, 2));
            var layout = new TextLayout("nn", new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN));
            _ = Assert.Throws<ArgumentException>(() => layout.SetTrimming(TextTrimming.Start, 2, Direction.Ltr));
        });

    /// <summary>
    /// The trimmed state says whether a text leaf of its node's subtree was trimmed, a hidden subtree left out; it changes with the
    /// width, is written at once when attached to a laid-out node, moves with its node, and keeps its last value when detached. A
    /// frame with no change walks no node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column holding a box 50 px wide around a text of ten "n" trimmed at End, and a text "nn".
    ///
    /// Steps:
    /// - Attach a state to the column after the first layout; draw again with nothing changed; widen the box to 100; narrow it to
    ///   50 again; hide the box; show it; move the state to the "nn" text; free the column's tree.
    ///
    /// Expected:
    /// - True at once; no node walked by the frame with no change; false at 100, true at 50; false hidden, true shown; false on the
    ///   "nn" text; the last value kept, and no trimmed leaf counted, once the tree is gone.
    /// </remarks>
    [Fact]
    public void TrimmedState_FollowsTheSubtree() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            Element box = default;
            Element other = default;
            scene.Mount(() =>
                column = Column(box = Box(Elements.Text("nnnnnnnnnn").TextTrimming(TextTrimming.End)).Width(50), other = Elements.Text("nn"))
            );
            scene.Draw();
            var state = new TextTrimmedState();
            _ = column.TextTrimmed(state);

            Assert.True(state.IsTrimmed.Get());
            long walked = scene.Tree.TrimmedNodesWalked;
            scene.Draw();
            Assert.Equal(walked, scene.Tree.TrimmedNodesWalked);

            _ = box.Width(100);
            scene.Draw();
            Assert.False(state.IsTrimmed.Get());
            _ = box.Width(50);
            scene.Draw();
            Assert.True(state.IsTrimmed.Get());

            LayoutStyle shown = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
            scene.Tree.SetStyle(box.Node, shown with { Hidden = true });
            scene.Draw();
            Assert.False(state.IsTrimmed.Get());
            scene.Tree.SetStyle(box.Node, shown);
            scene.Draw();
            Assert.True(state.IsTrimmed.Get());

            _ = other.TextTrimmed(state);
            Assert.False(state.IsTrimmed.Get());
            _ = column.TextTrimmed(state);
            Assert.True(state.IsTrimmed.Get());
            Assert.Equal(1, scene.Tree.TrimmedLeaves);
        });

    /// <summary>
    /// The ellipsis stands for the text it hid: a point on its first half is the hidden text's start and on its second half its end,
    /// a position inside it is at the ellipsis's start downstream and its end upstream, and the cluster under it is the hidden
    /// text's start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of ten "n" 50 px wide, trimmed at Middle ("nn…nn", hiding 2 to 8).
    ///
    /// Steps:
    /// - Hit-test line 0 at 20 and at 30; read the caret of 5 downstream and upstream; find the cluster at (25, 5).
    ///
    /// Expected:
    /// - 2 and 8; 17.08 and 31.08; 2.
    /// </remarks>
    [Fact]
    public void Ellipsis_StandsForTheHiddenText_InTheCaretAndThePoint() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(TextTrimming.Middle)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);

            Assert.Equal(2, TextCaret.HitTestText(leaf, 0, 20).TextOffset);
            Assert.Equal(8, TextCaret.HitTestText(leaf, 0, 30).TextOffset);
            Assert.Equal(Round(2 * N), Round(TextCaret.CaretGeometry(leaf, 5, Affinity.Downstream).Rect.X));
            Assert.Equal(Round((2 * N) + Ellipsis), Round(TextCaret.CaretGeometry(leaf, 5, Affinity.Upstream).Rect.X));
            Assert.Equal(2, TextCaret.ClusterAt(leaf, 25, 5));
        });

    /// <summary>
    /// A selection of the hidden text alone draws its background behind the ellipsis.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of ten "n" 50 px wide, trimmed at End ("nnnn…").
    ///
    /// Steps:
    /// - Select 6 to 8, inside the hidden text; draw.
    ///
    /// Expected:
    /// - One background rectangle, at 34.16 and 14 wide within a pixel.
    /// </remarks>
    [Fact]
    public void Selection_OfTheHiddenText_IsDrawnBehindTheEllipsis() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(TextTrimming.End)));
            scene.Draw();
            scene.Tree.SetTextSelection(text.Node, 6, 8, Color.FromRgb(0x0000FF), null);
            scene.Draw();
            TextScene.Drawn background = Assert.Single(scene.Commands(), c => c.Tag == CommandTag.FillRect && c.Color == Color.FromRgb(0x0000FF));

            // The rectangle is put on pixels, as a line's selection is.
            Assert.InRange(background.A, (4 * N) - 1, (4 * N) + 1);
            Assert.InRange(background.C, Ellipsis - 1, Ellipsis + 1);
        });

    /// <summary>
    /// A draw function's text is trimmed at the width given to its layout, and says whether it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text layout of ten "n" trimmed at End.
    ///
    /// Steps:
    /// - Lay it out at 50, then with all the room it wants.
    ///
    /// Expected:
    /// - 48.16 wide and trimmed; 85.4 wide and not trimmed.
    /// </remarks>
    [Fact]
    public void DrawFunctionText_IsTrimmedAtItsWidth() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            scene.Mount(() => Box());
            var layout = new TextLayout("nnnnnnnnnn", new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN));
            layout.SetTrimming(TextTrimming.End, 1, Direction.Ltr);

            Size narrow = LayoutEngine.LayOutText(scene.Tree.Text!, layout.Leaf, 50);
            Assert.Equal((Round((4 * N) + Ellipsis), true), (Round(narrow.Width), layout.IsTrimmed));
            Size wide = LayoutEngine.LayOutText(scene.Tree.Text!, layout.Leaf, float.PositiveInfinity);
            Assert.Equal((Round(10 * N), false), (Round(wide.Width), layout.IsTrimmed));
        });

    /// <summary>
    /// Resizing a trimmed text, reading its caret, and finding the cluster under a point allocate nothing once its widths are kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column around a text of ten "n" trimmed at Middle, its width toggled between 50 and 60; the iteration run four times
    ///   with the frame each asked for.
    ///
    /// Steps:
    /// - 1,000 runs in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, each after the frame the run before asked for: set
    ///   the width by the index's parity, read the caret of 5, hit-test line 0 at 20, and find the cluster at (25, 5).
    ///
    /// Expected:
    /// - 0 bytes in every window; the text trimmed at the end.
    /// </remarks>
    [Fact]
    public void Resize_AndTheQueries_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(TextTrimming.Middle)));
            TextLeaf leaf = scene.Leaf(text);
            LayoutStyle narrow = scene.Tree.Nodes.GetRef(text.Node).Layout.Style;
            LayoutStyle wide = narrow with { Width = Length.Px(60) };

            void Iteration(int index)
            {
                scene.Tree.SetStyle(text.Node, (index & 1) == 0 ? wide : narrow);
                _ = TextCaret.CaretGeometry(leaf, 5, Affinity.Downstream);
                _ = TextCaret.HitTestText(leaf, 0, 20);
                _ = TextCaret.ClusterAt(leaf, 25, 5);
            }

            for (int i = 0; i < 4; i++)
            {
                scene.Draw();
                Iteration(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => scene.Draw(), Iteration);

            Assert.True(leaf.IsTrimmed);
        });

    private static LineBreakEntry Committed(TextLeaf leaf) => leaf.LineBreaks![leaf.LineBreaks.Committed];

    // The text a committed entry shows: the text of each glyph's cluster, the ellipsis as "…", and a cluster's glyphs once.
    private static string Shown(TextLeaf leaf, LineBreakEntry entry)
    {
        ShapingResult result = leaf.Shaped!.Result!;
        var text = new System.Text.StringBuilder();
        int last = -1;
        foreach (LaidGlyph glyph in entry.Layout.Glyphs)
        {
            if (result.IsEllipsis(glyph))
            {
                _ = text.Append('…');
                last = -1;
                continue;
            }

            if (glyph.Cluster != last)
            {
                char c = leaf.Text[glyph.Cluster];
                _ = text.Append(c is '\n' or '\r' ? ' ' : c);
                last = glyph.Cluster;
            }
        }

        return text.ToString();
    }

    private static bool Laid(TextScene scene, Element node)
    {
        DirtyState dirty = scene.Tree.Nodes.GetRef(node.Node).Dirty;
        return ((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) != 0;
    }

    private static float Round(float value) => MathF.Round(value, 3);
}
