using System.Numerics;
using ExternalPlot;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;

namespace XylemUI.Desktop.Tests;

// The sample that draws a plot with its own D3D11 device (design §5.0.5, row XS1), headless on WARP: the curve in the window's
// pixels is where the sample's function has it for the range the text says.
[Trait("Category", "Gpu")]
public sealed class ExternalPlotTests
{
    /// <summary>
    /// The plot shows the range that a drag, a key, and the reset button leave, at a scale other than 100 % too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample in a headless app of 320 x 240 on WARP.
    ///
    /// Steps:
    /// - Drag the plot by a quarter of its width to the right; press Left, which moves by a tenth; drag
    ///   back by a quarter; click "Reset"; turn the wheel up by a notch at a quarter of the width. Settle after
    ///   each.
    ///
    /// Expected:
    /// - The curve is drawn for x from 0, then from -5, then from -7, then from -2, then from 0 again, 20 wide each
    ///   time; then nearer, with the point under the pointer where it was.
    /// </remarks>
    /// <param name="scale">The window's scale.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(1.5f)]
    public async Task TheCurve_FollowsTheInput(float scale)
    {
        await using HeadlessApp app = await StartAsync(new WarpRenderer(), scale);
        AssertCurve(app, 0);

        int quarter = (int)(320 * scale / 4);
        Drag(quarter, 2 * quarter);
        AssertCurve(app, -5);

        _ = app.Keyboard.Press(Key.Left);
        _ = app.PumpAndSettle();
        AssertCurve(app, -7);

        Drag(2 * quarter, quarter);
        AssertCurve(app, -2);

        app.Pointer.Click(app.Find("Reset"));
        _ = app.PumpAndSettle();
        AssertCurve(app, 0);

        app.Pointer.Move(quarter, (int)(120 * scale));
        app.Pointer.Wheel(new Vector2(0, -100));
        _ = app.PumpAndSettle();
        double part = Math.Pow(1.002, -100);
        int bottom = (int)(240 * scale);
        int top = Top(app, bottom);
        AssertCurve(app, ExternalPlotApp.Start.Zoomed(part, 0.25, ((120 * scale) - top) / (bottom - top)));

        void Drag(int from, int to)
        {
            app.Pointer.Move(from, (int)(120 * scale));
            app.Pointer.Down();
            app.Pointer.Move(to, (int)(120 * scale));
            app.Pointer.Up();
            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// The plot draws again at a new size, and after the device was lost; it draws nothing while the window is hidden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, at 100 %.
    ///
    /// Steps:
    /// - Make the window 400 x 300 and settle. Hide it, press Left, and settle; show it and settle. Lose the device and give the
    ///   renderer back; settle.
    ///
    /// Expected:
    /// - The curve is right for the new size; for x from -2 once the window is back, with no frame presented while it was hidden; and
    ///   the same after the loss.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheCurve_ComesBack_AfterAResize_AHiddenWindow_AndALostDevice()
    {
        var renderer = new WarpRenderer();
        await using HeadlessApp app = await StartAsync(renderer, 1);
        Assert.True(app.Focus(app.FindByRole(SemanticsRole.Pane)[0]));

        app.Resize(400, 300);
        _ = app.PumpAndSettle();
        AssertCurve(app, 0);

        app.SetVisible(false);
        int presents = app.PresentCount;
        _ = app.Keyboard.Press(Key.Left);
        _ = app.PumpAndSettle();
        Assert.Equal(presents, app.PresentCount);
        app.SetVisible(true);
        _ = app.PumpAndSettle();
        AssertCurve(app, -2);

        ExternalSurface.LoseAll();
        ExternalSurface.Restore(() => renderer.Target.SurfaceHost!);
        _ = app.PumpAndSettle();
        AssertCurve(app, -2);
    }

    private static async Task<HeadlessApp> StartAsync(WarpRenderer renderer, float scale)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(
            ExternalPlotApp.Root,
            new HeadlessOptions
            {
                Width = 320,
                Height = 240,
                Scale = scale,
                Renderer = () => renderer,
            }
        );
        _ = app.PumpAndSettle();
        return app;
    }

    // The plot's top in a frame of a height, in physical pixels: the plot fills the window under the text.
    private static int Top(HeadlessApp app, int height) =>
        height - (int)MathF.Round(app.Tree.Nodes.GetRef(app.FindByRole(SemanticsRole.Pane)[0].Node).Layout.Rect.Height * app.Tree.MainWindow.Scale);

    // Reads the plot's pixels where the function is, for a range, or for the first one from another x.
    private static void AssertCurve(HeadlessApp app, double left) => AssertCurve(app, ExternalPlotApp.Start with { Left = left });

    private static void AssertCurve(HeadlessApp app, PlotRange range)
    {
        Color[] frame = app.Capture(out int width, out int height);
        int top = Top(app, height);
        int checkedColumns = 0;

        // Not the first and the last pixels: the ring of the focus is there.
        for (int x = 7; x < width - 6; x += 7)
        {
            double at = range.Left + ((x + 0.5) * range.Width / width);
            double y = (range.Bottom + range.Height - ExternalPlotApp.ValueAt(at)) / range.Height * (height - top);

            // The button covers the top right corner.
            if (x > width / 2 && y < 60 * app.Tree.MainWindow.Scale)
            {
                continue;
            }

            checkedColumns++;
            Color on = frame[((top + (int)y) * width) + x];
            Assert.True(Near(on, ExternalPlotApp.Curve), $"column {x}: {on} at the curve, {range}");
            Color off = frame[((top + (((int)y + ((height - top) / 2)) % (height - top))) * width) + x];
            Assert.False(Near(off, ExternalPlotApp.Curve), $"column {x}: {off} away from the curve, {range}");
        }

        Assert.True(checkedColumns > 20);

        static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 60;
    }
}
