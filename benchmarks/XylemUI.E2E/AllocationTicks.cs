using System.Diagnostics.Tracing;

namespace XylemUI.E2E;

// The runtime's allocation ticks (about one per 100 KB), summed by type, for a profile of where a scene's bytes go.
internal sealed class AllocationTicks : EventListener
{
    private readonly Dictionary<string, long> _bytes = [];

    public void Print()
    {
        // The runtime hands its events to a listener about once a second, on another thread.
        Thread.Sleep(3000);
        long total;
        lock (_bytes)
        {
            total = _bytes.Values.Sum();
        }

        Console.WriteLine($"ticks total {total}");
        foreach (KeyValuePair<string, long> pair in _bytes.OrderByDescending(static p => p.Value).Take(40))
        {
            Console.WriteLine($"{pair.Value * 100.0 / total,6:F2}% {pair.Key}");
        }
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
        {
            EnableEvents(eventSource, EventLevel.Verbose, (EventKeywords)0x1);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.EventName is not null && eventData.EventName.StartsWith("GCAllocationTick", StringComparison.Ordinal) && eventData.Payload is { } payload)
        {
            int name = eventData.PayloadNames!.IndexOf("TypeName");
            int amount = eventData.PayloadNames.IndexOf("AllocationAmount64");
            string type = name >= 0 ? payload[name]?.ToString() ?? "?" : "?";
            long bytes = amount >= 0 ? Convert.ToInt64(payload[amount], System.Globalization.CultureInfo.InvariantCulture) : 0;
            lock (_bytes)
            {
                _bytes[type] = _bytes.GetValueOrDefault(type) + bytes;
            }
        }
    }
}
