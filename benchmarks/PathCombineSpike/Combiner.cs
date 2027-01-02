using System.Runtime.InteropServices;
namespace R15;

public enum Op { Union, Intersect, Difference, Xor }

public readonly record struct Pt(double X, double Y)
{
    public static Pt operator +(Pt a, Pt b) => new(a.X + b.X, a.Y + b.Y);
    public static Pt operator -(Pt a, Pt b) => new(a.X - b.X, a.Y - b.Y);
    public static Pt operator *(Pt a, double s) => new(a.X * s, a.Y * s);
    public static Pt Lerp(Pt a, Pt b, double t) => a + ((b - a) * t);
    public double Length => Math.Sqrt((X * X) + (Y * Y));
}

// A line (degree 1), a quadratic (2) or a cubic (3).
public readonly record struct Curve(int Degree, Pt A, Pt B, Pt C, Pt D)
{
    public static Curve Line(Pt a, Pt b) => new(1, a, b, default, default);
    public static Curve Quad(Pt a, Pt b, Pt c) => new(2, a, b, c, default);
    public static Curve Cubic(Pt a, Pt b, Pt c, Pt d) => new(3, a, b, c, d);
    public Pt End => Degree switch { 1 => B, 2 => C, _ => D };

    public Pt At(double t) => Degree switch
    {
        1 => Pt.Lerp(A, B, t),
        2 => Pt.Lerp(Pt.Lerp(A, B, t), Pt.Lerp(B, C, t), t),
        _ => Pt.Lerp(Pt.Lerp(Pt.Lerp(A, B, t), Pt.Lerp(B, C, t), t), Pt.Lerp(Pt.Lerp(B, C, t), Pt.Lerp(C, D, t), t), t),
    };

    public Pt Slope(double t) => Degree switch
    {
        1 => B - A,
        2 => Pt.Lerp(B - A, C - B, t) * 2,
        _ => Pt.Lerp(Pt.Lerp(B - A, C - B, t), Pt.Lerp(C - B, D - C, t), t) * 3,
    };

    // The part from t0 to t1, which may run backwards: its points are the blossoms.
    public Curve Part(double t0, double t1)
    {
        if (t0 == 0 && t1 == 1) return this;
        switch (Degree)
        {
            case 1: return Line(At(t0), At(t1));
            case 2: return Quad(At(t0), Pt.Lerp(Pt.Lerp(A, B, t0), Pt.Lerp(B, C, t0), t1), At(t1));
            default:
                Curve s = this;
                return Cubic(At(t0), Blossom(s, t0, t0, t1), Blossom(s, t0, t1, t1), At(t1));
        }
        static Pt Blossom(Curve c, double u, double v, double w)
        {
            Pt ab = Pt.Lerp(c.A, c.B, u), bc = Pt.Lerp(c.B, c.C, u), cd = Pt.Lerp(c.C, c.D, u);
            return Pt.Lerp(Pt.Lerp(ab, bc, v), Pt.Lerp(bc, cd, v), w);
        }
    }

    public Curve WithEnds(Pt from, Pt to) => Degree switch
    {
        1 => Line(from, to),
        2 => Quad(from, B + (((from - A) + (to - C)) * 0.5), to),
        _ => Cubic(from, B + (from - A), C + (to - D), to),
    };

    // How far the curve is from the line between its ends, at most, when it is not cut; a part of it, by the square of its length in t.
    public double Bend()
    {
        if (Degree == 1) return 0;
        double most = ((A - B) + (C - B)).Length;
        if (Degree == 3) most = Math.Max(most, ((B - C) + (D - C)).Length);
        return Degree * (Degree - 1) / 8.0 * most;
    }

    // Where the curve turns in x or in y, in order.
    public int Turns(Span<double> to)
    {
        if (Degree == 1) return 0;
        Pt p = B - A, q = C - B, r = Degree == 3 ? D - C : default;
        int n = 0;
        Axis(Degree, p.X, q.X, r.X, to, ref n);
        Axis(Degree, p.Y, q.Y, r.Y, to, ref n);
        to[..n].Sort();
        return n;

        static void Axis(int degree, double p, double q, double r, Span<double> to, ref int n)
        {
            if (degree == 2) { Put(p / (p - q), to, ref n); return; }
            double a = p - (2 * q) + r, h = q - p, d = (h * h) - (a * p);
            if (d <= 0) return;
            double s = -(h + Math.CopySign(Math.Sqrt(d), h));
            Put(s / a, to, ref n);
            Put(p / s, to, ref n);
        }

        static void Put(double t, Span<double> to, ref int n) { if (t > 0 && t < 1) to[n++] = t; }
    }
}

// Closed contours: each curve starts where the one before it ends, and the last ends at the start.
public sealed class Shape
{
    public List<Curve> Curves = [];
    public List<int> Starts = [];      // the first curve of each contour
    public bool EvenOdd;
    public void Clear() { Curves.Clear(); Starts.Clear(); }
}

// Two shapes into one. The curves are cut into chords, whose arrangement is made on integers by snap rounding (Hobby 1999: each segment that
// passes through the unit square of a vertex is led through the vertex), so that the topology is exact; what is kept is written as parts of
// the curves themselves.
public sealed class Combiner
{
    // The picture is 2^26 units wide at most: the product of two differences, doubled, is within 64 bits.
    const int Bits = 26;
    public double Flatness = 1.0 / (1 << 15), Finest = 0.01;
    public bool Trail;
    public int Rounds, Segments, Crossings, Dropped, Halvings;

    struct Seg { public int X0, Y0, X1, Y1, Curve; public double T0, T1; }
    struct Edge { public int A, B, Curve, WindA, WindB; public double T0, T1; public int BelowA, BelowB; public sbyte Keep; }
    struct Cut { public int Seg, X, Y; public double T; public double Along; }
    struct Vertex { public long Key; public Pt At; public int Rank; }
    struct Half { public int From, To, Curve; public double T0, T1; public bool Used; }

    readonly List<Curve> _curves = [];
    readonly List<Seg> _segs = [];
    List<Seg> _next = [], _pieces = [];
    readonly List<double> _bends = [];
    readonly List<bool> _meets = [];
    readonly List<int> _order = [], _active = [], _ring = [], _seen = [];
    readonly List<long> _keys = [];
    readonly List<Cut> _cuts = [];
    readonly List<Vertex> _vertices = [];
    readonly List<Edge> _edges = [];
    readonly List<Half> _halves = [];
    readonly List<(long Key, int Edge)> _starts = [];
    Cut[] _room = new Cut[64];
    int _second;
    bool _touches;
    double _unit, _left, _top, _tolerance, _extent;

    public void Combine(Shape a, Shape b, Op op, Shape result)
    {
        // The result may be one of the two: everything that is read of them is read before it is cleared.
        bool oddA = a.EvenOdd, oddB = b.EvenOdd;
        _curves.Clear(); _segs.Clear(); _vertices.Clear(); _cuts.Clear();
        _curves.AddRange(a.Curves); _second = _curves.Count; _curves.AddRange(b.Curves);
        result.Clear();
        result.EvenOdd = false;
        if (_curves.Count == 0) return;
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        Scale();
        Chords(); Lap(0, ref t);
        Arrange(); Lap(1, ref t);
        Merge(); Lap(2, ref t);
        Wind();
        Choose(oddA, oddB, op); Lap(3, ref t);
        Trace(result); Lap(4, ref t);
    }

    // Chords, arrangement, merge, winding, contours: the time each has taken, added up.
    public readonly long[] Stages = new long[5];

    void Lap(int stage, ref long t)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        Stages[stage] += now - t;
        t = now;
    }

    static long Key(int x, int y) => ((long)x << 32) | (uint)(y ^ int.MinValue);
    static int KeyX(long key) => (int)(key >> 32);
    static int KeyY(long key) => (int)(uint)key ^ int.MinValue;

    void Scale()
    {
        double l = double.MaxValue, t = l, r = -l, d = -l;
        foreach (ref readonly Curve c in CollectionsMarshal.AsSpan(_curves))
        {
            Add(c.A); Add(c.B);
            if (c.Degree > 1) Add(c.C);
            if (c.Degree > 2) Add(c.D);
        }
        double extent = Math.Max(Math.Max(r - l, d - t), 1e-30);
        _extent = extent;
        _unit = Math.ScaleB(1, Math.ILogB(extent) + 1 - Bits);
        _left = Math.Floor((l + r) / 2 / _unit) * _unit;
        _top = Math.Floor((t + d) / 2 / _unit) * _unit;
        _tolerance = Math.Max(4 * _unit, Math.Min(Finest, extent * Flatness));
        void Add(Pt p) { l = Math.Min(l, p.X); r = Math.Max(r, p.X); t = Math.Min(t, p.Y); d = Math.Max(d, p.Y); }
    }

    int GridX(double x) => (int)Math.Floor(((x - _left) / _unit) + 0.5);
    int GridY(double y) => (int)Math.Floor(((y - _top) / _unit) + 0.5);
    Pt Back(long key) => new((KeyX(key) * _unit) + _left, (KeyY(key) * _unit) + _top);

    // A curve is cut where it turns in x or in y, so that a piece stays in the box of its ends, and its chord does too. While the insides of two
    // boxes have no point in common, chord and curve lie the same way to everything else, and one chord is enough, however much the piece is
    // bent; a piece whose box meets another's is halved until it does not, or its chord is as near as the tolerance.
    void Chords()
    {
        _pieces.Clear(); _bends.Clear();
        Span<double> turns = stackalloc double[6];
        for (int i = 0; i < _curves.Count; i++)
        {
            Curve c = _curves[i];
            _bends.Add(c.Bend());
            int n = c.Turns(turns);
            double from = 0;
            long a = Grid(c.A);
            _vertices.Add(new Vertex { Key = a, At = c.A });
            for (int k = 0; k <= n; k++)
            {
                double t = k == n ? 1 : turns[k];
                long b = Grid(k == n ? c.End : c.At(t));
                _pieces.Add(new Seg { X0 = KeyX(a), Y0 = KeyY(a), X1 = KeyX(b), Y1 = KeyY(b), Curve = i, T0 = from, T1 = t });
                (a, from) = (b, t);
            }
        }
        for (Halvings = 0; MarkMeeting(); Halvings++)
        {
            _next.Clear();
            Span<Seg> all = CollectionsMarshal.AsSpan(_pieces);
            for (int i = 0; i < all.Length; i++)
            {
                Seg s = all[i];
                if (!_meets[i]) { _next.Add(s); continue; }
                double t = (s.T0 + s.T1) / 2;
                long m = Grid(_curves[s.Curve].At(t));
                _next.Add(s with { X1 = KeyX(m), Y1 = KeyY(m), T1 = t });
                _next.Add(s with { X0 = KeyX(m), Y0 = KeyY(m), T0 = t });
            }
            (_pieces, _next) = (_next, _pieces);
        }

        foreach (ref readonly Seg s in CollectionsMarshal.AsSpan(_pieces))
        {
            bool goes = _segs.Count > 0 && _segs[^1].Curve == s.Curve;
            if (s.X0 == s.X1 && s.Y0 == s.Y1)
            {
                // Too short for a step: the one before takes it in.
                if (goes) CollectionsMarshal.AsSpan(_segs)[^1].T1 = s.T1;
                continue;
            }
            _segs.Add(goes ? s with { T0 = _segs[^1].T1 } : s);
        }
        Segments = _segs.Count;
    }

    long Grid(Pt p) => Key(GridX(p.X), GridY(p.Y));

    bool IsFlat(in Seg s) => _bends[s.Curve] * (s.T1 - s.T0) * (s.T1 - s.T0) <= _tolerance || (s.X0 == s.X1 && s.Y0 == s.Y1);

    // Marks the bent pieces whose box has a point inside another's.
    bool MarkMeeting()
    {
        Span<Seg> all = CollectionsMarshal.AsSpan(_pieces);
        CollectionsMarshal.SetCount(_meets, all.Length);
        Span<bool> meets = CollectionsMarshal.AsSpan(_meets);
        meets.Clear();
        _keys.Clear(); _active.Clear();
        for (int i = 0; i < all.Length; i++) _keys.Add(((long)Math.Min(all[i].X0, all[i].X1) << 32) | (uint)i);
        _keys.Sort();
        bool any = false;
        foreach (long key in _keys)
        {
            int i = (int)key;
            ref readonly Seg s = ref all[i];
            int left = Math.Min(s.X0, s.X1), right = Math.Max(s.X0, s.X1), low = Math.Min(s.Y0, s.Y1), high = Math.Max(s.Y0, s.Y1);
            bool flat = IsFlat(s);
            Span<int> active = CollectionsMarshal.AsSpan(_active);
            int kept = 0;
            for (int k = 0; k < active.Length; k++)
            {
                int j = active[k];
                ref readonly Seg o = ref all[j];
                if (Math.Max(o.X0, o.X1) <= left && !(o.X0 == o.X1 && o.X0 == left)) continue;
                active[kept++] = j;
                if ((flat && IsFlat(o)) || Math.Max(o.Y0, o.Y1) <= low || Math.Min(o.Y0, o.Y1) >= high || Math.Min(o.X0, o.X1) >= right) continue;
                if (!flat) any = meets[i] = true;
                if (!IsFlat(o)) any = meets[j] = true;
            }
            CollectionsMarshal.SetCount(_active, kept);
            _active.Add(i);
        }
        _keys.Clear();
        return any;
    }

    static long Cross(long ax, long ay, long bx, long by) => (ax * by) - (ay * bx);
    static long Side(in Seg s, long x, long y) => Cross((long)s.X1 - s.X0, (long)s.Y1 - s.Y0, x - s.X0, y - s.Y0);

    void Arrange()
    {
        Crossings = 0;
        for (Rounds = 1; ; Rounds++)
        {
            _cuts.Clear(); _touches = false;
            FindCrossings();
            if (Rounds > 1 && _cuts.Count == 0 && !_touches) return;
            if (Trail && Rounds > 18)
                foreach (Cut q in _cuts) { Seg s = _segs[q.Seg]; Console.WriteLine($"round {Rounds}: ({s.X0},{s.Y0})-({s.X1},{s.Y1}) c{s.Curve} {s.T0}-{s.T1} cut at {q.X},{q.Y}"); }
            if (Rounds > 20) throw new InvalidOperationException("The arrangement does not settle.");
            if (Rounds == 1) Crossings = _cuts.Count / 2;
            foreach (ref readonly Seg s in CollectionsMarshal.AsSpan(_segs)) { _keys.Add(Key(s.X0, s.Y0)); _keys.Add(Key(s.X1, s.Y1)); }
            foreach (ref readonly Cut c in CollectionsMarshal.AsSpan(_cuts)) _keys.Add(Key(c.X, c.Y));
            Sort(_keys);
            Split();
        }
    }

    static void Sort(List<long> keys)
    {
        keys.Sort();
        Span<long> all = CollectionsMarshal.AsSpan(keys);
        int n = 0;
        for (int i = 0; i < all.Length; i++) if (i == 0 || all[i] != all[n - 1]) all[n++] = all[i];
        CollectionsMarshal.SetCount(keys, n);
    }

    // Every pair whose boxes meet, by a sweep from left to right; the ones that cross give a cut each.
    void FindCrossings()
    {
        Span<Seg> segs = CollectionsMarshal.AsSpan(_segs);
        _keys.Clear(); _active.Clear();
        for (int i = 0; i < segs.Length; i++) _keys.Add(((long)Math.Min(segs[i].X0, segs[i].X1) << 32) | (uint)i);
        _keys.Sort();
        foreach (long key in _keys)
        {
            int i = (int)key;
            ref readonly Seg s = ref segs[i];
            int left = Math.Min(s.X0, s.X1), low = Math.Min(s.Y0, s.Y1), high = Math.Max(s.Y0, s.Y1);
            Span<int> active = CollectionsMarshal.AsSpan(_active);
            int kept = 0;
            for (int k = 0; k < active.Length; k++)
            {
                int j = active[k];
                ref readonly Seg o = ref segs[j];
                if (Math.Max(o.X0, o.X1) < left) continue;
                active[kept++] = j;
                if (Math.Max(o.Y0, o.Y1) >= low && Math.Min(o.Y0, o.Y1) <= high) Meet(i, s, j, o);
            }
            CollectionsMarshal.SetCount(_active, kept);
            _active.Add(i);
        }
        _keys.Clear();
    }

    void Meet(int i, in Seg s, int j, in Seg o)
    {
        long a = Side(s, o.X0, o.Y0), b = Side(s, o.X1, o.Y1);
        if ((a == 0 && Within(s, o.X0, o.Y0)) || (b == 0 && Within(s, o.X1, o.Y1))) _touches = true;
        long c = Side(o, s.X0, s.Y0), d = Side(o, s.X1, s.Y1);
        if ((c == 0 && Within(o, s.X0, s.Y0)) || (d == 0 && Within(o, s.X1, s.Y1))) _touches = true;

        // An end on the other is no crossing: its vertex cuts it (Split).
        if ((a >= 0 && b >= 0) || (a <= 0 && b <= 0) || (c >= 0 && d >= 0) || (c <= 0 && d <= 0)) return;
        double u = (double)a / ((double)a - b), v = (double)c / ((double)c - d);
        // Rounded exactly: a point off by one rounding would be outside the square that Split looks in, and the crossing would stay.
        int x = o.X0 + Share((long)o.X1 - o.X0, a, a - b), y = o.Y0 + Share((long)o.Y1 - o.Y0, a, a - b);
        double ts = s.T0 + ((s.T1 - s.T0) * v), to = o.T0 + ((o.T1 - o.T0) * u);
        Curve p = _curves[s.Curve], q = _curves[o.Curve];
        long key = Key(x, y);
        Pt at = Back(key);
        if (p.Degree > 1 || q.Degree > 1)
        {
            // The crossing of the curves themselves, near that of the chords.
            double f = ts, g = to;
            bool found = false;
            for (int k = 0; k < 8 && !found; k++)
            {
                Pt e = q.At(g) - p.At(f), m = p.Slope(f), n = q.Slope(g);
                double det = (m.Y * n.X) - (m.X * n.Y);
                if (Math.Abs(det) < 1e-12 * m.Length * n.Length) break;
                double df = ((e.Y * n.X) - (e.X * n.Y)) / det, dg = ((m.X * e.Y) - (m.Y * e.X)) / det;
                f += df; g += dg;
                found = Math.Abs(df) < 1e-13 && Math.Abs(dg) < 1e-13;
            }
            if (f > s.T0 && f < s.T1 && g > o.T0 && g < o.T1 && (p.At(f) - at).Length < 4 * _tolerance && (q.At(g) - p.At(f)).Length < _unit)
                (ts, to, at) = (f, g, p.At(f));
        }
        else at = Pt.Lerp(p.A, p.B, ts);
        _vertices.Add(new Vertex { Key = key, At = at, Rank = 1 });
        _cuts.Add(new Cut { Seg = i, X = x, Y = y, T = ts });
        _cuts.Add(new Cut { Seg = j, X = x, Y = y, T = to });
    }

    // d * a / b to the nearest whole number, halves up.
    static int Share(long d, long a, long b)
    {
        Int128 up = ((Int128)d * a * 2) + b, down = (Int128)b * 2;
        if (down < 0) (up, down) = (-up, -down);
        // With b below 0 the half was taken away, not added.
        if (b < 0) up = ((Int128)d * -a * 2) + -(Int128)b;
        Int128 q = up / down;
        return (int)(q * down > up ? q - 1 : q);
    }

    // For a look at one case: the winding of both shapes below each edge, worked out anew by a ray down from its middle.
    public void Check()
    {
        Span<Edge> e = CollectionsMarshal.AsSpan(_edges);
        Console.WriteLine($"{e.Length} edges, {_keys.Count} vertices");
        int bad = 0;
        for (int i = 0; i < e.Length; i++)
        {
            long ax = KeyX(_keys[e[i].A]), bx = KeyX(_keys[e[i].B]), ay = KeyY(_keys[e[i].A]), by = KeyY(_keys[e[i].B]);
            if (bx - ax < 2) continue;
            double x = ((ax + bx) / 2) + 0.25, y = ay + ((by - ay) * (x - ax) / (bx - ax));
            int a = 0, b = 0;
            for (int j = 0; j < e.Length; j++)
            {
                if (j == i) continue;
                long cx = KeyX(_keys[e[j].A]), dx = KeyX(_keys[e[j].B]), cy = KeyY(_keys[e[j].A]), dy = KeyY(_keys[e[j].B]);
                if (cx < x && dx > x && cy + ((double)(dy - cy) * (x - cx) / (dx - cx)) < y) { a += e[j].WindA; b += e[j].WindB; }
            }
            if ((a != e[i].BelowA || b != e[i].BelowB) && bad++ < 12)
                Console.WriteLine($"edge {i} ({ax},{ay})-({bx},{by}) wind {e[i].WindA},{e[i].WindB}: below {e[i].BelowA},{e[i].BelowB}, by the ray {a},{b}");
        }
        Console.WriteLine($"wrong below: {bad}");
    }

    // Whether a point on the line of a segment is between its ends.
    static bool Within(in Seg s, int x, int y) =>
        x >= Math.Min(s.X0, s.X1) && x <= Math.Max(s.X0, s.X1) && y >= Math.Min(s.Y0, s.Y1) && y <= Math.Max(s.Y0, s.Y1)
        && !(x == s.X0 && y == s.Y0) && !(x == s.X1 && y == s.Y1);

    // Leads each segment through the vertices whose unit square it passes through.
    void Split()
    {
        _cuts.Sort(static (a, b) => a.Seg.CompareTo(b.Seg));
        Span<Cut> known = CollectionsMarshal.AsSpan(_cuts);
        Span<long> keys = CollectionsMarshal.AsSpan(_keys);
        Span<Seg> segs = CollectionsMarshal.AsSpan(_segs);
        _next.Clear();
        int at = 0;
        Span<Cut> room = _room;
        for (int i = 0; i < segs.Length; i++)
        {
            Seg s = segs[i];
            int first = at;
            while (at < known.Length && known[at].Seg == i) at++;
            int low = Math.Min(s.Y0, s.Y1), high = Math.Max(s.Y0, s.Y1), left = Math.Min(s.X0, s.X1), right = Math.Max(s.X0, s.X1);
            long dx = (long)s.X1 - s.X0, dy = (long)s.Y1 - s.Y0, reach = Math.Abs(dx) + Math.Abs(dy);
            int k = keys.BinarySearch(Key(left, low));
            if (k < 0) k = ~k;
            int n = 0;
            for (; k < keys.Length && KeyX(keys[k]) <= right; k++)
            {
                int y = KeyY(keys[k]);
                if (y < low || y > high) continue;
                int x = KeyX(keys[k]);
                long side = Side(s, x, y) * 2;
                // A square has its left and lower side and the corner between them, as the rounding does: were all sides in, two lines
                // that cross in the middle of four vertices would be led through all four, and cross again.
                if (Math.Abs(side) > reach || (Math.Abs(side) == reach && side != dx - dy) || (x == s.X0 && y == s.Y0) || (x == s.X1 && y == s.Y1)) continue;
                double along = (((double)(x - s.X0) * dx) + ((double)(y - s.Y0) * dy)) / (((double)dx * dx) + ((double)dy * dy));
                double t = s.T0 + ((s.T1 - s.T0) * Math.Clamp(along, 0, 1));
                for (int c = first; c < at; c++) if (known[c].X == x && known[c].Y == y) { t = known[c].T; break; }
                if (n == room.Length) { Array.Resize(ref _room, n * 2); room = _room; }
                int p = n++;
                for (; p > 0 && room[p - 1].Along > along; p--) room[p] = room[p - 1];
                room[p] = new Cut { X = x, Y = y, T = t, Along = along };
            }
            for (int c = 0; c < n; c++)
            {
                double t = Math.Clamp(room[c].T, s.T0, s.T1);
                _next.Add(s with { X1 = room[c].X, Y1 = room[c].Y, T1 = t });
                (s.X0, s.Y0, s.T0) = (room[c].X, room[c].Y, t);
            }
            _next.Add(s);
        }
        _segs.Clear(); _segs.AddRange(CollectionsMarshal.AsSpan(_next));
    }

    // One edge for the segments on each other, from its lower end to its higher one in the order of x and then y.
    void Merge()
    {
        _keys.Clear(); _edges.Clear();
        foreach (ref readonly Seg s in CollectionsMarshal.AsSpan(_segs)) { _keys.Add(Key(s.X0, s.Y0)); _keys.Add(Key(s.X1, s.Y1)); }
        Sort(_keys);
        Span<long> keys = CollectionsMarshal.AsSpan(_keys);
        foreach (ref readonly Seg s in CollectionsMarshal.AsSpan(_segs))
        {
            int a = keys.BinarySearch(Key(s.X0, s.Y0)), b = keys.BinarySearch(Key(s.X1, s.Y1));
            if (a == b) continue;
            int wind = a < b ? 1 : -1;
            bool second = s.Curve >= _second;
            _edges.Add(new Edge
            {
                A = Math.Min(a, b), B = Math.Max(a, b), Curve = s.Curve, T0 = a < b ? s.T0 : s.T1, T1 = a < b ? s.T1 : s.T0,
                WindA = second ? 0 : wind, WindB = second ? wind : 0,
            });
        }
        _edges.Sort(static (p, q) => p.A != q.A ? p.A.CompareTo(q.A) : p.B != q.B ? p.B.CompareTo(q.B) : p.Curve.CompareTo(q.Curve));
        Span<Edge> edges = CollectionsMarshal.AsSpan(_edges);
        int n = 0;
        for (int i = 0; i < edges.Length; i++)
        {
            if (n > 0 && edges[n - 1].A == edges[i].A && edges[n - 1].B == edges[i].B)
            {
                edges[n - 1].WindA += edges[i].WindA;
                edges[n - 1].WindB += edges[i].WindB;
            }
            else edges[n++] = edges[i];
        }
        CollectionsMarshal.SetCount(_edges, n);
    }

    long SideOf(in Edge e, int v)
    {
        long a = _keys[e.A], b = _keys[e.B], c = _keys[v];
        return Cross((long)KeyX(b) - KeyX(a), (long)KeyY(b) - KeyY(a), (long)KeyX(c) - KeyX(a), (long)KeyY(c) - KeyY(a));
    }

    // How often each shape winds around the space below each edge: a sweep over the vertices, with the edges over it in their order.
    void Wind()
    {
        Span<Edge> edges = CollectionsMarshal.AsSpan(_edges);
        _active.Clear();
        int next = 0;
        for (int v = 0; v < _keys.Count; v++)
        {
            int low = 0, high = _active.Count;
            while (low < high)
            {
                int mid = (low + high) / 2;
                if (SideOf(edges[_active[mid]], v) > 0) low = mid + 1; else high = mid;
            }
            int ends = low;
            while (ends < _active.Count && edges[_active[ends]].B == v) ends++;
            _active.RemoveRange(low, ends - low);
            (int a, int b) = low == 0 ? (0, 0) : (edges[_active[low - 1]].BelowA + edges[_active[low - 1]].WindA, edges[_active[low - 1]].BelowB + edges[_active[low - 1]].WindB);
            _order.Clear();
            for (; next < edges.Length && edges[next].A == v; next++)
            {
                int p = _order.Count;
                while (p > 0 && SideOf(edges[_order[p - 1]], edges[next].B) < 0) p--;
                _order.Insert(p, next);
            }
            foreach (int e in _order)
            {
                (edges[e].BelowA, edges[e].BelowB) = (a, b);
                (a, b) = (a + edges[e].WindA, b + edges[e].WindB);
            }
            _active.InsertRange(low, _order);
        }
    }

    void Choose(bool oddA, bool oddB, Op op)
    {
        foreach (ref Edge e in CollectionsMarshal.AsSpan(_edges))
        {
            bool below = In(e.BelowA, e.BelowB), above = In(e.BelowA + e.WindA, e.BelowB + e.WindB);
            e.Keep = (sbyte)(below == above ? 0 : above ? 1 : -1);
        }
        bool In(int a, int b)
        {
            bool p = oddA ? (a & 1) != 0 : a != 0, q = oddB ? (b & 1) != 0 : b != 0;
            return op switch { Op.Union => p || q, Op.Intersect => p && q, Op.Difference => p && !q, _ => p != q };
        }
    }

    // The kept edges, with the inside on the left, into contours, and runs of them on one curve into one part of it.
    void Trace(Shape result)
    {
        _halves.Clear(); _starts.Clear();
        foreach (ref readonly Edge e in CollectionsMarshal.AsSpan(_edges))
        {
            if (e.Keep == 0) continue;
            bool on = e.Keep > 0;
            _halves.Add(new Half { From = on ? e.A : e.B, To = on ? e.B : e.A, Curve = e.Curve, T0 = on ? e.T0 : e.T1, T1 = on ? e.T1 : e.T0 });
        }
        _halves.Sort(static (p, q) => p.From.CompareTo(q.From));
        _vertices.Sort(static (p, q) => p.Key != q.Key ? p.Key.CompareTo(q.Key) : p.Rank.CompareTo(q.Rank));
        Span<Half> halves = CollectionsMarshal.AsSpan(_halves);
        Dropped = 0;
        CollectionsMarshal.SetCount(_seen, _keys.Count);
        CollectionsMarshal.AsSpan(_seen).Fill(-1);
        for (int i = 0; i < halves.Length; i++)
        {
            if (halves[i].Used) continue;
            _ring.Clear();
            int at = i;
            do
            {
                halves[at].Used = true;
                _seen[halves[at].From] = _ring.Count;
                _ring.Add(at);
                int from = _seen[halves[at].To];
                if (from >= 0)
                {
                    // Back at a vertex of the ring: what lies between is a contour of its own, so that none touches itself and the area of
                    // one is not taken away by another.
                    Span<int> ring = CollectionsMarshal.AsSpan(_ring)[from..];
                    foreach (int k in ring) _seen[halves[k].From] = -1;
                    Write(halves, ring, result);
                    CollectionsMarshal.SetCount(_ring, from);
                }
                if (_ring.Count > 0) at = Next(halves, at);
            }
            while (_ring.Count > 0);
        }
    }

    // The first edge out of the end of one, clockwise from the way back.
    int Next(Span<Half> halves, int at)
    {
        int v = halves[at].To, low = 0, high = halves.Length;
        while (low < high) { int mid = (low + high) / 2; if (halves[mid].From < v) low = mid + 1; else high = mid; }
        int best = -1;
        for (int k = low; k < halves.Length && halves[k].From == v; k++)
            if (!halves[k].Used && (best < 0 || Before(v, halves[at].From, halves[k].To, halves[best].To))) best = k;
        return best;
    }

    // Whether p comes before q when one turns clockwise (to smaller angles) from `back`, all seen from v.
    bool Before(int v, int back, int p, int q)
    {
        (long x, long y) o = (KeyX(_keys[v]), KeyY(_keys[v]));
        (long x, long y) b = At(back), c = At(p), d = At(q);
        int hp = Half(c), hq = Half(d);
        return hp != hq ? hp < hq : Cross(c.x, c.y, d.x, d.y) < 0;
        (long, long) At(int i) => (KeyX(_keys[i]) - o.x, KeyY(_keys[i]) - o.y);
        int Half((long x, long y) w)
        {
            long s = Cross(b.x, b.y, w.x, w.y);
            return s < 0 ? 0 : s > 0 ? 2 : (b.x * w.x) + (b.y * w.y) < 0 ? 1 : 3;
        }
    }

    Pt Place(int v)
    {
        long key = _keys[v];
        Span<Vertex> all = CollectionsMarshal.AsSpan(_vertices);
        int low = 0, high = all.Length;
        while (low < high) { int mid = (low + high) / 2; if (all[mid].Key < key) low = mid + 1; else high = mid; }
        return low < all.Length && all[low].Key == key ? all[low].At : Back(key);
    }

    // Whether b goes on where the run a ends: along the same curve, or along the same line to within two steps of the grid (each vertex is off by less than one). The run as a whole is
    // looked at, not its last edge, which may be a single step that a crossing bent to the side.
    bool Follows(in Half a, in Half b)
    {
        int p0 = _curves[a.Curve].Degree, q0 = _curves[b.Curve].Degree;
        if (p0 != 1 || q0 != 1) return a.Curve == b.Curve && a.T1 == b.T0 && (a.T1 > a.T0) == (b.T1 > b.T0);
        long p = _keys[a.From], q = _keys[a.To], r = _keys[b.To];
        long ux = (long)KeyX(q) - KeyX(p), uy = (long)KeyY(q) - KeyY(p), wx = (long)KeyX(r) - KeyX(p), wy = (long)KeyY(r) - KeyY(p);
        double w = Math.Sqrt(((double)wx * wx) + ((double)wy * wy)), along = (((double)ux * wx) + ((double)uy * wy)) / w;
        return Math.Abs(Cross(ux, uy, wx, wy)) <= 2 * w && along >= -2 && along <= w + 2;
    }

    void Write(Span<Half> halves, ReadOnlySpan<int> ring, Shape result)
    {
        // A ring thinner than the chords' error is their doing, not the shapes'.
        // Lines have no such error: of them only a ring as thin as the grid goes.
        double area = 0, length = 0, thin = 2 * _unit;
        foreach (int i in ring)
        {
            long p = _keys[halves[i].From], q = _keys[halves[i].To];
            if (_curves[halves[i].Curve].Degree > 1) thin = _tolerance;
            double dx = KeyX(q) - KeyX(p), dy = KeyY(q) - KeyY(p);
            area += ((double)KeyX(p) * dy) - ((double)KeyY(p) * dx);
            length += Math.Sqrt((dx * dx) + (dy * dy));
        }
        // Thin on the whole is not enough: a long thin ring may widen at one end, and what is left out there would be seen.
        double twice = Math.Abs(area) * _unit;
        if (twice <= length * thin && twice * _unit <= thin * _extent / 64) { Dropped++; return; }

        if (Trail) Console.WriteLine("ring " + string.Join(" ", ring.ToArray().Select(i => $"{Back(_keys[_halves[i].From]).X:0.##},{Back(_keys[_halves[i].From]).Y:0.##}>{Back(_keys[_halves[i].To]).X:0.##},{Back(_keys[_halves[i].To]).Y:0.##} c{_halves[i].Curve} {_halves[i].T0:0.####}-{_halves[i].T1:0.####}")));
        int n = ring.Length, first = 0;
        while (first < n && Follows(halves[ring[(first + n - 1) % n]], halves[ring[first]])) first++;
        if (first == n) first = 0;
        int count = result.Curves.Count;
        result.Starts.Add(count);
        for (int k = 0; k < n; )
        {
            Half run = halves[ring[(first + k++) % n]];
            while (k < n && Follows(run, halves[ring[(first + k) % n]]))
            {
                Half more = halves[ring[(first + k++) % n]];
                run = more with { From = run.From, T0 = more.Curve == run.Curve ? run.T0 : more.T0 };
            }
            Curve c = _curves[run.Curve];
            Pt from = Place(run.From), to = Place(run.To);
            result.Curves.Add(c.Degree == 1 ? Curve.Line(from, to) : c.Part(run.T0, run.T1).WithEnds(from, to));
        }
    }
}
