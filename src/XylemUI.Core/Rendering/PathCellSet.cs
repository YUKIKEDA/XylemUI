namespace XylemUI;

/// <summary>
/// The cells one shape was drawn with: those of its fill, and those of its strokes, each at the scales it was drawn at. The shape holds
/// them, and <see cref="PathCellBuilder"/> drops the ones that were not drawn for longest.
/// </summary>
internal sealed class PathCellSet
{
    // How many cells of a shape's fill, and how many of its strokes, are kept when the shape itself does not change: enough for windows on
    // screens of different scales, and few enough that a line whose width moves soon writes over its own.
    private const int MostOfAKind = 4;

    private readonly List<Entry> _entries = [];

    /// <summary>
    /// Finds the cells of a drawn path, or says which are to be filled for it: ones of an earlier shape, the oldest, or new ones.
    /// </summary>
    /// <param name="record">The drawn path.</param>
    /// <param name="scale">How many units of the cells one logical pixel of the path is.</param>
    /// <param name="fineness">How many device pixels one is where it is largest, for how finely curves are cut.</param>
    /// <param name="frame">The number of the draw: cells it already uses are not written over in it.</param>
    /// <param name="isMade"><see langword="true"/> when the caller must fill the cells.</param>
    /// <returns>The cells.</returns>
    internal Entry Take(in PathRecord record, float scale, float fineness, long frame, out bool isMade)
    {
        Entry? oldest = null;
        Entry? stale = null;
        int count = 0;
        foreach (Entry entry in _entries)
        {
            if (entry.IsOf(record, scale, fineness))
            {
                entry.Frame = frame;
                isMade = false;
                return entry;
            }

            if (entry.IsStroke != record.IsStroke)
            {
                continue;
            }

            count++;
            if (entry.Frame != frame)
            {
                oldest = oldest is null || entry.Frame < oldest.Frame ? entry : oldest;
                stale = entry.Version != record.Version ? entry : stale;
            }
        }

        Entry? taken = stale ?? (count >= MostOfAKind ? oldest : null);
        if (taken is null)
        {
            taken = new Entry(this);
            _entries.Add(taken);
        }

        taken.Set(record, scale, fineness, frame);
        isMade = true;
        return taken;
    }

    /// <summary>
    /// The cells of one fill or stroke at one scale.
    /// </summary>
    /// <param name="owner">The set they are in.</param>
    internal sealed class Entry(PathCellSet owner)
    {
        private FillRule _fillRule;
        private Stroke _stroke;
        private float _scale;
        private float _fineness;

        /// <summary>
        /// Gets the cells.
        /// </summary>
        public PathCells Cells { get; } = new();

        /// <summary>
        /// Gets or sets the number of the last draw that used them.
        /// </summary>
        public long Frame { get; set; }

        /// <summary>
        /// Gets or sets how many bytes the builder counts for them; 0 for ones it does not know yet.
        /// </summary>
        public long Bytes { get; set; }

        /// <summary>
        /// Gets a value indicating whether they are those of a stroke.
        /// </summary>
        public bool IsStroke { get; private set; }

        /// <summary>
        /// Gets the version of the shape they were made from.
        /// </summary>
        public int Version { get; private set; }

        /// <summary>
        /// Returns whether the cells are of this shape, at a scale at which their margins still hold half a pixel and their curves are cut
        /// finely enough.
        /// </summary>
        /// <param name="record">The drawn path.</param>
        /// <param name="scale">The scale.</param>
        /// <param name="fineness">How finely curves are cut.</param>
        /// <returns><see langword="true"/> when they can be drawn for it.</returns>
        public bool IsOf(in PathRecord record, float scale, float fineness) =>
            Version == record.Version
            && IsStroke == record.IsStroke
            && _scale <= scale * 1.33f
            && _scale >= scale * 0.5f
            && _fineness >= fineness * 0.5f
            && (
                IsStroke
                    ? _stroke.Width == record.Stroke.Width
                        && _stroke.Cap == record.Stroke.Cap
                        && _stroke.Join == record.Stroke.Join
                        && _stroke.MiterLimit == record.Stroke.MiterLimit
                        && _stroke.Dash == record.Stroke.Dash
                    : _fillRule == record.FillRule
            );

        /// <summary>
        /// Makes them those of a drawn path, which the caller fills.
        /// </summary>
        /// <param name="record">The drawn path.</param>
        /// <param name="scale">The scale.</param>
        /// <param name="fineness">How finely curves are cut.</param>
        /// <param name="frame">The number of the draw.</param>
        public void Set(in PathRecord record, float scale, float fineness, long frame)
        {
            Frame = frame;
            IsStroke = record.IsStroke;
            Version = record.Version;
            _fillRule = record.FillRule;

            // Without the paint, which the cells do not depend on.
            _stroke = record.Stroke with { Paint = default };
            _scale = scale;
            _fineness = fineness;
        }

        /// <summary>
        /// Takes the cells out of the shape's set.
        /// </summary>
        public void Drop() => owner._entries.Remove(this);
    }
}
