using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The lines of a code field that assistive technology reads (design §13.1, "コードの欄", "読み上げる範囲"): all of a text of up to
/// <see cref="Whole"/> code units, and of a longer one the lines on the screen with up to <see cref="Around"/> lines, or half of
/// <see cref="Whole"/>, before and after them. The lines given move with those on the screen only when half of that room is used up,
/// and they move by lines left out at one end and added at the other, so that those that stay keep their nodes. A line of a long text
/// is cut where the field cuts it (<see cref="CodeLine.Longest"/>).
/// </summary>
/// <param name="buffer">The text.</param>
internal sealed class CodeWindow(TextBuffer buffer)
{
    /// <summary>The longest text that is given whole, in UTF-16 code units.</summary>
    public const int Whole = 100_000;

    /// <summary>The most lines before and after those on the screen.</summary>
    public const int Around = 1_000;

    private char[] _text = [];
    private int[] _starts = new int[16];
    private int _length;
    private int _count;

    // The lines given, whether the text of one changed since they were written, and whether they are to be chosen anew.
    private int _last = -1;
    private bool _stale;
    private bool _anew = true;

    /// <summary>Gets the first line given.</summary>
    public int First { get; private set; }

    /// <summary>Gets the lines' text.</summary>
    public ReadOnlySpan<char> Text => _text.AsSpan(0, _length);

    /// <summary>Gets where each line starts in <see cref="Text"/>.</summary>
    public ReadOnlySpan<int> Starts => _starts.AsSpan(0, _count);

    /// <summary>Gets the part the last step wrote (<see cref="ITextRunLines.Step"/>).</summary>
    public (int Start, int End, int ReplacedEnd)? Step { get; private set; }

    private bool Cuts => buffer.Length > Whole;

    /// <summary>
    /// Follows a change of the text.
    /// </summary>
    /// <param name="lines">The lines it touched.</param>
    public void Changed(in LineChange lines)
    {
        if (lines.OldLast < First)
        {
            First += lines.Added;
            _last += lines.Added;
        }
        else if (lines.First >= First && lines.OldLast <= _last)
        {
            _last += lines.Added;
        }
        else if (lines.First <= _last)
        {
            _anew = true;
        }

        _stale = true;
    }

    /// <summary>
    /// Takes one step to the lines to give (<see cref="ITextRunLines.Advance"/>).
    /// </summary>
    /// <param name="top">The first line on the screen.</param>
    /// <param name="bottom">The last line on the screen.</param>
    /// <returns><see langword="true"/> when another step is to follow.</returns>
    public bool Advance(int top, int bottom)
    {
        Step = null;
        if (_anew)
        {
            (First, _last) = Room(top, bottom, 1);
            Write();
            return false;
        }

        if (_stale)
        {
            Write();
            return !Suits(top, bottom);
        }

        if (Suits(top, bottom))
        {
            return false;
        }

        (int first, int last) = Room(top, bottom, 1);
        if (first > _last || last < First)
        {
            (First, _last) = (first, last);
            Write();
            return false;
        }

        int length = _length;
        if (first > First)
        {
            int left = _starts[first - First];
            First = first;
            Write();
            Step = (0, 0, left);
        }
        else if (last < _last)
        {
            _last = last;
            Write();
            Step = (_length, _length, length);
        }
        else if (first < First)
        {
            First = first;
            Write();
            Step = (0, _length - length, 0);
        }
        else
        {
            _last = last;
            Write();
            Step = (length, _length, length);
        }

        return First != first || _last != last;
    }

    /// <summary>
    /// Returns where a place of the whole text is in <see cref="Text"/>: the nearest there for one that is not.
    /// </summary>
    /// <param name="offset">The place in the whole text.</param>
    /// <returns>The place in <see cref="Text"/>.</returns>
    public int FromBuffer(int offset)
    {
        int line = buffer.LineAt(offset) - First;
        if (line < 0 || _count == 0)
        {
            return 0;
        }

        return line >= _count ? _length : _starts[line] + Math.Min(offset - buffer.LineStart(First + line), Drawn(line));
    }

    /// <summary>
    /// Returns where a place of <see cref="Text"/> is in the whole text.
    /// </summary>
    /// <param name="offset">The place in <see cref="Text"/>.</param>
    /// <returns>The place in the whole text; past a line's cut, the end of the line.</returns>
    public int ToBuffer(int offset)
    {
        int found = Starts.BinarySearch(offset);
        int line = found >= 0 ? found : ~found - 1;
        if (First + line >= buffer.LineCount)
        {
            // Asked with runs made before the lines were taken away.
            return buffer.Length;
        }

        int at = offset - _starts[line];
        int start = buffer.LineStart(First + line);
        int drawn = Drawn(line);
        return at <= drawn ? Math.Min(start + at, buffer.Length) : Math.Max(start, EndOf(First + line) - (EndIn(line) - offset));
    }

    // The characters of a line given that are the line's first: all but the line break after a cut.
    private int Drawn(int line)
    {
        int given = EndIn(line) - _starts[line];
        int all = EndOf(First + line) - buffer.LineStart(First + line);
        return given == all ? given : CutOf(buffer.LineStart(First + line));
    }

    private int EndIn(int line) => line + 1 < _count ? _starts[line + 1] : _length;

    // Where a line ends, with its line break.
    private int EndOf(int line) => line + 1 < buffer.LineCount ? buffer.LineStart(line + 1) : buffer.Length;

    // The characters kept of a line that is cut: no half of a pair.
    private int CutOf(int start)
    {
        char last = default;
        buffer.CopyTo(start + CodeLine.Longest - 1, new Span<char>(ref last));
        return char.IsHighSurrogate(last) ? CodeLine.Longest - 1 : CodeLine.Longest;
    }

    // Whether the lines given leave half of the room around the lines on the screen, and are not many more than are asked for.
    private bool Suits(int top, int bottom)
    {
        if (_last >= buffer.LineCount)
        {
            return false;
        }

        (int first, int last) = Room(top, bottom, 2);
        int beside = EndOf(_last) - buffer.LineStart(First) - (EndOf(bottom) - buffer.LineStart(top));
        return First <= first && _last >= last && beside <= 2 * Whole;
    }

    // The lines on the screen with the room around them, or a part of it.
    private (int First, int Last) Room(int top, int bottom, int part)
    {
        if (!Cuts)
        {
            return (0, buffer.LineCount - 1);
        }

        int lines = Around / part;
        int characters = Whole / 2 / part;
        int start = buffer.LineStart(top);
        int end = EndOf(bottom);

        // The whole lines in the characters before and after; the last line is one when the text ends in reach.
        int first = start <= characters ? 0 : Math.Min(top, buffer.LineAt(start - characters - 1) + 1);
        int last = buffer.Length - end <= characters ? buffer.LineCount - 1 : Math.Max(bottom, buffer.LineAt(end + characters) - 1);
        return (Math.Max(first, top - lines), Math.Min(last, bottom + lines));
    }

    // Writes the text of the lines and their starts.
    private void Write()
    {
        _stale = false;
        _anew = false;
        _count = _last - First + 1;
        if (_starts.Length < _count)
        {
            _starts = new int[Math.Max(_count, _starts.Length * 2)];
        }

        bool cuts = Cuts;
        _length = 0;
        int from = buffer.LineStart(First);
        int start = from;
        for (int line = First; line <= _last; line++)
        {
            _starts[line - First] = _length + start - from;
            int end = EndOf(line);
            if (cuts && end - start > CodeLine.Longest)
            {
                int breaks = BreakLength(start, end);
                if (end - start - breaks > CodeLine.Longest)
                {
                    Copy(from, start + CutOf(start));
                    from = end - breaks;
                }
            }

            start = end;
        }

        Copy(from, start);
    }

    private void Copy(int from, int to)
    {
        int length = to - from;
        if (_text.Length < _length + length)
        {
            Array.Resize(ref _text, Math.Max(_length + length, _text.Length * 2));
        }

        buffer.CopyTo(from, _text.AsSpan(_length, length));
        _length += length;
    }

    // The length of the line break before a place.
    private int BreakLength(int start, int end)
    {
        Span<char> two = stackalloc char[2];
        two = two[..Math.Min(2, end - start)];
        buffer.CopyTo(end - two.Length, two);
        return two is [.., '\r', '\n'] ? 2
            : two is [.., '\n' or '\r'] ? 1
            : 0;
    }
}
