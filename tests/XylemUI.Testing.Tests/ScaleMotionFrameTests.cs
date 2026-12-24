using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The frames of a window whose transform's scale moves (design §5.0.3, "拡大が動く文字", row R13): its state is written at the step
// while it moves, and one frame, asked for by a timer and not by each vsync, writes it at its scale 300 ms after its last change. The
// tree holds no text: the state's text scale is written with or without it.
public sealed class ScaleMotionFrameTests
{
    /// <summary>
    /// A scale that changed is written at its step; no frame is asked for while it waits; the frame 300 ms after the change writes
    /// it at its scale, and then nothing is left to run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box of 10 x 10 scaled by 0.9, settled.
    ///
    /// Steps:
    /// - Set the scale 0.95 and pump 16 ms; pump 100 ms; settle.
    ///
    /// Expected:
    /// - The box's state at 0.9 when settled; at 1, the step, after the change and still after 100 ms, with no frame presented in
    ///   them; at 0.95 after settling, with one more frame presented, the clock 300 ms or more past the change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_ScaleThatStops_StepThenOneFrameAtItsScale()
    {
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            box = Box().Width(10).Height(10).Background(Color.FromRgb(0xFF0000)).Transform(Matrix3x2.CreateScale(0.9f));
            return Column(box);
        });
        _ = app.PumpAndSettle();
        Assert.Equal(0.9f, TextScale(app));

        app.Tree.SetTransform(box.Node, Matrix3x2.CreateScale(0.95f));
        app.Pump(TimeSpan.FromMilliseconds(16));
        TimeSpan changed = app.Time.GetElapsedTime(0);
        int presented = app.PresentCount;
        Assert.Equal(1f, TextScale(app));

        app.Pump(TimeSpan.FromMilliseconds(100));
        Assert.Equal(presented, app.PresentCount);
        Assert.Equal(1f, TextScale(app));

        _ = app.PumpAndSettle();
        Assert.Equal(presented + 1, app.PresentCount);
        Assert.Equal(0.95f, TextScale(app));
        Assert.True(app.Time.GetElapsedTime(0) - changed >= ScaleMotion.SettleTime);
    }

    // The text scale of the window's one state that scales.
    private static float TextScale(HeadlessApp app)
    {
        foreach (StateRecord state in app.Frames.List.States)
        {
            if (state.Transform.M11 != 1)
            {
                return state.TextScale;
            }
        }

        throw new InvalidOperationException("No state scales.");
    }
}
