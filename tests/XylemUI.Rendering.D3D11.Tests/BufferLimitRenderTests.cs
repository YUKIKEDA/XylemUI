using XylemUI.Platform.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// The limit of the GPU buffers that grow with a frame (design §5.0.2, "インスタンスのバッファの上限"): a frame that a buffer cannot
// hold is not drawn or presented, and is reported once until a frame fits. The tests lower the limit from 256 MB, so that a few
// hundred commands reach it.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class BufferLimitRenderTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Blue = Color.FromRgb(0x3366CC);

    /// <summary>
    /// A frame of more instances than the limit holds is not presented and is reported once; a frame that fits is presented and
    /// clears the record, so the next one over the limit is reported again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window and a WARP renderer whose buffer limit holds 256 instances (8,192 bytes), the instance buffer's first
    ///   size. A handler that keeps the reports.
    ///
    /// Steps:
    /// - Draw and present 10 red rectangles. Draw and present 300 blue ones, twice. Draw and present 10 blue ones. Draw and present
    ///   300 again.
    ///
    /// Expected:
    /// - The first frame is presented. The two frames of 300 are dropped, their presents add no present, and one report of
    ///   <see cref="FrameTooLargeException"/> names the instance buffer.
    /// - The frame of 10 blue is presented and its pixel is blue. The last frame of 300 is dropped and reported again: 2 reports,
    ///   3 dropped frames.
    /// </remarks>
    [Fact]
    public void Draw_OverTheInstanceLimit_IsNotPresentedAndIsReportedOnceUntilAFrameFits() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("limit", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            renderer.BufferLimit = 256 * 32;
            var reports = new List<Exception>();
            Action<ErrorReport> previous = ErrorReporting.Handler;
            ErrorReporting.Handler = report =>
            {
                if (report.Exception is FrameTooLargeException)
                {
                    reports.Add(report.Exception);
                }
            };
            try
            {
                Render(renderer, Rects(10, Red));
                uint first = PresentCount(renderer);

                Render(renderer, Rects(300, Blue));
                Assert.True(renderer.DroppedLastDraw);
                Render(renderer, Rects(300, Blue));
                Assert.Equal(first, PresentCount(renderer));
                Exception reported = Assert.Single(reports);
                Assert.Contains("instance", reported.Message, StringComparison.Ordinal);

                DisplayList fits = Rects(10, Blue);
                renderer.Draw(fits, Clear);
                Assert.False(renderer.DroppedLastDraw);
                Assert.Equal(Blue, renderer.ReadPixel(5, 5));
                renderer.Present();
                Assert.Equal(first + 1, PresentCount(renderer));

                Render(renderer, Rects(300, Blue));
                Assert.Equal(2, reports.Count);
                Assert.Equal(3, renderer.DroppedFrames);
                Assert.Equal(first + 1, PresentCount(renderer));
            }
            finally
            {
                ErrorReporting.Handler = previous;
            }
        });

    /// <summary>
    /// A frame whose shapes need more rows than the limit holds is dropped though its instances fit: the limit is on each buffer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window and a WARP renderer whose buffer limit is 8,192 bytes: 256 instances, or 85 shapes of 6 rows of 16 bytes.
    ///
    /// Steps:
    /// - Draw 100 ellipses (100 instances, 600 rows); then 10 ellipses.
    ///
    /// Expected:
    /// - The first draw is dropped; the second is drawn, an ellipse's center in its color.
    /// </remarks>
    [Fact]
    public void Draw_OverTheShapeRowLimit_IsDroppedThoughTheInstancesFit() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("rows", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            renderer.BufferLimit = 256 * 32;
            Action<ErrorReport> previous = ErrorReporting.Handler;
            ErrorReporting.Handler = _ => { };
            try
            {
                renderer.Draw(Ellipses(100), Clear);
                Assert.True(renderer.DroppedLastDraw);

                renderer.Draw(Ellipses(10), Clear);
                Assert.False(renderer.DroppedLastDraw);
                Assert.Equal(Red, renderer.ReadPixel(10, 10));
                renderer.Present();
            }
            finally
            {
                ErrorReporting.Handler = previous;
            }
        });

    /// <summary>
    /// An instance buffer that cannot grow (<c>E_OUTOFMEMORY</c>) under the limit drops the frame and keeps its old buffers: a
    /// frame that fits them draws, and the next large frame grows the buffer and draws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window and a WARP renderer with the default limit; the test hook makes the next buffer made fail as out of memory
    ///   (CreationFaults).
    ///
    /// Steps:
    /// - Draw 300 red rectangles (the buffer holds 256); draw 10 blue ones; draw 300 blue ones.
    ///
    /// Expected:
    /// - The first is dropped, and the report's result is <c>E_OUTOFMEMORY</c>. The second and the third are drawn: blue at
    ///   (5, 5), and at the 300th rectangle.
    /// </remarks>
    [Fact]
    public void Draw_WhenTheInstanceBufferCannotGrow_DropsTheFrameAndTriesAgainOnTheNext() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("memory", 400, 100);
            (int width, int height) = window.ClientSize;
            Assert.True(width >= 300);
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            CreationFaults.Fail(FaultedObject.Buffer, after: 0);
            var reports = new List<Exception>();
            Action<ErrorReport> previous = ErrorReporting.Handler;
            ErrorReporting.Handler = report =>
            {
                if (report.Exception is FrameTooLargeException)
                {
                    reports.Add(report.Exception);
                }
            };
            try
            {
                renderer.Draw(Rects(300, Red), Clear);
                Assert.True(renderer.DroppedLastDraw);
                Assert.Equal(TerraFX.Interop.Windows.E.E_OUTOFMEMORY, Assert.Single(reports).HResult);

                renderer.Draw(Rects(10, Blue), Clear);
                Assert.False(renderer.DroppedLastDraw);
                Assert.Equal(Blue, renderer.ReadPixel(5, 5));

                renderer.Draw(Rects(300, Blue), Clear);
                Assert.False(renderer.DroppedLastDraw);
                Assert.Equal(Blue, renderer.ReadPixel(299, 0));
                renderer.Present();
            }
            finally
            {
                CreationFaults.Clear();
                ErrorReporting.Handler = previous;
            }
        });

    // Rectangles of 1 x 1 along row 0 from x = 0, the first covering (0, 0) to (19, 19).
    private static DisplayList Rects(int count, Color color)
    {
        var list = new DisplayList();
        list.FillRect(0, 0, 20, 20, color);
        for (int i = 1; i < count; i++)
        {
            list.FillRect(i, 0, 1, 1, color);
        }

        return list;
    }

    private static DisplayList Ellipses(int count)
    {
        var list = new DisplayList();
        for (int i = 0; i < count; i++)
        {
            list.FillEllipse(10, 10, 8, 8, Red);
        }

        return list;
    }

    private static void Render(D3D11Renderer renderer, DisplayList list)
    {
        renderer.Draw(list, Clear);
        renderer.Present();
    }

    private static uint PresentCount(D3D11Renderer renderer)
    {
        uint count;
        Assert.True(renderer.SwapChain->GetLastPresentCount(&count) >= 0);
        return count;
    }
}
