using System.Numerics;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The places in the glyph atlas a text layout keeps, so that a frame that draws it again asks the atlas for no glyph (design §5.0.3,
// "The places a text layout keeps", roadmap row R12). A text layout made anew for a draw keeps nothing yet, so it is drawn by asking
// for each glyph: the tests compare with it.
[Collection(UiThreadGroup.Name)]
public sealed class TextPlacesTests(UiThreadFixture ui) : IDisposable
{
    private const uint GlyphH = 41;

    private static readonly TextStyle Style = new(FontRequest.Default, 20, TestFont.Japanese, float.NaN);
    private static readonly Color Ink = Color.FromRgb(0x202020);

    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A text drawn from its kept places is drawn as one that asks the atlas: where it stays, where it moves by whole pixels or by
    /// less, at another scale, and inside a transform and a group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose draw function draws a kept layout and a new one of the same text at one place; one glyph, several, and a
    ///   space; grayscale and ClearType.
    ///
    /// Steps:
    /// - Draw 3 frames at each of 40 places, the second half the first half moved by whole pixels, at scales 1, 1.25, and 1.75;
    ///   plain, inside a move by a fraction, inside a scale of 0.8, and inside a group of opacity 0.5.
    ///
    /// Expected:
    /// - In each frame the runs of the kept layout are those of the new one, quad for quad. In the third frame at a place the kept
    ///   layout holds its places.
    /// </remarks>
    [Theory]
    [InlineData("n", GlyphCoverage.Gray)]
    [InlineData("n", GlyphCoverage.Rgb)]
    [InlineData("nHn", GlyphCoverage.Gray)]
    [InlineData("n n", GlyphCoverage.Rgb)]
    [InlineData(" ", GlyphCoverage.Gray)]
    public void KeptPlaces_DrawWhatTheAtlasGives(string text, GlyphCoverage coverage) =>
        ui.Invoke(() =>
        {
            var kept = new TextLayout(text, Style);
            var at = default(Vector2);
            int mode = 0;
            List<GlyphInstance[]> anew = [];
            using var scene = new TextScene(_font);
            scene.Window.TextRendering = TextRenderingParameters.Default with { Coverage = coverage };
            Mount(scene, context =>
            {
                Draw(context, kept, at, mode);
                Draw(context, new TextLayout(text, Style), at, mode);
            });

            var random = new Random(1373);
            foreach (float scale in (float[])[1, 1.25f, 1.75f])
            {
                scene.Window.Resize(new Size(400, 300), scale);
                for (mode = 0; mode < 4; mode++)
                {
                    var places = new Vector2[40];
                    for (int i = 0; i < 20; i++)
                    {
                        places[i] = new Vector2(random.NextSingle() * 200, random.NextSingle() * 200);
                        places[i + 20] = places[i] + (new Vector2(random.Next(1, 50), random.Next(1, 50)) / scale);
                    }

                    foreach (Vector2 place in places)
                    {
                        at = place;
                        for (int frame = 0; frame < 3; frame++)
                        {
                            Redraw(scene);
                            anew = Runs(scene);
                            Assert.Equal(0, anew.Count % 2);
                            for (int run = 0; run < anew.Count / 2; run++)
                            {
                                Assert.Equal(anew[(anew.Count / 2) + run], anew[run]);
                            }
                        }

                        Assert.NotNull(kept.Placed!.Atlas);
                    }
                }
            }
        });

    /// <summary>
    /// A frame that draws an unchanged text writes the kept quads and does not ask the atlas, and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that draws a layout of one glyph and one of three, drawn for 3 frames.
    ///
    /// Steps:
    /// - Move the kept quads of each by 100 px, which only a frame that reads them shows; draw. Then draw 1,000 frames in the
    ///   windows of <c>PerformanceAssert.DoesNotAllocate</c>, the one-glyph text a whole pixel further in each.
    ///
    /// Expected:
    /// - Both texts are drawn 100 px to the right. The frames allocate 0 bytes and rasterize nothing.
    /// </remarks>
    [Fact]
    public void UnchangedText_IsWrittenFromItsKeptPlaces_AndAllocatesNothing() =>
        ui.Invoke(() =>
        {
            var one = new TextLayout("n", Style);
            var three = new TextLayout("nHn", Style);
            float x = 10;
            using var atlas = new GlyphAtlas(new TestRasterizer());
            using var scene = new TextScene(_font, atlas);
            Mount(scene, context =>
            {
                Draw(context, one, new Vector2(x, 10), 0);
                Draw(context, three, new Vector2(10, 50), 0);
            });
            Redraw(scene);
            Redraw(scene);
            List<GlyphInstance[]> before = Runs(scene);
            Shift(one.Placed!);
            Shift(three.Placed!);

            Redraw(scene);

            List<GlyphInstance[]> after = Runs(scene);
            Assert.Equal(before[0][0].X + 100, after[0][0].X);
            Assert.Equal(before[1].Select(g => g.X + 100), after[1].Select(g => g.X));

            int rasterized = atlas.RasterizeCount;
            PerformanceAssert.DoesNotAllocate(1_000, i =>
            {
                x = 10 + (i % 100);
                Redraw(scene);
            });
            Assert.Equal(rasterized, atlas.RasterizeCount);
        });

    /// <summary>
    /// Kept places protect their plot in the frames that draw them, and are asked for again once the plot was emptied while the
    /// text was not drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An atlas of one page of 4 plots; a box that draws a layout of "n" while a flag is set, drawn for 3 frames.
    ///
    /// Steps:
    /// - For 20 frames, put 26 new sizes of "H" (each larger than a quarter of a plot) into the atlas after the text is drawn, one a
    ///   frame. Clear the flag for 20 more such frames. Set it and draw.
    ///
    /// Expected:
    /// - Plots were emptied in the first 20 frames, and the text's quad stayed over the pixels of "n". The first frame that draws the
    ///   text again has its quad over the pixels of "n", at a generation later than the kept one.
    /// </remarks>
    [Fact]
    public void KeptPlaces_ProtectTheirPlot_AndAreAskedForAgainAfterItWasEmptied() =>
        ui.Invoke(() =>
        {
            var layout = new TextLayout("n", Style);
            bool shown = true;
            using var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 256, plotSize: 128, maxPages: 1);
            using var scene = new TextScene(_font, atlas);
            float size = 100;
            Mount(scene, context =>
            {
                if (shown)
                {
                    Draw(context, layout, new Vector2(10, 10), 0);
                }

                size += 0.5f;
                Assert.True(atlas.TryGet(new GlyphKey(_font, GlyphH, size, 0), out _));
            });
            Redraw(scene);
            Redraw(scene);
            GlyphKey key = new(_font, GlyphOf(layout), 20, 0);
            AssertPixels(scene, atlas, key);
            int evictions = atlas.EvictionCount;

            for (int i = 0; i < 20; i++)
            {
                Redraw(scene);
                AssertPixels(scene, atlas, key);
            }

            Assert.True(atlas.EvictionCount > evictions, "no plot was emptied while the text was drawn");
            long kept = atlas.Generation;
            shown = false;
            int rasterized = 0;
            for (int i = 0; i < 20; i++)
            {
                Redraw(scene);
                rasterized = atlas.RasterizeCount;
            }

            shown = true;
            Redraw(scene);

            AssertPixels(scene, atlas, key);
            Assert.Equal(rasterized + 2, atlas.RasterizeCount);
            Assert.True(atlas.Generation > kept, "the generation did not change when plots were emptied");
        });

    /// <summary>
    /// The places are not those of another text, style, alignment, color of a color glyph, kind of coverage, or bilevel text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that draws a kept layout and a new one with the same text and style; "日" is a color glyph with a layer in the text's
    ///   color.
    ///
    /// Steps:
    /// - After 3 frames of each: "n"; "H"; "日"; "日" in another color; "n" at 30 px; ClearType; bilevel; a wider line of two
    ///   glyphs; "n" again; an empty text.
    ///
    /// Expected:
    /// - In every frame the kept layout is drawn as the new one.
    /// </remarks>
    [Fact]
    public void AChange_AsksTheAtlasAgain() =>
        ui.Invoke(() =>
        {
            var rasterizer = new TestRasterizer();
            rasterizer.ColorGlyphs.Add(240, true);
            using var atlas = new GlyphAtlas(rasterizer);
            using var scene = new TextScene(_font, atlas);
            var kept = new TextLayout("n", Style);
            string text = "n";
            TextStyle style = Style;
            Color color = Ink;
            Mount(scene, context =>
            {
                Draw(context, kept, new Vector2(10.3f, 10), 0, color);
                Draw(context, new TextLayout(text, style), new Vector2(10.3f, 10), 0, color);
            });

            Same();
            Change("H", Style);
            Change("日", Style);
            color = Color.FromRgb(0xCC3333);
            Same();
            Change("n", Style with { Size = 30 });
            scene.Window.TextRendering = TextRenderingParameters.Default with { Coverage = GlyphCoverage.Rgb };
            Same();
            scene.Window.TextRendering = TextRenderingParameters.Default with { IsAliased = true };
            Same();
            Change("nH", Style);
            Change("n", Style);
            Change(string.Empty, Style);
            Change("n", Style);

            void Change(string next, TextStyle nextStyle)
            {
                text = next;
                style = nextStyle;
                kept.SetText(next);
                kept.SetStyle(nextStyle);
                Same();
            }

            void Same()
            {
                for (int frame = 0; frame < 3; frame++)
                {
                    Redraw(scene);
                    List<GlyphInstance[]> runs = Runs(scene);
                    Assert.Equal(text.Length == 0 ? 0 : 2, runs.Count);
                    if (runs.Count == 2)
                    {
                        Assert.Equal(runs[1], runs[0]);
                    }
                }
            }
        });

    /// <summary>
    /// A text drawn while the atlas refused one of its glyphs is not kept without it: the glyph is drawn once there is room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An atlas of one page of 4 plots, at most 2 pages; a box that draws "nH". While a flag is set it first fills the 8 plots and
    ///   asks for the text's glyphs, which the atlas refuses.
    ///
    /// Steps:
    /// - Draw 3 frames with the flag. Clear it; draw a frame.
    ///
    /// Expected:
    /// - With the flag no glyph of the text is drawn; without it both are.
    /// </remarks>
    [Fact]
    public void ARefusedGlyph_IsAskedForAgain() =>
        ui.Invoke(() =>
        {
            var layout = new TextLayout("nH", Style);
            using var shaper = new TextShaper();
            uint n = shaper.Shape(_font, "n", TestFont.Japanese)[0].GlyphId;
            bool full = true;
            using var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 256, plotSize: 128, maxPages: 1);
            using var scene = new TextScene(_font, atlas);
            Mount(scene, context =>
            {
                for (int i = 0; full && i < 8; i++)
                {
                    Assert.True(atlas.TryGet(new GlyphKey(_font, GlyphH, 150 + i, 0), out _));
                }

                // Refused before the text is drawn, as by a list drawn earlier in the frame: the text has no glyph waiting.
                for (int step = 0; full && step < 4; step++)
                {
                    Assert.False(atlas.TryGet(new GlyphKey(_font, GlyphH, 20, step), out _));
                    Assert.False(atlas.TryGet(new GlyphKey(_font, n, 20, step), out _));
                }

                Draw(context, layout, new Vector2(10, 10), 0);
            });
            Redraw(scene);
            Redraw(scene);
            Assert.Empty(Runs(scene));

            full = false;
            Redraw(scene);

            Assert.Equal(2, Assert.Single(Runs(scene)).Length);
        });

    /// <summary>
    /// A layout whose alignment changes between start and justified is drawn as a new one with that alignment, whether its places are
    /// kept (one line, which is the last and never widened) or not (several lines, whose glyphs move).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box whose draw function draws a kept layout and a new one of the same text at one place, laid out in 70 logical pixels: "n n"
    ///   takes one line, and "n n nnnn n n nnnn" several of different widths.
    ///
    /// Steps:
    /// - Draw 3 frames with the text at its start, 3 justified, and 3 at its start again.
    ///
    /// Expected:
    /// - In each frame the runs of the kept layout are those of the new one, quad for quad. Justifying moves the glyphs of the text of
    ///   several lines, and none of the text of one line.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="moves">Whether justifying moves its glyphs.</param>
    [Theory]
    [InlineData("n n", false)]
    [InlineData("n n nnnn n n nnnn", true)]
    public void ChangedAlignment_DrawsWhatANewLayoutDraws(string text, bool moves) =>
        ui.Invoke(() =>
        {
            var kept = new TextLayout(text, Style);
            TextAlignment alignment = TextAlignment.Start;
            using var scene = new TextScene(_font);
            Mount(scene, context =>
            {
                foreach (TextLayout layout in (ReadOnlySpan<TextLayout>)[kept, new TextLayout(text, Style)])
                {
                    _ = context.LayoutText(layout, 70);
                    layout.SetAlignment(alignment, Direction.Ltr);
                    context.DrawText(layout, 10, 20, Ink);
                }
            });

            var drawn = new List<GlyphInstance[]>();
            foreach (TextAlignment next in (ReadOnlySpan<TextAlignment>)[TextAlignment.Start, TextAlignment.Justify, TextAlignment.Start])
            {
                alignment = next;
                for (int frame = 0; frame < 3; frame++)
                {
                    Redraw(scene);
                    List<GlyphInstance[]> runs = Runs(scene);
                    Assert.Equal(0, runs.Count % 2);
                    int half = runs.Count / 2;
                    Assert.Equal(runs[half..].SelectMany(run => run), runs[..half].SelectMany(run => run));
                    if (frame == 2)
                    {
                        drawn.Add([.. runs[..half].SelectMany(run => run)]);
                    }
                }
            }

            Assert.Equal(moves, !drawn[0].SequenceEqual(drawn[1]));
            Assert.Equal(drawn[0], drawn[2]);
        });

    /// <summary>
    /// A text that scrolls by whole pixels keeps its places and stays with its box at 125 % and 150 %, also when both are at the middle
    /// of a pixel, where rounding to even moved one of them and not the other (Issue #247).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that draws a rectangle and a layout of one glyph whose baseline is on the rectangle's lower edge, half way between two
    ///   pixels, at the case's scale.
    ///
    /// Steps:
    /// - Draw twice. Move the kept quad by 100 px across, which only a frame that reads it shows.
    /// - Draw 40 frames, both a device pixel lower in each: by their own coordinates, or by a transform around them.
    ///
    /// Expected:
    /// - In each frame the quad has the 100 px, and is one pixel lower than in the last one, as the lower edge is.
    /// </remarks>
    /// <param name="scale">The window's scale.</param>
    /// <param name="inTransform">Whether a transform moves them.</param>
    [Theory]
    [InlineData(1.25f, false)]
    [InlineData(1.5f, false)]
    [InlineData(1.25f, true)]
    [InlineData(1.5f, true)]
    public void AScrolledText_KeepsItsPlaces_AndStaysWithItsBox(float scale, bool inTransform) =>
        ui.Invoke(() =>
        {
            var layout = new TextLayout("n", Style);
            float top = 0;
            float height = 0;
            float scrolled = 0;
            using var scene = new TextScene(_font);
            Mount(scene, context =>
            {
                using DrawingScope scope = context.PushTransform(Matrix3x2.CreateTranslation(0, inTransform ? scrolled : 0));
                float y = top + (inTransform ? 0 : scrolled);
                context.FillRect(10, y, 20, height, Ink);
                Draw(context, layout, new Vector2(10, y), 0);
            });
            scene.Window.Resize(new Size(400, 300), scale);
            Redraw(scene);
            height = layout.Placed!.OriginY / scale;
            top = (30.5f / scale) - height;
            Redraw(scene);
            Redraw(scene);
            GlyphInstance first = Assert.Single(Assert.Single(Runs(scene)));
            float edge = LowerEdge(scene);
            Assert.Equal(31, edge);
            Shift(layout.Placed!);

            for (int i = 1; i <= 40; i++)
            {
                scrolled = i / scale;
                Redraw(scene);
                GlyphInstance glyph = Assert.Single(Assert.Single(Runs(scene)));
                Assert.Equal(first with { X = first.X + 100, Y = first.Y + i }, glyph);
                Assert.Equal(edge + i, LowerEdge(scene));
            }
        });

    private static float LowerEdge(TextScene scene) => scene.Window.List.Rects[1] + scene.Window.List.Rects[3];

    private static void Mount(TextScene scene, Action<DrawingContext> draw) =>
        scene.Mount(() => Box().Width(400).Height(300).Draw((DrawingContext context, Rect box) => draw(context)));

    private static void Draw(DrawingContext context, TextLayout layout, Vector2 at, int mode, Color? color = null)
    {
        _ = context.LayoutText(layout, float.PositiveInfinity);
        if (mode == 0)
        {
            context.DrawText(layout, at.X, at.Y, color ?? Ink);
            return;
        }

        using DrawingScope scope = mode switch
        {
            1 => context.PushTransform(Matrix3x2.CreateTranslation(3.3f, 5.6f)),
            2 => context.PushTransform(Matrix3x2.CreateScale(0.8f)),
            _ => context.PushOpacity(0.5f),
        };
        context.DrawText(layout, at.X, at.Y, color ?? Ink);
    }

    private static void Redraw(TextScene scene)
    {
        // A frame with nothing marked draws nothing.
        scene.Tree.MainWindow.MarkRootsToBuild();
        scene.Window.RequestFrame();
        scene.Draw();
    }

    private static List<GlyphInstance[]> Runs(TextScene scene)
    {
        var runs = new List<GlyphInstance[]>();
        int from = 0;
        foreach (int length in scene.Window.List.RunLengths)
        {
            runs.Add(scene.Window.List.Glyphs.Slice(from, length).ToArray());
            from += length;
        }

        return runs;
    }

    private static void Shift(PlacedLine line)
    {
        Assert.NotNull(line.Atlas);
        for (int i = 0; i < line.Count; i++)
        {
            line.Glyphs[i] = line.Glyphs[i] with { X = line.Glyphs[i].X + 100 };
        }
    }

    private static uint GlyphOf(TextLayout layout) => layout.Leaf.LineBreaks![layout.Leaf.LineBreaks.Committed].Layout.Glyphs[0].GlyphId;

    // The one quad drawn covers the glyph's pixels.
    private static void AssertPixels(TextScene scene, GlyphAtlas atlas, GlyphKey key)
    {
        GlyphInstance glyph = Assert.Single(Assert.Single(Runs(scene)));
        ReadOnlySpan<byte> pixels = atlas.GetPagePixels(GlyphCoverage.Gray, glyph.Page);
        for (int row = 0; row < glyph.Height; row++)
        {
            for (int column = 0; column < glyph.Width; column++)
            {
                Assert.Equal(TestRasterizer.Value(key, row, column), pixels[((glyph.AtlasY + row) * atlas.PageSize) + glyph.AtlasX + column]);
            }
        }
    }
}
