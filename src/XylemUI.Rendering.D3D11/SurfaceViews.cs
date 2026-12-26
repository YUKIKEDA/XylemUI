using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The copies of apps' pictures as one renderer reads them (design §5.0.5): each opened on the renderer's device when a list first
/// draws it, and let go when a frame no longer draws its surface.
/// </summary>
/// <param name="device">The renderer's device, which outlives this.</param>
internal sealed unsafe class SurfaceViews(ID3D11Device* device) : IDisposable
{
    // How long a mutex is waited for. No one holds it on the CPU when it is taken, so the wait ends at once; the time is for a
    // broken driver, whose app fails with a message instead of a window that hangs.
    private const uint Patience = 2000;

    private readonly ID3D11Device* _device = device;
    private readonly List<Entry> _entries = [];

    // The copies the list being drawn reads, as its surfaces are numbered; -1 for a surface that shows nothing.
    private int[] _taken = new int[4];
    private int _takenCount;

    /// <summary>
    /// Gets the number of copies opened, for the tests.
    /// </summary>
    internal int Count => _entries.Count;

    /// <summary>
    /// Takes the mutex of a copy with key 0.
    /// </summary>
    /// <param name="mutex">The mutex.</param>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    /// <exception cref="InvalidOperationException">The mutex was not free.</exception>
    public static void Take(IDXGIKeyedMutex* mutex)
    {
        int result = mutex->AcquireSync(0, Patience);
        HResults.ThrowIfFailed(result, "IDXGIKeyedMutex::AcquireSync");
        if (result != S.S_OK)
        {
            throw new InvalidOperationException($"IDXGIKeyedMutex::AcquireSync did not take the copy of an external picture (0x{result:X8}).");
        }
    }

    /// <summary>
    /// Takes the copies that the surfaces of a list show, for the draws that follow until <see cref="GiveBack"/>.
    /// </summary>
    /// <param name="surfaces">The surfaces.</param>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void Take(ReadOnlySpan<ExternalSurface?> surfaces)
    {
        if (_taken.Length < surfaces.Length)
        {
            _taken = new int[surfaces.Length];
        }

        _takenCount = 0;
        foreach (ExternalSurface? surface in surfaces)
        {
            int entry = surface?.Shown is SurfaceCopy copy ? Open(surface, copy) : -1;
            if (entry >= 0)
            {
                Take((IDXGIKeyedMutex*)_entries[entry].Mutex);
            }

            _taken[_takenCount++] = entry;
        }
    }

    /// <summary>
    /// Gives the copies back once the draws are recorded.
    /// </summary>
    public void GiveBack()
    {
        for (int i = 0; i < _takenCount; i++)
        {
            if (_taken[i] >= 0)
            {
                _ = ((IDXGIKeyedMutex*)_entries[_taken[i]].Mutex)->ReleaseSync(0);
            }
        }

        _takenCount = 0;
    }

    /// <summary>
    /// Returns the view of the copy a surface of the list shows.
    /// </summary>
    /// <param name="surface">The surface's place in the list.</param>
    /// <returns>The view; null for a surface that shows nothing.</returns>
    public ID3D11ShaderResourceView* View(int surface) => _taken[surface] >= 0 ? (ID3D11ShaderResourceView*)_entries[_taken[surface]].View : null;

    /// <summary>
    /// Returns the size of the copy a surface of the list shows.
    /// </summary>
    /// <param name="surface">The surface's place in the list.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns><see langword="false"/> for a surface that shows nothing.</returns>
    public bool SizeOf(int surface, out int width, out int height)
    {
        SurfaceCopy? copy = _taken[surface] >= 0 ? _entries[_taken[surface]].Copy : null;
        (width, height) = copy is null ? (0, 0) : (copy.Width, copy.Height);
        return copy is not null;
    }

    /// <summary>
    /// Ends a frame: lets go of the copies of the surfaces that no list drew since the last one, and of those a surface no longer
    /// uses.
    /// </summary>
    public void LetUndrawnGo()
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            ref Entry entry = ref CollectionsMarshal.AsSpan(_entries)[i];
            if (!entry.Drawn || entry.Copy.IsReleased)
            {
                entry.Release();
                _entries.RemoveAt(i);
            }
            else
            {
                entry.Drawn = false;
            }
        }
    }

    /// <summary>
    /// Lets go of every copy.
    /// </summary>
    public void Dispose()
    {
        foreach (Entry entry in _entries)
        {
            entry.Release();
        }

        _entries.Clear();
    }

    // The entry of a copy, opened when it is new, with every copy of its surface marked as drawn: a surface goes round its copies.
    private int Open(ExternalSurface surface, SurfaceCopy copy)
    {
        int found = -1;
        Span<Entry> entries = CollectionsMarshal.AsSpan(_entries);
        for (int i = 0; i < entries.Length; i++)
        {
            ref Entry entry = ref entries[i];
            if (entry.Surface == surface)
            {
                entry.Drawn = true;
                if (entry.Copy == copy)
                {
                    found = i;
                }
            }
        }

        if (found < 0)
        {
            found = _entries.Count;
            _entries.Add(new Entry(_device, surface, copy) { Drawn = true });
        }

        return found;
    }

    // One copy opened on the renderer's device. A value, so that a surface whose size changes every frame, which gives a new copy each
    // time, allocates nothing.
    private struct Entry
    {
        private readonly ID3D11Texture2D* _texture;

        public Entry(ID3D11Device* device, ExternalSurface surface, SurfaceCopy copy)
        {
            Surface = surface;
            Copy = copy;
            ID3D11Texture2D* texture;
            HResults.ThrowIfFailed(
                device->OpenSharedResource(copy.Handle, __uuidof<ID3D11Texture2D>(), (void**)&texture),
                "ID3D11Device::OpenSharedResource"
            );
            _texture = texture;
            IDXGIKeyedMutex* mutex = null;
            ID3D11ShaderResourceView* view = null;
            string call = "QueryInterface(IDXGIKeyedMutex)";
            HRESULT result = texture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&mutex);
            if (result >= 0)
            {
                call = "ID3D11Device::CreateShaderResourceView";
                result = device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view);
            }

            (Mutex, View) = ((nint)mutex, (nint)view);
            if (result < 0)
            {
                Release();
                HResults.ThrowIfFailed(result, call);
            }
        }

        public ExternalSurface Surface { get; }

        public SurfaceCopy Copy { get; }

        public nint Mutex { get; }

        public nint View { get; }

        // Whether a list drew the surface since the last frame's end.
        public bool Drawn { get; set; }

        public readonly void Release()
        {
            if (View != 0)
            {
                _ = ((ID3D11ShaderResourceView*)View)->Release();
            }

            if (Mutex != 0)
            {
                _ = ((IDXGIKeyedMutex*)Mutex)->Release();
            }

            _ = _texture->Release();
        }
    }
}
