namespace XylemUI;

// Measuring only (DG1e, not for merge): the bytes a thread allocated inside named parts of a frame, summed.
public static class MeasureBytes
{
    public static readonly long[] Slots = new long[16];
    public static readonly long[] Counts = new long[16];
    public static bool On { get; set; }

    public static long Start() => On ? GC.GetAllocatedBytesForCurrentThread() : 0;

    public static void Stop(int slot, long start)
    {
        if (On)
        {
            Slots[slot] += GC.GetAllocatedBytesForCurrentThread() - start;
            Counts[slot]++;
        }
    }
}
