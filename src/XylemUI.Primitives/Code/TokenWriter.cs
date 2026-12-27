namespace XylemUI.Primitives;

/// <summary>
/// Where a <see cref="LineTokenizer"/> writes the parts of a line it told apart.
/// </summary>
internal ref struct TokenWriter
{
    private readonly TokenList _tokens;
    private readonly int _length;
    private int _end;

    /// <summary>
    /// Initializes a new instance of the <see cref="TokenWriter"/> struct.
    /// </summary>
    /// <param name="tokens">Where the parts go, emptied here.</param>
    /// <param name="length">The line's length.</param>
    internal TokenWriter(TokenList tokens, int length)
    {
        _tokens = tokens;
        _length = length;
        tokens.Clear();
    }

    /// <summary>
    /// Writes a part of the line. The parts come in their order and do not overlap; what is between them is
    /// <see cref="TokenKind.Text"/>.
    /// </summary>
    /// <param name="start">Where the part starts, in UTF-16 code units from the line's start.</param>
    /// <param name="length">The part's length; an empty part writes nothing.</param>
    /// <param name="kind">What the part is.</param>
    /// <exception cref="ArgumentOutOfRangeException">The part starts before the end of the one before it, or ends after the line; or
    /// <paramref name="kind"/> is not a value of <see cref="TokenKind"/>.</exception>
    public void Add(int start, int length, TokenKind kind)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(start, _end);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, _length - start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)kind, (int)TokenKind.Invalid, nameof(kind));
        if (length > 0)
        {
            _tokens.Add(new Token(start, length, kind));
            _end = start + length;
        }
    }
}
