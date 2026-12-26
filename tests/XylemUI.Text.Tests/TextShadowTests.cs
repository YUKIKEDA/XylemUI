using System.Numerics;

namespace XylemUI.Text.Tests;

// The shadows of text up to the display list (design §4.8, roadmap row T14): the steps of the blur, the images the atlas keeps, and the
// runs of stretched glyphs, with the test rasterizer. The pixels are in tests/XylemUI.Rendering.D3D11.Tests/TextShadowRenderTests.cs.
public sealed class TextShadowTests
{
    private const uint H = 41;
    private const float Size = 20;
    private static readonly Color Ink = Color.FromRgb(0x202020);
    private static readonly Color Shade = new(0x10, 0x20, 0x30, 128);

    /// <summary>
    /// A standard deviation is rounded to sixteenths of a pixel below 1 pixel, and to an eighth of a doubling from there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Take the step of standard deviations from 0 to 2,000 pixels, and the standard deviation of each step.
    ///
    /// Expected:
    /// - 0 gives step 0; below 1 pixel, the step's standard deviation is within 1/32 pixel of the one given; from 1 pixel on, within
    ///   half an eighth of a doubling (a ratio of 2^(1/16)). The steps never go down as the standard deviation grows, and one far past
    ///   the last step takes the last step.
    /// </remarks>
    [Fact]
    public void StepOf_RoundsToSixteenthsThenToEighthsOfADoubling()
    {
        Assert.Equal(0, GlyphBlur.StepOf(0));
        int last = 0;
        for (float sigma = 0; sigma < 2_000; sigma += sigma < 4 ? 0.01f : sigma / 100)
        {
            int step = GlyphBlur.StepOf(sigma);
            float rounded = GlyphBlur.SigmaOf(step);
            Assert.True(step >= last, $"The step of {sigma} is {step}, below {last}.");
            last = step;
            if (sigma < 1)
            {
                Assert.InRange(rounded - sigma, -0.03126f, 0.03126f);
            }
            else
            {
                Assert.InRange(rounded / sigma, MathF.Pow(2, -1 / 15.9f), MathF.Pow(2, 1 / 15.9f));
            }
        }

        Assert.Equal(GlyphBlur.LastStep, GlyphBlur.StepOf(1e30f));
    }

    /// <summary>
    /// An image is made smaller from a standard deviation of 4 pixels on, by the power of 2 that leaves it 2 to 4 texels, and by more
    /// when it would not fit a plot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A glyph's box of <paramref name="side"/> pixels a side, 1 pixel right of the pen, on the baseline.
    ///
    /// Steps:
    /// - Take the size of its image for the standard deviation <paramref name="sigma"/> and a limit of 254 texels.
    ///
    /// Expected:
    /// - A texel covers <paramref name="reduction"/> pixels; the image holds the box and 3 standard deviations on each side, rounded up
    ///   to a pixel and to a texel, and its bearings are the box's moved by the margin.
    /// </remarks>
    /// <param name="side">The side of the box.</param>
    /// <param name="sigma">The standard deviation; it is one a step has.</param>
    /// <param name="reduction">The pixels a texel covers.</param>
    [Theory]
    [InlineData(16, 0, 1)]
    [InlineData(16, 2, 1)]
    [InlineData(16, 4, 2)]
    [InlineData(16, 8, 4)]
    [InlineData(16, 64, 32)]
    [InlineData(254, 0, 1)]
    [InlineData(254, 2, 2)]
    [InlineData(254, 4, 2)]
    public void ImageOf_ShrinksFromFourPixels_AndUntilItFits(int side, float sigma, int reduction)
    {
        int margin = (int)(3 * sigma);

        GlyphBox image = GlyphBlur.ImageOf(new GlyphBox(1, side, side, side), GlyphBlur.StepOf(sigma), 254, out int k);

        Assert.Equal(reduction, k);
        int expected = (side + (2 * margin) + k - 1) / k;
        Assert.Equal(new GlyphBox(1 - margin, side + margin, expected, expected), image);
        Assert.InRange(expected, 1, 254);
    }

    /// <summary>
    /// A shadow is one command between the commands around it, in its color, with a glyph for each glyph with ink; the list cannot be
    /// read before its images are made, and the next frame finds them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, a shaper, the test rasterizer, an empty atlas, and an empty display list at scale 1.
    ///
    /// Steps:
    /// - Draw the shadow of "H H" at 20 px, pen 10, baseline 50 and 50.5, offset (3, 4), without blur; then the text; resolve; read.
    /// - Write the same again in the next frame.
    ///
    /// Expected:
    /// - Before ResolveGlyphs, HasPendingGlyphs is true. Then the list reads a run of stretched glyphs in the shadow's color and a run
    ///   of glyphs in the text's. Each stretched "H" is where the text's "H" is, moved by (3, 4), as large as it, and as large as its
    ///   image. The space, asked for the first time, has no size.
    /// - The second time, nothing is pending or rasterized, and the space is not in the run.
    /// </remarks>
    /// <param name="baseline">The baseline; one halfway between two pixels goes to the lower pixel, as the text's does.</param>
    [Theory]
    [InlineData(50)]
    [InlineData(50.5f)]
    public void DrawTextShadow_IsARunOfItsOwn_WhereTheTextIs(float baseline)
    {
        using Font font = TestFont.Open();
        using var shaper = new TextShaper();
        var atlas = new GlyphAtlas(new TestRasterizer());
        var list = new DisplayList();

        (StretchedGlyph[] shadow, GlyphInstance[] text) = Frame(pending: true);

        Assert.Equal(3, shadow.Length);
        Assert.Equal(0, shadow[1].Width);
        AssertUnder(shadow[0], text[0]);
        AssertUnder(shadow[2], text[1]);
        int rasterized = atlas.RasterizeCount;
        (StretchedGlyph[] again, _) = Frame(pending: false);
        Assert.Equal([shadow[0], shadow[2]], again);
        Assert.Equal(rasterized, atlas.RasterizeCount);

        (StretchedGlyph[] Shadow, GlyphInstance[] Text) Frame(bool pending)
        {
            atlas.BeginFrame();
            list.Reset();
            ReadOnlySpan<ShapedGlyph> glyphs = shaper.Shape(font, "H H", TestFont.Japanese);
            list.DrawTextShadow(glyphs, font, Size, atlas, 10, baseline, new Vector2(3, 4), 0, Shade);
            _ = list.DrawText(glyphs, font, Size, atlas, 10, baseline, Ink);
            Assert.Equal(pending, list.HasPendingGlyphs);
            list.ResolveGlyphs(atlas);
            Assert.False(list.HasPendingGlyphs);
            DisplayListReader reader = list.GetReader();
            Assert.True(reader.TryNext(out CommandTag first) && first == CommandTag.StretchedGlyphs);
            StretchedGlyph[] shadow = reader.ReadStretchedGlyphs(out Color color).ToArray();
            Assert.Equal(Shade, color);
            Assert.True(reader.TryNext(out CommandTag second) && second == CommandTag.GlyphRun);
            GlyphInstance[] text = reader.ReadGlyphRun().Glyphs.ToArray();
            Assert.False(reader.TryNext(out _));
            return (shadow, text);
        }

        static void AssertUnder(in StretchedGlyph shadow, in GlyphInstance glyph)
        {
            Assert.Equal((glyph.X + 3f, glyph.Y + 4f), (shadow.X, shadow.Y));
            Assert.Equal((glyph.Width, glyph.Height), ((int)shadow.Width, (int)shadow.Height));
            Assert.Equal((glyph.Width, glyph.Height), (shadow.ImageWidth, shadow.ImageHeight));
        }
    }

    /// <summary>
    /// A small blur has an image for each quarter of a pixel, drawn on whole pixels; a large one has one image, drawn at the pen's
    /// place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, a shaper, the test rasterizer, an empty atlas, and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw the shadow of "H" with the pen at 10, 10.25, 10.5, and 10.75 and the baseline at 50.3, with a blur radius of 4 (a standard
    ///   deviation of 2); then with one of 32 (16).
    ///
    /// Expected:
    /// - Radius 4: four images, each as large as it is drawn, at the same whole pixel; the row is that of baseline 50.
    /// - Radius 32: one image, drawn 8 times as large, a quarter of a pixel apart, with its top 50.3 pixels below what a baseline at 0
    ///   gives.
    /// </remarks>
    [Fact]
    public void DrawTextShadow_SmallBlurSnaps_LargeBlurIsPlacedBetweenPixels()
    {
        using Font font = TestFont.Open();
        using var shaper = new TextShaper();
        var atlas = new GlyphAtlas(new TestRasterizer());

        StretchedGlyph[] small = Draw(4);
        StretchedGlyph[] large = Draw(32);

        Assert.Equal(4, small.Select(g => (g.Page, g.AtlasX, g.AtlasY)).Distinct().Count());
        Assert.All(small, g => Assert.Equal((10f + 1 - 6, 50f - 16 - 6), (g.X, g.Y)));
        Assert.All(small, g => Assert.Equal((g.ImageWidth, g.ImageHeight), ((int)g.Width, (int)g.Height)));
        _ = Assert.Single(large.Select(g => (g.Page, g.AtlasX, g.AtlasY)).Distinct());
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(10 + (i / 4f) + 1 - 48, large[i].X, 3);
            Assert.Equal(50.3f - 16 - 48, large[i].Y, 3);
            Assert.Equal((8 * large[i].ImageWidth, 8 * large[i].ImageHeight), ((int)large[i].Width, (int)large[i].Height));
        }

        StretchedGlyph[] Draw(float radius)
        {
            var list = new DisplayList();
            ReadOnlySpan<ShapedGlyph> glyphs = shaper.Shape(font, "H", TestFont.Japanese);
            for (int i = 0; i < 4; i++)
            {
                list.DrawTextShadow(glyphs, font, Size, atlas, 10 + (i / 4f), 50.3f, default, radius, Shade);
            }

            list.ResolveGlyphs(atlas);
            return Read(list);
        }
    }

    /// <summary>
    /// The blur keeps the glyph's coverage: the sum of an image's texels, times the pixels each covers, is the sum of the glyph's ink.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and an atlas with the test rasterizer.
    ///
    /// Steps:
    /// - Make the shadow of glyph 41 at 20 px with the standard deviation <paramref name="sigma"/>.
    ///
    /// Expected:
    /// - The sum is that of the glyph's coverage, within 2 % (the margin leaves out 0.3 % on each side, and each texel is rounded).
    /// </remarks>
    /// <param name="sigma">The standard deviation, in pixels.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(0.5f)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(16)]
    public void GetManyShadows_KeepsTheCoverage(float sigma)
    {
        using Font font = TestFont.Open();
        var atlas = new GlyphAtlas(new TestRasterizer());
        var key = new GlyphKey(font, H, Size, 0);
        long ink = 0;
        for (int row = 0; row < 16; row++)
        {
            for (int column = 0; column < 16; column++)
            {
                ink += TestRasterizer.Value(key, row, column);
            }
        }

        (ShadowGlyph[] glyphs, bool[] found) = GetMany(atlas, [new ShadowKey(key, GlyphBlur.StepOf(sigma))]);

        Assert.True(found[0]);
        AtlasGlyph image = glyphs[0].Image;
        long sum = 0;
        for (int y = 0; y < image.Height; y++)
        {
            foreach (byte texel in atlas.GetPagePixels(GlyphCoverage.Gray, image.Page).Slice(((image.Y + y) * atlas.PageSize) + image.X, image.Width))
            {
                sum += texel;
            }
        }

        Assert.InRange((double)sum * glyphs[0].Reduction * glyphs[0].Reduction / ink, 0.98, 1.02);
    }

    /// <summary>
    /// Four threads make the images on the same pages, in the same regions, as one thread, with color glyphs, a space, and a glyph
    /// larger than a plot among them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and two atlases made with a function that creates test rasterizers: one with 1 thread, one with 4. Glyphs 40
    ///   and 41 are color glyphs (41 with a layer in the text's color); glyph 50 is 300 px square, larger than a plot.
    ///
    /// Steps:
    /// - Ask each atlas for the shadows of glyphs 1 to 60 at 4 subpixel steps with a standard deviation of 1, and at one with 8.
    ///
    /// Expected:
    /// - The regions, the found flags, and the grayscale pages are the same. The space is found with no ink; glyph 50 is not found. The
    ///   four steps of a color glyph share one image, marked as a color glyph's, and no color page is made.
    /// </remarks>
    [Fact]
    public void GetManyShadows_FourThreads_SamePagesAndRegionsAsOne()
    {
        using Font font = TestFont.Open();
        ShadowKey[] requests =
        [
            .. from glyph in Enumerable.Range(1, 60)
            from step in Enumerable.Range(0, 5)
            select new ShadowKey(new GlyphKey(font, (uint)glyph, Size, step % 4), GlyphBlur.StepOf(step < 4 ? 1 : 8)),
        ];
        using var serial = new GlyphAtlas(NewRasterizer, threads: 1);
        using var parallel = new GlyphAtlas(NewRasterizer, threads: 4);

        (ShadowGlyph[] Glyphs, bool[] Found) one = GetMany(serial, requests);
        (ShadowGlyph[] Glyphs, bool[] Found) four = GetMany(parallel, requests);

        Assert.NotNull(parallel.RunningWorkers);
        Assert.Equal(one.Glyphs, four.Glyphs);
        Assert.Equal(one.Found, four.Found);
        Assert.Equal(serial.GetPageCount(GlyphCoverage.Gray), parallel.GetPageCount(GlyphCoverage.Gray));
        for (int page = 0; page < serial.GetPageCount(GlyphCoverage.Gray); page++)
        {
            Assert.True(serial.GetPagePixels(GlyphCoverage.Gray, page).SequenceEqual(parallel.GetPagePixels(GlyphCoverage.Gray, page)));
        }

        for (int i = 0; i < requests.Length; i++)
        {
            uint glyph = requests[i].Glyph.GlyphId;
            Assert.Equal(glyph != 50, one.Found[i]);
            Assert.Equal(glyph is 40 or 41, one.Glyphs[i].IsColor);
            Assert.Equal(glyph is TestRasterizer.Space or 50, one.Glyphs[i].Image.Width == 0);
        }

        int color = Array.FindIndex(requests, r => r.Glyph.GlyphId == 40);
        Assert.All(one.Glyphs[color..(color + 4)], g => Assert.Equal(one.Glyphs[color], g));
        Assert.Equal(0, serial.GetPageCount(GlyphCoverage.Color));

        static TestRasterizer NewRasterizer()
        {
            var rasterizer = new TestRasterizer();
            rasterizer.ColorGlyphs[40] = false;
            rasterizer.ColorGlyphs[41] = true;
            rasterizer.Sides[50] = 300;
            return rasterizer;
        }
    }

    /// <summary>
    /// Shadows and glyphs share the plots: a plot evicted for one kind forgets what it held of both, and a blur that moves for many
    /// frames keeps the atlas at its size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and an atlas of one page of 128 px with 4 plots of 64 px (a grayscale maximum of 1 page).
    ///
    /// Steps:
    /// - Run 400 frames, each asking for the glyphs 41 and 42 and the shadows of both, with a standard deviation that takes another step
    ///   each frame. Then run 5,000 frames, each asking for the shadow of the space at another size.
    ///
    /// Expected:
    /// - Every glyph and shadow is found in every frame, with the coverage of its own; plots were evicted; the atlas keeps at most 2
    ///   pages (its limit); after the frames of the space, it keeps no more glyphs without a plot than their limit and one frame's.
    /// </remarks>
    [Fact]
    public void Shadows_AreEvictedWithTheGlyphs()
    {
        using Font font = TestFont.Open();
        var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 128, plotSize: 64, maxPages: 1);
        for (int frame = 0; frame < 400; frame++)
        {
            atlas.BeginFrame();
            int blur = 1 + (frame % 40);
            foreach (uint id in (ReadOnlySpan<uint>)[H, H + 1])
            {
                var key = new GlyphKey(font, id, Size, 0);
                Assert.True(atlas.TryGet(key, out AtlasGlyph glyph));
                int texel = (glyph.Y * atlas.PageSize) + glyph.X;
                Assert.Equal(TestRasterizer.Value(key, 0, 0), atlas.GetPagePixels(GlyphCoverage.Gray, glyph.Page)[texel]);
                (ShadowGlyph[] shadow, bool[] found) = GetMany(atlas, [new ShadowKey(key, blur)]);
                Assert.True(found[0] && shadow[0].Image.Width > 0);
                AtlasGlyph image = shadow[0].Image;
                int middle = ((image.Y + (image.Height / 2)) * atlas.PageSize) + image.X + (image.Width / 2);
                Assert.NotEqual(0, atlas.GetPagePixels(GlyphCoverage.Gray, image.Page)[middle]);
            }

            Assert.InRange(atlas.GetPageCount(GlyphCoverage.Gray), 1, 2);
        }

        Assert.True(atlas.EvictionCount > 10);
        for (int frame = 0; frame < 5_000; frame++)
        {
            atlas.BeginFrame();
            _ = GetMany(atlas, [new ShadowKey(new GlyphKey(font, TestRasterizer.Space, 1 + (frame / 100f), 0), 1)]);
        }

        Assert.InRange(atlas.PlotlessCount, 1, GlyphAtlas.PlotlessLimit + 1);
    }

    /// <summary>
    /// A rasterizer that fails leaves no image in the atlas over pixels that were not written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and an atlas whose test rasterizer fails to rasterize glyph 42.
    ///
    /// Steps:
    /// - Ask for the shadows of glyphs 41 and 42; then, with the rasterizer mended, look both up and ask again.
    ///
    /// Expected:
    /// - The first call throws InvalidOperationException; after it both are missing; the second finds both.
    /// </remarks>
    [Fact]
    public void GetManyShadows_RasterizerFails_ForgetsTheImages()
    {
        using Font font = TestFont.Open();
        var rasterizer = new TestRasterizer { RasterizeFails = H + 1 };
        var atlas = new GlyphAtlas(rasterizer);
        ShadowKey[] requests = [new(new GlyphKey(font, H, Size, 0), 5), new(new GlyphKey(font, H + 1, Size, 0), 5)];

        _ = Assert.Throws<InvalidOperationException>(() => GetMany(atlas, requests));

        rasterizer.RasterizeFails = null;
        Assert.All(requests, key => Assert.Equal(GlyphLookup.Missing, atlas.LookupShadow(key, out _)));
        Assert.Equal([true, true], GetMany(atlas, requests).Found);
    }

    /// <summary>
    /// A group's layer holds the shadow inside it, blur and all, whether its image was in the atlas or is made after the list is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, a shaper, the test rasterizer, an empty atlas, and a display list at scale 1.
    ///
    /// Steps:
    /// - In a group of opacity 0.5, inside a translation by (100, 20) and a scale of 2, draw the shadow of "H" at 20 px, pen 10,
    ///   baseline 50, with a blur radius of 8 and an offset of (5, 5). Resolve, and read the group. Write the same in the next frame.
    ///
    /// Expected:
    /// - Both times the group is a layer whose bounds are the shadow's quad: the image of "H" at 40 px (32 px wide) with a standard
    ///   deviation of 8 (a margin of 24 pixels, 80 pixels a side), its left edge at 100 + 2 × 15 + 1 − 24 and its top at
    ///   20 + 2 × 55 − 32 − 24.
    /// </remarks>
    [Fact]
    public void DrawTextShadow_InAGroup_IsInItsLayer()
    {
        using Font font = TestFont.Open();
        using var shaper = new TextShaper();
        var atlas = new GlyphAtlas(new TestRasterizer());
        var list = new DisplayList();

        for (int frame = 0; frame < 2; frame++)
        {
            atlas.BeginFrame();
            list.Reset();
            list.PushOpacity(0.5f);
            list.PushTransform(new Matrix3x2(2, 0, 0, 2, 100, 20));
            list.DrawTextShadow(shaper.Shape(font, "H", TestFont.Japanese), font, Size, atlas, 10, 50, new Vector2(5, 5), 8, Shade);
            list.Pop();
            list.Pop();
            Assert.Equal(frame == 0, list.HasPendingGlyphs);
            list.ResolveGlyphs(atlas);

            DisplayListReader reader = list.GetReader();
            Assert.True(reader.TryNext(out CommandTag tag) && tag == CommandTag.PushOpacity);
            GroupCommand group = reader.ReadGroup();
            Assert.True(group.Layer);
            Assert.Equal((107f, 74f, 80f, 80f), (group.X, group.Y, group.Width, group.Height));
        }
    }

    /// <summary>
    /// The values a shadow cannot have are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, a shaper, an atlas, and a display list.
    ///
    /// Steps:
    /// - Draw the shadow of "H" with the blur radius <paramref name="radius"/>, the offset (<paramref name="offset"/>, 0), and the size
    ///   <paramref name="size"/>.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException.
    /// </remarks>
    /// <param name="radius">The blur radius.</param>
    /// <param name="offset">The offset across.</param>
    /// <param name="size">The size.</param>
    [Theory]
    [InlineData(-1, 0, 20)]
    [InlineData(float.NaN, 0, 20)]
    [InlineData(float.PositiveInfinity, 0, 20)]
    [InlineData(1, float.NaN, 20)]
    [InlineData(1, 0, 0)]
    public void DrawTextShadow_InvalidValue_Throws(float radius, float offset, float size)
    {
        using Font font = TestFont.Open();
        using var shaper = new TextShaper();
        var atlas = new GlyphAtlas(new TestRasterizer());
        var list = new DisplayList();
        ShapedGlyph[] glyphs = shaper.Shape(font, "H", TestFont.Japanese).ToArray();

        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            list.DrawTextShadow(glyphs, font, size, atlas, 0, 0, new Vector2(offset, 0), radius, Shade)
        );
    }

    private static StretchedGlyph[] Read(DisplayList list)
    {
        var glyphs = new List<StretchedGlyph>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            Assert.Equal(CommandTag.StretchedGlyphs, tag);
            glyphs.AddRange(reader.ReadStretchedGlyphs(out _));
        }

        return [.. glyphs];
    }

    private static (ShadowGlyph[] Glyphs, bool[] Found) GetMany(GlyphAtlas atlas, ShadowKey[] requests)
    {
        var glyphs = new ShadowGlyph[requests.Length];
        bool[] found = new bool[requests.Length];
        atlas.GetManyShadows(requests, glyphs, found);
        return (glyphs, found);
    }
}
