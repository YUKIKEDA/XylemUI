using System.Numerics;

namespace XylemUI.Text.Tests;

// The glyphs of text inside a transform whose scale moves (design §5.0.3, "拡大が動く文字", row R13, Issue #1397): with the
// window's motion, the atlas rasterizes a glyph for each step and not for each scale, the frames allocate nothing once the steps
// are drawn, and a scale that stops is drawn at its size.
public sealed class ScaleMotionTextTests
{
    private const string Text = "Ab";
    private const float Size = 21;
    private static readonly Handle<UiNode> Node = new(1, 1);
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(16);

    /// <summary>
    /// 40,000 frames of different scales between 0.875 and 1 rasterize the two glyphs once, at the step 1; without the motion each
    /// scale rasterizes them again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font and its shaped "Ab"; an atlas of test rasterizers; a display list with a motion, and one without.
    ///
    /// Steps:
    /// - 40,000 frames 16 ms apart, the scale 0.875 + 0.125 * i / 40,000 in frame i, each frame drawing the text at 21 px in the
    ///   node's scale; the same 1,000 frames with the list without the motion, on an atlas of its own.
    ///
    /// Expected:
    /// - With the motion: 2 rasterized after the first frame (at 0.875, seen first) and 2 more at the step, 4 in all, and nothing
    ///   evicted. Without: 2,000 rasterized in 1,000 frames.
    /// </remarks>
    [Fact]
    public void Frames_ScaleMovingEveryFrame_RasterizeEachStepOnce()
    {
        using Font font = TestFont.Open();
        using var shaper = new TextShaper();
        using var atlas = new GlyphAtlas(() => new TestRasterizer());
        var motion = new ScaleMotion();
        var list = new DisplayList { Motion = motion };
        const int Frames = 40_000;
        for (int i = 0; i < Frames; i++)
        {
            Frame(list, motion, atlas, font, shaper, i * FrameTime, 0.875f + (0.125f * i / Frames));
        }

        Assert.Equal(4, atlas.RasterizeCount);
        Assert.Equal(0, atlas.EvictionCount);

        using var exact = new GlyphAtlas(() => new TestRasterizer());
        var plain = new DisplayList();
        for (int i = 0; i < 1_000; i++)
        {
            Frame(plain, null, exact, font, shaper, i * FrameTime, 0.875f + (0.125f * i / 1_000));
        }

        Assert.Equal(2_000, exact.RasterizeCount);
    }

    /// <summary>
    /// A pinch from 1 to 4 over 60 frames rasterizes the glyphs at the 8 steps it passes, and the frame 300 ms after it stops at 4
    /// draws them at 4, a step already rasterized.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, with the motion.
    ///
    /// Steps:
    /// - Frame 0 at 1; frames 1 to 60 at 1 + 3 * i / 60, 16 ms apart; frames at 4 until 400 ms after the last change.
    ///
    /// Expected:
    /// - 20 rasterized, and no more after the stop: 2 in frame 0, whose scale 1 pushes no transform; 2 in frame 1 at 1.05, where the
    ///   motion sees the transform for the first time and draws it at its scale; 2 for each of the steps 2^(1/4) to 2^2 (8 steps).
    /// </remarks>
    [Fact]
    public void Frames_Pinch1To4_RasterizeTheStepsPassed()
    {
        using Font font = TestFont.Open();
        using var shaper = new TextShaper();
        using var atlas = new GlyphAtlas(() => new TestRasterizer());
        var motion = new ScaleMotion();
        var list = new DisplayList { Motion = motion };
        int i = 0;
        for (; i <= 60; i++)
        {
            Frame(list, motion, atlas, font, shaper, i * FrameTime, 1 + (3f * i / 60));
        }

        for (; i * FrameTime < TimeSpan.FromMilliseconds(1_400); i++)
        {
            Frame(list, motion, atlas, font, shaper, i * FrameTime, 4);
        }

        Assert.Equal(20, atlas.RasterizeCount);
    }

    /// <summary>
    /// Text under a scale that keeps moving allocates nothing per frame once its steps are drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, with the motion; 100 warm-up frames at scales between 0.875 and 1.
    ///
    /// Steps:
    /// - 1,000 frames in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, each at another scale between 0.875 and 1.
    ///
    /// Expected:
    /// - 0 bytes in every window; nothing rasterized in them.
    /// </remarks>
    [Fact]
    public void Frames_ScaleMoving_AllocateNothing()
    {
        using Font font = TestFont.Open();
        using var shaper = new TextShaper();
        using var atlas = new GlyphAtlas(() => new TestRasterizer());
        var motion = new ScaleMotion();
        var list = new DisplayList { Motion = motion };
        int frame = 0;
        for (; frame < 100; frame++)
        {
            Frame(list, motion, atlas, font, shaper, frame * FrameTime, 0.875f + (0.001f * frame));
        }

        int rasterized = atlas.RasterizeCount;
        PerformanceAssert.DoesNotAllocate(1_000, _ =>
        {
            frame++;
            Frame(list, motion, atlas, font, shaper, frame * FrameTime, 0.875f + (0.0001f * (frame % 1_000)));
        });

        Assert.Equal(rasterized, atlas.RasterizeCount);
    }

    private static void Frame(DisplayList list, ScaleMotion? motion, GlyphAtlas atlas, Font font, TextShaper shaper, TimeSpan now, float scale)
    {
        motion?.Begin(now);
        atlas.BeginFrame();
        list.Reset();
        list.DrawingNode(Node);
        list.PushTransform(Matrix3x2.CreateScale(scale));
        _ = list.DrawText(shaper.Shape(font, Text, TestFont.Japanese), font, Size, atlas, 0, Size, Color.FromRgb(0x202020));
        list.Pop();
        list.ResolveGlyphs(atlas);
        motion?.EndWindowBuild();
    }
}
