using System.Diagnostics;

namespace TitleBarSpike;

// A fake of XylemUI's flat hit list (DisplayList.Hits: one rectangle a node, in draw order, tried back to front; research §0, §6):
// the answer of WM_NCHITTEST under design D5 (a) and D4. The first hit from the back gives a node; the walk to the root returns
// the first window-control mark it meets, or "client" at the first interactive node.
//
// Order of the entries: 0 the root (the whole client area), 1 the title bar (Drag), 2 to 4 the buttons (Minimize, Maximize, Close),
// then the content below the strip: rows, each followed by its cells. The bar is drawn before the content, as a column whose first
// child is the bar draws it, so a point on the strip is tested against every content entry first: the worst case.
internal static class HitList
{
    public const byte None = 0;
    public const byte Drag = 1;
    public const byte Minimize = 2;
    public const byte Maximize = 3;
    public const byte Close = 4;

    private const byte Interactive = 1;

    private static Entry[] _entries = [];
    private static int[] _parent = [];
    private static byte[] _mark = [];
    private static byte[] _flags = [];
    private static int _perRow;
    private static int _rows;

    // A sink that keeps the answers observable, so that the bench loop is not optimized away (bench.mdc: no GC.KeepAlive).
    private static int _sink;
    private static object? _objectSink;

    public static int Count => _entries.Length;

    // How many entries the last answer tested before it hit (or all of them): proves that the answer did its work.
    public static int LastScanned { get; private set; }

    public static void Build(int count)
    {
        if (count < 6)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "The hit list needs at least 6 entries.");
        }

        _entries = new Entry[count];
        _parent = new int[count];
        _mark = new byte[count];
        _flags = new byte[count];

        int content = count - 5;
        _perRow = (int)Math.Ceiling(Math.Sqrt(content));
        if (_perRow < 2)
        {
            _perRow = 2;
        }

        _rows = (content + _perRow - 1) / _perRow;

        _parent[0] = -1;
        _parent[1] = 0;
        _mark[1] = Drag;
        for (int i = 2; i <= 4; i++)
        {
            _parent[i] = 1;
            _flags[i] = Interactive;
        }

        _mark[2] = Minimize;
        _mark[3] = Maximize;
        _mark[4] = Close;

        int row = 0;
        for (int i = 5; i < count; i++)
        {
            int inRow = (i - 5) % _perRow;
            if (inRow == 0)
            {
                row = i;
                _parent[i] = 0;
            }
            else
            {
                _parent[i] = row;
                if (inRow % 7 == 0)
                {
                    _flags[i] = Interactive;
                }
            }

            _entries[i].Node = i;
        }

        for (int i = 0; i < 5; i++)
        {
            _entries[i].Node = i;
        }
    }

    // Lays the entries out in logical pixels from the physical sizes the window paints with, so that the hit list and the GDI
    // drawing agree to the pixel at every scale.
    public static void Layout(int width, int height, int strip, int button, float scale)
    {
        float s = scale;
        Set(0, 0, 0, width, height, s);
        Set(1, 0, 0, width, strip, s);
        Set(2, width - (3 * button), 0, width - (2 * button), strip, s);
        Set(3, width - (2 * button), 0, width - button, strip, s);
        Set(4, width - button, 0, width, strip, s);

        int contentHeight = Math.Max(height - strip, _rows);
        int cellsPerRow = _perRow - 1;
        for (int i = 5; i < _entries.Length; i++)
        {
            int index = i - 5;
            int r = index / _perRow;
            int inRow = index % _perRow;
            int top = strip + (int)((long)contentHeight * r / _rows);
            int bottom = strip + (int)((long)contentHeight * (r + 1) / _rows);
            if (inRow == 0)
            {
                Set(i, 0, top, width, bottom, s);
            }
            else
            {
                int c = inRow - 1;
                int left = (int)((long)width * c / cellsPerRow);
                int right = (int)((long)width * (c + 1) / cellsPerRow);
                Set(i, left, top, right, bottom, s);
            }
        }
    }

    // The answer: a mark, or None for the client area. It allocates nothing and calls nothing.
    public static byte Answer(float x, float y)
    {
        Entry[] entries = _entries;
        int node = -1;
        int i = entries.Length - 1;
        for (; i >= 0; i--)
        {
            ref readonly Entry e = ref entries[i];
            if (x >= e.Left && x < e.Right && y >= e.Top && y < e.Bottom)
            {
                node = e.Node;
                break;
            }
        }

        LastScanned = entries.Length - Math.Max(i, 0);
        while (node >= 0)
        {
            byte mark = _mark[node];
            if (mark != None)
            {
                return mark;
            }

            if ((_flags[node] & Interactive) != 0)
            {
                return None;
            }

            node = _parent[node];
        }

        return None;
    }

    // The warm cost in a loop, before the window opens, at the logical size the window starts with (bench.mdc: report the loop
    // and the cost inside the real message; a call near the clock's resolution is repeated inside a sample).
    public static void Bench(int width, int height, int strip, int button)
    {
        Layout(width, height, strip, button, 1f);
        Point(
            "strip_drag",
            width / 3f,
            strip / 2f,
            Drag
        );
        Point("close", width - (button / 2f), strip / 2f, Close);
        Point("content_first_row", 10.5f, strip + 2.5f, None);
        Point("content_last_row", width - 10.5f, height - 2.5f, None);
        Control();
    }

    private static void Point(string name, float x, float y, byte expected)
    {
        const int Warm = 2000;
        const int Samples = 200;
        const int Repeats = 50;

        for (int i = 0; i < Warm; i++)
        {
            _sink += Answer(x, y);
        }

        if (Answer(x, y) != expected)
        {
            new JsonLine("hit_bench_error").Str("point", name).Num("expected", expected).Num("got", Answer(x, y)).Write();
            return;
        }

        long[] ticks = new long[Samples];
        long bytes = 0;
        _ = Stopwatch.GetTimestamp();
        for (int s = 0; s < Samples; s++)
        {
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            for (int r = 0; r < Repeats; r++)
            {
                _sink += Answer(x, y);
            }

            long t1 = Stopwatch.GetTimestamp();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            ticks[s] = t1 - t0;
            bytes += b1 - b0;
        }

        Array.Sort(ticks);
        new JsonLine("hit_bench")
            .Str("point", name)
            .Num("x", x)
            .Num("y", y)
            .Num("entries", _entries.Length)
            .Num("scanned", LastScanned)
            .Num("samples", Samples)
            .Num("calls_per_sample", Repeats)
            .Num("ns_per_call_p50", Log.TicksToNs(ticks[Samples / 2]) / Repeats)
            .Num("ns_per_call_min", Log.TicksToNs(ticks[0]) / Repeats)
            .Num("ns_per_call_max", Log.TicksToNs(ticks[Samples - 1]) / Repeats)
            .Num("bytes_total", bytes)
            .Write();
    }

    // The counter's control: the same window around an allocation put in on purpose must count it (bench.mdc).
    private static void Control()
    {
        _objectSink = new object();
        long b0 = GC.GetAllocatedBytesForCurrentThread();
        _objectSink = new object();
        long b1 = GC.GetAllocatedBytesForCurrentThread();
        new JsonLine("hit_bench_control").Num("bytes_for_one_object", b1 - b0).Num("sink", _sink).Write();
    }

    private static void Set(int i, int left, int top, int right, int bottom, float scale)
    {
        ref Entry e = ref _entries[i];
        e.Left = left / scale;
        e.Top = top / scale;
        e.Right = right / scale;
        e.Bottom = bottom / scale;
    }

    private struct Entry
    {
        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
        public int Node;
    }
}
