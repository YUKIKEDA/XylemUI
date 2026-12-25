namespace XylemUI;

/// <summary>
/// What <see cref="LineReader.ReadAsync"/> found.
/// </summary>
internal enum LineStatus
{
    /// <summary>A line.</summary>
    Line,

    /// <summary>The end of the stream; what came after the last line's end is no line.</summary>
    End,

    /// <summary>A line longer than the limit. Nothing can be read after it.</summary>
    TooLong,
}

/// <summary>
/// Reads lines of bytes from a stream, up to a length, so that a sender that never ends its line cannot use up the memory.
/// </summary>
/// <param name="stream">The stream.</param>
/// <param name="limit">The most bytes of a line, its end not counted.</param>
internal sealed class LineReader(Stream stream, int limit)
{
    private byte[] _buffer = new byte[Math.Min(4096, limit + 1)];

    // The bytes read and not given out are from _start to _end; those before _scanned hold no line end.
    private int _start;
    private int _scanned;
    private int _end;

    /// <summary>
    /// Reads the next line.
    /// </summary>
    /// <param name="cancellation">Stops the wait for more bytes.</param>
    /// <returns>What was found, and the line without its end, which holds until the next call.</returns>
    public async ValueTask<(LineStatus Status, ReadOnlyMemory<byte> Line)> ReadAsync(CancellationToken cancellation)
    {
        while (true)
        {
            int at = _buffer.AsSpan(_scanned, _end - _scanned).IndexOf((byte)'\n');
            int length = (at >= 0 ? _scanned + at : _end) - _start;
            if (length > limit)
            {
                return (LineStatus.TooLong, default);
            }

            if (at >= 0)
            {
                ReadOnlyMemory<byte> line = _buffer.AsMemory(_start, length);
                _start += length + 1;
                _scanned = _start;
                return (LineStatus.Line, line);
            }

            if (_start > 0)
            {
                _buffer.AsSpan(_start, length).CopyTo(_buffer);
                _start = 0;
                _end = length;
            }

            _scanned = _end;
            if (_end == _buffer.Length)
            {
                Array.Resize(ref _buffer, (int)Math.Min(_buffer.Length * 2L, limit + 1L));
            }

            int read = await stream.ReadAsync(_buffer.AsMemory(_end), cancellation);
            if (read == 0)
            {
                return (LineStatus.End, default);
            }

            _end += read;
        }
    }
}
