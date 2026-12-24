using BenchmarkDotNet.Attributes;

namespace XylemUI.Benchmarks;

// The time and the allocation of Signal.Create and Signal.CreateList (row H1a, design §2.13, "発行した exe"): XylemUI's generator
// intercepts both calls here, as in an app, and the interceptor calls the method itself while signals are not kept. Run on this
// branch and on the commit before row H1a; the two must match.
[MemoryDiagnoser]
public class SignalCreateBenchmarks
{
    private readonly int[] _items = [1, 2, 3];
    private int _value;

    [GlobalSetup]
    public void Setup()
    {
        UiThread.Initialize();
        _value = 1;
    }

    [Benchmark(Baseline = true)]
    public Signal<int> Create() => Signal.Create(_value);

    [Benchmark]
    public ListSignal<int, int> CreateList() => Signal.CreateList(_items, static item => item);
}
