using System.Numerics;

namespace XylemUI.Core.Tests;

// The text scales of a window's transforms between builds (design §5.0.3, "拡大が動く文字", row R13): the step a moving scale is
// drawn at, when a scale counts as moving and as stopped, the deadline of the frame that draws it at its size, and the transforms
// forgotten.
public sealed class ScaleMotionTests
{
    private static readonly NodeHandle Node = new(1, 1);
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    /// <summary>
    /// A moving scale is drawn at the power of 2^(1/4) at or above it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Step 1, 0.9, 0.875, 0.84, 1.3, 2, and 3.
    ///
    /// Expected:
    /// - 1, 1, 1, 2^(-1/4), 2^(1/2), 2, and 2^(7/4): never below the scale, and shrunk by no less than 2^(-1/4).
    /// </remarks>
    /// <param name="scale">The scale.</param>
    /// <param name="quarters">The step, in quarters of a doubling.</param>
    [Theory]
    [InlineData(1f, 0)]
    [InlineData(0.9f, 0)]
    [InlineData(0.875f, 0)]
    [InlineData(0.84f, -1)]
    [InlineData(1.3f, 2)]
    [InlineData(2f, 4)]
    [InlineData(3f, 7)]
    public void Step_Scale_IsThePowerAtOrAbove(float scale, int quarters)
    {
        float step = ScaleMotion.Step(scale);

        Assert.Equal(MathF.Pow(2, quarters / 4f), step, 5);
        Assert.True(step >= scale * 0.99999f);
        Assert.True(scale / step >= MathF.Pow(2, -0.25f) * 0.99999f);
    }

    /// <summary>
    /// A transform seen for the first time, or whose scale stays, is drawn at its scale; one whose scale changed is drawn at the step
    /// until its scale has stayed the same for 300 ms, and the deadline is when it stops.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A motion.
    ///
    /// Steps:
    /// - Builds 16 ms apart: 0.9 at 0 ms; 0.9; 0.95 at 32 ms; then 0.95 until 400 ms.
    ///
    /// Expected:
    /// - 0.9 and 0.9 with no deadline; then 1 (the step), with the deadline 332 ms, until the build at 320 ms; 0.95 from the build
    ///   at 336 ms.
    /// </remarks>
    [Fact]
    public void TextScale_ChangeThenStill_StepUntil300Ms()
    {
        var motion = new ScaleMotion();

        Assert.Equal(0.9f, Build(motion, TimeSpan.Zero, 0.9f));
        Assert.Equal(0.9f, Build(motion, Frame, 0.9f));
        Assert.Null(motion.Deadline);
        Assert.Equal(1f, Build(motion, 2 * Frame, 0.95f));
        Assert.Equal(TimeSpan.FromMilliseconds(332), motion.Deadline);
        for (int i = 3; i * Frame < TimeSpan.FromMilliseconds(400); i++)
        {
            float expected = i * Frame < TimeSpan.FromMilliseconds(332) ? 1f : 0.95f;
            Assert.Equal(expected, Build(motion, i * Frame, 0.95f));
        }
    }

    /// <summary>
    /// A scale that changes less often than the frames, 30 times a second under frames at 120 a second, moves until 300 ms after
    /// its last change: no frame between its changes draws it at its scale.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A motion; its transform seen at 1.
    ///
    /// Steps:
    /// - Frames every 1/120 s for 2 s; the scale changes every fourth, by 0.001 from 0.99 down; then frames at the last scale for
    ///   0.5 s.
    ///
    /// Expected:
    /// - Every frame of the 2 s draws at 1, the step; the frames from 300 ms after the last change draw at the scale.
    /// </remarks>
    [Fact]
    public void TextScale_ChangesSparserThanFrames_KeepTheStep()
    {
        var motion = new ScaleMotion();
        TimeSpan frame = TimeSpan.FromSeconds(1.0 / 120);
        _ = Build(motion, TimeSpan.Zero, 1);
        float scale = 1;
        TimeSpan last = TimeSpan.Zero;
        int i = 1;
        for (; i <= 240; i++)
        {
            if (i % 4 == 1)
            {
                scale = 0.99f - (0.001f * (i / 4));
                last = i * frame;
            }

            Assert.Equal(1f, Build(motion, i * frame, scale));
        }

        for (; i <= 300; i++)
        {
            float expected = (i * frame) - last >= ScaleMotion.SettleTime ? scale : 1f;
            Assert.Equal(expected, Build(motion, i * frame, scale));
        }
    }

    /// <summary>
    /// Transforms are known by their node and their order in its draw, and a build of the window's list forgets the ones it did not
    /// push.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A motion.
    ///
    /// Steps:
    /// - A build of two transforms of one node at 2 and 3; a build of the first alone, at 2.5; a build of both at 2.5 and 3.
    ///
    /// Expected:
    /// - 2 known after the first build, 1 after the second; in the third, the first at its step (2^(3/2)) and the second, seen
    ///   again for the first time, at 3.
    /// </remarks>
    [Fact]
    public void TextScale_NodeAndOrder_KnowATransform()
    {
        var motion = new ScaleMotion();
        motion.Begin(TimeSpan.Zero);
        _ = motion.TextScale(Node, 0, 2);
        _ = motion.TextScale(Node, 1, 3);
        motion.EndWindowBuild();
        Assert.Equal(2, motion.Count);

        motion.Begin(Frame);
        _ = motion.TextScale(Node, 0, 2.5f);
        motion.EndWindowBuild();
        Assert.Equal(1, motion.Count);

        motion.Begin(2 * Frame);
        Assert.Equal(MathF.Pow(2, 1.5f), motion.TextScale(Node, 0, 2.5f), 5);
        Assert.Equal(3f, motion.TextScale(Node, 1, 3));
        motion.EndWindowBuild();
    }

    /// <summary>
    /// A display list with a motion writes a moving transform's state at the step, and its text in the step's pixels.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list with a motion.
    ///
    /// Steps:
    /// - Two builds 16 ms apart, each of a node that pushes a scale (0.9, then 0.95) and fills a rectangle in it.
    ///
    /// Expected:
    /// - The first state's text scale is 0.9, the second's 1.
    /// </remarks>
    [Fact]
    public void PushTransform_MovingScale_StateAtTheStep()
    {
        var motion = new ScaleMotion();
        var list = new DisplayList { Motion = motion };

        Assert.Equal(0.9f, Draw(list, motion, TimeSpan.Zero, 0.9f));
        Assert.Equal(1f, Draw(list, motion, Frame, 0.95f));
    }

    private static float Build(ScaleMotion motion, TimeSpan now, float scale)
    {
        motion.Begin(now);
        float drawn = motion.TextScale(Node, 0, scale);
        motion.EndWindowBuild();
        return drawn;
    }

    private static float Draw(DisplayList list, ScaleMotion motion, TimeSpan now, float scale)
    {
        motion.Begin(now);
        list.Reset();
        list.DrawingNode(Node);
        list.PushTransform(Matrix3x2.CreateScale(scale));
        list.FillRect(0, 0, 10, 10, Color.FromRgb(0x202020));
        list.Pop();
        motion.EndWindowBuild();
        return list.States[0].TextScale;
    }
}
