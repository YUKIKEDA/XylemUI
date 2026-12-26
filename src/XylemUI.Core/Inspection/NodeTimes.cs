using System.Runtime.InteropServices;

namespace XylemUI;

/// <summary>
/// Measures the layout and the drawing of each node of a window while the developer tools ask for it (design §12.6). It reads the clock
/// twice a node, so the frames it measures are slower.
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class NodeTimes(TimeProvider time)
{
    // By the nodes' indices in the arena; the generation tells a node from one that had its place before it.
    private Entry[] _entries = new Entry[256];
    private Open[] _open = new Open[64];
    private int _depth;

    /// <summary>
    /// A node's layout or drawing starts.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void Enter(NodeHandle node)
    {
        if (_depth == _open.Length)
        {
            Array.Resize(ref _open, _open.Length * 2);
        }

        _open[_depth++] = new Open { Node = node, Start = time.GetTimestamp() };
    }

    /// <summary>
    /// The one that started last ends.
    /// </summary>
    internal void Exit()
    {
        ref Open open = ref _open[--_depth];
        long total = time.GetTimestamp() - open.Start;
        if (_depth > 0)
        {
            _open[_depth - 1].Children += total;
        }

        int index = open.Node.Index;
        if (index >= _entries.Length)
        {
            Array.Resize(ref _entries, Math.Max(index + 1, _entries.Length * 2));
        }

        ref Entry entry = ref _entries[index];
        if (entry.Generation != open.Node.Generation)
        {
            entry = new Entry { Generation = open.Node.Generation };
        }

        entry.Self += total - open.Children;
        entry.Total += total;
        entry.Count++;
        entry.Max = Math.Max(entry.Max, total);
    }

    /// <summary>
    /// Returns the nodes measured, the one with the longest time of its own first.
    /// </summary>
    /// <returns>The nodes, those that are gone included.</returns>
    internal List<NodeTime> ToList()
    {
        double unit = 1000.0 / time.TimestampFrequency;
        var list = new List<NodeTime>();
        for (int i = 0; i < _entries.Length; i++)
        {
            Entry entry = _entries[i];
            if (entry.Count > 0)
            {
                var node = new NodeHandle(i, entry.Generation);
                list.Add(new NodeTime(node, entry.Self * unit, entry.Total * unit, entry.Count, entry.Max * unit));
            }
        }

        list.Sort(static (a, b) => b.Self.CompareTo(a.Self));
        return list;
    }

    [StructLayout(LayoutKind.Auto)]
    private struct Entry
    {
        public ulong Generation;
        public long Self;
        public long Total;
        public long Max;
        public int Count;
    }

    [StructLayout(LayoutKind.Auto)]
    private struct Open
    {
        public NodeHandle Node;
        public long Start;
        public long Children;
    }
}
