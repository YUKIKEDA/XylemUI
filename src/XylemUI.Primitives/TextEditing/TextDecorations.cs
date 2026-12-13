namespace XylemUI.Primitives;

/// <summary>
/// The decorations a <see cref="TextDecorator"/> wrote for a text field, kept in arrays the field owns and uses again at each write:
/// a field's write allocates nothing once its arrays hold the most decorations it has seen.
/// </summary>
internal sealed class TextDecorations
{
    private int[] _styleStarts = [];
    private int[] _styleEnds = [];
    private SpanStyle[] _styles = [];
    private int[] _ghostIndexes = [];
    private string[] _ghostTexts = [];
    private SpanStyle[] _ghostStyles = [];

    /// <summary>
    /// Gets the number of looks written.
    /// </summary>
    public int StyleCount { get; private set; }

    /// <summary>
    /// Gets the number of ghost texts written.
    /// </summary>
    public int GhostCount { get; private set; }

    /// <summary>
    /// Gets the starts of the looks, in the order written.
    /// </summary>
    public Span<int> StyleStarts => _styleStarts.AsSpan(0, StyleCount);

    /// <summary>
    /// Gets the ends of the looks.
    /// </summary>
    public Span<int> StyleEnds => _styleEnds.AsSpan(0, StyleCount);

    /// <summary>
    /// Gets the looks.
    /// </summary>
    public ReadOnlySpan<SpanStyle> Styles => _styles.AsSpan(0, StyleCount);

    /// <summary>
    /// Gets the positions of the ghost texts, in the order of their positions (the order written among equal positions) once
    /// <see cref="SortGhosts"/> ran.
    /// </summary>
    public Span<int> GhostIndexes => _ghostIndexes.AsSpan(0, GhostCount);

    /// <summary>
    /// Gets the ghost texts.
    /// </summary>
    public ReadOnlySpan<string> GhostTexts => _ghostTexts.AsSpan(0, GhostCount);

    /// <summary>
    /// Gets the looks of the ghost texts.
    /// </summary>
    public ReadOnlySpan<SpanStyle> GhostStyles => _ghostStyles.AsSpan(0, GhostCount);

    /// <summary>
    /// Forgets the decorations, keeping the arrays.
    /// </summary>
    public void Clear()
    {
        Array.Clear(_ghostTexts, 0, GhostCount);
        StyleCount = 0;
        GhostCount = 0;
    }

    /// <summary>
    /// Adds a look of a range.
    /// </summary>
    /// <param name="start">The range's start.</param>
    /// <param name="length">The range's length.</param>
    /// <param name="style">The look.</param>
    public void AddStyle(int start, int length, in SpanStyle style)
    {
        if (StyleCount == _styles.Length)
        {
            Grow(ref _styleStarts, ref _styleEnds, ref _styles);
        }

        _styleStarts[StyleCount] = start;
        _styleEnds[StyleCount] = start + length;
        _styles[StyleCount] = style;
        StyleCount++;
    }

    /// <summary>
    /// Adds a ghost text.
    /// </summary>
    /// <param name="index">Its position.</param>
    /// <param name="text">The text.</param>
    /// <param name="style">Its look.</param>
    public void AddGhost(int index, string text, in SpanStyle style)
    {
        if (GhostCount == _ghostStyles.Length)
        {
            int size = Math.Max(4, _ghostStyles.Length * 2);
            Array.Resize(ref _ghostIndexes, size);
            Array.Resize(ref _ghostTexts, size);
            Array.Resize(ref _ghostStyles, size);
        }

        _ghostIndexes[GhostCount] = index;
        _ghostTexts[GhostCount] = text;
        _ghostStyles[GhostCount] = style;
        GhostCount++;
    }

    /// <summary>
    /// Orders the ghost texts by their positions, keeping the order written among equal positions (an insertion sort: a decorator
    /// writes them mostly in order).
    /// </summary>
    public void SortGhosts()
    {
        for (int i = 1; i < GhostCount; i++)
        {
            int index = _ghostIndexes[i];
            string text = _ghostTexts[i];
            SpanStyle style = _ghostStyles[i];
            int j = i - 1;
            while (j >= 0 && _ghostIndexes[j] > index)
            {
                _ghostIndexes[j + 1] = _ghostIndexes[j];
                _ghostTexts[j + 1] = _ghostTexts[j];
                _ghostStyles[j + 1] = _ghostStyles[j];
                j--;
            }

            _ghostIndexes[j + 1] = index;
            _ghostTexts[j + 1] = text;
            _ghostStyles[j + 1] = style;
        }
    }

    private static void Grow(ref int[] starts, ref int[] ends, ref SpanStyle[] styles)
    {
        int size = Math.Max(4, styles.Length * 2);
        Array.Resize(ref starts, size);
        Array.Resize(ref ends, size);
        Array.Resize(ref styles, size);
    }
}
