namespace XylemUI.Text;

/// <summary>
/// A text of any size that is edited in place: a change costs the same however long the text is.
/// </summary>
/// <remarks>
/// <para>
/// Offsets count UTF-16 code units. LF, CR, and CR LF each end a line, and are kept as they are; a text always has one line more than
/// line ends.
/// </para>
/// <para>
/// A buffer belongs to one thread, the UI thread once a control shows it. Another thread reads a <see cref="Snapshot"/>.
/// </para>
/// </remarks>
public sealed class TextBuffer
{
    /// <summary>
    /// The most UTF-16 code units of a chunk (design §13.1, "大きな文字の入れ物").
    /// </summary>
    internal const int DefaultChunk = 512;

    private readonly RopeEditor _editor;

    // The text now, made again by each change, so that Snapshot returns the same object until the next one.
    private TextBufferSnapshot _now;
    private bool _isTelling;

    /// <summary>
    /// Initializes a new instance of the <see cref="TextBuffer"/> class with no text.
    /// </summary>
    public TextBuffer()
        : this([]) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="TextBuffer"/> class.
    /// </summary>
    /// <param name="text">The text, which is copied.</param>
    public TextBuffer(ReadOnlySpan<char> text)
        : this(text, DefaultChunk) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="TextBuffer"/> class with chunks of another size, for the tests and the measurements.
    /// </summary>
    /// <param name="text">The text, which is copied.</param>
    /// <param name="chunk">The most UTF-16 code units of a chunk, at least 4.</param>
    internal TextBuffer(ReadOnlySpan<char> text, int chunk)
    {
        _editor = new RopeEditor(chunk);
        _now = new TextBufferSnapshot(_editor.Make(text));
    }

    /// <summary>
    /// Occurs after each change of the text, before <see cref="Replace"/> returns. A handler does not change the text.
    /// </summary>
    public event Action<TextBufferChange>? Changed;

    /// <summary>
    /// Gets the number of UTF-16 code units.
    /// </summary>
    public int Length => _now.Length;

    /// <summary>
    /// Gets the number of lines: 1 for an empty text.
    /// </summary>
    public int LineCount => _now.LineCount;

    /// <summary>
    /// Gets the root of the tree, for the tests.
    /// </summary>
    internal RopeNode Root => _now.Root;

    /// <inheritdoc cref="TextBufferSnapshot.LineStart"/>
    public int LineStart(int line) => _now.LineStart(line);

    /// <inheritdoc cref="TextBufferSnapshot.LineAt"/>
    public int LineAt(int offset) => _now.LineAt(offset);

    /// <inheritdoc cref="TextBufferSnapshot.CopyTo"/>
    public void CopyTo(int start, Span<char> destination) => _now.CopyTo(start, destination);

    /// <inheritdoc cref="TextBufferSnapshot.GetText"/>
    public string GetText(int start, int length) => _now.GetText(start, length);

    /// <summary>
    /// Gets the text as it is now. No later change changes it, and any thread may read it. It copies no text.
    /// </summary>
    /// <returns>The text now; the same object until the text changes.</returns>
    public TextBufferSnapshot Snapshot() => _now;

    /// <summary>
    /// Puts a text in the place of a part of the text.
    /// </summary>
    /// <param name="start">The offset of the part.</param>
    /// <param name="length">The length of the part; 0 to put the text in at <paramref name="start"/>.</param>
    /// <param name="text">The text to put in, which is copied; empty to take the part out.</param>
    /// <exception cref="ArgumentOutOfRangeException">The part is not in the text.</exception>
    /// <exception cref="ArgumentException">The text would be longer than <see cref="int.MaxValue"/>.</exception>
    /// <exception cref="InvalidOperationException">A handler of <see cref="Changed"/> calls it.</exception>
    public void Replace(int start, int length, ReadOnlySpan<char> text)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Length - length);
        if (_isTelling)
        {
            throw new InvalidOperationException("A handler of TextBuffer.Changed cannot change the text.");
        }

        if (text.Length > int.MaxValue - (Length - length))
        {
            throw new ArgumentException("The text would be longer than int.MaxValue.", nameof(text));
        }

        if (length == 0 && text.IsEmpty)
        {
            return;
        }

        _now = new TextBufferSnapshot(_editor.Replace(_now.Root, start, length, text));
        if (Changed is { } changed)
        {
            _isTelling = true;
            try
            {
                changed(new TextBufferChange(start, length, text.Length));
            }
            finally
            {
                _isTelling = false;
            }
        }
    }
}
