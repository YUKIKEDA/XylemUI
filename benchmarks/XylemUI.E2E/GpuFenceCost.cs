using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// How the UI thread learns that the GPU finished (roadmap row R2, design §2.11, "GPU を待つ間も UI スレッドを止めない", "測ること",
// the part that needs no window). No window opens and nothing is presented. On WARP and on the hardware, each round copies one
// 2,048 x 2,048 BGRA texture into another `copies` times (the GPU's load), then marks the end in three ways, one a round, in turn:
//
// - "poll": ID3D11DeviceContext4::Signal on an ID3D11Fence, then GetCompletedValue in a loop with no sleep. The time it reads
//   the value is the GPU's end, to within the loop's turn; the other two are compared with it.
// - "fence": the same Signal, then ID3D11Fence::SetEventOnCompletion on an event, waited for in MsgWaitForMultipleObjectsEx with
//   the thread's messages, as the frame loop would.
// - "enqueue": IDXGIDevice2::EnqueueSetEvent on the event (design §2.11's fallback for a device with no fence), waited for the
//   same way.
//
// Each round flushes its commands before it waits. It reports whether CreateFence worked, the time from the flush to the wake of
// each way (p50, p95, max), the issue time of the commands, and the bytes the thread allocated over the measured rounds (0 is what
// the design asks for). The first 3 rounds of each way are a warm-up and are not counted.
internal static unsafe class GpuFenceCost
{
    private const int Side = 2048;
    private const int WarmUp = 3;

    public static int Run(int rounds, int copies)
    {
        using var report = new Report("gpu-fence");
        report.Number("rounds", rounds);
        report.Number("copies", copies);
        foreach (D3D_DRIVER_TYPE driver in (D3D_DRIVER_TYPE[])[D3D_DRIVER_TYPE_WARP, D3D_DRIVER_TYPE_HARDWARE])
        {
            Measure(report, driver == D3D_DRIVER_TYPE_WARP ? "warp" : "hardware", driver, rounds, copies);
        }

        return 0;
    }

    private static void Measure(Report report, string name, D3D_DRIVER_TYPE driver, int rounds, int copies)
    {
        ID3D11Device* device = null;
        ID3D11DeviceContext* context = null;
        ID3D11Device5* device5 = null;
        ID3D11DeviceContext4* context4 = null;
        ID3D11Fence* fence = null;
        IDXGIDevice2* dxgi = null;
        ID3D11Texture2D* source = null;
        ID3D11Texture2D* target = null;
        HANDLE done = CreateEventW(null, BOOL.FALSE, BOOL.FALSE, null);
        try
        {
            D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
            Check(D3D11CreateDevice(null, driver, HMODULE.NULL, 0, &level, 1, D3D11.D3D11_SDK_VERSION, &device, null, &context));
            Check(device->QueryInterface(__uuidof<IDXGIDevice2>(), (void**)&dxgi));
            bool hasFence =
                device->QueryInterface(__uuidof<ID3D11Device5>(), (void**)&device5) >= 0
                && context->QueryInterface(__uuidof<ID3D11DeviceContext4>(), (void**)&context4) >= 0;
            HRESULT made = hasFence
                ? device5->CreateFence(0, D3D11_FENCE_FLAG.D3D11_FENCE_FLAG_NONE, __uuidof<ID3D11Fence>(), (void**)&fence)
                : E.E_NOINTERFACE;
            report.Text(name + "_create_fence", made >= 0 ? "ok" : $"0x{(uint)made.Value:X8}");

            var description = new D3D11_TEXTURE2D_DESC
            {
                Width = Side,
                Height = Side,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
                BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET,
            };
            Check(device->CreateTexture2D(&description, null, &source));
            Check(device->CreateTexture2D(&description, null, &target));

            string[] ways = fence is null ? ["enqueue"] : ["poll", "fence", "enqueue"];
            var wakes = new Dictionary<string, List<double>>();
            var issues = new List<double>(rounds * ways.Length);
            foreach (string way in ways)
            {
                wakes[way] = new List<double>(rounds);
            }

            ulong value = 0;
            long allocated = 0;
            for (int round = 0; round < rounds + WarmUp; round++)
            {
                foreach (string way in ways)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    for (int i = 0; i < copies; i++)
                    {
                        context->CopyResource((ID3D11Resource*)target, (ID3D11Resource*)source);
                    }

                    if (way == "enqueue")
                    {
                        Check(dxgi->EnqueueSetEvent(done));
                    }
                    else
                    {
                        Check(context4->Signal(fence, ++value));
                        if (way == "fence")
                        {
                            Check(fence->SetEventOnCompletion(value, done));
                        }
                    }

                    context->Flush();
                    long flushed = Stopwatch.GetTimestamp();
                    if (way == "poll")
                    {
                        while (fence->GetCompletedValue() < value) { }
                    }
                    else
                    {
                        HANDLE handle = done;
                        uint result = MsgWaitForMultipleObjectsEx(1, &handle, 10_000, (uint)QS.QS_ALLINPUT, (uint)MWMO.MWMO_INPUTAVAILABLE);
                        if (result != WAIT.WAIT_OBJECT_0)
                        {
                            throw new InvalidOperationException($"{name} {way}: the wait returned {result}.");
                        }
                    }

                    long woke = Stopwatch.GetTimestamp();
                    long after = GC.GetAllocatedBytesForCurrentThread();
                    if (round >= WarmUp)
                    {
                        wakes[way].Add(Stopwatch.GetElapsedTime(flushed, woke).TotalMilliseconds);
                        issues.Add(Stopwatch.GetElapsedTime(start, flushed).TotalMilliseconds);
                        allocated += after - before;
                    }
                }
            }

            foreach (string way in ways)
            {
                report.Series($"{name}_{way}_wake_ms", wakes[way]);
            }

            report.Series(name + "_issue_ms", issues);
            report.Number(name + "_allocated_bytes", allocated);
        }
        finally
        {
            if (target is not null)
            {
                _ = target->Release();
            }

            if (source is not null)
            {
                _ = source->Release();
            }

            if (fence is not null)
            {
                _ = fence->Release();
            }

            if (context4 is not null)
            {
                _ = context4->Release();
            }

            if (device5 is not null)
            {
                _ = device5->Release();
            }

            if (dxgi is not null)
            {
                _ = dxgi->Release();
            }

            if (context is not null)
            {
                _ = context->Release();
            }

            if (device is not null)
            {
                _ = device->Release();
            }

            _ = CloseHandle(done);
        }
    }

    private static void Check(HRESULT result)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"HRESULT 0x{(uint)result.Value:X8}");
        }
    }
}
