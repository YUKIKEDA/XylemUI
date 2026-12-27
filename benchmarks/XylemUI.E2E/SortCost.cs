using System.Runtime.InteropServices;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The bytes a sort of the frame path allocates at each call (Issue #2152): NativeAOT's Array.Sort and Span.Sort allocated at each call where
// the JIT's did not. Each form is the one of a site of the frame path, with its types, over 8 items in a fixed shuffled order, 1,000
// calls after 10 unmeasured; the figure is the bytes per call (GC.GetAllocatedBytesForCurrentThread):
//   list_of_nodes_by_comparison: List<AccessibilityNode>.Sort with a static Comparison (AccessibilityTree's work, by depth).
//   list_of_rows_by_comparison: List<Row>.Sort with a static Comparison, Row a class nested in a generic class as VirtualBlock's.
//   list_of_requests_by_comparison: List<LayoutRequest>.Sort with a cached Comparison (LayoutEngine's roots, shallowest first).
//   array_of_doubles_with_items: Array.Sort(double[], int[], 0, n) (ScrollMarkLayer's marks by start).
//   array_of_floats_with_items, array_of_floats, span_of_ints: the three of SpansHost before Issue #2152.
//   span_of_longs: Span<long>.Sort() (the grid's line names of a subgrid, LayoutEngine.SortUnique).
//   list_of_ints: List<int>.Sort().
//   heap_sort_of_floats_with_items, heap_sort_of_ints, heap_sort_of_longs: HeapSort, which takes their place.
internal static class SortCost
{
    private const int Count = 8;
    private const int Calls = 1_000;
    private static readonly int[] Shuffled = [5, 2, 7, 0, 6, 3, 1, 4];

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("sort-bytes");
        var nodes = new List<AccessibilityNode>(Count);
        var nodeOf = new AccessibilityNode[Count];
        for (int i = 0; i < Count; i++)
        {
            nodeOf[i] = new AccessibilityNode(new AccessibilityNodeId((ulong)i + 1), default) { Depth = i };
        }

        report.Number(
            "list_of_nodes_by_comparison_bytes_per_call",
            PerCall(() =>
            {
                nodes.Clear();
                foreach (int i in Shuffled)
                {
                    nodes.Add(nodeOf[i]);
                }

                nodes.Sort(static (a, b) => a.Depth.CompareTo(b.Depth));
            })
        );

        var rows = new RowHolder<int, int>();
        report.Number("list_of_rows_by_comparison_bytes_per_call", PerCall(rows.Sort));

        var requests = new List<LayoutRequest>(Count);
        Comparison<LayoutRequest> shallowestFirst = static (a, b) => a.Node.Index.CompareTo(b.Node.Index);
        report.Number(
            "list_of_requests_by_comparison_bytes_per_call",
            PerCall(() =>
            {
                requests.Clear();
                foreach (int i in Shuffled)
                {
                    requests.Add(new LayoutRequest { Node = new NodeHandle(i + 1, 1) });
                }

                requests.Sort(shallowestFirst);
            })
        );

        double[] doubles = new double[Count];
        float[] floats = new float[Count];
        int[] items = new int[Count];
        report.Number(
            "array_of_doubles_with_items_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                Array.Sort(doubles, items, 0, Count);
            })
        );
        report.Number(
            "array_of_floats_with_items_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                Array.Sort(floats, items, 0, Count);
            })
        );
        report.Number(
            "array_of_floats_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                Array.Sort(floats, 0, Count);
            })
        );
        report.Number(
            "span_of_ints_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                items.AsSpan(0, Count).Sort();
            })
        );
        long[] longs = new long[Count];
        report.Number(
            "span_of_longs_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                for (int i = 0; i < Count; i++)
                {
                    longs[i] = items[i];
                }

                longs.AsSpan().Sort();
            })
        );
        var ints = new List<int>(Count);
        report.Number(
            "list_of_ints_bytes_per_call",
            PerCall(() =>
            {
                ints.Clear();
                ints.AddRange(Shuffled);
                ints.Sort();
            })
        );
        report.Number(
            "heap_sort_of_floats_with_items_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                HeapSort.Sort(floats.AsSpan(), items);
            })
        );
        report.Number(
            "heap_sort_of_ints_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                HeapSort.Sort(items.AsSpan());
            })
        );
        report.Number(
            "heap_sort_of_longs_bytes_per_call",
            PerCall(() =>
            {
                Fill(doubles, floats, items);
                for (int i = 0; i < Count; i++)
                {
                    longs[i] = items[i];
                }

                HeapSort.Sort(longs.AsSpan());
            })
        );
        return 0;
    }

    private static void Fill(double[] doubles, float[] floats, int[] items)
    {
        for (int i = 0; i < Count; i++)
        {
            doubles[i] = Shuffled[i];
            floats[i] = Shuffled[i];
            items[i] = Shuffled[(i + 3) % Count];
        }
    }

    private static double PerCall(Action sort)
    {
        for (int i = 0; i < 10; i++)
        {
            sort();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Calls; i++)
        {
            sort();
        }

        return (double)(GC.GetAllocatedBytesForCurrentThread() - before) / Calls;
    }

    // A list of rows of a class nested in a generic class, sorted by index, as VirtualBlock<T, TKey>.Relink sorts its rows.
    private sealed class RowHolder<T, TKey>
    {
        private readonly List<Row> _order = new(Count);
        private readonly Row[] _rows = new Row[Count];

        public RowHolder()
        {
            for (int i = 0; i < Count; i++)
            {
                _rows[i] = new Row(i);
            }
        }

        public void Sort()
        {
            _order.Clear();
            foreach (int i in Shuffled)
            {
                _order.Add(_rows[i]);
            }

            _order.Sort(static (a, b) => a.Index.CompareTo(b.Index));
        }

        private sealed class Row(int index)
        {
            public int Index { get; } = index;
        }
    }
}
