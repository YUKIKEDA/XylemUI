using TerraFX.Interop.DirectX;
using static TerraFX.Interop.DirectX.D3D11_QUERY;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// Measures the time on the GPU from the first command of a frame (the uploads and the draws) to its last, with timestamp queries read some frames
/// later without waiting (design §11.3, GPU execution time; roadmap row M1a). For the benchmarks and the developer tools; off unless the renderer is asked to measure.
/// </summary>
/// <remarks>
/// A frame brackets its draws with <see cref="Begin"/> and <see cref="End"/>. The results come back in order through
/// <see cref="TryRead(out double)"/> once the GPU has them; a frame begun while every slot still waits is not measured, so the CPU never
/// waits for the GPU here. A result whose disjoint query reports a changed clock (a power state change) is dropped.
/// <para>
/// The time is not the GPU's work alone: a wait of the GPU between the two commands, or work it did for others, is in it. A window with a
/// native view read 14 ms for frames drawn without a pause, and 4.3 ms for the same frames 40 ms apart (Issue #2374, an Iris Plus).
/// </para>
/// </remarks>
internal sealed unsafe class GpuFrameTimer : IDisposable
{
    private const int Slots = 4;

    private readonly ID3D11DeviceContext* _context;
    private readonly nint[] _disjoint = new nint[Slots];
    private readonly nint[] _start = new nint[Slots];
    private readonly nint[] _end = new nint[Slots];
    private readonly int[] _numbers = new int[Slots];
    private int _oldest;
    private int _pending;
    private bool _open;

    /// <summary>
    /// Initializes a new instance of the <see cref="GpuFrameTimer"/> class with the queries of every slot.
    /// </summary>
    /// <param name="device">The device that creates the queries.</param>
    /// <param name="context">The immediate context the frames are drawn on, which issues and reads the queries.</param>
    /// <exception cref="GpuDeviceLostException">The device was lost while a query was created.</exception>
    /// <exception cref="InvalidOperationException">A query could not be created.</exception>
    public GpuFrameTimer(ID3D11Device* device, ID3D11DeviceContext* context)
    {
        _context = context;
        try
        {
            for (int i = 0; i < Slots; i++)
            {
                _disjoint[i] = CreateQuery(device, D3D11_QUERY_TIMESTAMP_DISJOINT);
                _start[i] = CreateQuery(device, D3D11_QUERY_TIMESTAMP);
                _end[i] = CreateQuery(device, D3D11_QUERY_TIMESTAMP);
            }
        }
        catch
        {
            // The queries made are released before the failure goes on: the caller gets no timer to dispose (Issue #1157).
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets the number of frames not measured because every slot was still waiting for the GPU.
    /// </summary>
    public int Skipped { get; private set; }

    /// <summary>
    /// Gets the number of finished frames with no time because the GPU's clock changed in them.
    /// </summary>
    public int ClockChanges { get; private set; }

    /// <summary>
    /// Opens the measurement of a frame, before its first command.
    /// </summary>
    /// <param name="number">The number that <see cref="TryRead(out int, out double)"/> tells the frame by.</param>
    public void Begin(int number)
    {
        if (_pending == Slots)
        {
            Skipped++;
            return;
        }

        int slot = (_oldest + _pending) % Slots;
        _numbers[slot] = number;
        _context->Begin((ID3D11Asynchronous*)_disjoint[slot]);
        _context->End((ID3D11Asynchronous*)_start[slot]);
        _open = true;
    }

    /// <summary>
    /// Closes the measurement opened by <see cref="Begin"/>, after the frame's last command.
    /// </summary>
    public void End()
    {
        if (!_open)
        {
            return;
        }

        int slot = (_oldest + _pending) % Slots;
        _context->End((ID3D11Asynchronous*)_end[slot]);
        _context->End((ID3D11Asynchronous*)_disjoint[slot]);
        _pending++;
        _open = false;
    }

    /// <summary>
    /// Returns the GPU time of the oldest measured frame, if the GPU has finished it.
    /// </summary>
    /// <param name="milliseconds">The time from the frame's first command to its last, on the GPU.</param>
    /// <returns><see langword="false"/> when no measured frame is finished yet.</returns>
    public bool TryRead(out double milliseconds) => TryRead(out _, out milliseconds);

    /// <summary>
    /// Returns the GPU time of the oldest measured frame, if the GPU has finished it, and which frame it was.
    /// </summary>
    /// <param name="number">The number that <see cref="Begin"/> was given.</param>
    /// <param name="milliseconds">The time from the frame's first command to its last, on the GPU.</param>
    /// <returns><see langword="false"/> when no measured frame is finished yet.</returns>
    public bool TryRead(out int number, out double milliseconds)
    {
        number = 0;
        milliseconds = 0;
        while (_pending > 0)
        {
            int slot = _oldest;
            D3D11_QUERY_DATA_TIMESTAMP_DISJOINT disjoint;
            if (GetData(_disjoint[slot], &disjoint, (uint)sizeof(D3D11_QUERY_DATA_TIMESTAMP_DISJOINT)) != 0)
            {
                return false;
            }

            // The disjoint query's result can come before the timestamps inside it, as on an Iris Plus (Issue #2374): the frame then keeps
            // its slot until they are there. A failure, of a lost device, gives no time ever, and the slot goes on.
            ulong start = 0;
            ulong end = 0;
            int read = GetData(_start[slot], &start, sizeof(ulong));
            if (read == 0)
            {
                read = GetData(_end[slot], &end, sizeof(ulong));
            }

            if (read > 0)
            {
                return false;
            }

            number = _numbers[slot];
            _oldest = (_oldest + 1) % Slots;
            _pending--;
            if (read == 0 && !disjoint.Disjoint && disjoint.Frequency != 0)
            {
                milliseconds = (end - start) * 1000.0 / disjoint.Frequency;
                return true;
            }

            ClockChanges += disjoint.Disjoint ? 1 : 0;
        }

        return false;
    }

    /// <summary>
    /// Releases the queries.
    /// </summary>
    public void Dispose()
    {
        for (int i = 0; i < Slots; i++)
        {
            Release(_disjoint[i]);
            Release(_start[i]);
            Release(_end[i]);
            (_disjoint[i], _start[i], _end[i]) = (0, 0, 0);
        }
    }

    // S_OK with the result, S_FALSE when the GPU does not have it yet, or a failure. Nothing is flushed for it: the frame's present was.
    private int GetData(nint query, void* data, uint size) =>
        _context->GetData((ID3D11Asynchronous*)query, data, size, (uint)D3D11_ASYNC_GETDATA_FLAG.D3D11_ASYNC_GETDATA_DONOTFLUSH);

    private static nint CreateQuery(ID3D11Device* device, D3D11_QUERY kind)
    {
        var description = new D3D11_QUERY_DESC { Query = kind };
        CreationFaults.ThrowIfAsked(FaultedObject.Query);
        ID3D11Query* query;
        HResults.ThrowIfFailed(device->CreateQuery(&description, &query), "ID3D11Device::CreateQuery");
        return (nint)query;
    }

    private static void Release(nint query)
    {
        if (query != 0)
        {
            _ = ((ID3D11Query*)query)->Release();
        }
    }
}
