namespace XylemUI.Platform.Windows;

/// <summary>
/// The times of a window's last <see cref="Capacity"/> frames, in counter ticks, and the time nine in ten of them stay within
/// (design §2.11, "余裕", Issue #2348).
/// </summary>
/// <remarks>
/// One frame replaces the oldest in a ring and moves at most <see cref="Capacity"/> numbers in a sorted copy. Nothing is allocated
/// after the constructor, but for the runtime's sort helper, once in the process. UI thread only, as its scheduler is.
/// </remarks>
internal sealed class FrameTimes
{
    /// <summary>How many frames are kept: a second at 60 Hz, as Chromium keeps (<c>compositor_timing_history.cc</c>).</summary>
    internal const int Capacity = 60;

    private readonly long[] _ring = new long[Capacity];
    private readonly long[] _sorted = new long[Capacity];
    private int _next;
    private int _count;

    /// <summary>Gets the 90th percentile of the times kept, 0 with none. With 10 or fewer it is the longest.</summary>
    public long Percentile90 => _count == 0 ? 0 : _sorted[(_count * 9) / 10];

    /// <summary>Adds a frame's time; the oldest is dropped when <see cref="Capacity"/> are kept.</summary>
    /// <param name="ticks">The time.</param>
    public void Add(long ticks)
    {
        // The place to fill: behind the last one, or the one that the oldest leaves.
        int at = _count;
        if (_count == Capacity)
        {
            at = Array.BinarySearch(_sorted, _ring[_next]);
        }
        else
        {
            _count++;
        }

        _ring[_next] = ticks;
        _next = (_next + 1) % Capacity;

        for (; at > 0 && _sorted[at - 1] > ticks; at--)
        {
            _sorted[at] = _sorted[at - 1];
        }

        for (; at < _count - 1 && _sorted[at + 1] < ticks; at++)
        {
            _sorted[at] = _sorted[at + 1];
        }

        _sorted[at] = ticks;
    }

    /// <summary>Forgets every time.</summary>
    public void Clear() => (_next, _count) = (0, 0);
}
