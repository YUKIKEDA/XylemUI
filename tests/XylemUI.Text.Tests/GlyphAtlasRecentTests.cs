using System.Runtime.CompilerServices;

namespace XylemUI.Text.Tests;

// The table of glyphs found last, in front of the atlas's dictionary (Issue #2053): Lookup finds a glyph there only while its
// region holds, and a glyph found there counts as a use of its plot, as one found in the dictionary does. The glyphs come from
// TestRasterizer: at 24 px a glyph is 19 x 19, so a 32 px plot holds one.
public sealed class GlyphAtlasRecentTests
{
    private const uint Ink = 0xFF202020;
    private const uint GlyphH = 41;

    /// <summary>
    /// A glyph whose plot was emptied is not found in the table with its old region: it is missing, and the glyph that took the
    /// plot is found there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and an atlas of one 64 px page with 32 px plots, at most 1 page: 4 plots for G0..G3 at 24 px.
    ///
    /// Steps:
    /// - Frame 1: get G0..G3. Frame 2: look G1 up twice (the second from the table). Frame 3: get G0, G2, and G3, then G4.
    /// - Look G1 and G4 up.
    ///
    /// Expected:
    /// - G4 took G1's region, and the generation changed; G1 is missing, and G4 is found in that region.
    /// </remarks>
    [Fact]
    public void Lookup_GlyphOfAnEmptiedPlot_IsMissing()
    {
        using Font font = TestFont.Open();
        var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 64, plotSize: 32, maxPages: 1);
        GlyphKey[] g = Keys(font, 5);
        AtlasGlyph[] regions = Get(atlas, g[..4]);
        atlas.BeginFrame();
        Assert.Equal(GlyphLookup.Found, atlas.Lookup(g[1], Ink, out _));
        Assert.Equal(GlyphLookup.Found, atlas.Lookup(g[1], Ink, out AtlasGlyph fromTable));
        Assert.Equal(regions[1], fromTable);
        atlas.BeginFrame();
        _ = Get(atlas, [g[0], g[2], g[3]]);
        long generation = atlas.Generation;

        AtlasGlyph g4 = Get(atlas, [g[4]])[0];

        Assert.Equal((regions[1].Page, regions[1].X, regions[1].Y), (g4.Page, g4.X, g4.Y));
        Assert.NotEqual(generation, atlas.Generation);
        Assert.Equal(GlyphLookup.Missing, atlas.Lookup(g[1], Ink, out _));
        Assert.Equal(GlyphLookup.Found, atlas.Lookup(g[4], Ink, out AtlasGlyph found));
        Assert.Equal(g4, found);
    }

    /// <summary>
    /// A glyph found in the table counts as a use of its plot in that frame, so the plot is not the one emptied next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The atlas of the test above, with G0..G3 got in frame 1.
    ///
    /// Steps:
    /// - Frame 2: look G1 up twice. Frame 3: look G1 up once more (from the table), then get G4.
    ///
    /// Expected:
    /// - G4 took the region of G0, G2, or G3, all last used in frame 1, not G1's; G1 is still found in its region.
    /// </remarks>
    [Fact]
    public void Lookup_GlyphFoundInTheTable_KeepsItsPlot()
    {
        using Font font = TestFont.Open();
        var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 64, plotSize: 32, maxPages: 1);
        GlyphKey[] g = Keys(font, 5);
        AtlasGlyph[] regions = Get(atlas, g[..4]);
        atlas.BeginFrame();
        _ = atlas.Lookup(g[1], Ink, out _);
        _ = atlas.Lookup(g[1], Ink, out _);
        atlas.BeginFrame();
        Assert.Equal(GlyphLookup.Found, atlas.Lookup(g[1], Ink, out _));

        AtlasGlyph g4 = Get(atlas, [g[4]])[0];

        Assert.Contains((g4.Page, g4.X, g4.Y), new[] { regions[0], regions[2], regions[3] }.Select(r => (r.Page, r.X, r.Y)));
        Assert.Equal(GlyphLookup.Found, atlas.Lookup(g[1], Ink, out AtlasGlyph g1));
        Assert.Equal(regions[1], g1);
    }

    /// <summary>
    /// A glyph of a font the atlas forgot is not found in the table; the other font's glyph still is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and a second font opened from the same bytes; an atlas over the test rasterizer.
    ///
    /// Steps:
    /// - Get "H" at 32 px in both fonts and look each up twice. Forget the second font. Look both up.
    ///
    /// Expected:
    /// - The second font's "H" is missing; the test font's is found in its region.
    /// </remarks>
    [Fact]
    public void Lookup_GlyphOfAForgottenFont_IsMissing()
    {
        using Font font = TestFont.Open();
        using Font other = TestFont.Open();
        var atlas = new GlyphAtlas(new TestRasterizer(), pageSize: 256, plotSize: 128, maxPages: 1);
        GlyphKey kept = new(font, GlyphH, 32, 0);
        GlyphKey forgotten = new(other, GlyphH, 32, 0);
        AtlasGlyph[] regions = Get(atlas, [kept, forgotten]);
        foreach (GlyphKey key in new[] { kept, forgotten, kept, forgotten })
        {
            Assert.Equal(GlyphLookup.Found, atlas.Lookup(key, Ink, out _));
        }

        atlas.ForgetFonts([other]);

        Assert.Equal(GlyphLookup.Missing, atlas.Lookup(forgotten, Ink, out _));
        Assert.Equal(GlyphLookup.Found, atlas.Lookup(kept, Ink, out AtlasGlyph found));
        Assert.Equal(regions[0], found);
    }

    /// <summary>
    /// Two keys that differ only in their font object are two glyphs, as GlyphKey's own equality makes them: the comparer takes the
    /// font by reference, and Font has no equality of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and a second font opened from the same bytes.
    ///
    /// Steps:
    /// - Compare keys of "H" at 32 px in the two fonts, and in the same font, with the comparer and with GlyphKey's equality.
    ///
    /// Expected:
    /// - The comparer and GlyphKey's equality agree on both pairs; equal keys have the same hash.
    /// </remarks>
    [Fact]
    public void Comparer_AgreesWithTheKeysEquality()
    {
        using Font font = TestFont.Open();
        using Font other = TestFont.Open();
        GlyphKey a = new(font, GlyphH, 32, 0);
        GlyphKey same = new(font, GlyphH, 32, 0);
        GlyphKey b = new(other, GlyphH, 32, 0);

        Assert.Equal(a.Equals(same), GlyphKeyComparer.Instance.Equals(a, same));
        Assert.Equal(a.Equals(b), GlyphKeyComparer.Instance.Equals(a, b));
        Assert.True(GlyphKeyComparer.Instance.Equals(a, same));
        Assert.False(GlyphKeyComparer.Instance.Equals(a, b));
        Assert.Equal(GlyphKeyComparer.Instance.GetHashCode(a), GlyphKeyComparer.Instance.GetHashCode(same));
    }

    /// <summary>
    /// The table takes 81,920 bytes an atlas, below the large object heap's 85,000.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Take the size of a slot and the number of slots.
    ///
    /// Expected:
    /// - 80 bytes a slot, 1,024 slots, 81,920 bytes.
    /// </remarks>
    [Fact]
    public void Table_TakesItsBytes()
    {
        Assert.Equal(80, Unsafe.SizeOf<GlyphAtlas.Recent>());
        Assert.Equal(1024, GlyphAtlas.RecentCount);
        Assert.Equal(81_920, Unsafe.SizeOf<GlyphAtlas.Recent>() * GlyphAtlas.RecentCount);
    }

    private static GlyphKey[] Keys(Font font, int count)
    {
        using var shaper = new TextShaper();
        uint[] glyphs = shaper.Shape(font, "日本語のテキスト", TestFont.Japanese).ToArray().Select(glyph => glyph.GlyphId).Distinct().ToArray();
        return [.. glyphs.Take(count).Select(id => new GlyphKey(font, id, 24, 0))];
    }

    private static AtlasGlyph[] Get(GlyphAtlas atlas, GlyphKey[] keys)
    {
        var regions = new AtlasGlyph[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            Assert.True(atlas.TryGet(keys[i], Ink, out regions[i]));
        }

        return regions;
    }
}
