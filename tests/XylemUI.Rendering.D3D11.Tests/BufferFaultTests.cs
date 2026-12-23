using System.Numerics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// A buffer of the renderer that fails to be made while it grows (Issue #1157): the draw throws the failure, the renderer keeps no
// buffer it released and unmaps only what it mapped, and the next draw makes the buffer again.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class BufferFaultTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Accent = Color.FromRgb(0x3366CC);

    /// <summary>
    /// When the instance buffer fails to grow, the old one is released once: Dispose does not release it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 64 x 64, with 256 instances; two more references held to its instance buffer.
    ///
    /// Steps:
    /// - Ask the next buffer to fail; draw 300 rectangles; dispose the renderer; release the two references.
    ///
    /// Expected:
    /// - The draw throws the failure; the renderer holds no instance buffer after it; the first release leaves 1 reference, the
    ///   second 0: the renderer released the buffer once.
    /// </remarks>
    [Fact]
    public void InstancesThatFailToGrow_AreReleasedOnce() =>
        ui.Invoke(() =>
        {
            var renderer = D3D11Renderer.CreateOffscreen(64, 64);
            var old = (IUnknown*)renderer.InstanceBuffer;
            _ = old->AddRef();
            _ = old->AddRef();
            DisplayList list = Rects(300);
            BufferCreationFaults.Fail(after: 0);
            try
            {
                _ = Assert.Throws<InvalidOperationException>(() => renderer.Draw(list, Clear));
                Assert.Equal(0, renderer.InstanceBuffer);
            }
            finally
            {
                BufferCreationFaults.Clear();
                renderer.Dispose();
            }

            Assert.Equal(1u, old->Release());
            Assert.Equal(0u, old->Release());
        });

    /// <summary>
    /// When the state rows fail to grow inside a draw, the draw throws the failure and unmaps only the buffers it mapped, and the
    /// next draw makes the rows again and draws the frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 64 x 64, whose state rows hold 8 states; a list of 12 rotated rectangles, each in a transform
    ///   of its own, over a rectangle of the accent that covers the texture.
    ///
    /// Steps:
    /// - Ask the next buffer to fail; draw the list; draw it again; read the pixel (2, 2).
    ///
    /// Expected:
    /// - The first draw throws the failure; the second draws, and the pixel is the accent.
    /// </remarks>
    [Fact]
    public void StateRowsThatFailToGrow_ThrowAndAreMadeAgain() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(64, 64);
            var list = new DisplayList();
            list.FillRect(0, 0, 64, 64, Accent);
            for (int i = 0; i < 12; i++)
            {
                list.PushTransform(Matrix3x2.CreateRotation(0.1f * (i + 1), new Vector2(40, 40)));
                list.FillRect(36, 36, 8, 8, Color.FromRgb(0xE8E8E8));
                list.Pop();
            }

            BufferCreationFaults.Fail(after: 0);
            try
            {
                _ = Assert.Throws<InvalidOperationException>(() => renderer.Draw(list, Clear));
            }
            finally
            {
                BufferCreationFaults.Clear();
            }

            renderer.Draw(list, Clear);

            Assert.Equal(Accent, renderer.ReadPixel(2, 2));
        });

    private static DisplayList Rects(int count)
    {
        var list = new DisplayList();
        for (int i = 0; i < count; i++)
        {
            list.FillRect(i % 60, i % 60, 4, 4, Accent);
        }

        return list;
    }
}
