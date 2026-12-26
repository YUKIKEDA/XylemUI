using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_FEATURE_LEVEL;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// Copies the pictures of the <see cref="ExternalSurface"/>s on a thread and a D3D11 device of its own (design §5.0.5, "UI のフレームを
/// 守る写し"), so that neither an app's slow drawing nor a texture whose key the app holds makes a window's frame wait. There is one for
/// an adapter, from the first surface on it to the last.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Threads of apps may still wait for the events when the relay closes; the finalizers of their handles close them."
)]
internal sealed unsafe class SurfaceRelay : SurfaceHost
{
    // The pictures a surface has room for: the one shown, the newest one ready, and the one being copied.
    private const int MostCopies = 3;

    // How long the thread waits before it asks again for a key that an app holds, in milliseconds: at first soon, for a key that is
    // about to come, then less often, so that an app that never gives it back costs no more than a look now and then.
    private const int FirstRetry = 1;
    private const int LastRetry = 16;

    // The device's time to finish its copies before the thread looks whether it was lost, in milliseconds.
    private const uint GpuPatience = 1000;

    private static readonly SendOrPostCallback ShowCopies = static state => ((SurfaceRelay)state!).RequestFrames();
    private static readonly SendOrPostCallback TellOfLoss = static state => ((SurfaceRelay)state!).TellOwner();

    // The one that runs now. Under the gate.
    private static SurfaceRelay? _current;

    private readonly AutoResetEvent _wake = new(false);
    private readonly AutoResetEvent _settled = new(false);
    private readonly ManualResetEvent _made = new(false);
    private readonly List<Work> _works = [];
    private readonly List<Work> _dropped = [];

    // The works of one round of copies: one list for every round, so that a picture allocates nothing.
    private readonly List<Work> _round = [];

    // The surfaces with a new copy, for RequestFrames: one list for every call, so that a picture allocates nothing on the UI thread.
    private readonly List<ExternalSurface> _ready = [];

    // What the loss of the device is told to; null for a renderer with resources nobody recovers.
    private readonly D3D11SharedDevice? _owner;

    // The adapter, which the thread makes its device on and then releases.
    private IDXGIAdapter* _adapter;
    private ID3D11Device1* _device;
    private ID3D11DeviceContext* _context;
    private IDXGIDevice2* _dxgi;
    private HANDLE _copied;

    // How often it was woken, and the wake whose updates are all copied or wait for a key. Under the gate.
    private long _wakes;
    private long _served;
    private bool _posted;
    private bool _closed;

    // The device could not be made, or was lost: every import is lost, and every update dropped, until the surfaces move on.
    private bool _dead;

    // An import found the device lost, which the thread has not noticed.
    private bool _found;

    private SurfaceRelay(IDXGIAdapter* adapter, long luid, D3D11SharedDevice? owner)
    {
        _owner = owner;
        _adapter = adapter;
        AdapterLuid = luid;
        new Thread(Run) { IsBackground = true, Name = "XylemUI external surfaces" }.Start();
    }

    /// <inheritdoc/>
    public override long AdapterLuid { get; }

    /// <inheritdoc/>
    public override bool Copies => true;

    /// <summary>
    /// Returns the relay for the adapter of a renderer's device, with the gate held: the one that runs, or a new one.
    /// </summary>
    /// <param name="device">The renderer's device.</param>
    /// <param name="owner">What is told when the relay's own device is lost, on the UI thread.</param>
    /// <returns>The relay.</returns>
    /// <exception cref="InvalidOperationException">The device did not tell its adapter.</exception>
    public static SurfaceRelay For(ID3D11Device* device, D3D11SharedDevice? owner)
    {
        IDXGIDevice* dxgi;
        HResults.ThrowIfFailed(device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgi), "QueryInterface(IDXGIDevice)");
        IDXGIAdapter* adapter;
        HRESULT result = dxgi->GetAdapter(&adapter);
        _ = dxgi->Release();
        HResults.ThrowIfFailed(result, "IDXGIDevice::GetAdapter");
        DXGI_ADAPTER_DESC description;
        result = adapter->GetDesc(&description);
        long luid = ((long)description.AdapterLuid.HighPart << 32) | description.AdapterLuid.LowPart;
        if (result >= 0 && _current is { _closed: false, _dead: false } current && current.AdapterLuid == luid)
        {
            _ = adapter->Release();
            return current;
        }

        if (result < 0)
        {
            _ = adapter->Release();
            HResults.ThrowIfFailed(result, "IDXGIAdapter::GetDesc");
        }

        return _current = new SurfaceRelay(adapter, luid, owner);
    }

    /// <inheritdoc/>
    public override SurfaceTexture? Open(ExternalImageHandle handle, int width, int height, ExternalImageFormat format)
    {
        // The thread makes the device from the first surface on, so an app's first import seldom waits for it.
        _ = _made.WaitOne();
        if (Volatile.Read(ref _dead))
        {
            return null;
        }

        ID3D11Texture2D* texture;
        HRESULT result =
            handle.Kind == ExternalImageHandleKind.Nt
                ? _device->OpenSharedResource1((HANDLE)handle.Value, __uuidof<ID3D11Texture2D>(), (void**)&texture)
                : _device->OpenSharedResource((HANDLE)handle.Value, __uuidof<ID3D11Texture2D>(), (void**)&texture);
        if (result < 0)
        {
            if (HResults.IsDeviceLost(result) || _device->GetDeviceRemovedReason() < 0)
            {
                // An app that gives no picture before its import succeeds would never make the thread look at the device.
                Volatile.Write(ref _found, true);
                _ = _wake.Set();
                return null;
            }

            throw new ArgumentException(
                $"The texture could not be opened (0x{(int)result:X8}): it must be shared, and made by a device on the adapter ExternalSurface.AdapterLuid.",
                nameof(handle)
            );
        }

        IDXGIKeyedMutex* mutex = null;
        try
        {
            D3D11_TEXTURE2D_DESC description;
            texture->GetDesc(&description);
            if (texture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&mutex) < 0)
            {
                mutex = null;
                throw new ArgumentException("The texture has no keyed mutex: make it with D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX.", nameof(handle));
            }

            if (description.MipLevels != 1 || description.ArraySize != 1 || description.SampleDesc.Count != 1)
            {
                throw new ArgumentException("The texture must have one mip level, one slice, and no multisampling.", nameof(handle));
            }

            if (description.Width != (uint)width || description.Height != (uint)height)
            {
                throw new ArgumentException($"The texture is {description.Width} x {description.Height}, not {width} x {height}.", nameof(handle));
            }

            if (description.Format != DxgiFormat(format))
            {
                throw new ArgumentException($"The texture's format is {description.Format}, not {DxgiFormat(format)}.", nameof(handle));
            }
        }
        catch
        {
            if (mutex is not null)
            {
                _ = mutex->Release();
            }

            _ = texture->Release();
            throw;
        }

        return new OpenedTexture(texture, mutex, format);
    }

    /// <inheritdoc/>
    public override void Wake()
    {
        _wakes++;
        _ = _wake.Set();
    }

    /// <inheritdoc/>
    public override void Forget(ExternalSurface surface)
    {
        int index = IndexOf(surface);
        if (index >= 0)
        {
            _dropped.Add(_works[index]);
            _works.RemoveAt(index);
            _ = _wake.Set();
        }
    }

    /// <inheritdoc/>
    public override void Close()
    {
        _closed = true;
        if (_current == this)
        {
            _current = null;
        }

        _ = _wake.Set();
    }

    /// <inheritdoc/>
    public override void WaitForCopies()
    {
        // A look of its own: a key the app gave back since the last look is found now, not at the next retry.
        long asked;
        lock (ExternalSurface.Gate)
        {
            Wake();
            asked = _wakes;
        }

        while (true)
        {
            lock (ExternalSurface.Gate)
            {
                if (_served >= asked)
                {
                    return;
                }
            }

            _ = _settled.WaitOne();
        }
    }

    /// <summary>
    /// Returns DXGI's name of a format.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>DXGI's.</returns>
    internal static DXGI_FORMAT DxgiFormat(ExternalImageFormat format) =>
        format == ExternalImageFormat.Rgba8 ? DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM : DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM;

    // On the UI thread: a frame for each window that shows a surface with a new copy.
    private void RequestFrames()
    {
        lock (ExternalSurface.Gate)
        {
            _posted = false;
            foreach (ExternalSurface surface in Surfaces)
            {
                if (surface.Ready is not null)
                {
                    _ready.Add(surface);
                }
            }
        }

        foreach (ExternalSurface surface in _ready)
        {
            surface.RequestFrames();
        }

        _ready.Clear();
    }

    // The thread. An exception it does not expect is a lost device for the surfaces, so that no window waits for a thread that ended.
    private void Run()
    {
        try
        {
            CreateDevice();
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            Die(exception);
        }

        _ = _made.Set();
        int retry = Timeout.Infinite;
        while (true)
        {
            _ = _wake.WaitOne(retry);
            long wakes;
            lock (ExternalSurface.Gate)
            {
                if (_closed)
                {
                    break;
                }

                wakes = _wakes;
                TakeUpdates();
            }

            ReleaseDropped();
            bool waits = false;
            if (!_dead)
            {
                try
                {
                    if (Volatile.Read(ref _found))
                    {
                        throw new GpuDeviceLostException("An import found the device of the external surfaces lost.");
                    }

                    DeviceLossFaults.ThrowIfCopiesAsked();
                    waits = CopyAll();
                }
                catch (Exception exception) when (exception is GpuDeviceLostException or InvalidOperationException or OutOfMemoryException)
                {
                    Die(exception);
                }
            }

            lock (ExternalSurface.Gate)
            {
                if (_dead)
                {
                    DropAll();
                }

                _served = wakes;
            }

            _ = _settled.Set();
            retry =
                !waits ? Timeout.Infinite
                : retry == Timeout.Infinite ? FirstRetry
                : Math.Min(retry * 2, LastRetry);
        }

        ReleaseDropped();
        ReleaseDevice();
        lock (ExternalSurface.Gate)
        {
            _served = long.MaxValue;
        }

        _ = _settled.Set();
    }

    // The place of a surface's work, or -1. With the gate held.
    private int IndexOf(ExternalSurface surface)
    {
        for (int i = 0; i < _works.Count; i++)
        {
            if (_works[i].Surface == surface)
            {
                return i;
            }
        }

        return -1;
    }

    // Takes the updates given since the last look, of every surface that is not held back until the frame callbacks end.
    private void TakeUpdates()
    {
        foreach (ExternalSurface surface in Surfaces)
        {
            if (surface.Pending.Count == 0 || surface.IsHeldBack)
            {
                continue;
            }

            int index = IndexOf(surface);
            if (index < 0)
            {
                index = _works.Count;
                _works.Add(new Work(surface));
            }

            Work work = _works[index];
            work.Updates.AddRange(surface.Pending);
            surface.Pending.Clear();
        }
    }

    // Copies the newest picture of each surface and gives back the keys of the ones before it; then, when the GPU has finished, gives
    // the copies to the surfaces together. Returns whether an update waits for a key.
    private bool CopyAll()
    {
        // Only this thread adds to the list, and a surface closed meanwhile keeps its copies until ReleaseDropped.
        _round.Clear();
        lock (ExternalSurface.Gate)
        {
            foreach (Work work in _works)
            {
                if (work.Updates.Count > 0)
                {
                    _round.Add(work);
                }
            }
        }

        bool waits = false;
        bool copied = false;
        foreach (Work work in _round)
        {
            work.Copied = null;
            work.Done = CopyNewest(work);
            copied |= work.Copied is not null;
            waits |= work.Done < work.Updates.Count;
        }

        if (copied)
        {
            WaitForGpu();
        }

        SynchronizeWorks(copied);
        return waits;
    }

    // Gives the surfaces what was copied, and counts the updates that are done with.
    private void SynchronizeWorks(bool copied)
    {
        lock (ExternalSurface.Gate)
        {
            ExternalSurface? poster = null;
            foreach (Work work in _round)
            {
                for (int i = 0; i < work.Done; i++)
                {
                    ExternalSurface.Drop(work.Updates[i]);
                }

                if (work.Done > 0 && _works.Contains(work))
                {
                    work.Surface.Complete(work.Updates[work.Done - 1].Number);
                    if (work.Copied is { } copy)
                    {
                        work.Surface.Publish(copy);
                        poster = work.Surface;
                    }
                }

                work.Updates.RemoveRange(0, work.Done);
                work.Copied = null;
            }

            if (copied && poster is not null && !_posted)
            {
                _posted = true;
                poster.Post(ShowCopies, this);
            }
        }
    }

    // Goes through the updates of one surface in their order and copies the last; returns how many it is done with, all of them
    // unless the app holds the key of one.
    private int CopyNewest(Work work)
    {
        for (int i = 0; i < work.Updates.Count; i++)
        {
            SurfaceUpdate update = work.Updates[i];
            bool last = i == work.Updates.Count - 1;
            if (update.Pixels is not null)
            {
                if (last)
                {
                    CopyPixels(work, update);
                }

                continue;
            }

            // One that is only counted, or whose texture the app left with its mutex held.
            if (update.Image is not { IsAbandoned: false, Texture: OpenedTexture texture } image)
            {
                continue;
            }

            int result = texture.Mutex->AcquireSync(update.AcquireKey, 0);
            if (result == WAIT.WAIT_TIMEOUT)
            {
                return i;
            }

            if (result == WAIT.WAIT_ABANDONED)
            {
                // The app's device ended while it held the key, so what the texture has is not known (design §5.0.5).
                image.IsAbandoned = true;
                _ = texture.Mutex->ReleaseSync(update.ReleaseKey);
                continue;
            }

            HResults.ThrowIfFailed(result, "IDXGIKeyedMutex::AcquireSync");
            try
            {
                if (last)
                {
                    CopyTexture(work, texture);
                }
            }
            finally
            {
                _ = texture.Mutex->ReleaseSync(update.ReleaseKey);
            }
        }

        return work.Updates.Count;
    }

    private void CopyTexture(Work work, OpenedTexture texture)
    {
        D3D11_TEXTURE2D_DESC description;
        texture.Texture->GetDesc(&description);
        SurfaceCopy copy = FreeCopy(work, (int)description.Width, (int)description.Height, texture.Format);
        copy.Take();
        _context->CopyResource(copy.Texture, (ID3D11Resource*)texture.Texture);
        copy.GiveBack();
        work.Copied = copy;
    }

    private void CopyPixels(Work work, in SurfaceUpdate update)
    {
        SurfaceCopy copy = FreeCopy(work, update.Width, update.Height, update.Format);
        copy.Take();
        fixed (byte* pixels = update.Pixels)
        {
            _context->UpdateSubresource(copy.Texture, 0, null, pixels, (uint)(update.Width * 4), 0);
        }

        copy.GiveBack();
        work.Copied = copy;
    }

    // A copy that the surface neither shows nor has ready, of the picture's size: one there is, or a new one in a free place.
    private SurfaceCopy FreeCopy(Work work, int width, int height, ExternalImageFormat format)
    {
        int free = -1;
        lock (ExternalSurface.Gate)
        {
            for (int i = 0; i < MostCopies; i++)
            {
                SurfaceCopy? copy = work.Copies[i];
                if (copy is not null && (copy == work.Surface.Ready || work.Surface.IsShowing(copy)))
                {
                    continue;
                }

                if (copy is not null && copy.Width == width && copy.Height == height && copy.Format == format)
                {
                    return copy;
                }

                // A copy of another size gives its place before an empty one is filled: a resize keeps no copies of the sizes it passed.
                if (free < 0 || (work.Copies[free] is null && copy is not null))
                {
                    free = i;
                }
            }
        }

        work.Copies[free]?.Release();
        work.Copies[free] = null;
        return work.Copies[free] = new SurfaceCopy((ID3D11Device*)_device, width, height, format);
    }

    // Until the GPU has finished the copies, the app's drawing before them included: what a window's frame draws is then ready.
    private void WaitForGpu()
    {
        HRESULT result = _dxgi->EnqueueSetEvent(_copied);
        HResults.ThrowIfFailed(result, "IDXGIDevice2::EnqueueSetEvent", _device->GetDeviceRemovedReason());
        _context->Flush();
        while (WaitForSingleObject(_copied, GpuPatience) == WAIT.WAIT_TIMEOUT)
        {
            int reason = _device->GetDeviceRemovedReason();
            HResults.ThrowIfFailed(reason, "ID3D11Device::GetDeviceRemovedReason", reason);
        }
    }

    private void CreateDevice()
    {
        try
        {
            D3D_FEATURE_LEVEL* levels = stackalloc D3D_FEATURE_LEVEL[] { D3D_FEATURE_LEVEL_11_0, D3D_FEATURE_LEVEL_10_1, D3D_FEATURE_LEVEL_10_0 };
            ID3D11Device* device;
            ID3D11DeviceContext* context;
            HResults.ThrowIfFailed(
                D3D11CreateDevice(
                    _adapter,
                    D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN,
                    HMODULE.NULL,
                    (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                    levels,
                    3,
                    TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
                    &device,
                    null,
                    &context
                ),
                "D3D11CreateDevice"
            );
            _context = context;
            ID3D11Device1* device1;
            HRESULT result = device->QueryInterface(__uuidof<ID3D11Device1>(), (void**)&device1);
            _ = device->Release();
            HResults.ThrowIfFailed(result, "QueryInterface(ID3D11Device1)");
            _device = device1;
            IDXGIDevice2* dxgi;
            HResults.ThrowIfFailed(device1->QueryInterface(__uuidof<IDXGIDevice2>(), (void**)&dxgi), "QueryInterface(IDXGIDevice2)");
            _dxgi = dxgi;
            _copied = CreateEventW(null, BOOL.FALSE, BOOL.FALSE, null);
            if (_copied == HANDLE.NULL)
            {
                throw new InvalidOperationException("CreateEventW failed.");
            }
        }
        finally
        {
            _ = _adapter->Release();
            _adapter = null;
        }
    }

    private void Die(Exception exception)
    {
        Trace.TraceError($"The pictures of external surfaces are no longer copied: {exception}");
        Volatile.Write(ref _dead, true);
        lock (ExternalSurface.Gate)
        {
            // Without a surface no one waits for the relay, and the next surface gets a new one.
            if (Surfaces.Count > 0)
            {
                Surfaces[0].Post(TellOfLoss, this);
            }
        }
    }

    // On the UI thread. The surfaces may have left meanwhile, with the renderers' device.
    private void TellOwner()
    {
        bool closed;
        lock (ExternalSurface.Gate)
        {
            closed = _closed;
        }

        if (!closed)
        {
            _owner?.SurfacesLost();
        }
    }

    // Drops every update of a relay whose device is gone; a surface goes on with the renderer made after the loss.
    private void DropAll()
    {
        foreach (Work work in _works)
        {
            work.DropUpdates();
        }
    }

    // The copies and the updates of the surfaces that left, on the thread that uses them.
    private void ReleaseDropped()
    {
        Work[] dropped;
        lock (ExternalSurface.Gate)
        {
            if (_dropped.Count == 0)
            {
                return;
            }

            dropped = [.. _dropped];
            _dropped.Clear();
            foreach (Work work in dropped)
            {
                work.DropUpdates();
            }
        }

        foreach (Work work in dropped)
        {
            foreach (SurfaceCopy? copy in work.Copies)
            {
                copy?.Release();
            }
        }
    }

    private void ReleaseDevice()
    {
        if (_dxgi is not null)
        {
            _ = _dxgi->Release();
        }

        if (_context is not null)
        {
            _ = _context->Release();
        }

        if (_device is not null)
        {
            _ = _device->Release();
        }

        if (_copied != HANDLE.NULL)
        {
            _ = CloseHandle(_copied);
        }
    }

    // What the thread has of one surface: the updates it took and is not done with, the oldest first, and the copies.
    private sealed class Work(ExternalSurface surface)
    {
        public ExternalSurface Surface { get; } = surface;

        public List<SurfaceUpdate> Updates { get; } = [];

        public SurfaceCopy?[] Copies { get; } = new SurfaceCopy?[MostCopies];

        // The copy made in this round, and the number of updates done with.
        public SurfaceCopy? Copied { get; set; }

        public int Done { get; set; }

        // With the gate held.
        public void DropUpdates()
        {
            foreach (SurfaceUpdate update in Updates)
            {
                ExternalSurface.Drop(update);
            }

            if (Updates.Count > 0)
            {
                Surface.Complete(Updates[^1].Number);
                Updates.Clear();
            }
        }
    }

    // An app's texture on the relay's device.
    private sealed class OpenedTexture(ID3D11Texture2D* texture, IDXGIKeyedMutex* mutex, ExternalImageFormat format) : SurfaceTexture
    {
        public ID3D11Texture2D* Texture => texture;

        public IDXGIKeyedMutex* Mutex => mutex;

        public ExternalImageFormat Format => format;

        public override void Release()
        {
            _ = mutex->Release();
            _ = texture->Release();
        }
    }
}
