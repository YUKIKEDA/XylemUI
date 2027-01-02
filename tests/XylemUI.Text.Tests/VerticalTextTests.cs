using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text.LineBreak;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The lines of a vertical text leaf (row P03c2, design §4.16, "行" and "寝かせた字の描画"): the size, the breaks at the height, the
// places of the lines and the glyphs, the vhal spacing, the marks of a font without vert, the ellipsis, the inline objects, the
// shadows, the glyph atlas, and the allocations. The values of the fonts are read from their tables with a reader of its own, not with
// HarfBuzz. The vertical test font at 20 px: a full-width character advances 20 px down its line; its vertical origin is 17.6 px
// (880 units) above its baseline, and that of 日 19 px (950); a line is 28.96 px wide (1,160 + 288 units), with its center 14.48 px
// from each side. Lying on its side, a character has its baseline 8.72 px ((1,160 − 288) / 2 units) left of the center. The test
// rasterizer draws a glyph of 20 px as a square of 16, 1 px right of its pen and standing on its baseline.
[Collection(UiThreadGroup.Name)]
public sealed class VerticalTextTests(UiThreadFixture ui) : IDisposable
{
    private const float Em = 20;
    private const float Across = 28.96f;
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);
    private readonly Font _font = Open("XylemUITestVertical.ttf");

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A vertical leaf is as wide as its lines are high and as high as its longest line, and it has no baseline.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "日本語\n日" in a row that does not stretch it.
    ///
    /// Steps:
    /// - Lay it out with horizontal lines, then right to left, then left to right, then with horizontal lines.
    ///
    /// Expected:
    /// - 60 × 57.92 with horizontal lines, both times; 57.92 × 60 with vertical ones.
    /// </remarks>
    [Fact]
    public void Size_IsSwapped() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Row(text = Large("日本語\n日")).AlignItems(XylemUI.AlignItems.Start));
            var sizes = new List<(float, float)>();
            WritingMode[] modes = [WritingMode.HorizontalTb, WritingMode.VerticalRl, WritingMode.VerticalLr, WritingMode.HorizontalTb];
            foreach (WritingMode mode in modes)
            {
                Turn(scene, text, mode);
                Rect rect = scene.Tree.GetRect(text.Node);
                sizes.Add((Round(rect.Width), Round(rect.Height)));
            }

            Assert.Equal([(60, 57.92f), (57.92f, 60), (57.92f, 60), (60, 57.92f)], sizes);
        });

    /// <summary>
    /// A vertical text breaks at its height where the same text with horizontal lines breaks at that width, the kinsoku rules and the
    /// halved marks included: vhal takes off a mark's advance down the line what halt takes off its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text whose every character is an em wide and high, with marks next to each other and marks at the ends of lines, and no
    ///   kana, which the font kerns otherwise down (vkrn) than across (kern).
    ///
    /// Steps:
    /// - For each length from 40 to 260 px in steps of 10, lay it out with horizontal lines that wide and with vertical lines that
    ///   high; read the lines' starts, ends, and widths.
    ///
    /// Expected:
    /// - The same lines; at 260 px, the text with pairs of marks has a line shorter than its characters, and the other one none.
    /// </remarks>
    [Theory]
    [InlineData("「日本」「語」、（東京）。首都日本語動東。")]
    [InlineData("日本語動東京首都、東京首都日本語動東京。日本")]
    public void Breaks_AreThoseOfHorizontalText(string content) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element across = default;
            Element down = default;
            scene.Mount(() => Row(across = Large(content), down = Large(content)).AlignItems(XylemUI.AlignItems.Start));
            Turn(scene, down, WritingMode.VerticalRl);
            for (int length = 40; length <= 260; length += 10)
            {
                _ = across.Width(length);
                _ = down.Height(length);
                scene.Draw();

                Assert.Equal(LinesOf(scene.Leaf(across)), LinesOf(scene.Leaf(down)));
            }

            Assert.Equal(content[0] == '「', LinesOf(scene.Leaf(down)).Any(line => line.Width < (line.End - line.Start) * Em));
        });

    /// <summary>
    /// An open bracket halved by vhal is drawn half an em higher, so that its ink is at the start of the room it keeps.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "」「", whose marks are glyphs 297 and 296 by vert; vhal gives 296 a y placement of +500 and an advance of −500, and
    ///   297 an advance of −500 (GPOS).
    ///
    /// Steps:
    /// - Lay it out in vertical lines; read the glyphs' advances and offsets down the line.
    ///
    /// Expected:
    /// - Of the two marks that meet, one half an em is taken: the line is 30 px. The open bracket's place down the line is 17.6 less
    ///   the 10 px of its halved side when it is the one that is halved, and the close mark's 17.6.
    /// </remarks>
    [Fact]
    public void OpenBracket_IsHalvedAtItsTop() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Row(text = Large("」「")).AlignItems(XylemUI.AlignItems.Start));
            Turn(scene, text, WritingMode.VerticalRl);
            LaidGlyph[] glyphs = Glyphs(scene.Leaf(text));

            Assert.Equal([297u, 296u], glyphs.Select(glyph => glyph.GlyphId));
            Assert.Equal(30, Round(glyphs.Sum(glyph => glyph.Advance)));
            foreach (LaidGlyph glyph in glyphs)
            {
                float placed = glyph is { GlyphId: 296, Advance: < 15 } ? 7.6f : 17.6f;
                Assert.Equal(placed, Round(glyph.OffsetX));
            }
        });

    /// <summary>
    /// Each glyph is in its place on the screen: the lines stack from the right or from the left, an upright glyph hangs from its
    /// vertical origin (VORG) with its middle on the line's center, and a sideways one is turned, takes vrtr, and has its baseline
    /// left of the center.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "日本A\n日" in a box of 100 × 200 px at (0, 0).
    ///
    /// Steps:
    /// - Draw it with lines from right to left and from left to right; read the glyphs the atlas was asked for and their quads.
    ///
    /// Expected:
    /// - Right to left, the first line's center is at 100 − 14.48 = 85.52, so its upright pens are at 75.52: pixel 75 and a half; 日
    ///   hangs at 19 and 本 at 20 + 17.6. A is B (glyph 35) by vrtr, turned, on its baseline at x 85.52 − 8.72 = 76.8 and y 40. The
    ///   second line's pen is 28.96 to the left: 46.56, pixel 46 and a half.
    /// - Left to right, the centers are at 14.48 and 43.44: the pens at 4.48 and 33.44, both at a half, and the baseline of B at 5.76.
    /// </remarks>
    [Theory]
    [InlineData(WritingMode.VerticalRl, 75, 77, 46)]
    [InlineData(WritingMode.VerticalLr, 4, 6, 33)]
    internal void Glyphs_AreInTheirPlaces(WritingMode mode, int first, int sideways, int second) =>
        ui.Invoke(() =>
        {
            var rasterizer = new TestRasterizer();
            using var atlas = new GlyphAtlas(rasterizer);
            using var scene = new TextScene(_font, atlas);
            Element text = default;
            scene.Mount(() => text = Large("日本A\n日").Width(100).Height(200));
            rasterizer.Measured.Clear();
            Turn(scene, text, mode);

            (int, int)[] quads = [.. Quads(scene).Select(quad => (quad.X, quad.Y))];
            Assert.Equal([(first + 1, 19 - 16), (first + 1, 38 - 16), (sideways + 1, 40 - 16), (second + 1, 19 - 16)], quads);
            GlyphKey turned = Assert.Single(rasterizer.Measured, key => key.Sideways && key.GlyphId != TestRasterizer.Space);
            Assert.Equal((35u, 0), (turned.GlyphId, turned.SubpixelX));
        });

    /// <summary>
    /// The alignment places the lines at the top, in the middle, or at the bottom, and a right to left paragraph turns Start and End
    /// over.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "日" of each alignment in a box of 100 × 200 px with a padding of 10, under no locale and under "ar".
    ///
    /// Steps:
    /// - Draw it in vertical lines; read the quad's place.
    ///
    /// Expected:
    /// - The line starts at the top of the content box (10), in its middle (10 + 80), or 20 px above its bottom (170); 日 hangs 19 px
    ///   below, and its quad is 16 px high. Across, its pen is at 90 − 14.48 − 10 = 65.52.
    /// </remarks>
    [Theory]
    [InlineData(TextAlignment.Start, false, 10)]
    [InlineData(TextAlignment.Center, false, 90)]
    [InlineData(TextAlignment.End, false, 170)]
    [InlineData(TextAlignment.Start, true, 170)]
    [InlineData(TextAlignment.Center, true, 90)]
    [InlineData(TextAlignment.End, true, 10)]
    public void Alignment_IsDownTheLine(TextAlignment alignment, bool rightToLeft, int top) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font) { UiLocale = rightToLeft ? Locale.Parse("ar") : null };
            Element text = default;
            scene.Mount(() => text = Large("日").Width(100).Height(200).Padding(10).TextAlignment(alignment));
            Turn(scene, text, WritingMode.VerticalRl);

            GlyphInstance quad = Assert.Single(Quads(scene));
            Assert.Equal((66, top + 19 - 16), (quad.X, quad.Y));
        });

    /// <summary>
    /// 、 and 。 of a font without vert move half an em to the right and up, from the lower left of their cell to the upper right;
    /// other marks stay (design §4.16, "vert の無い書体の約物").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font, whose vert is not applied (the feature is off), with its vmtx and with the tag of its vmtx renamed.
    ///   、 has a top side bearing of 656 and a box of y −56 to 224, 。 of 636 and y −61 to 244, and ・ of 394 and y 274 to 486: each
    ///   has its vertical origin 880 above its baseline.
    ///
    /// Steps:
    /// - Shape each mark upright in the coordinates of its line.
    ///
    /// Expected:
    /// - With vmtx, the baselines are 880 down and the pens 500 to the left of the center; the two marks' are 380 down and on the
    ///   center. Without vmtx, the two marks' baselines are the ascent of 1,160 less 500 down.
    /// - With vert on, 、 is its vertical form (281), 880 down and 500 to the left: the font placed it.
    /// </remarks>
    [Fact]
    public void Marks_WithoutVert_MoveToTheUpperRight()
    {
        using var shaper = new TextShaper();
        using Font punct = Open("XylemUITestPunct.ttf");
        using Font bare = Open("XylemUITestPunct.ttf", "vmtx");
        var off = new FontFeatures(FontFeature.Create("vert", 0));

        Assert.Equal((106u, 380, 0), Mark(shaper, punct, "、", off));
        Assert.Equal((107u, 380, 0), Mark(shaper, punct, "。", off));
        Assert.Equal((135u, 880, -500), Mark(shaper, punct, "・", off));
        Assert.Equal((281u, 880, -500), Mark(shaper, punct, "、", null));
        Assert.Equal((106u, 660, 0), Mark(shaper, bare, "、", off));
        Assert.Equal((107u, 660, 0), Mark(shaper, bare, "。", off));
    }

    /// <summary>
    /// The gaps between the upright characters of a line are even within a pixel, and stay the same while the line moves by parts of a
    /// pixel, at 100, 125, and 150 %: a line starts on a whole pixel, and its characters keep their places from there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of twelve 本 at 13 px in vertical lines, so that a character advances 13, 16.25, and 19.5 physical pixels.
    ///
    /// Steps:
    /// - At each scale, move the text down by 0 to 2 px in steps of 0.1, as a scroll or an animation does; read the rows of the quads
    ///   at each place.
    ///
    /// Expected:
    /// - The gaps of every place are the same, each the advance rounded down or up, and their sum is within a pixel of 11 advances.
    ///   The first row is within a pixel of the place asked for.
    /// </remarks>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void Spacing_IsEven_AndDoesNotChangeWhileTheLineMoves(float scale) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            Element box = default;
            scene.Mount(() => box = Column(text = Elements.Text(new string('本', 12)).FontSize(13)).Padding(0).AlignItems(XylemUI.AlignItems.Start));
            Turn(scene, text, WritingMode.VerticalRl);
            scene.Window.Resize(new Size(400, 300), scale);
            int[]? gaps = null;
            int start = 0;
            for (int step = 0; step <= 20; step++)
            {
                _ = box.Padding(0, step / 10f, 0, 0);
                scene.Draw();
                int[] rows = [.. Quads(scene).Select(quad => quad.Y)];
                int[] now = [.. rows.Skip(1).Zip(rows, (next, row) => next - row)];
                if (gaps is null)
                {
                    gaps = now;
                    start = rows[0];
                }

                Assert.Equal(11, now.Length);
                Assert.Equal(gaps, now);
                Assert.InRange(rows[0] - start - (step / 10f * scale), -1f, 1f);
            }

            float advance = 13 * scale;
            Assert.All(gaps!, gap => Assert.InRange(gap, MathF.Floor(advance), MathF.Ceiling(advance)));
            Assert.InRange(gaps!.Sum() - (11 * advance), -1f, 1f);
        });

    /// <summary>
    /// A turned glyph is an atlas entry of its own, made only for the characters that lie on their side: horizontal text and upright
    /// characters have none, and an upright character shares the entry of horizontal text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font, which has no vrtr. A text "日本AB" at 20 px in a box of 100 × 200.
    ///
    /// Steps:
    /// - Draw it with horizontal lines, then with vertical ones, then with vertical ones again after a change of color; after each
    ///   read the keys the rasterizer drew.
    ///
    /// Expected:
    /// - Horizontal: 4 glyphs, none turned. Vertical: only A and B are turned, one entry each, and 日 and 本 have at most one more
    ///   entry, for the quarter of a pixel they stand on. Drawing again: nothing.
    /// </remarks>
    [Fact]
    public void Atlas_HasTurnedGlyphs_OnlyForSidewaysCharacters() =>
        ui.Invoke(() =>
        {
            var rasterizer = new TestRasterizer();
            using var atlas = new GlyphAtlas(rasterizer);
            using Font punct = Open("XylemUITestPunct.ttf");
            using var scene = new TextScene(punct, atlas);
            Element text = default;
            scene.Mount(() => text = Large("日本AB").Width(100).Height(200));
            GlyphKey[] horizontal = [.. rasterizer.Rasterized];
            rasterizer.Rasterized.Clear();
            Turn(scene, text, WritingMode.VerticalRl);
            GlyphKey[] vertical = [.. rasterizer.Rasterized];
            rasterizer.Rasterized.Clear();
            _ = text.Foreground(Red);
            scene.Draw();

            Assert.Equal((4, 0), (horizontal.Length, horizontal.Count(key => key.Sideways && key.GlyphId != TestRasterizer.Space)));
            Assert.Equal([34u, 35u], vertical.Where(key => key.Sideways && key.GlyphId != TestRasterizer.Space).Select(key => key.GlyphId).Order());
            Assert.InRange(vertical.Count(key => !key.Sideways), 0, 2);
            Assert.Empty(rasterizer.Rasterized);
        });

    /// <summary>
    /// A key that says a glyph lies on its side differs from the one that does not, and takes no more room in the atlas's look-ups.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two keys equal but for <see cref="GlyphKey.Sideways"/>.
    ///
    /// Steps:
    /// - Compare them, and read the sizes of the key, a font run, a laid glyph, and the atlas's recent entry.
    ///
    /// Expected:
    /// - Not equal; 32, 24, 24, and 80 bytes, as before vertical text.
    /// </remarks>
    [Fact]
    public void Key_HoldsTheTurn_InTheSameSize()
    {
        var upright = new GlyphKey(_font, 34, 20, 1);
        GlyphKey turned = upright with { Sideways = true };

        Assert.NotEqual(upright, turned);
        Assert.Equal(
            (32, 24, 24, 80),
            (Unsafe.SizeOf<GlyphKey>(), Unsafe.SizeOf<FontRun>(), Unsafe.SizeOf<LaidGlyph>(), Unsafe.SizeOf<GlyphAtlas.Recent>())
        );
    }

    /// <summary>
    /// Only the glyphs near the clip are drawn of a line longer than the window, those its width shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical text of 5,000 本 on one line of 100,000 px, moved up by 50,000 px in a box of 300 px that clips it.
    ///
    /// Steps:
    /// - Draw it; read the quads.
    ///
    /// Expected:
    /// - The quads are 20 px apart, cover the rows 0 to 300, and are fewer than 100.
    /// </remarks>
    [Fact]
    public void LongLine_DrawsTheGlyphsNearTheClip() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() =>
                Column(Column(text = Large(new string('本', 5000)).Height(100_000)).Margin(0, -50_000, 0, 0).AlignItems(XylemUI.AlignItems.Start))
                    .Height(300)
                    .Overflow(Overflow.Hidden, Overflow.Hidden)
            );
            Turn(scene, text, WritingMode.VerticalRl);
            int[] rows = [.. Quads(scene).Select(quad => quad.Y)];

            Assert.InRange(rows.Length, 15, 99);
            Assert.All(rows.Skip(1).Zip(rows, (next, row) => next - row), gap => Assert.Equal(20, gap));
            Assert.True(rows[0] <= 2 && rows[^1] >= 284, $"{rows[0]} to {rows[^1]}");
        });

    /// <summary>
    /// A sideways color glyph, which has no quarters of a pixel, stands on the pixel nearest its place down the line; a sideways glyph
    /// of coverage stands on the pixel of its quarter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical text "AA" at 13 px, whose glyphs are B (35) by vrtr, 8.541 px long; the rasterizer's square is 10 px.
    ///
    /// Steps:
    /// - Draw it with B as a glyph of coverage and as a color glyph, each once with an empty atlas and once more with the glyphs in it;
    ///   read the rows.
    ///
    /// Expected:
    /// - The baselines are at 0 and 8 (8.5, of which the half is in the image) for coverage, and at 0 and 9 for color, both times.
    /// </remarks>
    [Theory]
    [InlineData(false, 8)]
    [InlineData(true, 9)]
    public void SidewaysGlyph_StandsOnItsPixel(bool color, int second) =>
        ui.Invoke(() =>
        {
            var rasterizer = new TestRasterizer();
            if (color)
            {
                rasterizer.ColorGlyphs[35] = false;
            }

            using var atlas = new GlyphAtlas(rasterizer);
            using var scene = new TextScene(_font, atlas);
            Element text = default;
            scene.Mount(() => text = Elements.Text("AA").FontSize(13).Width(100).Height(100));
            Turn(scene, text, WritingMode.VerticalRl);
            int[] pending = [.. Quads(scene).Select(quad => quad.Y)];
            _ = text.Foreground(Red);
            scene.Draw();

            Assert.Equal([-10, second - 10], pending);
            Assert.Equal(pending, Quads(scene).Select(quad => quad.Y));
        });

    /// <summary>
    /// A vertical text inside a transform is drawn from glyphs of the size it has on the screen, in its places under the transform.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical text "日本A日" at 20 px.
    ///
    /// Steps:
    /// - Draw it, then draw it under a scale of 2; read the quads.
    ///
    /// Expected:
    /// - Under the scale, the quads are 32 px instead of 16, and the gaps between them are twice as large, within 2 px.
    /// </remarks>
    [Fact]
    public void Transform_DrawsTheGlyphsAtTheirSize() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Large("日本A日").Width(100).Height(100));
            Turn(scene, text, WritingMode.VerticalRl);
            GlyphInstance[] plain = [.. Quads(scene)];
            _ = text.Transform(Matrix3x2.CreateScale(2));
            scene.Draw();
            GlyphInstance[] scaled = [.. Quads(scene)];

            Assert.Equal(plain.Length, scaled.Length);
            Assert.All(plain, quad => Assert.Equal(16, quad.Height));
            Assert.All(scaled, quad => Assert.Equal(32, quad.Height));
            for (int i = 1; i < plain.Length; i++)
            {
                Assert.InRange(scaled[i].Y - scaled[i - 1].Y - (2 * (plain[i].Y - plain[i - 1].Y)), -2, 2);
                Assert.InRange(scaled[i].X - scaled[i - 1].X - (2 * (plain[i].X - plain[i - 1].X)), -2, 2);
            }
        });

    /// <summary>
    /// A vertical text too long for its height is trimmed with an ellipsis that lies on its side, so that its dots go down the line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, which has U+2026 (glyph 472, 1 em). A text of six 日 in a box 50 px high, trimmed at its end.
    ///
    /// Steps:
    /// - Draw it in vertical lines; read the glyphs laid out.
    ///
    /// Expected:
    /// - One 日 and the ellipsis, 40 px; the ellipsis's run is sideways, and the leaf is trimmed.
    /// </remarks>
    [Fact]
    public void Ellipsis_LiesOnItsSide() =>
        ui.Invoke(() =>
        {
            using Font sans = TestFont.Open();
            using var scene = new TextScene(sans);
            Element text = default;
            scene.Mount(() => Row(text = Large("日日日日日日").Height(50).TextTrimming(TextTrimming.End)).AlignItems(XylemUI.AlignItems.Start));
            Turn(scene, text, WritingMode.VerticalRl);
            TextLeaf leaf = scene.Leaf(text);
            LaidGlyph[] glyphs = Glyphs(leaf);

            Assert.Equal(472u, glyphs[^1].GlyphId);
            Assert.Equal(RunOrientation.Sideways, leaf.Shaped!.Result!.GlyphRuns[glyphs[^1].Run].Orientation);
            Assert.Equal((2, 40f), (glyphs.Length, Round(glyphs.Sum(glyph => glyph.Advance))));
            Assert.True(leaf.IsTrimmed);
        });

    /// <summary>
    /// An inline object takes its height along the line, with its middle on the line's center.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text 日, a box of 10 × 30 px, 日, in a box of 100 × 200.
    ///
    /// Steps:
    /// - Lay it out in vertical lines from right to left and from left to right; read the box's place.
    ///
    /// Expected:
    /// - 20 px down, and 5 px to the left of the line's center: 100 − 14.48 − 5, and 14.48 − 5. The last 日 starts at 50.
    /// </remarks>
    [Theory]
    [InlineData(WritingMode.VerticalRl, 80.52f)]
    [InlineData(WritingMode.VerticalLr, 9.48f)]
    internal void Inline_IsCenteredInItsLine(WritingMode mode, float left) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element box = default;
            Element text = default;
            scene.Mount(() =>
            {
                box = Box().Width(10).Height(30);
                return text = Elements
                    .Text(
                        (ref w) =>
                        {
                            w.Write("日".AsSpan());
                            w.Inline(box);
                            w.Write("日".AsSpan());
                        }
                    )
                    .FontSize(Em)
                    .Width(100)
                    .Height(200);
            });
            Turn(scene, text, mode);
            Rect rect = scene.Tree.GetRect(box.Node);

            Assert.Equal((left, 20f, 10f, 30f), (Round(rect.X), Round(rect.Y), rect.Width, rect.Height));
            Assert.Equal([3, 53], Quads(scene).Select(quad => quad.Y));
        });

    /// <summary>
    /// A change of the height alone lays a vertical text out again, and its container takes its new width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row with a height of 60 that stretches a vertical text "日本語日本", next to a box.
    ///
    /// Steps:
    /// - Read the text's width and the box's place; make the row 100 high and read them, and 60 again.
    ///
    /// Expected:
    /// - Two lines, 57.92 px, one line, 28.96 px, and two again, with the box at the text's right each time.
    /// </remarks>
    [Fact]
    public void Height_OfTheContainer_DecidesTheWidth() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element row = default;
            Element text = default;
            Element next = default;
            scene.Mount(() => row = Row(text = Large("日本語日本"), next = Box().Width(5)).Height(60));
            Turn(scene, text, WritingMode.VerticalRl);
            var widths = new List<(float, float)>();
            foreach (float height in (float[])[60, 100, 60])
            {
                _ = row.Height(height);
                scene.Draw();
                widths.Add((Round(scene.Tree.GetRect(text.Node).Width), Round(scene.Tree.GetRect(next.Node).X)));
            }

            Assert.Equal([(57.92f, 57.92f), (Across, Across), (57.92f, 57.92f)], widths);
        });

    /// <summary>
    /// The ranges' backgrounds are under all the lines' text, the shadows over them and under the glyphs, and each glyph has its
    /// range's color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text 日, then 本 in red on blue, with a shadow moved by (3, 4), in a box of 100 × 200.
    ///
    /// Steps:
    /// - Draw it in vertical lines; read the commands.
    ///
    /// Expected:
    /// - The blue rectangle of 本's 20 px down the whole width of the line, the shadows, then 日 and 本, 本 in red.
    /// </remarks>
    [Fact]
    public void Ranges_DrawBackgrounds_Shadows_AndColors() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() =>
                text = Elements
                    .Text(
                        (ref w) =>
                        {
                            w.Write("日".AsSpan());
                            using (w.Style(new SpanStyle(Color: Red, Background: Blue)))
                            {
                                w.Write("本".AsSpan());
                            }
                        }
                    )
                    .FontSize(Em)
                    .Width(100)
                    .Height(200)
                    .TextShadows([new TextShadow(Blue, new Vector2(3, 4), 0)])
            );
            Turn(scene, text, WritingMode.VerticalRl);
            var tags = new List<CommandTag>();
            var shadows = new List<(float X, float Y)>();
            var glyphs = new List<(float X, float Y)>();
            var colors = new List<Color>();
            FillRectCommand background = default;
            DisplayListReader reader = scene.Window.List.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                tags.Add(tag);
                if (tag == CommandTag.FillRect)
                {
                    background = reader.ReadFillRect();
                }
                else if (tag == CommandTag.StretchedGlyphs)
                {
                    foreach (StretchedGlyph glyph in reader.ReadStretchedGlyphs(out _))
                    {
                        shadows.Add((glyph.X, glyph.Y));
                    }
                }
                else
                {
                    GlyphRunCommand run = reader.ReadGlyphRun();
                    colors.Add(run.Color);
                    glyphs.AddRange(run.Glyphs.ToArray().Select(glyph => ((float)glyph.X, (float)glyph.Y)));
                }
            }

            Assert.Equal(
                [CommandTag.FillRect, CommandTag.StretchedGlyphs, CommandTag.StretchedGlyphs, CommandTag.GlyphRun, CommandTag.GlyphRun],
                tags
            );
            Assert.Equal((71f, 20f, 29f, 20f, Blue), (background.X, background.Y, background.Width, background.Height, background.Color));
            Assert.Equal(Red, colors[1]);
            Assert.NotEqual(Red, colors[0]);
            Assert.Equal(glyphs.Select(glyph => (glyph.X + 3, glyph.Y + 4)), shadows);
        });

    /// <summary>
    /// The limits of a text's lines hold across a vertical text: at least two lines wide, and at most.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical text in a row, its lines at least and at most 2.
    ///
    /// Steps:
    /// - Lay out a text of one line and a text of three.
    ///
    /// Expected:
    /// - Both are two lines wide, 57.92 px.
    /// </remarks>
    [Theory]
    [InlineData("日")]
    [InlineData("日\n日\n日")]
    public void LineLimits_AreAcross(string content) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => Row(text = Large(content)).AlignItems(XylemUI.AlignItems.Start));
            scene.Tree.SetTextLineLimits(text.Node, 2, 2);
            Turn(scene, text, WritingMode.VerticalRl);

            Assert.Equal(57.92f, Round(scene.Tree.GetRect(text.Node).Width));
        });

    /// <summary>
    /// A vertical text laid out at new heights and drawn again allocates nothing once its caches are full.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical text with upright and sideways parts and halved marks; the frames below run 40 times.
    ///
    /// Steps:
    /// - 1,000 frames in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, cycling through six heights, more than the line
    ///   cache holds.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    [Fact]
    public void Frames_OfNewHeights_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Large("「日本」「語」AB、（東京）。とうきょは動ます。").Width(200));
            Turn(scene, text, WritingMode.VerticalRl);
            void Iteration(int index) => _ = text.Height(60 + ((((index % 6) + 6) % 6) * 20));
            for (int i = 0; i < 40; i++)
            {
                Iteration(i);
                scene.Draw();
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => scene.Draw(), Iteration);
        });

    private static Font Open(string name, string? without = null)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", name));
        if (without is not null)
        {
            // The table's record keeps its place, under a tag no reader looks for.
            int record = bytes.AsSpan(0, 1024).IndexOf(System.Text.Encoding.ASCII.GetBytes(without));
            bytes[record] = (byte)'z';
        }

        return new Font(bytes);
    }

    private static Element Large(string text) => Elements.Text(text).FontSize(Em);

    private static void Turn(TextScene scene, Element text, WritingMode mode)
    {
        scene.Tree.SetTextWritingMode(text.Node, mode);
        scene.Draw();
    }

    private static (uint Glyph, int Along, int Across) Mark(TextShaper shaper, Font font, string mark, FontFeatures? features)
    {
        ShapedGlyph glyph = shaper.ShapeInLine(
            font,
            RunOrientation.Upright,
            mark,
            0,
            1,
            TestFont.Japanese,
            features,
            script: 0,
            halt: default,
            rightToLeft: false
        )[0];
        return (glyph.GlyphId, glyph.XOffset, glyph.YOffset);
    }

    private static (int Start, int End, float Width)[] LinesOf(TextLeaf leaf) =>
        [.. Layout(leaf).Lines.ToArray().Select(line => (line.Span.Start, line.Span.End, Round(line.Width)))];

    private static LaidGlyph[] Glyphs(TextLeaf leaf) => Layout(leaf).Glyphs.ToArray();

    private static LineLayoutResult Layout(TextLeaf leaf) => leaf.LineBreaks![leaf.LineBreaks!.Committed].Layout;

    // The quads of the glyphs, whatever clip or transform they are in.
    private static List<GlyphInstance> Quads(TextScene scene)
    {
        var quads = new List<GlyphInstance>();
        DisplayListReader reader = scene.Window.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                default:
                    Assert.Equal(CommandTag.GlyphRun, tag);
                    quads.AddRange(reader.ReadGlyphRun().Glyphs.ToArray());
                    break;
            }
        }

        return quads;
    }

    private static float Round(float value) => MathF.Round(value, 2);
}
