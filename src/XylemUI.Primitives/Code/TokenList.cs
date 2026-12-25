using System.Runtime.InteropServices;

namespace XylemUI.Primitives;

/// <summary>
/// A part of a line of code.
/// </summary>
/// <param name="start">Where it starts in the line.</param>
/// <param name="length">Its length.</param>
/// <param name="kind">What it is.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly struct Token(int start, int length, TokenKind kind)
{
    /// <summary>Gets where the part starts in the line.</summary>
    public int Start { get; } = start;

    /// <summary>Gets where it ends.</summary>
    public int End { get; } = start + length;

    /// <summary>Gets what it is.</summary>
    public TokenKind Kind { get; } = kind;
}

/// <summary>
/// The parts of one line, in a buffer used again for each line.
/// </summary>
internal sealed class TokenList
{
    private Token[] _items = new Token[16];
    private int _count;

    /// <summary>
    /// Gets the parts, in their order.
    /// </summary>
    public ReadOnlySpan<Token> Items => _items.AsSpan(0, _count);

    /// <summary>
    /// Takes the parts out.
    /// </summary>
    public void Clear() => _count = 0;

    /// <summary>
    /// Adds a part.
    /// </summary>
    /// <param name="token">The part.</param>
    public void Add(Token token)
    {
        if (_count == _items.Length)
        {
            Array.Resize(ref _items, _count * 2);
        }

        _items[_count++] = token;
    }
}
