using System.Numerics;
using XylemUI.Text.LineBreak;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Text.Tests;

// Text cut with an ellipsis (row T17, design §4.13): the graphemes kept and where the ellipsis goes for End, Start, and Middle, the
// lines shown, the hard line breaks joined, the sizes and content widths, the automatic minimum, the inheritance, the trimmed
// state, the caret, the selection, the inline objects, a draw function's text, the argument checks, and the allocations. The text
// is 14 px of the test font: "n" advances 8.54 px, a space 3.136 px, and a line is 20.272 px high. The ellipsis is the test
// font's U+2026 (glyph 472), 1 em and so 14 px wide.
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

            Assert.Equal(new TrimmedText(hiddenStart, hiddenEnd), entry.Trim);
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
            Assert.Equal(new TrimmedText(3, 6), Committed(leaf).Trim);
            Assert.Equal(Round(width), Round(scene.Tree.GetRect(text.Node).Width));
            IntrinsicWidths widths = LayoutEngine.TextIntrinsicWidths(scene.Tree.Text!, leaf);
            Assert.Equal((Round(width), Round(width)), (Round(widths.Min), Round(widths.Max)));
        });

    /// <summary>
    /// A text that ends with a hard line break, on one line at End, hides only the line of no characters after the break: it shows
    /// the first line with no ellipsis and is not trimmed (design §4.1, "Wrapping"). With two lines, both are shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nnn\n" with all the room it wants, trimmed at End on 1 line and on 2 lines, in a column.
    ///
    /// Steps:
    /// - Lay them out; read their glyphs, their lines, and whether they are trimmed.
    ///
    /// Expected:
    /// - On 1 line: one line with no ellipsis, nothing hidden, the leaf not trimmed. On 2 lines: two lines, the second of no characters,
    ///   nothing hidden.
    /// </remarks>
    [Fact]
    public void FinalHardBreak_HidingOnlyTheEmptyLine_IsNotTrimmed() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element one = default;
            Element two = default;
            scene.Mount(() =>
                Column(
                    one = Elements.Text("nnn\n").TextTrimming(TextTrimming.End),
                    two = Elements.Text("nnn\n").TextTrimming(TextTrimming.End, 2)
                )
            );
            scene.Draw();
            TextLeaf leaf = scene.Leaf(one);
            LineBreakEntry entry = Committed(leaf);
            LineBreakEntry both = Committed(scene.Leaf(two));

            Assert.DoesNotContain("…", Shown(leaf, entry), StringComparison.Ordinal);
            Assert.Equal(1, entry.Layout.Lines.Length);
            Assert.False(entry.Trim.Trimmed);
            Assert.False(leaf.IsTrimmed);
            Assert.Equal(2, both.Layout.Lines.Length);
            Assert.False(both.Trim.Trimmed);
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
            Assert.Equal(new TrimmedText(4, 8), entry.Trim);
            Assert.Equal(Round(2 * Line), Round(scene.Tree.GetRect(two.Node).Height));
            Assert.False(Committed(scene.Leaf(three)).Trim.Trimmed);
            Assert.Equal(Round(3 * Line), Round(scene.Tree.GetRect(three.Node).Height));
        });

    /// <summary>
    /// End with more lines, whose hard line breaks hide lines with no width given, counts the ellipsis in its content widths: the
    /// max-content width is the lines shown with the ellipsis after the last, and the min-content width the lines laid at the
    /// longest word's width; a box narrower than the lines cuts the last before the ellipsis to fit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn\nnnnn\nn" trimmed at End on 2 lines, in a row with all the room it wants, and in a row 40 px wide.
    ///
    /// Steps:
    /// - Lay them out; read the content widths, each leaf's width, and its lines.
    ///
    /// Expected:
    /// - The content widths 31.08 ("nn…" at the longest word's 34.16) and 48.16 ("nnnn…"). With all the room: 48.16 wide, the
    ///   lines "nn" and "nnnn…" (the helper shows the break as a space). In 40: 40 wide, the lines "nn" and "nnn…" (39.62); no line
    ///   is wider than its box.
    /// </remarks>
    [Fact]
    public void MoreLines_HiddenByHardBreaks_CountTheEllipsisInTheContentWidths() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element wide = default;
            Element narrow = default;
            scene.Mount(() =>
                Column(
                    Row(wide = Elements.Text("nn\nnnnn\nn").TextTrimming(TextTrimming.End, 2)),
                    Row(narrow = Elements.Text("nn\nnnnn\nn").TextTrimming(TextTrimming.End, 2)).Width(40)
                )
            );
            scene.Draw();
            IntrinsicWidths widths = LayoutEngine.TextIntrinsicWidths(scene.Tree.Text!, scene.Leaf(wide));
            LineBreakEntry all = Committed(scene.Leaf(wide));
            LineBreakEntry cut = Committed(scene.Leaf(narrow));

            Assert.Equal((Round((2 * N) + Ellipsis), Round((4 * N) + Ellipsis)), (Round(widths.Min), Round(widths.Max)));
            Assert.Equal(Round((4 * N) + Ellipsis), Round(scene.Tree.GetRect(wide.Node).Width));
            Assert.Equal("nn nnnn…", Shown(scene.Leaf(wide), all));
            Assert.Equal(Round((4 * N) + Ellipsis), Round(all.Layout.Lines[1].Width));
            Assert.Equal(40f, scene.Tree.GetRect(narrow.Node).Width);
            Assert.Equal("nn nnn…", Shown(scene.Leaf(narrow), cut));
            Assert.Equal(Round((3 * N) + Ellipsis), Round(cut.Layout.Lines[1].Width));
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

            Assert.Equal(1, entry.Layout.Lines.Length);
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
            Assert.Equal(new TrimmedText(0, 4), Committed(scene.Leaf(none)).Trim);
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
            _ = Assert.Throws<ArgumentException>(() => layout.SetTrimming(TextTrimming.Start, 2));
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
            layout.SetTrimming(TextTrimming.End, 1);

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

    /// <summary>
    /// The ellipsis takes the style of the grapheme kept next to it: the last kept for End, the first kept for Start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Texts 50 px wide: "nn" then eight "n" in red, trimmed at End; eight "n" in red then "nn", trimmed at Start.
    ///
    /// Steps:
    /// - Draw them; read the glyph runs drawn.
    ///
    /// Expected:
    /// - The End text draws its 2 plain glyphs, then 2 red glyphs and the ellipsis in one red run; the Start text draws the
    ///   ellipsis and 2 red glyphs in one red run, then its 2 plain glyphs.
    /// </remarks>
    [Fact]
    public void Ellipsis_TakesTheStyleOfTheGraphemeNextToIt() =>
        ui.Invoke(() =>
        {
            Color red = Color.FromRgb(0xFF0000);
            using var scene = new TextScene(_font);
            scene.Mount(() =>
                Column(
                    Elements
                        .Text(
                            (ref w) =>
                            {
                                w.Write("nn".AsSpan());
                                using (w.Style(new SpanStyle(Color: red)))
                                {
                                    w.Write("nnnnnnnn".AsSpan());
                                }
                            }
                        )
                        .Width(50)
                        .TextTrimming(TextTrimming.End),
                    Elements
                        .Text(
                            (ref w) =>
                            {
                                using (w.Style(new SpanStyle(Color: red)))
                                {
                                    w.Write("nnnnnnnn".AsSpan());
                                }

                                w.Write("nn".AsSpan());
                            }
                        )
                        .Width(50)
                        .TextTrimming(TextTrimming.Start)
                )
            );
            scene.Draw();
            List<TextScene.Drawn> runs = scene.Commands().Where(c => c.Tag == CommandTag.GlyphRun).ToList();

            Color plain = runs[0].Color;

            // A run of glyphs is drawn for each style: the ellipsis joins the red glyphs kept next to it.
            Assert.NotEqual(red, plain);
            Assert.Equal([(2, plain), (3, red), (3, red), (2, plain)], runs.Select(c => (c.Glyphs, c.Color)));
        });

    /// <summary>
    /// A font with no ellipsis gives it to the fallback, as any other character it lacks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test app font registered, which holds printable ASCII alone; a text of ten "n" in its family, 50 px wide, trimmed at
    ///   End.
    ///
    /// Steps:
    /// - Lay it out; read the fonts of its runs and of the ellipsis.
    ///
    /// Expected:
    /// - The text is in the app font; the ellipsis in another font, the test font the fallback gives.
    /// </remarks>
    [Fact]
    public void Ellipsis_TheFontLacks_ComesFromTheFallback() =>
        ui.Invoke(() =>
        {
            AppFonts.Add(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Regular.ttf")));
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").FontFamily("XylemUI Test App").Width(50).TextTrimming(TextTrimming.End)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);
            ShapingResult result = leaf.Shaped!.Result!;
            LaidGlyph ellipsis = Committed(leaf).Layout.Glyphs.ToArray().Single(g => result.IsEllipsis(g));

            Assert.False(result.Runs[0].Font.HasGlyph('\u2026'));
            Assert.NotSame(result.Runs[0].Font, result.GlyphRuns[ellipsis.Run].Font);
        });

    /// <summary>
    /// An inline object is one grapheme, kept whole or hidden whole; a hidden one is neither drawn nor hit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Texts of "nn", a red box 30 x 10 that blocks the pointer, and six "n", trimmed at End: 50 px wide (2 "n" and the box, 47.08, leave no room for the
    ///   ellipsis) and 80 px wide.
    ///
    /// Steps:
    /// - Draw them; read the red rectangles drawn; find the nodes at the place of each box.
    ///
    /// Expected:
    /// - The narrow text hides from 2 on and draws one red rectangle, the wide text's at 17.08 within a pixel (put on pixels); the wide text hides from 5 on (it
    ///   keeps the box and two "n", 78.16 with the ellipsis); a point where the hidden box would be does not hit it, and a
    ///   point on the kept box hits that box.
    /// </remarks>
    [Fact]
    public void InlineObject_IsKeptOrHiddenWhole() =>
        ui.Invoke(() =>
        {
            Color red = Color.FromRgb(0xFF0000);
            using var scene = new TextScene(_font);
            Element narrow = default;
            Element wide = default;
            Element hidden = default;
            Element shown = default;
            scene.Mount(() =>
            {
                hidden = Box().Width(30).Height(10).Background(new Paint(red)).BlocksPointer();
                shown = Box().Width(30).Height(10).Background(new Paint(red)).BlocksPointer();
                narrow = Elements.Text(Content(hidden)).Width(50).TextTrimming(TextTrimming.End);
                wide = Elements.Text(Content(shown)).Width(80).TextTrimming(TextTrimming.End);
                return Column(narrow, wide);
            });
            scene.Draw();
            List<TextScene.Drawn> boxes = scene.Commands().Where(c => c.Tag == CommandTag.FillRect && c.Color == red).ToList();

            Assert.Equal(2, Committed(scene.Leaf(narrow)).Trim.HiddenStart);
            Assert.Equal(5, Committed(scene.Leaf(wide)).Trim.HiddenStart);
            Assert.InRange(Assert.Single(boxes).A, (2 * N) - 1, (2 * N) + 1);
            Rect kept = scene.Tree.GetRect(shown.Node);
            Rect wideText = scene.Tree.GetRect(wide.Node);
            Vector2 center = new(wideText.X + kept.X + 15, wideText.Y + kept.Y + 5);
            Assert.Equal(shown.Node, scene.Window.List.HitTestAt(center));
            Assert.NotEqual(hidden.Node, scene.Window.List.HitTestAt(center - new Vector2(0, wideText.Y)));

            static TextBuilder Content(Element box) =>
                (ref w) =>
                {
                    w.Write("nn".AsSpan());
                    w.Inline(box);
                    w.Write("nnnnnn".AsSpan());
                };
        });

    /// <summary>
    /// Joining the lines keeps the spaces around a hard line break and the break's position: the caret before and after the break
    /// is one space apart.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a row, a text "nn \n nn" trimmed at Middle with all the room it wants.
    ///
    /// Steps:
    /// - Lay it out; read its width and the carets of 3 and 4.
    ///
    /// Expected:
    /// - 4 "n" and 3 spaces wide; the caret of 3 at 2 "n" and a space, the caret of 4 one space further.
    /// </remarks>
    [Fact]
    public void Joining_KeepsTheSpacesAroundTheBreak_AndItsPosition() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Row(text = Elements.Text("nn \n nn").TextTrimming(TextTrimming.Middle)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);

            Assert.Equal(Round((4 * N) + (3 * Space)), Round(scene.Tree.GetRect(text.Node).Width));
            Assert.Equal(Round((2 * N) + Space), Round(TextCaret.CaretGeometry(leaf, 3, Affinity.Downstream).Rect.X));
            Assert.Equal(Round((2 * N) + (2 * Space)), Round(TextCaret.CaretGeometry(leaf, 4, Affinity.Downstream).Rect.X));
        });

    /// <summary>
    /// A trimmed line is aligned by its width with the ellipsis, in either direction of the locale; the ellipsis stays at the logical
    /// end of the kept text, as the shaper lays text in its logical order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of ten "n" 50 px wide, trimmed at End, aligned at End, under a locale left to right, then right to left.
    ///
    /// Steps:
    /// - Lay it out; read the caret of 0 and the shown text.
    ///
    /// Expected:
    /// - Left to right: the line at 50 less 48.16; right to left (End is the left): at 0. Both show "nnnn…".
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TrimmedLine_IsAlignedByItsWidth(bool rightToLeft) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font) { UiLocale = rightToLeft ? Locale.Parse("ar") : null };
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(TextTrimming.End).TextAlignment(TextAlignment.End)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);
            float width = (4 * N) + Ellipsis;

            Assert.Equal(Round(rightToLeft ? 0 : 50 - width), Round(TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X));
            Assert.Equal("nnnn…", Shown(leaf, Committed(leaf)));
        });

    /// <summary>
    /// The trimmed state follows the moves of the tree: a trimmed leaf taken out, moved to another parent, or freed; a state moved
    /// to another node; a state whose node is freed or hidden keeps its last value; an equal value is not written again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column holding box A around a trimmed text 50 px wide and an untrimmed box B; states on A and B; an effect that counts
    ///   the reads of A's state.
    ///
    /// Steps:
    /// - Draw; draw again with the width of A's text changed to 40, which keeps it trimmed; move the text from A to B; hide B; show
    ///   B; take the text out and append it to A; remove A, freeing the text.
    ///
    /// Expected:
    /// - A true, B false; the effect not run again by the second draw; after the move A false and B true; B hidden keeps true; B
    ///   shown true; after the text goes back A true and B false; A removed keeps true, and the tree counts no trimmed leaf.
    /// </remarks>
    [Fact]
    public void TrimmedState_FollowsTheMovesOfTheTree() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element a = default;
            Element b = default;
            Element text = default;
            scene.Mount(() =>
                Column(a = Box(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(TextTrimming.End)), b = Box(Elements.Text("nn")))
            );
            var inA = new TextTrimmedState();
            var inB = new TextTrimmedState();
            _ = a.TextTrimmed(inA);
            _ = b.TextTrimmed(inB);
            scene.Draw();
            int runs = 0;
            using var effect = Effect.Create(() =>
            {
                _ = inA.IsTrimmed.Get();
                runs++;
            });

            Assert.Equal((true, false), (inA.IsTrimmed.Get(), inB.IsTrimmed.Get()));
            _ = text.Width(40);
            scene.Draw();
            Assert.Equal(1, runs);

            Move(b.Node);
            Assert.Equal((false, true), (inA.IsTrimmed.Get(), inB.IsTrimmed.Get()));

            LayoutStyle shown = scene.Tree.Nodes.GetRef(b.Node).Layout.Style;
            scene.Tree.SetStyle(b.Node, shown with { Hidden = true });
            scene.Draw();
            Assert.True(inB.IsTrimmed.Get());
            scene.Tree.SetStyle(b.Node, shown);
            scene.Draw();
            Assert.True(inB.IsTrimmed.Get());

            Move(a.Node);
            Assert.Equal((true, false), (inA.IsTrimmed.Get(), inB.IsTrimmed.Get()));

            scene.Tree.Remove(a.Node);
            scene.Draw();
            Assert.True(inA.IsTrimmed.Get());
            Assert.Equal(0, scene.Tree.TrimmedLeaves);

            void Move(NodeHandle to)
            {
                NodeHandle from = scene.Tree.Nodes.GetRef(text.Node).Parent;
                NodeHandle previous = default;
                for (
                    NodeHandle child = scene.Tree.Nodes.GetRef(from).FirstChild;
                    child != text.Node;
                    child = scene.Tree.Nodes.GetRef(child).NextSibling
                )
                {
                    previous = child;
                }

                scene.Tree.DetachAfter(from, previous, text.Node);
                scene.Tree.AppendChild(to, text.Node);
                scene.Draw();
            }
        });

    /// <summary>
    /// A tree with no trimmed leaf does not walk its subtrees when its children change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a state, holding two untrimmed texts.
    ///
    /// Steps:
    /// - Draw; move the first text after the second; draw.
    ///
    /// Expected:
    /// - The state false, and no node walked by the second draw.
    /// </remarks>
    [Fact]
    public void TreeWithNoTrimmedLeaf_WalksNothing_WhenItsChildrenChange() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            Element first = default;
            scene.Mount(() => column = Column(first = Elements.Text("nn"), Elements.Text("nn")));
            var state = new TextTrimmedState();
            _ = column.TextTrimmed(state);
            scene.Draw();
            long walked = scene.Tree.TrimmedNodesWalked;

            scene.Tree.DetachAfter(column.Node, default, first.Node);
            scene.Tree.AppendChild(column.Node, first.Node);
            scene.Draw();

            Assert.False(state.IsTrimmed.Get());
            Assert.Equal(walked, scene.Tree.TrimmedNodesWalked);
        });

    /// <summary>
    /// An inline object the trimming hid is laid out on the ellipsis's rectangle, and goes back to its room when the text fits
    /// again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of "nn", a box 30 x 10, and six "n", 50 px wide and trimmed at End, which hides the box.
    ///
    /// Steps:
    /// - Lay it out; read the box's rectangle; widen the text to 200; lay it out; read the rectangle again.
    ///
    /// Expected:
    /// - Hidden: at 17.08 and 0, 14 wide and one line high, the ellipsis's rectangle. At 200: at 17.08, 30 x 10, as the text places
    ///   an inline object.
    /// </remarks>
    [Fact]
    public void HiddenInlineObject_IsOnTheEllipsis_AndGoesBackWhenTheTextFits() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            Element box = default;
            scene.Mount(() =>
            {
                box = Box().Width(30).Height(10);
                text = Elements
                    .Text(
                        (ref w) =>
                        {
                            w.Write("nn".AsSpan());
                            w.Inline(box);
                            w.Write("nnnnnn".AsSpan());
                        }
                    )
                    .Width(50)
                    .TextTrimming(TextTrimming.End);
                return Column(text);
            });
            scene.Draw();
            Rect hidden = scene.Tree.GetRect(box.Node);

            Assert.Equal((Round(2 * N), 0f, Ellipsis, Round(Line)), (Round(hidden.X), hidden.Y, Round(hidden.Width), Round(hidden.Height)));
            _ = text.Width(200);
            scene.Draw();
            Rect shown = scene.Tree.GetRect(box.Node);
            Assert.False(Committed(scene.Leaf(text)).Trim.Trimmed);
            Assert.Equal((Round(2 * N), 30f, 10f), (Round(shown.X), shown.Width, shown.Height));
        });

    /// <summary>
    /// Start and Middle under a locale right to left keep and hide the same graphemes as left to right, in logical order with the
    /// ellipsis where the text was hidden (design §4.13, "右から左", until row P03), and the line is aligned at the start, the right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Under the locale "ar", a text of ten "n" 50 px wide trimmed at Start or Middle.
    ///
    /// Steps:
    /// - Lay it out; read the shown text, what was hidden, and the line's left edge.
    ///
    /// Expected:
    /// - Start: "…nnnn", hiding 0 to 6; Middle: "nn…nn", hiding 2 to 8. The line, 48.16 wide, starts at 1.84.
    /// </remarks>
    /// <param name="trimming">The side the text is cut at.</param>
    /// <param name="shown">The text shown.</param>
    /// <param name="hiddenStart">The start of the text hidden.</param>
    /// <param name="hiddenEnd">The end of the text hidden.</param>
    [Theory]
    [InlineData(TextTrimming.Start, "…nnnn", 0, 6)]
    [InlineData(TextTrimming.Middle, "nn…nn", 2, 8)]
    public void RightToLeft_StartAndMiddle_CutInLogicalOrder(TextTrimming trimming, string shown, int hiddenStart, int hiddenEnd) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font) { UiLocale = Locale.Parse("ar") };
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(trimming)));
            scene.Draw();
            TextLeaf leaf = scene.Leaf(text);
            LineBreakEntry entry = Committed(leaf);

            Assert.Equal(shown, Shown(leaf, entry));
            Assert.Equal(new TrimmedText(hiddenStart, hiddenEnd), entry.Trim);
            Assert.Equal(Round(50 - ((4 * N) + Ellipsis)), Round(leaf.LineLeft(entry.Layout.Lines[0].Width)));
        });

    /// <summary>
    /// An emoji ZWJ sequence is one grapheme: the text kept is cut at its edges only, also where the advances alone would cut it
    /// inside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The family U+1F468 U+200D U+1F469 U+200D U+1F467, 8 UTF-16 units, which the shaper gives one cluster whose advance falls
    ///   on its first unit:
    ///   - End: "n", the family (1 to 9), "nnnn"; 40 px wide, too narrow for "n", the family, and the ellipsis.
    ///   - Start: "nnnn", the family (4 to 12), "n"; 40 px wide.
    ///   - Middle: "nnnnnnnnn", the family (9 to 17), "n"; 50 px wide, which leaves "nn" before the ellipsis and 18.92 px after it.
    /// - Start measures the text kept after the ellipsis from a cut to the end, so a cut after the family's first unit leaves out
    ///   the family's advance and fits: without the grapheme rule it cuts inside the family (checked by taking the rule out: Start
    ///   hid 0 to 9). End measures the text kept before the ellipsis, which holds the family's advance from its first unit on, and
    ///   Middle lays its two parts out again and gives up a grapheme more while they do not fit, so those two came out the same
    ///   without the rule; their cases check that the family goes whole.
    ///
    /// Steps:
    /// - Lay it out; read what was hidden.
    ///
    /// Expected:
    /// - End hides from 1, the family's start; Start hides to 12, its end; Middle hides 2 to 17, from after "nn" to the family's
    ///   end. Both ends of the hidden text are grapheme boundaries.
    /// </remarks>
    /// <param name="trimming">The side the text is cut at.</param>
    /// <param name="value">The text.</param>
    /// <param name="hiddenStart">The start of the text hidden.</param>
    /// <param name="hiddenEnd">The end of the text hidden.</param>
    [Theory]
    [InlineData(TextTrimming.End, "n\U0001F468\u200D\U0001F469\u200D\U0001F467nnnn", 1, 13)]
    [InlineData(TextTrimming.Start, "nnnn\U0001F468\u200D\U0001F469\u200D\U0001F467n", 0, 12)]
    [InlineData(TextTrimming.Middle, "nnnnnnnnn\U0001F468\u200D\U0001F469\u200D\U0001F467n", 2, 17)]
    public void EmojiSequence_IsHiddenWhole_WhereTheAdvancesWouldCutIt(TextTrimming trimming, string value, int hiddenStart, int hiddenEnd) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text(value).Width(trimming == TextTrimming.Middle ? 50 : 40).TextTrimming(trimming)));
            scene.Draw();
            TrimmedText trim = Committed(scene.Leaf(text)).Trim;

            Assert.Equal(new TrimmedText(hiddenStart, hiddenEnd), trim);
            Assert.True(Unicode.Graphemes.IsBoundary(value, trim.HiddenStart) && Unicode.Graphemes.IsBoundary(value, trim.HiddenEnd));
        });

    /// <summary>
    /// End on 2 and 3 lines shows the hard lines up to the limit and puts the ellipsis after the last when lines are hidden after a
    /// hard break, in a box wide enough for every line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn\nnn\nnn\nnn" 100 px wide, trimmed at End on 2 and on 3 lines.
    ///
    /// Steps:
    /// - Lay them out.
    ///
    /// Expected:
    /// - On 2: two lines, the second "nn…" (31.08), hiding 5 to 11; on 3: three lines, the third "nn…", hiding 8 to 11.
    /// </remarks>
    /// <param name="lines">The most lines shown.</param>
    /// <param name="hiddenStart">The start of the text hidden.</param>
    [Theory]
    [InlineData(2, 5)]
    [InlineData(3, 8)]
    public void MoreLines_AfterAHardBreak_ShowTheEllipsisOnTheLast(int lines, int hiddenStart) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nn\nnn\nnn\nnn").Width(100).TextTrimming(TextTrimming.End, lines)));
            scene.Draw();
            LineBreakEntry entry = Committed(scene.Leaf(text));

            Assert.Equal(lines, entry.Layout.Lines.Length);
            Assert.Equal(Round((2 * N) + Ellipsis), Round(entry.Layout.Lines[lines - 1].Width));
            Assert.Equal(new TrimmedText(hiddenStart, 11), entry.Trim);
            Assert.Equal(Round(lines * Line), Round(scene.Tree.GetRect(text.Node).Height));
        });

    /// <summary>
    /// A draw function's text takes the same table: each side's cut, and End on more lines hidden by hard breaks with all the room
    /// it wants.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Text layouts of ten "n" trimmed at End, Start, and Middle, and of "nn\nnnnn\nn" trimmed at End on 2 lines.
    ///
    /// Steps:
    /// - Lay the first three out at 50, the last with all the room it wants.
    ///
    /// Expected:
    /// - "nnnn…", "…nnnn", and "nn…nn", each 48.16 wide and trimmed; the last 48.16 wide, two lines, "nnnn…" last, trimmed.
    /// </remarks>
    [Fact]
    public void DrawFunctionText_TakesTheSameTable() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            scene.Mount(() => Box());
            var style = new TextStyle(FontRequest.Default, 14, TestFont.Japanese, float.NaN);
            foreach (
                (TextTrimming trimming, string shown) in new[]
                {
                    (TextTrimming.End, "nnnn…"),
                    (TextTrimming.Start, "…nnnn"),
                    (TextTrimming.Middle, "nn…nn"),
                }
            )
            {
                var layout = new TextLayout("nnnnnnnnnn", style);
                layout.SetTrimming(trimming, 1);
                Size size = LayoutEngine.LayOutText(scene.Tree.Text!, layout.Leaf, 50);
                Assert.Equal(
                    (shown, Round((4 * N) + Ellipsis), true),
                    (Shown(layout.Leaf, Committed(layout.Leaf)), Round(size.Width), layout.IsTrimmed)
                );
            }

            var lines = new TextLayout("nn\nnnnn\nn", style);
            lines.SetTrimming(TextTrimming.End, 2);
            Size all = LayoutEngine.LayOutText(scene.Tree.Text!, lines.Leaf, float.PositiveInfinity);
            LineBreakEntry entry = Committed(lines.Leaf);
            Assert.Equal((Round((4 * N) + Ellipsis), 2, true), (Round(all.Width), entry.Layout.Lines.Length, lines.IsTrimmed));
            Assert.Equal(Round((4 * N) + Ellipsis), Round(entry.Layout.Lines[1].Width));
        });

    /// <summary>
    /// A state on an ancestor that stays turns false when the trimmed leaf under it is freed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a state, holding a box around a text of ten "n" 50 px wide trimmed at End, and a text "nn".
    ///
    /// Steps:
    /// - Draw; remove the box, freeing the trimmed text; draw.
    ///
    /// Expected:
    /// - True, then false.
    /// </remarks>
    [Fact]
    public void TrimmedState_OfAnAncestorThatStays_TurnsFalse_WhenTheTrimmedLeafIsFreed() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            Element box = default;
            scene.Mount(() => column = Column(box = Box(Elements.Text("nnnnnnnnnn").Width(50).TextTrimming(TextTrimming.End)), Elements.Text("nn")));
            var state = new TextTrimmedState();
            _ = column.TextTrimmed(state);
            scene.Draw();
            bool before = state.IsTrimmed.Get();

            scene.Tree.Remove(box.Node);
            scene.Draw();

            Assert.Equal((true, false), (before, state.IsTrimmed.Get()));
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
