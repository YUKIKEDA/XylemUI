namespace XylemUI.Text.Tests;

// What the glyph atlas keeps of glyphs that take no room on its pages, and the sizes and lifetimes it accepts (Issue #1174): a glyph
// with no ink (a space) and a key that stands for a color glyph are cached with no plot, so no eviction forgets them.
public sealed class GlyphAtlasBoundsTests
{
    /// <summary>
    /// The glyphs with no ink that the atlas keeps are bounded: a space asked for at many sizes, one size a frame, as a zoom does,
    /// leaves at most <see cref="GlyphAtlas.PlotlessLimit"/> of them after the next frame starts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, the test rasterizer, and an empty atlas.
    ///
    /// Steps:
    /// - For 10,000 sizes from 8 px in steps of 0.01, start a frame and get the space at that size; start a frame.
    ///
    /// Expected:
    /// - At most PlotlessLimit glyphs with no plot are cached.
    /// </remarks>
    [Fact]
    public void GlyphsWithNoInk_AtManySizes_AreBounded()
    {
        using Font font = TestFont.Open();
        var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 256, plotSize: 128, maxPages: 1);
        for (int i = 0; i < 10_000; i++)
        {
            atlas.BeginFrame();
            Assert.True(atlas.TryGet(new GlyphKey(font, TestRasterizer.Space, 8 + (i * 0.01f), 0), out _));
        }

        atlas.BeginFrame();

        Assert.InRange(atlas.PlotlessCount, 0, GlyphAtlas.PlotlessLimit);
    }

    /// <summary>
    /// The keys that stand for a color glyph are bounded the same way: a color glyph asked for in grayscale at many sizes, one size
    /// a frame, leaves at most <see cref="GlyphAtlas.PlotlessLimit"/> keys with no plot after the next frame starts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, the test rasterizer with glyph 300 a color glyph, and an empty atlas.
    ///
    /// Steps:
    /// - For 10,000 sizes from 8 px in steps of 0.01, start a frame and get glyph 300 in grayscale at that size; start a frame.
    ///
    /// Expected:
    /// - At most PlotlessLimit keys with no plot are cached.
    /// </remarks>
    [Fact]
    public void KeysOfColorGlyphs_AtManySizes_AreBounded()
    {
        using Font font = TestFont.Open();
        var rasterizer = new TestRasterizer();
        rasterizer.ColorGlyphs[300] = false;
        var atlas = new GlyphAtlas(rasterizer, pageSize: 256, plotSize: 128, maxPages: 1);
        for (int i = 0; i < 10_000; i++)
        {
            atlas.BeginFrame();
            _ = atlas.TryGet(new GlyphKey(font, 300, 8 + (i * 0.01f), 0), out _);
        }

        atlas.BeginFrame();

        Assert.InRange(atlas.PlotlessCount, 0, GlyphAtlas.PlotlessLimit);
    }

    /// <summary>
    /// GetMany, the way a frame's text gets its glyphs, is bounded the same way: a space and a color glyph in grayscale asked for
    /// together at many sizes, one size a frame, leave at most <see cref="GlyphAtlas.PlotlessLimit"/> glyphs with no plot after
    /// the next frame starts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, an atlas of test rasterizers with glyph 300 a color glyph, on one thread.
    ///
    /// Steps:
    /// - For 10,000 sizes from 8 px in steps of 0.01, start a frame and ask GetMany for the space and glyph 300 at that size; start
    ///   a frame.
    ///
    /// Expected:
    /// - At most PlotlessLimit glyphs with no plot are cached.
    /// </remarks>
    [Fact]
    public void GlyphsWithNoPlot_FromGetMany_AreBounded()
    {
        using Font font = TestFont.Open();
        using var atlas = new GlyphAtlas(
            () =>
            {
                var rasterizer = new TestRasterizer();
                rasterizer.ColorGlyphs[300] = false;
                return rasterizer;
            },
            pageSize: 256,
            plotSize: 128,
            maxPages: 1,
            threads: 1
        );
        var requests = new GlyphRequest[2];
        var glyphs = new AtlasGlyph[2];
        bool[] found = new bool[2];
        for (int i = 0; i < 10_000; i++)
        {
            atlas.BeginFrame();
            float size = 8 + (i * 0.01f);
            requests[0] = new GlyphRequest(new GlyphKey(font, TestRasterizer.Space, size, 0), 0xFF000000);
            requests[1] = new GlyphRequest(new GlyphKey(font, 300, size, 0), 0xFF000000);
            atlas.GetMany(requests, glyphs, found);
        }

        atlas.BeginFrame();

        Assert.InRange(atlas.PlotlessCount, 0, GlyphAtlas.PlotlessLimit);
    }

    /// <summary>
    /// The frame that forgets the glyphs with no plot allocates nothing, and forgets them all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font, the test rasterizer, and an atlas that has forgotten once (so that what runs is compiled).
    ///
    /// Steps:
    /// - In one frame, get the space at PlotlessLimit + 1 sizes; start a frame, counting the bytes this thread allocates.
    ///
    /// Expected:
    /// - 0 bytes; no glyph with no plot is left.
    /// </remarks>
    [Fact]
    public void FrameThatForgets_AllocatesNothing()
    {
        using Font font = TestFont.Open();
        var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 256, plotSize: 128, maxPages: 1);
        Fill(atlas, font);
        atlas.BeginFrame();
        Fill(atlas, font);

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        atlas.BeginFrame();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(0, atlas.PlotlessCount);

        static void Fill(GlyphAtlas atlas, Font font)
        {
            for (int i = 0; i <= GlyphAtlas.PlotlessLimit; i++)
            {
                Assert.True(atlas.TryGet(new GlyphKey(font, TestRasterizer.Space, 8 + (i * 0.01f), 0), out _));
            }
        }
    }

    /// <summary>
    /// A font's bytes go when it is disposed, even while the atlas keeps one of its glyphs with no ink.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A font of the test font's bytes, the test rasterizer, and an empty atlas that outlives the font.
    ///
    /// Steps:
    /// - Get the space of the font; dispose the font; collect.
    ///
    /// Expected:
    /// - The font's bytes are collected.
    /// </remarks>
    [Fact]
    public void DisposedFont_WithAGlyphKept_ReleasesItsBytes()
    {
        var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 256, plotSize: 128, maxPages: 1);
        WeakReference bytes = KeepASpace(atlas);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(bytes.IsAlive);
        GC.KeepAlive(atlas);
    }

    /// <summary>
    /// A page whose pixels would not fit one array is refused when the atlas is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test rasterizer.
    ///
    /// Steps:
    /// - Make an atlas with grayscale pages of 65,536 px.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException: 65,536 × 65,536 bytes is more than an array holds.
    /// </remarks>
    [Fact]
    public void PageTooLargeForAnArray_IsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphAtlas(new TestRasterizer(), pageSize: 65_536, plotSize: 256, maxPages: 1));

    /// <summary>
    /// A disposed atlas refuses to rasterize a glyph, as <see cref="GlyphAtlas.GetMany"/> does, and still finds the glyphs it holds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and an atlas of rasterizers it made, with "H" in it, disposed.
    ///
    /// Steps:
    /// - Get "I", which is not in the atlas; get and look up "H".
    ///
    /// Expected:
    /// - ObjectDisposedException for "I"; "H" is found by both.
    /// </remarks>
    [Fact]
    public void DisposedAtlas_TryGet_RefusesToRasterize()
    {
        using Font font = TestFont.Open();
        var atlas = new GlyphAtlas(() => new TestRasterizer(), pageSize: 256, plotSize: 128, maxPages: 1, threads: 1);
        var held = new GlyphKey(font, 41, 32, 0);
        Assert.True(atlas.TryGet(held, out _));
        atlas.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => atlas.TryGet(new GlyphKey(font, 42, 32, 0), out _));
        Assert.True(atlas.TryGet(held, out _));
        Assert.Equal(GlyphLookup.Found, atlas.Lookup(held, 0xFF000000, out _));
    }

    // Gets the space of a font that is then disposed, and returns a weak reference to its bytes.
    private static WeakReference KeepASpace(GlyphAtlas atlas)
    {
        var font = TestFont.Open();
        Assert.True(atlas.TryGet(new GlyphKey(font, TestRasterizer.Space, 24, 0), out _));
        var bytes = new WeakReference(font.PinnedBytes);
        font.Dispose();
        return bytes;
    }
}
