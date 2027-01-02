using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// The GPU frame timer against a context that answers as a driver may (design §11.3; Issue #2374): the queries are WARP's, and a context
// of the tests' own, of which the timer calls Begin, End, and GetData, decides when their results are there.
[Trait("Category", "Gpu")]
public sealed unsafe class GpuFrameTimerTests
{
    private const int Failed = unchecked((int)0x887A0005);

    /// <summary>
    /// A frame whose disjoint query is done before its timestamps keeps its place until they are there, and is then read with its time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timer on a context whose clock has 1,000,000 ticks a second and goes on by 2,000 at each timestamp, and that holds the first two
    ///   reads of a timestamp back.
    ///
    /// Steps:
    /// - Measure the frame 7. Read three times: the start is not there, the end is not there, both are.
    ///
    /// Expected:
    /// - Nothing, nothing, and the frame 7 with 2 ms; then no more frames. No read asked for a flush.
    /// </remarks>
    [Fact]
    public void TimestampsThatComeLate_AreWaitedFor()
    {
        using var context = new FakeContext();
        using GpuFrameTimer timer = context.NewTimer();
        context.Answers.Enqueue(1);
        context.Answers.Enqueue(0);
        context.Answers.Enqueue(1);

        timer.Begin(7);
        timer.End();
        bool first = timer.TryRead(out _, out _);
        bool second = timer.TryRead(out _, out _);
        bool third = timer.TryRead(out int number, out double milliseconds);

        Assert.Equal((false, false, true), (first, second, third));
        Assert.Equal((7, 2.0), (number, milliseconds));
        Assert.False(timer.TryRead(out _, out _));
        Assert.Equal(0, context.Flushes);
    }

    /// <summary>
    /// A frame whose timestamp fails, as on a lost device, is dropped, and its place is free for the frames after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A timer as above, whose context fails the first read of a timestamp.
    ///
    /// Steps:
    /// - Measure the frames 1 to 4, as many as the timer holds, and read. Measure the frame 5 and read the rest.
    ///
    /// Expected:
    /// - The first read gives the frame 2; then 3, 4, and 5. No frame was skipped.
    /// </remarks>
    [Fact]
    public void TimestampThatFails_FreesItsPlace()
    {
        using var context = new FakeContext();
        using GpuFrameTimer timer = context.NewTimer();
        context.Answers.Enqueue(Failed);
        for (int i = 1; i <= 4; i++)
        {
            timer.Begin(i);
            timer.End();
        }

        var read = new List<int>();
        Assert.True(timer.TryRead(out int number, out _));
        read.Add(number);
        timer.Begin(5);
        timer.End();
        while (timer.TryRead(out number, out _))
        {
            read.Add(number);
        }

        Assert.Equal([2, 3, 4, 5], read);
        Assert.Equal(0, timer.Skipped);
    }

    // A device context with the three methods the timer calls. Their places in the table are those of d3d11.h's ID3D11DeviceContextVtbl.
    private sealed class FakeContext : IDisposable
    {
        private const int BeginSlot = 27;
        private const int EndSlot = 28;
        private const int GetDataSlot = 29;

        [ThreadStatic]
        private static FakeContext? _current;

        private readonly Dictionary<nint, ulong> _times = [];
        private readonly nint* _table;
        private readonly nint* _object;
        private ID3D11Device* _device;
        private ulong _clock;

        public FakeContext()
        {
            _table = (nint*)NativeMemory.AllocZeroed(GetDataSlot + 1, (nuint)sizeof(nint));
            _table[BeginSlot] = (nint)(delegate* unmanaged<nint, nint, void>)&Begin;
            _table[EndSlot] = (nint)(delegate* unmanaged<nint, nint, void>)&End;
            _table[GetDataSlot] = (nint)(delegate* unmanaged<nint, nint, void*, uint, uint, int>)&GetData;
            _object = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
            *_object = (nint)_table;
            _current = this;
        }

        // What the next reads of a timestamp return; S_OK after them.
        public Queue<int> Answers { get; } = [];

        // The reads that would flush the context.
        public int Flushes { get; private set; }

        public GpuFrameTimer NewTimer()
        {
            ID3D11Device* device;
            Assert.True(
                DirectX.D3D11CreateDevice(
                    null,
                    D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP,
                    HMODULE.NULL,
                    0,
                    null,
                    0,
                    TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
                    &device,
                    null,
                    null
                ) >= 0
            );
            _device = device;
            return new GpuFrameTimer(device, (ID3D11DeviceContext*)_object);
        }

        public void Dispose()
        {
            _current = null;
            if (_device is not null)
            {
                _ = _device->Release();
            }

            NativeMemory.Free(_object);
            NativeMemory.Free(_table);
        }

        [UnmanagedCallersOnly]
        private static void Begin(nint self, nint query) { }

        [UnmanagedCallersOnly]
        private static void End(nint self, nint query)
        {
            _current!._clock += 2_000;
            _current._times[query] = _current._clock;
        }

        [UnmanagedCallersOnly]
        private static int GetData(nint self, nint query, void* data, uint size, uint flags)
        {
            FakeContext context = _current!;
            if (flags != (uint)D3D11_ASYNC_GETDATA_FLAG.D3D11_ASYNC_GETDATA_DONOTFLUSH)
            {
                context.Flushes++;
            }

            if (size == sizeof(D3D11_QUERY_DATA_TIMESTAMP_DISJOINT))
            {
                *(D3D11_QUERY_DATA_TIMESTAMP_DISJOINT*)data = new D3D11_QUERY_DATA_TIMESTAMP_DISJOINT { Frequency = 1_000_000 };
                return 0;
            }

            int answer = context.Answers.Count > 0 ? context.Answers.Dequeue() : 0;
            if (answer == 0)
            {
                *(ulong*)data = context._times[query];
            }

            return answer;
        }
    }
}
