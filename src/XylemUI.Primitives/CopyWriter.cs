using System.Buffers;

namespace XylemUI.Primitives;

/// <summary>
/// Writes the text of a copy of a data grid's rows (design §13.1, "表のコピー"): the cells with tabs between them and the rows with
/// CR LF between them, as spreadsheets read them. A cell whose text holds a tab or a line break, or starts with a quotation mark, goes
/// between quotation marks, and each of its own is doubled. It writes to one rented array, so that a cell makes no text.
/// </summary>
/// <param name="locale">The locale of the numbers and the dates; <see langword="null"/> outside a window.</param>
/// <param name="use24HourFormat">Whether a time shows the hours from 0 to 23.</param>
internal ref struct CopyWriter(LocaleData? locale, bool use24HourFormat)
{
    private char[] _text = ArrayPool<char>.Shared.Rent(256);
    private int _length;
    private int _cell;

    /// <summary>
    /// Gets the locale of the numbers and the dates.
    /// </summary>
    public readonly LocaleData Locale => locale ?? throw new InvalidOperationException("The data grid is in no window, which gives the locale.");

    /// <summary>
    /// Gets a value indicating whether a time shows the hours from 0 to 23.
    /// </summary>
    public readonly bool Use24HourFormat => use24HourFormat;

    /// <summary>
    /// Ends a cell that has another after it in its row.
    /// </summary>
    public void EndCell() => Write("\t");

    /// <summary>
    /// Ends a row that has another after it.
    /// </summary>
    public void EndRow() => Write("\r\n");

    /// <summary>
    /// Begins a cell's text.
    /// </summary>
    public void BeginCell() => _cell = _length;

    /// <summary>
    /// Ends a cell's text: puts it between quotation marks when it needs them.
    /// </summary>
    public void QuoteCell()
    {
        ReadOnlySpan<char> cell = _text.AsSpan(_cell, _length - _cell);
        if (cell is not ['"', ..] && cell.IndexOfAny('\t', '\r', '\n') < 0)
        {
            return;
        }

        int added = cell.Count('"') + 2;
        int from = _length - 1;
        Reserve(added);
        int to = _length + added - 1;
        _length += added;

        // From the end, so that nothing is written over before it is read.
        _text[to--] = '"';
        for (; from >= _cell; from--)
        {
            char c = _text[from];
            _text[to--] = c;
            if (c == '"')
            {
                _text[to--] = c;
            }
        }

        _text[to] = '"';
    }

    /// <summary>
    /// Writes a text.
    /// </summary>
    /// <param name="text">The text; <see langword="null"/> writes nothing.</param>
    public void Write(string? text)
    {
        if (text is not null)
        {
            Reserve(text.Length);
            text.CopyTo(_text.AsSpan(_length));
            _length += text.Length;
        }
    }

    /// <summary>
    /// Writes a number or a date with its format.
    /// </summary>
    /// <typeparam name="TFormatted">The type of the value with its format.</typeparam>
    /// <param name="value">The value.</param>
    public void Write<TFormatted>(TFormatted value)
        where TFormatted : struct, ISpanFormattable
    {
        int written;
        while (!value.TryFormat(_text.AsSpan(_length), out written, default, null))
        {
            Reserve(_text.Length - _length + 1);
        }

        _length += written;
    }

    /// <summary>
    /// Returns what was written.
    /// </summary>
    /// <returns>The text.</returns>
    public override readonly string ToString() => new(_text, 0, _length);

    /// <summary>
    /// Gives the array back.
    /// </summary>
    public void Dispose()
    {
        char[] text = _text;
        _text = [];
        ArrayPool<char>.Shared.Return(text);
    }

    private void Reserve(int count)
    {
        if (_text.Length - _length >= count)
        {
            return;
        }

        char[] grown = ArrayPool<char>.Shared.Rent(Math.Max(checked(_length + count), (int)Math.Min(2L * _text.Length, Array.MaxLength)));
        _text.AsSpan(0, _length).CopyTo(grown);
        ArrayPool<char>.Shared.Return(_text);
        _text = grown;
    }
}
