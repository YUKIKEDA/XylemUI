namespace XylemUI.Primitives;

/// <summary>
/// The marks of an annotated scroll bar as the rectangles one node draws (design §13.1, "The shape of the annotated scroll bar",
/// item 8): each mark placed on the track at its share of the content, given the length its kind's look allows, and joined with the
/// marks after it of the same kind that start no more than a pixel past its end, as zed joins its scroll bar's markers
/// (<c>editor/src/element.rs</c> lines 10556 to 10620).
/// </summary>
internal sealed class ScrollMarkLayer
{
    // How far apart two marks of a kind may be, in logical pixels, and still be joined (zed's px(1.0), element.rs line 10608).
    private const float JoinGap = 1;

    private readonly bool _vertical;
    private readonly Dictionary<int, ScrollMarkLook> _looks = [];
    private MarkRect[] _rects = [];
    private double[] _starts = [];
    private int[] _order = [];
    private int _count;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollMarkLayer"/> class.
    /// </summary>
    /// <param name="vertical">Whether the track runs down; it runs right otherwise.</param>
    public ScrollMarkLayer(bool vertical) => _vertical = vertical;

    /// <summary>
    /// Gets or sets a value indicating whether the marks are drawn: not while the bar hides.
    /// </summary>
    public bool Shown { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a vertical track's marks start across it from its right edge: where the text runs
    /// right to left, and the content is at the bar's right.
    /// </summary>
    public bool FromRight { get; set; }

    /// <summary>
    /// Gets the rectangles of the last join, in the order of their starts.
    /// </summary>
    public ReadOnlySpan<MarkRect> Rects => _rects.AsSpan(0, _count);

    /// <summary>
    /// Asks the look of each kind the marks hold, once a kind; the join reads them. Called in the effect that joins the marks, so
    /// that a signal the look reads joins them again when it changes.
    /// </summary>
    /// <param name="marks">The marks, or <see langword="null"/> for none.</param>
    /// <param name="look">The look of a kind, or <see langword="null"/> to draw no marks.</param>
    public void AskLooks(IReadOnlyList<ScrollMark>? marks, Func<int, ScrollMarkLook>? look)
    {
        _looks.Clear();
        if (marks is null || look is null)
        {
            return;
        }

        for (int i = 0; i < marks.Count; i++)
        {
            int kind = marks[i].Kind;
            if (!_looks.ContainsKey(kind))
            {
                _looks[kind] = look(kind);
            }
        }
    }

    /// <summary>
    /// Places the marks on a track and joins them (the type's summary). A mark whose kind has no look asked is left out.
    /// </summary>
    /// <param name="marks">The marks, or <see langword="null"/> for none.</param>
    /// <param name="total">The content's whole length along the axis: the largest position plus the viewport's length.</param>
    /// <param name="length">The track's length.</param>
    /// <param name="list">The list whose rows the marks' positions are, or <see langword="null"/> for positions of the content.</param>
    public void Join(IReadOnlyList<ScrollMark>? marks, double total, float length, VirtualListState? list)
    {
        _count = 0;
        if (marks is null || marks.Count == 0 || _looks.Count == 0 || total <= 0 || length <= 0)
        {
            return;
        }

        int n = marks.Count;
        if (_starts.Length < n)
        {
            _starts = new double[n];
            _order = new int[n];
        }

        // The marks in the order of their starts: the app gives them so, and a list that is not is sorted here.
        bool sorted = true;
        for (int i = 0; i < n; i++)
        {
            _starts[i] = marks[i].Start;
            _order[i] = i;
            sorted &= i == 0 || _starts[i] >= _starts[i - 1];
        }

        if (!sorted)
        {
            Array.Sort(_starts, _order, 0, n);
        }

        double scale = length / total;
        int open = -1;
        int openKind = 0;
        for (int i = 0; i < n; i++)
        {
            ScrollMark mark = marks[_order[i]];
            if (!_looks.TryGetValue(mark.Kind, out ScrollMarkLook look))
            {
                continue;
            }

            double start = Content(mark.Start, list);
            double end = Math.Max(start, Content(mark.End, list));
            float from = (float)(start * scale);
            float size = Math.Max(look.MinLength, Math.Min((float)((end - start) * scale), look.MaxLength));

            // A mark is kept on the track: one past its end ends there.
            from = Math.Clamp(from, 0, Math.Max(0, length - size));
            float to = from + size;
            if (open >= 0 && openKind == mark.Kind && _rects[open].End >= from - JoinGap)
            {
                ref MarkRect joined = ref _rects[open];
                joined = joined with { End = Math.Max(joined.End, to) };
                continue;
            }

            if (_count == _rects.Length)
            {
                Array.Resize(ref _rects, Math.Max(16, _count * 2));
            }

            _rects[_count] = new MarkRect(from, to, look.CrossStart, look.CrossLength, look.Color);
            (open, openKind) = (_count, mark.Kind);
            _count++;
        }
    }

    /// <summary>
    /// Draws the rectangles over the track's box.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="bounds">The track's box.</param>
    public void Draw(DrawingContext context, Rect bounds)
    {
        if (!Shown)
        {
            return;
        }

        foreach (ref readonly MarkRect mark in _rects.AsSpan(0, _count))
        {
            if (_vertical)
            {
                float x = FromRight ? bounds.Width - mark.CrossStart - mark.CrossLength : mark.CrossStart;
                context.FillRect(bounds.X + x, bounds.Y + mark.Start, mark.CrossLength, mark.End - mark.Start, mark.Color);
            }
            else
            {
                context.FillRect(bounds.X + mark.Start, bounds.Y + mark.CrossStart, mark.End - mark.Start, mark.CrossLength, mark.Color);
            }
        }
    }

    /// <summary>
    /// Returns the position of the content a mark's position is: itself, or for a virtualized list, the start of the row its whole
    /// part names, and its fraction of that row's length (design §13.1, "The shape of the annotated scroll bar", item 14).
    /// </summary>
    /// <param name="at">The mark's or the label's position.</param>
    /// <param name="list">The list, or <see langword="null"/>.</param>
    /// <returns>The position of the content.</returns>
    public static double Content(double at, VirtualListState? list)
    {
        if (list?.Host is not { Count: > 0 } host)
        {
            return list is null ? at : 0;
        }

        double row = Math.Clamp(at, 0, host.Count);
        int index = (int)row;
        float start = host.PositionOf(index);
        return index == host.Count ? start : start + ((row - index) * (host.PositionOf(index + 1) - start));
    }

    /// <summary>
    /// Returns the row of a virtualized list at a position of the content, with the fraction of the row before the position: the
    /// inverse of <see cref="Content"/>.
    /// </summary>
    /// <param name="position">The position of the content.</param>
    /// <param name="list">The list.</param>
    /// <returns>The row's index and its fraction; 0 for a list with no rows.</returns>
    public static double Row(double position, VirtualListState list)
    {
        if (list.Host is not { Count: > 0 } host)
        {
            return 0;
        }

        int index = host.IndexAt((float)position);
        float start = host.PositionOf(index);
        float end = host.PositionOf(index + 1);
        return index + (end > start ? Math.Clamp((position - start) / (end - start), 0, 1) : 0);
    }

    /// <summary>
    /// One rectangle of marks.
    /// </summary>
    /// <param name="start">Where it starts along the track.</param>
    /// <param name="end">Where it ends along the track.</param>
    /// <param name="crossStart">Where it starts across the track, from the content's side.</param>
    /// <param name="crossLength">How far it reaches across the track.</param>
    /// <param name="color">Its color.</param>
    internal readonly struct MarkRect(float start, float end, float crossStart, float crossLength, Color color)
    {
        /// <summary>
        /// Gets where the rectangle starts along the track.
        /// </summary>
        public float Start { get; init; } = start;

        /// <summary>
        /// Gets where the rectangle ends along the track.
        /// </summary>
        public float End { get; init; } = end;

        /// <summary>
        /// Gets where the rectangle starts across the track, from the content's side.
        /// </summary>
        public float CrossStart { get; init; } = crossStart;

        /// <summary>
        /// Gets how far the rectangle reaches across the track.
        /// </summary>
        public float CrossLength { get; init; } = crossLength;

        /// <summary>
        /// Gets the rectangle's color.
        /// </summary>
        public Color Color { get; init; } = color;
    }
}
