using System.Numerics;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent.Tests;

// Text under a scale that moves, in a window, headless and on WARP (design §5.0.3, "拡大が動く文字", row R13, Issue #1397): the
// atlas stays bounded over 40,000 frames of a transition that never comes back to the same scale, and the step that moving text is
// drawn at looks as the pictures show. Here and not in XylemUI.Testing.Tests: this project is the one that has the WARP renderer.
public sealed class ScaleMotionAtlasTests
{
    private const string Words = "Kat Larrson 日本語";

    // The step of the phase of a scale that does not come back: (sqrt(5) - 1) / 2, the pinch scenario's irrational step.
    private const double Phase = 0.6180339887498949;

    /// <summary>
    /// 40,000 frames of a text leaf whose scale is new in every frame keep the atlas bounded: the glyphs are rasterized at the steps,
    /// the space (a glyph of size 0) included, and nothing is evicted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of 200 x 60, headless or with WARP, of a box over the text "Kat Larrson 日本語" at 14; settled.
    ///
    /// Steps:
    /// - 40,000 frames of 16 ms; before each, set the box's scale to 0.875 + 0.125 frac(i (sqrt(5) - 1) / 2) for frame i, a phase moved
    ///   by an irrational step, so that no two frames have the same scale. (A transition turned at a fixed period does not do this:
    ///   under the fake clock its curve repeats with the period, 2 different scales headless and 278 on WARP over 40,000 frames.)
    ///   Read the atlas's counts after frame 1,000 and after the last, write them to the output, and settle (which draws the text once
    ///   at its last scale, after the counts).
    ///
    /// Expected:
    /// - 40,000 different scales set, and on WARP as many drawn (the box's transform in the frame's list); the glyphs rasterized, the
    ///   glyphs cached with no plot (the space's), and the atlas pages the same after the last frame as after frame 1,000; nothing
    ///   evicted.
    /// </remarks>
    /// <param name="warp">Whether the app draws on WARP, with DirectWrite's rasterizer; else headless, whose glyphs have no size.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Frames_TextUnderATransitionThatNeverRepeats_KeepTheAtlasBounded(bool warp)
    {
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                box = Box(Elements.Text(Words).FontSize(14));
                return Column(box);
            },
            new HeadlessOptions
            {
                Width = 200,
                Height = 60,
                Renderer = warp ? () => new WarpRenderer() : null,
            }
        );
        _ = app.PumpAndSettle();
        int settled = app.Atlas.RasterizeCount;
        (int Rasterized, int Plotless, int Pages) early = default;
        var scales = new HashSet<float>();
        var drawn = new HashSet<float>();
        const int Frames = 40_000;
        for (int i = 0; i < Frames; i++)
        {
            if (i == 1_000)
            {
                early = (app.Atlas.RasterizeCount, app.Atlas.PlotlessCount, Pages(app));
            }

            float scale = 0.875f + (0.125f * (float)((i * Phase) % 1));
            _ = scales.Add(scale);
            app.Tree.SetTransform(box.Node, Matrix3x2.CreateScale(scale));
            app.Pump(TimeSpan.FromMilliseconds(16));
            foreach (StateRecord state in app.Frames.List.States)
            {
                if (state.Transform.M11 != 1)
                {
                    _ = drawn.Add(state.Transform.M11);
                }
            }
        }

        (int Rasterized, int Plotless, int Pages) end = (app.Atlas.RasterizeCount, app.Atlas.PlotlessCount, Pages(app));

        // Settled, the text is drawn once at its last scale, its own size: 14 glyphs more, which the counts above leave out.
        _ = app.PumpAndSettle();
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"warp {warp}: {scales.Count} scales set, {drawn.Count} drawn; rasterized {settled} settled, {early.Rasterized} at frame 1,000, {end.Rasterized} at the end; "
                + $"plotless {early.Plotless} and {end.Plotless}; pages {early.Pages} and {end.Pages}; evicted {app.Atlas.EvictionCount}"
        );

        Assert.Equal(Frames, scales.Count);
        if (warp)
        {
            Assert.Equal(Frames, drawn.Count);
        }

        Assert.Equal(early, end);
        Assert.Equal(0, app.Atlas.EvictionCount);
    }

    /// <summary>
    /// Text at 0.9 and at 1.3, each while its scale moves (drawn at the step above it, 1 and 2^(1/2), and scaled down) beside the
    /// same text still at that scale (drawn at its size): the pictures the design asked to show the owner, kept as goldens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of 420 x 180 with WARP, of two rows of two boxes of 140 x 40 holding the text "Kat Larrson 日本語" at 14, 50 apart
    ///   and 30 from the edges, so that a box scaled about its center to 1.3 stays in the window and clear of its neighbor: the left
    ///   box of each row starts at 0.85 (the first row) or 1.25 (the second), the right one at 0.9 or 1.3; settled.
    ///
    /// Steps:
    /// - Set the left boxes' scales to 0.9 and 1.3 and pump 16 ms; compare with the golden of the moving text; settle; compare with
    ///   the golden of the text stopped.
    ///
    /// Expected:
    /// - Both frames match their goldens; once stopped, each left box draws as its right one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_TextAt09And13_MovingAtTheStepAndStoppedAtItsSize()
    {
        Element slow = default;
        Element fast = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(Row(slow = Scaled(0.85f), Scaled(0.9f)).Gap(50), Row(fast = Scaled(1.25f), Scaled(1.3f)).Gap(50))
                    .Gap(30)
                    .Padding(30)
                    .Background(Color.FromRgb(0xFFFFFF)),
            new HeadlessOptions
            {
                Width = 420,
                Height = 180,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        app.Tree.SetTransform(slow.Node, Matrix3x2.CreateScale(0.9f));
        app.Tree.SetTransform(fast.Node, Matrix3x2.CreateScale(1.3f));
        app.Pump(TimeSpan.FromMilliseconds(16));
        await app.MatchesGoldenAsync("scale-motion-moving.png");

        _ = app.PumpAndSettle();
        await app.MatchesGoldenAsync("scale-motion-stopped.png");
    }

    // The atlas's pages of both coverages.
    private static int Pages(HeadlessApp app) => app.Atlas.GetPageCount(GlyphCoverage.Gray) + app.Atlas.GetPageCount(GlyphCoverage.Rgb);

    private static Element Scaled(float scale) =>
        Box(Elements.Text(Words).FontSize(14).Foreground(Color.FromRgb(0x202020))).Width(140).Height(40).Transform(Matrix3x2.CreateScale(scale));
}
