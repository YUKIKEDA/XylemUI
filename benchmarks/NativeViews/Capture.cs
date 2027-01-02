using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D11_CPU_ACCESS_FLAG;
using static TerraFX.Interop.DirectX.D3D11_MAP;
using static TerraFX.Interop.DirectX.D3D11_USAGE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.DirectX.DXGI_FORMAT;
using static TerraFX.Interop.Windows.Windows;

namespace NativeViews;

/// <summary>One frame that the DWM composed for the spike's own window, mapped for reading.</summary>
internal readonly unsafe ref struct CapturedFrame
{
    private readonly byte* _pixels;
    private readonly int _pitch;

    public CapturedFrame(byte* pixels, int pitch, int width, int height, long time)
    {
        _pixels = pixels;
        _pitch = pitch;
        Width = width;
        Height = height;
        Time = time;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>When the DWM composed it, in 100 ns units of the QPC clock (Direct3D11CaptureFrame.SystemRelativeTime).</summary>
    public long Time { get; }

    /// <summary>The pixel at (x, y) of the capture as 0xAARRGGBB, or 0 outside.</summary>
    public uint Pixel(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : *(uint*)(_pixels + (y * _pitch) + (x * 4));
}

/// <summary>
/// Windows.Graphics.Capture of the spike's own window only (GraphicsCaptureItem from the window's handle), polled with
/// TryGetNextFrame on a free-threaded frame pool. Nothing is written to disk: each frame is read and dropped.
/// </summary>
internal sealed unsafe class Capture : IDisposable
{
    private readonly Gpu _gpu;
    private void* _device;
    private void* _item;
    private void* _pool;
    private void* _session;
    private ID3D11Texture2D* _staging;
    private int _stagingWidth;
    private int _stagingHeight;

    public Capture(Gpu gpu, HWND window)
    {
        _gpu = gpu;
        void* device;
        Native.Check(Native.CreateDirect3D11DeviceFromDXGIDevice(gpu.DxgiDevice, &device), "CreateDirect3D11DeviceFromDXGIDevice");
        _device = device;

        void* interop = Native.Factory("Windows.Graphics.Capture.GraphicsCaptureItem", Native.IID_IGraphicsCaptureItemInterop);
        void* item;
        Guid itemIid = Native.IID_IGraphicsCaptureItem;

        // IGraphicsCaptureItemInterop: 3 CreateForWindow, 4 CreateForMonitor.
        Native.Check(
            ((delegate* unmanaged<void*, HWND, Guid*, void**, int>)Native.Slot(interop, 3))(interop, window, &itemIid, &item),
            "CreateForWindow"
        );
        Native.Release(interop);
        _item = item;

        // IGraphicsCaptureItem: 7 get_Size (SizeInt32).
        long size;
        Native.Check(((delegate* unmanaged<void*, long*, int>)Native.Slot(item, 7))(item, &size), "get_Size");

        void* statics = Native.Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool", Native.IID_IDirect3D11CaptureFramePoolStatics2);
        void* pool;

        // IDirect3D11CaptureFramePoolStatics2: 6 CreateFreeThreaded(device, DirectXPixelFormat, buffers, SizeInt32, pool).
        // 87 is DirectXPixelFormat.B8G8R8A8UIntNormalized.
        Native.Check(
            ((delegate* unmanaged<void*, void*, int, int, long, void**, int>)Native.Slot(statics, 6))(statics, device, 87, 3, size, &pool),
            "CreateFreeThreaded"
        );
        Native.Release(statics);
        _pool = pool;

        void* session;

        // IDirect3D11CaptureFramePool: 10 CreateCaptureSession(item, session).
        Native.Check(((delegate* unmanaged<void*, void*, void**, int>)Native.Slot(pool, 10))(pool, item, &session), "CreateCaptureSession");
        _session = session;

        void* session3;
        if (Native.QueryInterface(session, Native.IID_IGraphicsCaptureSession3, &session3) >= 0)
        {
            // IGraphicsCaptureSession3: 7 put_IsBorderRequired. Refused without the user's consent; the border is then drawn.
            BorderRemoved = ((delegate* unmanaged<void*, byte, int>)Native.Slot(session3, 7))(session3, 0) >= 0;
            Native.Release(session3);
        }

        // IGraphicsCaptureSession: 6 StartCapture.
        Native.Check(((delegate* unmanaged<void*, int>)Native.Slot(session, 6))(session), "StartCapture");
    }

    public bool BorderRemoved { get; }

    /// <summary>The QPC time now, in the 100 ns units of <see cref="CapturedFrame.Time"/>.</summary>
    public static long Now() => ToHundredNanoseconds(Stopwatch.GetTimestamp());

    public static long ToHundredNanoseconds(long timestamp) => (long)(timestamp * (10_000_000.0 / Stopwatch.Frequency));

    /// <summary>Reads every frame that has arrived, oldest first; returns how many.</summary>
    public int Poll(ReadFrame read)
    {
        int count = 0;
        while (true)
        {
            void* frame;

            // IDirect3D11CaptureFramePool: 7 TryGetNextFrame.
            if (((delegate* unmanaged<void*, void**, int>)Native.Slot(_pool, 7))(_pool, &frame) < 0 || frame == null)
            {
                return count;
            }

            try
            {
                long time;
                void* surface;

                // IDirect3D11CaptureFrame: 6 get_Surface, 7 get_SystemRelativeTime.
                Native.Check(((delegate* unmanaged<void*, long*, int>)Native.Slot(frame, 7))(frame, &time), "get_SystemRelativeTime");
                Native.Check(((delegate* unmanaged<void*, void**, int>)Native.Slot(frame, 6))(frame, &surface), "get_Surface");
                void* access;
                Native.Check(Native.QueryInterface(surface, Native.IID_IDirect3DDxgiInterfaceAccess, &access), "IDirect3DDxgiInterfaceAccess");
                ID3D11Texture2D* texture;
                Guid textureIid = __uuidof<ID3D11Texture2D>();

                // IDirect3DDxgiInterfaceAccess: 3 GetInterface.
                Native.Check(
                    ((delegate* unmanaged<void*, Guid*, void**, int>)Native.Slot(access, 3))(access, &textureIid, (void**)&texture),
                    "GetInterface"
                );
                Native.Release(access);
                Native.Release(surface);
                Read(texture, time, read);
                texture->Release();
                count++;
            }
            finally
            {
                Native.Release(frame);
            }
        }
    }

    public void Dispose()
    {
        if (_staging != null)
        {
            _staging->Release();
            _staging = null;
        }

        // Releasing the session and the pool ends the capture (both are IClosable; the last release closes them).
        Native.Release(_session);
        Native.Release(_pool);
        Native.Release(_item);
        Native.Release(_device);
        _session = _pool = _item = _device = null;
    }

    private void Read(ID3D11Texture2D* texture, long time, ReadFrame read)
    {
        D3D11_TEXTURE2D_DESC description;
        texture->GetDesc(&description);
        int width = (int)description.Width;
        int height = (int)description.Height;
        if (_staging == null || width != _stagingWidth || height != _stagingHeight)
        {
            if (_staging != null)
            {
                _staging->Release();
            }

            var staging = new D3D11_TEXTURE2D_DESC
            {
                Width = description.Width,
                Height = description.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1 },
                Usage = D3D11_USAGE_STAGING,
                CPUAccessFlags = (uint)D3D11_CPU_ACCESS_READ,
            };
            ID3D11Texture2D* made;
            Native.Check(_gpu.Device->CreateTexture2D(&staging, null, &made), "CreateTexture2D staging");
            _staging = made;
            _stagingWidth = width;
            _stagingHeight = height;
        }

        _gpu.Context->CopyResource((ID3D11Resource*)_staging, (ID3D11Resource*)texture);
        D3D11_MAPPED_SUBRESOURCE mapped;
        Native.Check(_gpu.Context->Map((ID3D11Resource*)_staging, 0, D3D11_MAP_READ, 0, &mapped), "Map");
        try
        {
            read(new CapturedFrame((byte*)mapped.pData, (int)mapped.RowPitch, width, height, time));
        }
        finally
        {
            _gpu.Context->Unmap((ID3D11Resource*)_staging, 0);
        }
    }
}

internal delegate void ReadFrame(CapturedFrame frame);
