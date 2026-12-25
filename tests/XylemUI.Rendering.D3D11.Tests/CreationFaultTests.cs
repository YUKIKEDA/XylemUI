using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// A device object of the renderer that fails to be made (Issue #1157): a buffer while it grows, before the target is cleared
// (design §5.0.2, "インスタンスのバッファの上限": out of memory drops the frame, the renderer keeps its old buffers and releases
// only what it made, it unmaps only what it mapped, and the next draw grows the buffer again and draws), and an input layout or
// a query while the objects around it are made (the objects already made are released).
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class CreationFaultTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Accent = Color.FromRgb(0x3366CC);

    /// <summary>
    /// When the instance buffer or the state stream after it fails to grow, the frame is dropped, the old instance buffer stays, and
    /// it is released once: Dispose does not release it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 64 x 64, with 256 instances; two more references held to its instance buffer.
    ///
    /// Steps:
    /// - Ask the buffer made after the given number to fail (0: the new instance buffer, 1: the new state stream after it); draw
    ///   300 rectangles; dispose the renderer; release the two references.
    ///
    /// Expected:
    /// - The draw is dropped and reports out of memory; the renderer still holds the old instance buffer; the first release leaves
    ///   1 reference, the second 0: the renderer released the buffer once.
    /// </remarks>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void InstancesThatFailToGrow_KeepTheOldBuffer_AndReleaseItOnce(int after) =>
        ui.Invoke(() =>
        {
            var renderer = D3D11Renderer.CreateOffscreen(64, 64);
            nint buffer = renderer.InstanceBuffer;
            var old = (IUnknown*)buffer;
            _ = old->AddRef();
            _ = old->AddRef();
            List<Exception> reports = [];
            Action<ErrorReport> previous = ErrorReporting.Handler;
            ErrorReporting.Handler = report => reports.Add(report.Exception);
            CreationFaults.Fail(FaultedObject.Buffer, after);
            try
            {
                renderer.Draw(Rects(300), Clear);
                Assert.True(renderer.DroppedLastDraw);
                Assert.Equal(E.E_OUTOFMEMORY, Assert.IsType<FrameTooLargeException>(Assert.Single(reports)).HResult);
                Assert.Equal(buffer, renderer.InstanceBuffer);
            }
            finally
            {
                CreationFaults.Clear();
                ErrorReporting.Handler = previous;
                renderer.Dispose();
            }

            Assert.Equal(1u, old->Release());
            Assert.Equal(0u, old->Release());
        });

    /// <summary>
    /// When the state, shape, or brush rows fail to grow, the frame is dropped before anything is mapped, and the next draw grows
    /// the rows and draws the frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 64 x 64, whose state rows hold 8 states and whose shape and brush rows hold 64 rows each. A
    ///   list with a rectangle of the accent over the texture and, over its middle, 12 rotated rectangles each in a transform of its
    ///   own (state), 20 ellipses of 6 rows each (shape), or 20 rectangles each with a gradient of its own of 6 rows (brush).
    ///
    /// Steps:
    /// - Ask the next buffer to fail; draw the list; draw it again; read the pixel (2, 2).
    ///
    /// Expected:
    /// - The first draw is dropped and reports out of memory; the second draws, and the pixel is the accent.
    /// </remarks>
    [Theory]
    [InlineData("state")]
    [InlineData("shape")]
    [InlineData("brush")]
    public void RowsThatFailToGrow_DropTheFrame_AndAreMadeAgain(string rows) =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(64, 64);
            DisplayList list = RowsList(rows);
            List<Exception> reports = [];
            Action<ErrorReport> previous = ErrorReporting.Handler;
            ErrorReporting.Handler = report => reports.Add(report.Exception);
            CreationFaults.Fail(FaultedObject.Buffer, after: 0);
            try
            {
                renderer.Draw(list, Clear);
                Assert.True(renderer.DroppedLastDraw);
                Assert.Equal(E.E_OUTOFMEMORY, Assert.IsType<FrameTooLargeException>(Assert.Single(reports)).HResult);
            }
            finally
            {
                CreationFaults.Clear();
                ErrorReporting.Handler = previous;
            }

            renderer.Draw(list, Clear);

            Assert.False(renderer.DroppedLastDraw);
            Assert.Equal(Accent, renderer.ReadPixel(2, 2));
        });

    private static DisplayList RowsList(string rows)
    {
        var list = new DisplayList();
        list.FillRect(0, 0, 64, 64, Accent);
        for (int i = 0; i < (rows == "state" ? 12 : 20); i++)
        {
            switch (rows)
            {
                case "state":
                    list.PushTransform(Matrix3x2.CreateRotation(0.1f * (i + 1), new Vector2(40, 40)));
                    list.FillRect(36, 36, 8, 8, Color.FromRgb(0xE8E8E8));
                    list.Pop();
                    break;
                case "shape":
                    list.FillEllipse(40, 40, 4 + (i % 4), 4, Color.FromRgb(0xE8E8E8));
                    break;
                default:
                    GradientBrush brush = GradientBrush.Linear(9 * i, [new(0, Color.FromRgb(0xE02020)), new(1, Color.FromRgb(0x20E020))]);
                    list.FillRect(36, 36, 8, 8, brush, default);
                    break;
            }
        }

        return list;
    }

    /// <summary>
    /// When the stated vertex shader's input layout fails to be made, the shader made before it is released: the device holds no
    /// object after the failure.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP device and its context.
    ///
    /// Steps:
    /// - Ask the next input layout to fail; make the stated vertex shader; release the context and the device.
    ///
    /// Expected:
    /// - Making the shader throws the failure; the last release of the device leaves no reference.
    /// </remarks>
    [Fact]
    public void StatedVertexShader_WhoseLayoutFails_IsReleased()
    {
        (nint device, nint context) = WarpDevice();
        CreationFaults.Fail(FaultedObject.InputLayout, after: 0);
        try
        {
            _ = Assert.Throws<InvalidOperationException>(() =>
                ShaderCompiler.CreateStatedVertexShader((ID3D11Device*)device, QuadShaders.StatedVertexEntry, out _)
            );
        }
        finally
        {
            CreationFaults.Clear();
        }

        _ = ((IUnknown*)context)->Release();
        Assert.Equal(0u, ((IUnknown*)device)->Release());
    }

    /// <summary>
    /// When a query of the GPU frame timer fails to be made, the queries made before it are released: the device holds no object
    /// after the failure.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP device and its context.
    ///
    /// Steps:
    /// - Ask the fifth query to fail; make a timer; release the context and the device.
    ///
    /// Expected:
    /// - Making the timer throws the failure; the last release of the device leaves no reference.
    /// </remarks>
    [Fact]
    public void FrameTimer_WhoseQueryFails_ReleasesTheOthers()
    {
        (nint device, nint context) = WarpDevice();
        CreationFaults.Fail(FaultedObject.Query, after: 4);
        try
        {
            _ = Assert.Throws<InvalidOperationException>(() => new GpuFrameTimer((ID3D11Device*)device, (ID3D11DeviceContext*)context));
        }
        finally
        {
            CreationFaults.Clear();
        }

        _ = ((IUnknown*)context)->Release();
        Assert.Equal(0u, ((IUnknown*)device)->Release());
    }

    private static (nint Device, nint Context) WarpDevice()
    {
        ID3D11Device* device;
        ID3D11DeviceContext* context;
        Assert.True(
            DirectX.D3D11CreateDevice(
                null,
                D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP,
                HMODULE.NULL,
                (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                null,
                0,
                TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
                &device,
                null,
                &context
            ) >= 0
        );
        return ((nint)device, (nint)context);
    }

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
