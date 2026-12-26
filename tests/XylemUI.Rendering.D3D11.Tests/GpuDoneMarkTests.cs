using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// The marks that tell when the GPU finished a window's frame (row R2, design §2.11, "完了の印", "フェンスの無いデバイス"): the
// device's fence, or EnqueueSetEvent when it has none, and the window's event of the frame presented last. On WARP, with a hidden
// window for the swap chain.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class GpuDoneMarkTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);

    /// <summary>
    /// A window's renderer has no mark before its first present; after a present, the event is set once the GPU has finished
    /// that frame, and the mark says so; each present moves the mark to the frame it showed, on one sequence for the device.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window, and the resources of a WARP device, with its fence, and without it (EnqueueSetEvent).
    ///
    /// Steps:
    /// - Create a renderer for the window and read its mark. Draw and present; wait up to 5 s for its event. Draw and present
    ///   again, and wait again.
    ///
    /// Expected:
    /// - The device has a fence only when it is not refused, and can mark either way.
    /// - Before the first present, the frame counts as done and there is no event.
    /// - After each present the event is the same handle, it is set within 5 s, and the frame then counts as done.
    /// </remarks>
    /// <param name="refuseFence">Whether the device makes no fence.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WindowRenderer_MarksTheFramePresentedLast(bool refuseFence) =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("gpu done", 200, 100);
            (int width, int height) = window.ClientSize;
            D3D11DeviceResources.FenceRefused = refuseFence;
            D3D11DeviceResources shared;
            try
            {
                shared = D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, featureLevel10: false);
            }
            finally
            {
                D3D11DeviceResources.FenceRefused = false;
            }

            using (shared)
            {
                Assert.Equal((!refuseFence, true), (shared.HasFence, shared.CanMarkDone));
                using var renderer = D3D11Renderer.Create(shared, window.Handle, width, height, composed: false);
                Assert.Equal((true, (nint)0), (renderer.LastFrameDone, renderer.LastFrameDoneEvent));

                nint first = DrawPresentAndWait(renderer);
                Assert.Equal(first, DrawPresentAndWait(renderer));
            }
        });

    /// <summary>
    /// An offscreen renderer has no mark: its frames count as done, and there is no event to wait for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer on WARP.
    ///
    /// Steps:
    /// - Draw and present.
    ///
    /// Expected:
    /// - The frame counts as done, and the event is 0.
    /// </remarks>
    [Fact]
    public void OffscreenRenderer_HasNoMark() =>
        ui.Invoke(() =>
        {
            using var renderer = D3D11Renderer.CreateOffscreen(64, 32);
            renderer.Draw(Rectangle(), Clear);
            renderer.Present();
            Assert.Equal((true, (nint)0), (renderer.LastFrameDone, renderer.LastFrameDoneEvent));
        });

    private static nint DrawPresentAndWait(D3D11Renderer renderer)
    {
        renderer.Draw(Rectangle(), Clear);
        renderer.Present();
        nint done = renderer.LastFrameDoneEvent;
        Assert.NotEqual(0, done);
        Assert.Equal(WAIT.WAIT_OBJECT_0, WaitForSingleObject((HANDLE)done, 5000));
        Assert.True(renderer.LastFrameDone);
        return done;
    }

    private static DisplayList Rectangle()
    {
        var list = new DisplayList();
        list.FillRect(0, 0, 32, 32, Color.FromRgb(0xCC2020));
        return list;
    }
}
