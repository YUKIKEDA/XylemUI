using System.Runtime.InteropServices;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// Two windows that draw glyphs from one atlas (row MW1, design §6.0.1, "グリフアトラス"): a glyph is rasterized once for both, and a
// window whose glyphs lost their room to the other's builds its lists again before it draws them.
[Collection(UiThreadGroup.Name)]
public sealed class SharedAtlasTests(UiThreadFixture ui) : IDisposable
{
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// The second window that shows a text rasterizes none of its glyphs: they are in the atlas from the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows with one atlas.
    ///
    /// Steps:
    /// - Mount "日本" at 24 px in the first, read the number of glyphs rasterized, and mount the same in the second.
    ///
    /// Expected:
    /// - The first rasterized 2 glyphs; the second none; both draw the same coverage.
    /// </remarks>
    [Fact]
    public void TwoWindows_WithTheSameText_RasterizeItOnce() =>
        ui.Invoke(() =>
        {
            var atlas = SmallAtlas();
            using TextScene first = Open(atlas, static () => "日本");
            int once = atlas.RasterizeCount;

            using TextScene second = Open(atlas, static () => "日本");

            Assert.Equal(2, once);
            Assert.Equal(once, atlas.RasterizeCount);
            Assert.Equal(Drawn(first, atlas), Drawn(second, atlas));
            Assert.Equal(2, Drawn(second, atlas).Count);
        });

    /// <summary>
    /// A window at rest whose glyphs another window evicted draws them right in its next frame, also when that frame builds a popup's
    /// list alone: the window's own list is built again in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An atlas of 4 plots in steady state, each with room for one 24 px glyph. The first window shows "日本" and an open popup with
    ///   "ト"; settled. The second shows "W": the 4 plots are full.
    ///
    /// Steps:
    /// - The second window's text becomes "X", which evicts a glyph of the first. The popup's text becomes "W", which builds the
    ///   popup's list alone when nothing was evicted; run the first window's frame.
    ///
    /// Expected:
    /// - A plot was evicted before that frame. The frame built the window's list, and the window and the popup draw the coverage that
    ///   the same window draws with an atlas of its own.
    /// </remarks>
    [Fact]
    public void PopupAloneChanged_AfterAnotherWindowEvicted_BuildsEveryList() =>
        ui.Invoke(() =>
        {
            var atlas = SmallAtlas();
            var popup = Signal.Create("ト");
            var other = Signal.Create("W");
            using TextScene first = OpenWithPopup(atlas, "日本", popup);
            using TextScene second = Open(atlas, () => other.Get());
            other.Set("X");
            second.Draw();
            int evictions = atlas.EvictionCount;
            int builds = first.Window.MainBuilds;

            popup.Set("W");
            first.Draw();

            Assert.True(evictions > 0);
            Assert.Equal(builds + 1, first.Window.MainBuilds);
            Assert.Equal(Alone("日本", "W"), Drawn(first, atlas));
        });

    /// <summary>
    /// A new glyph of a popup that takes the room of the window's own list, which another window's frame left unprotected, builds the
    /// window's list again in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An atlas of 4 plots in steady state, each with room for one 24 px glyph. The first window shows "日本" and an open popup with
    ///   "ト"; settled. The second window opened after it and shows "W": the 4 plots are full, and nothing was evicted.
    ///
    /// Steps:
    /// - The popup's text becomes "X"; run the first window's frame.
    ///
    /// Expected:
    /// - Nothing was evicted before the frame, and a plot was in it. The frame built the window's list, and the window and the popup
    ///   draw the coverage that the same window draws with an atlas of its own.
    /// </remarks>
    [Fact]
    public void PopupAloneChanged_ItsGlyphEvictsTheWindows_BuildsEveryList() =>
        ui.Invoke(() =>
        {
            var atlas = SmallAtlas();
            var popup = Signal.Create("ト");
            using TextScene first = OpenWithPopup(atlas, "日本", popup);
            using TextScene second = Open(atlas, static () => "W");
            int before = atlas.EvictionCount;
            int builds = first.Window.MainBuilds;

            popup.Set("X");
            first.Draw();

            Assert.Equal(0, before);
            Assert.True(atlas.EvictionCount > 0);
            Assert.Equal(builds + 1, first.Window.MainBuilds);
            Assert.Equal(Alone("日本", "X"), Drawn(first, atlas));
        });

    /// <summary>
    /// Two windows that draw in turn and need together more than the atlas keeps in steady state do not evict each other's glyphs: the
    /// atlas holds both, over its maximum, and no frame rasterizes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An atlas of 4 plots in steady state and at most 8, each with room for one 24 px glyph. Two windows, of 3 glyphs each.
    ///
    /// Steps:
    /// - Draw both once more. Then draw both in turn 5 times, each building its list.
    ///
    /// Expected:
    /// - The 5 rounds rasterize nothing and evict nothing.
    /// </remarks>
    [Fact]
    public void WindowsThatDrawInTurn_KeepTheirGlyphs() =>
        ui.Invoke(() =>
        {
            var atlas = SmallAtlas();
            using TextScene first = Open(atlas, static () => "日本語");
            using TextScene second = Open(atlas, static () => "WXY");
            DrawAgain(first);
            DrawAgain(second);
            (int, int) before = (atlas.RasterizeCount, atlas.EvictionCount);

            for (int round = 0; round < 5; round++)
            {
                DrawAgain(first);
                DrawAgain(second);
            }

            Assert.Equal(before, (atlas.RasterizeCount, atlas.EvictionCount));
            Assert.Equal(3, Drawn(first, atlas).Count);
            Assert.Equal(3, Drawn(second, atlas).Count);
        });

    /// <summary>
    /// A window that finds the atlas full of glyphs another window drew in the same frame of the atlas draws every glyph all the same,
    /// in its one frame: it starts a frame of the atlas of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An atlas of at most 8 plots, each with room for one 24 px glyph. The first window shows 6 glyphs, the second 3 others; the
    ///   second drew last.
    ///
    /// Steps:
    /// - Draw the first window again.
    ///
    /// Expected:
    /// - A glyph was refused for want of room, and the window draws its 6 glyphs, with the coverage it draws with an atlas of its own.
    /// </remarks>
    [Fact]
    public void AtlasFullOfAnotherWindowsGlyphs_StillDrawsEveryGlyph() =>
        ui.Invoke(() =>
        {
            var atlas = SmallAtlas();
            using TextScene first = Open(atlas, static () => "日本語のテキ");
            using TextScene second = Open(atlas, static () => "WXY");
            int refused = atlas.RefusedCount;

            DrawAgain(first);

            Assert.True(atlas.RefusedCount > refused);
            Assert.Equal(6, Drawn(first, atlas).Count);
            Assert.Equal(Alone("日本語のテキ", null), Drawn(first, atlas));
        });

    // One 64 px page of 32 px plots in steady state, two at most; a glyph of 24 px takes a plot.
    private static GlyphAtlas SmallAtlas() => new(new TestRasterizer(), pageSize: 64, plotSize: 32, maxPages: 1);

    private TextScene Open(GlyphAtlas atlas, Func<string> text)
    {
        var scene = new TextScene(_font, atlas) { UiLocale = Locale.Parse("ja") };
        scene.Mount(() => Elements.Text(text).FontSize(24));
        Settle(scene);
        return scene;
    }

    private TextScene OpenWithPopup(GlyphAtlas atlas, string text, Signal<string> popup)
    {
        var scene = new TextScene(_font, atlas) { UiLocale = Locale.Parse("ja") };
        var open = Signal.Create(true);
        scene.Mount(() =>
            Column(Elements.Text(text).FontSize(24), Box().Width(10).Height(10).Popup(open, () => Elements.Text(() => popup.Get()).FontSize(24)))
        );
        Settle(scene);
        return scene;
    }

    // What a window with an atlas of its own, with room for everything, draws.
    private List<string> Alone(string text, string? popup)
    {
        var atlas = new GlyphAtlas(new TestRasterizer());
        using TextScene scene = popup is null ? Open(atlas, () => text) : OpenWithPopup(atlas, text, Signal.Create(popup));
        return Drawn(scene, atlas);
    }

    private static void Settle(TextScene scene)
    {
        for (int i = 0; i < 10 && scene.Scheduler.Pending; i++)
        {
            scene.Draw();
        }

        Assert.False(scene.Scheduler.Pending);
    }

    private static void DrawAgain(TextScene scene)
    {
        Invalidation.Invalidate(scene.Tree, scene.Tree.Root, ChangeKind.Color);
        scene.Draw();
    }

    // Each glyph the window's lists draw: where, and the coverage the atlas holds at its place now.
    private static List<string> Drawn(TextScene scene, GlyphAtlas atlas)
    {
        var glyphs = new List<string>();
        Read(scene.Window.List);
        foreach (PopupHandle popup in scene.Tree.Popups.Opened)
        {
            Read(popup.List);
        }

        return glyphs;

        void Read(DisplayList list)
        {
            DisplayListReader reader = list.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                Assert.Equal(CommandTag.GlyphRun, tag);
                foreach (GlyphInstance glyph in reader.ReadGlyphRun().Glyphs)
                {
                    int stride = atlas.GetPageSize(GlyphCoverage.Gray);
                    ReadOnlySpan<byte> page = atlas.GetPagePixels(GlyphCoverage.Gray, glyph.Page);
                    var coverage = new List<byte>();
                    for (int row = 0; row < glyph.Height; row++)
                    {
                        coverage.AddRange(page.Slice(((glyph.AtlasY + row) * stride) + glyph.AtlasX, glyph.Width));
                    }

                    glyphs.Add($"{glyph.X},{glyph.Y} {Convert.ToHexString(CollectionsMarshal.AsSpan(coverage))}");
                }
            }
        }
    }
}
