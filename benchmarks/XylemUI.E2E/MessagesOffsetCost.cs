using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace XylemUI.E2E;

// The time of an integer placeholder with offset: in a generated message (row LC3, design §4.11, "offset: の値"), with no window.
// messages-offset [--calls N] [--sibling P]: each case runs its calls once unmeasured, then 7 batches of N calls.
//   choice, ordinal, pound          a generated member in its writer form, of BenchMessages: offsetChoice (a plural, offset:1, each
//                                   message one letter), offsetOrdinal (a selectordinal, offset:1, one letter), and offsetPound (a
//                                   plural, offset:1, each message #), with counts of 1,000 to 2,023 in turn.
//   choice_outside, ordinal_outside, pound_outside  the same members with long.MinValue, whose difference a long does not hold.
//   choice_plain, ordinal_plain, pound_plain  the same messages without offset:, the least the three can come to.
//   select_long, select_decimal, select_ordinal_long, select_ordinal_decimal, number_long, number_decimal  the calls alone, with the
//                                   value less 1 as a long and as a decimal: PluralRules.Select and SelectOrdinal (the decimal one
//                                   checks the range and casts, as the generated code did at commit 902c1e1e), and DecimalFormat's
//                                   Of written with ISpanFormattable.
// Reported for each case: the nanoseconds of one call in each batch (_ns_0 to _ns_6) and their median (_ns_p50); the thread's cycles of
// one call in each batch (_cycles_0 to _cycles_6, QueryThreadCycleTime), which a wait adds nothing to; what tells a slow core from a
// slow program: the nanoseconds of one step of a chain of dependent multiplications, over 100,000 steps before and after each batch
// (_chain_0 to _chain_6, the mean of the two), and the share of the batch that the core's other hardware thread P (3, the sibling of
// 2) was not idle (_sibling_0 to _sibling_6); the collections that began across the batches (_gc), the bytes they allocated (_bytes),
// which must be 0 on NativeAOT, and the methods compiled (_jit).
internal static class MessagesOffsetCost
{
    private const int Batches = 7;

    private static readonly char[] Buffer = new char[64];
    private static readonly TextRangeWriter Ranges = new();

    // The written lengths and the categories of every batch, so that the calls stay observable (.cursor/rules/bench.mdc, S2).
    private static long _sink;

    private static int Sibling { get; set; }

    private delegate void WriteMessage(ref NodeTextWriter writer, long value);

    public static int Run(int calls, int sibling)
    {
        if (calls <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(calls), calls, "The number of calls in a batch must be positive.");
        }

        Sibling = sibling;
        UiThread.Initialize();
        BenchMessages strings = English();
        LocaleData data = CldrLocales.En;
        using var report = new Report("messages-offset");
        report.Number("calls", calls);
        Message(report, "choice", calls, strings.OffsetChoice, 1_000, 1_023);
        Message(report, "ordinal", calls, strings.OffsetOrdinal, 1_000, 1_023);
        Message(report, "pound", calls, strings.OffsetPound, 1_000, 1_023);
        Message(report, "choice_outside", calls, strings.OffsetChoice, long.MinValue, 0);
        Message(report, "ordinal_outside", calls, strings.OffsetOrdinal, long.MinValue, 0);
        Message(report, "pound_outside", calls, strings.OffsetPound, long.MinValue, 0);
        Message(report, "choice_plain", calls, strings.PlainChoice, 1_000, 1_023);
        Message(report, "ordinal_plain", calls, strings.PlainOrdinal, 1_000, 1_023);
        Message(report, "pound_plain", calls, strings.PlainPound, 1_000, 1_023);
        Time(report, "select_long", calls, n => SelectLong(data.Plurals, n));
        Time(report, "select_decimal", calls, n => SelectDecimal(data.Plurals, n));
        Time(report, "select_ordinal_long", calls, n => SelectOrdinalLong(data.Plurals, n));
        Time(report, "select_ordinal_decimal", calls, n => SelectOrdinalDecimal(data.Plurals, n));
        Time(report, "number_long", calls, n => NumberLong(data.DecimalFormat, n));
        Time(report, "number_decimal", calls, n => NumberDecimal(data.DecimalFormat, n));
        report.Number("sink", _sink);
        return 0;
    }

    // The object of the en tables, read as an app reads it.
    private static BenchMessages English()
    {
        BenchMessages? strings = null;
        ScopeHandle scope = Scope.Create(() =>
            _ = Localization.Provide(
                Signal.Create(CldrLocales.En),
                () =>
                {
                    strings = BenchMessages.Use().Get();
                    return default;
                }
            )
        );
        Scope.Dispose(scope);
        return strings!;
    }

    // The message's delegate is made here, once: made in each batch it was 48 bytes in the window of the bytes (NativeAOT).
    private static void Message(Report report, string name, int calls, WriteMessage message, long first, int mask) =>
        Time(report, name, calls, n => Write(message, n, first, mask));

    private static void Time(Report report, string name, int calls, Func<int, long> batch)
    {
        _sink += batch(calls);
        var nanoseconds = new double[Batches];
        var cycles = new double[Batches];
        var chain = new double[Batches];
        var busy = new double[Batches];
        _ = Chain();
        _ = Processors.Idle(Sibling);
        long frequency = Stopwatch.Frequency;
        _ = Cycles();
        int collections = GC.CollectionCount(0);
        long compiled = JitInfo.GetCompiledMethodCount(currentThread: true);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Batches; i++)
        {
            chain[i] = Chain();
            long idle = Processors.Idle(Sibling);
            ulong firstCycle = Cycles();
            long start = Stopwatch.GetTimestamp();
            _sink += batch(calls);
            long end = Stopwatch.GetTimestamp();
            cycles[i] = (double)(Cycles() - firstCycle) / calls;
            nanoseconds[i] = (end - start) * 1e9 / frequency / calls;

            // The idle time is in units of 100 ns.
            busy[i] = 1 - ((Processors.Idle(Sibling) - idle) / ((end - start) * 1e7 / frequency));
            chain[i] = (chain[i] + Chain()) / 2;
        }

        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        compiled = JitInfo.GetCompiledMethodCount(currentThread: true) - compiled;
        for (int i = 0; i < Batches; i++)
        {
            report.Number($"{name}_ns_{i}", nanoseconds[i]);
            report.Number($"{name}_cycles_{i}", cycles[i]);
            report.Number($"{name}_chain_{i}", chain[i]);
            report.Number($"{name}_sibling_{i}", busy[i]);
        }

        Array.Sort(nanoseconds);
        report.Number($"{name}_ns_p50", nanoseconds[Batches / 2]);
        report.Number($"{name}_bytes", bytes);
        report.Number($"{name}_gc", GC.CollectionCount(0) - collections);
        report.Number($"{name}_jit", compiled);
    }

    private static double Chain()
    {
        const int Steps = 100_000;
        long start = Stopwatch.GetTimestamp();
        ulong x = 1;
        for (int i = 0; i < Steps; i++)
        {
            x = (x * 6364136223846793005UL) + 1;
        }

        _sink += (long)(x & 1);
        return (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / Steps;
    }

    private static ulong Cycles()
    {
        // GetCurrentThread's pseudo handle is -2.
        if (!ThreadCycleTime.Query(-2, out ulong cycles))
        {
            throw new InvalidOperationException("QueryThreadCycleTime did not return the thread's cycles.");
        }

        return cycles;
    }

    private static long Write(WriteMessage message, int calls, long first, int mask)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            message(ref writer, first + (i & mask));
            sum += writer.Length;
        }

        return sum;
    }

    private static long SelectLong(PluralRules rules, int calls)
    {
        long sum = 0;
        for (long i = 0; i < calls; i++)
        {
            sum += (int)rules.Select(i - 1L);
        }

        return sum;
    }

    private static long SelectDecimal(PluralRules rules, int calls)
    {
        long sum = 0;
        for (long i = 0; i < calls; i++)
        {
            sum += (int)rules.Select(i - 1m);
        }

        return sum;
    }

    private static long SelectOrdinalLong(PluralRules rules, int calls)
    {
        long sum = 0;
        for (long i = 0; i < calls; i++)
        {
            sum += (int)rules.SelectOrdinal(i - 1L);
        }

        return sum;
    }

    private static long SelectOrdinalDecimal(PluralRules rules, int calls)
    {
        long sum = 0;
        for (long i = 0; i < calls; i++)
        {
            long difference = (i - 1m) is >= -9223372036854775808m and <= 9223372036854775807m
                ? (long)(i - 1m)
                : 1000000000000000000L + Math.Abs((long)((i - 1m) % 1000000000000000000m));
            sum += (int)rules.SelectOrdinal(difference);
        }

        return sum;
    }

    private static long NumberLong(NumberFormatter format, int calls)
    {
        Span<char> buffer = stackalloc char[64];
        long sum = 0;
        for (long i = 0; i < calls; i++)
        {
            _ = format.Of(i - 1L).TryFormat(buffer, out int written, default, null);
            sum += written;
        }

        return sum;
    }

    private static long NumberDecimal(NumberFormatter format, int calls)
    {
        Span<char> buffer = stackalloc char[64];
        long sum = 0;
        for (long i = 0; i < calls; i++)
        {
            _ = format.Of(i - 1m).TryFormat(buffer, out int written, default, null);
            sum += written;
        }

        return sum;
    }
}

// The time each logical processor has been idle (NtQuerySystemInformation, SystemProcessorPerformanceInformation).
internal static partial class Processors
{
    private const int ProcessorPerformance = 8;
    private const int Most = 64;

    // IdleTime, KernelTime, UserTime, DpcTime, InterruptTime (64 bits each), and InterruptCount with its padding.
    private const int Fields = 6;

    public static long Idle(int processor)
    {
        Span<long> times = stackalloc long[Most * Fields];
        int status = Query(ProcessorPerformance, times, times.Length * sizeof(long), out _);
        if (status != 0 || (uint)processor >= Most)
        {
            throw new InvalidOperationException($"NtQuerySystemInformation returned 0x{status:X8} for the processor {processor}.");
        }

        return times[processor * Fields];
    }

    [LibraryImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")]
    private static partial int Query(int kind, Span<long> times, int bytes, out int returned);
}
