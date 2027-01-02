using System.Runtime.InteropServices;

// The cycles that the thread ran for, that its process did, and that a processor was idle for, all at the processor's constant rate. In a
// step of a thread that is pinned to the processor, idle cycles are a wait of the thread's own, and a time that none of the three
// accounts for went to another process or to an interrupt. The reading itself adds its own cycles to the thread's.
internal readonly partial record struct CycleTimes(ulong Thread, ulong Process, ulong Idle)
{
    // Reads the three, the idle one of the processor.
    public static CycleTimes Read(int processor)
    {
        Span<ulong> idle = stackalloc ulong[Environment.ProcessorCount > 64 ? Environment.ProcessorCount : 64];
        uint bytes = (uint)(idle.Length * sizeof(ulong));
        return
            QueryIdleProcessorCycleTime(ref bytes, ref MemoryMarshal.GetReference(idle))
            && QueryProcessCycleTime(-1, out ulong process)
            && QueryThreadCycleTime(-2, out ulong thread)
            ? new CycleTimes(thread, process, idle[processor])
            : throw new InvalidOperationException("Windows did not return the cycles.");
    }

    public static CycleTimes operator -(CycleTimes after, CycleTimes before) =>
        new(after.Thread - before.Thread, after.Process - before.Process, after.Idle - before.Idle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryThreadCycleTime(nint thread, out ulong cycles);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryProcessCycleTime(nint process, out ulong cycles);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryIdleProcessorCycleTime(ref uint bytes, ref ulong cycles);
}
