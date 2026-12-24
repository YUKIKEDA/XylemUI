using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// A dynamic buffer of rows of four floats that the pixel shader reads as <c>Buffer&lt;float4&gt;</c> (roadmap row R4): the
/// values of the shapes and the stops of the gradients. A typed buffer, unlike a structured one, is read by pixel shaders at
/// feature level 10.0. A frame reserves its rows first (<see cref="Reserve"/>): the buffer grows to twice its rows, up to the
/// renderer's limit, and its view is made again.
/// </summary>
internal unsafe struct RowBuffer : IDisposable
{
    private ID3D11Buffer* _buffer;
    private ID3D11ShaderResourceView* _view;
    private int _rows;
    private bool _mapped;

    /// <summary>
    /// Gets the view the pixel shader reads.
    /// </summary>
    public readonly ID3D11ShaderResourceView* View => _view;

    /// <summary>
    /// Returns a buffer of the given rows.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="rows">The rows it holds before it first grows.</param>
    /// <returns>The buffer.</returns>
    public static RowBuffer Create(ID3D11Device* device, int rows)
    {
        var buffer = default(RowBuffer);
        buffer.Allocate(device, rows);
        return buffer;
    }

    /// <summary>
    /// Grows the buffer before a frame writes it when it holds fewer rows than the frame needs: to twice its rows, at least the
    /// frame's and at most what the limit holds. The old buffer is kept until the new one is made, so a buffer that cannot grow
    /// keeps its rows.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="rows">The rows the frame writes.</param>
    /// <param name="limit">The most bytes the buffer may hold.</param>
    /// <param name="name">The buffer's name, for the exception.</param>
    /// <exception cref="FrameTooLargeException">The rows are over the limit, or the buffer could not grow (<c>E_OUTOFMEMORY</c>).</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void Reserve(ID3D11Device* device, int rows, long limit, string name)
    {
        if (rows > _rows)
        {
            Grow(device, rows, limit, name);
        }
    }

    /// <summary>
    /// Maps the buffer for this frame, which reserved its rows (<see cref="Reserve"/>).
    /// </summary>
    /// <param name="context">The immediate context.</param>
    /// <param name="rows">The rows the frame writes.</param>
    /// <returns>The rows, to write before <see cref="Unmap"/>.</returns>
    /// <exception cref="InvalidOperationException">The frame did not reserve the rows.</exception>
    public Span<Vector4> Map(ID3D11DeviceContext* context, int rows)
    {
        if (rows > _rows)
        {
            ThrowNotReserved(rows);
        }

        D3D11_MAPPED_SUBRESOURCE mapped;
        HResults.ThrowIfFailed(context->Map((ID3D11Resource*)_buffer, 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped), "ID3D11DeviceContext::Map");
        _mapped = true;
        return new Span<Vector4>(mapped.pData, rows);
    }

    /// <summary>
    /// Ends the writes of <see cref="Map"/>; does nothing when the buffer is not mapped, as after a <see cref="Map"/> that failed
    /// (Issue #1157).
    /// </summary>
    /// <param name="context">The immediate context.</param>
    public void Unmap(ID3D11DeviceContext* context)
    {
        if (_mapped)
        {
            context->Unmap((ID3D11Resource*)_buffer, 0);
            _mapped = false;
        }
    }

    /// <summary>
    /// Releases the buffer and its view.
    /// </summary>
    public void Dispose()
    {
        if (_view is not null)
        {
            _ = _view->Release();
            _view = null;
        }

        if (_buffer is not null)
        {
            _ = _buffer->Release();
            _buffer = null;
        }

        // With no buffer it holds no rows, so that the next Map makes one again after a grow that failed (Issue #1157).
        _rows = 0;
        _mapped = false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(ID3D11Device* device, int rows, long limit, string name)
    {
        long bytes = (long)rows * sizeof(Vector4);
        if (bytes > limit)
        {
            throw new FrameTooLargeException(name, bytes, limit);
        }

        int grown = (int)Math.Min(Math.Max(rows, (long)_rows * 2), limit / sizeof(Vector4));
        try
        {
            Make(device, grown, out ID3D11Buffer* buffer, out ID3D11ShaderResourceView* view);
            Dispose();
            _buffer = buffer;
            _view = view;
            _rows = grown;
        }
        catch (InvalidOperationException exception) when (exception.HResult == E.E_OUTOFMEMORY)
        {
            throw new FrameTooLargeException(name, (long)grown * sizeof(Vector4), exception);
        }
    }

    private void Allocate(ID3D11Device* device, int rows)
    {
        Make(device, rows, out ID3D11Buffer* buffer, out ID3D11ShaderResourceView* view);
        _buffer = buffer;
        _view = view;
        _rows = rows;
    }

    [DoesNotReturn]
    [StackTraceHidden]
    private static void ThrowNotReserved(int rows) => throw new InvalidOperationException($"The frame maps {rows} rows that it did not reserve.");

    // The buffer and its view, or neither: a view that cannot be made releases the buffer.
    private static void Make(ID3D11Device* device, int rows, out ID3D11Buffer* made, out ID3D11ShaderResourceView* madeView)
    {
        var description = new D3D11_BUFFER_DESC
        {
            ByteWidth = (uint)(rows * sizeof(Vector4)),
            Usage = D3D11_USAGE.D3D11_USAGE_DYNAMIC,
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE,
            CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE,
        };
        CreationFaults.ThrowIfAsked(FaultedObject.Buffer);
        ID3D11Buffer* buffer;
        HResults.ThrowIfFailed(device->CreateBuffer(&description, null, &buffer), "ID3D11Device::CreateBuffer");
        var view = new D3D11_SHADER_RESOURCE_VIEW_DESC
        {
            Format = DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT,
            ViewDimension = D3D_SRV_DIMENSION.D3D11_SRV_DIMENSION_BUFFER,
        };
        view.Buffer.FirstElement = 0;
        view.Buffer.NumElements = (uint)rows;
        ID3D11ShaderResourceView* created;
        HRESULT result = device->CreateShaderResourceView((ID3D11Resource*)buffer, &view, &created);
        if (result < 0)
        {
            _ = buffer->Release();
            HResults.ThrowIfFailed(result, "ID3D11Device::CreateShaderResourceView");
        }

        made = buffer;
        madeView = created;
    }
}
