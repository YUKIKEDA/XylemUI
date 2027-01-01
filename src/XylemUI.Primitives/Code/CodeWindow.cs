using XylemUI.RecordTextSwitches.Primitives;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The lines of a code field that assistive technology reads (design §13.1, "コードの欄", "読み上げる範囲"): all of a text of up to
/// <see cref="Whole"/> code units, and of a longer one the lines on the screen with up to <see cref="Around"/> lines, or half of
/// <see cref="Whole"/>, before and after them, and the caret's line with half of that room, but at least <see cref="Near"/> lines on each
/// side of it, however long. Where the two are apart, a line with an ellipsis stands for the lines between. The lines given move with
/// those on the screen and the caret only when half of a room is used up, and they move by steps that each leave out or add lines at one
/// place, so that those that stay keep their nodes. A line of a long text is cut where the field cuts it (<see cref="CodeLine.Longest"/>).
/// </summary>
/// <param name="buffer">The text.</param>
internal sealed class CodeWindow(TextBuffer buffer)
{
    /// <summary>The longest text that is given whole, in UTF-16 code units.</summary>
    public const int Whole = 100_000;

    /// <summary>The most lines before and after those on the screen; half as many before and after the caret's.</summary>
    public const int Around = 1_000;

    /// <summary>
    /// The lines always given before and after the caret's, whatever their length: NVDA reads 10 lines ahead of the one it speaks and
    /// takes the caret to (<c>sayAll.py</c>, <c>MAX_BUFFERED_LINES</c>), and would come to the end of what is given.
    /// </summary>
    public const int Near = 20;

    /// <summary>The line that stands for lines left out between others.</summary>
    public const string Gap = "\u2026\n";

    // The most parts of lines at once: two are asked for, and the steps from two to two others pass no more than the pieces of both.
    private const int MostParts = 8;

    // The parts of lines given, in order and apart.
    private readonly Part[] _parts = new Part[MostParts];
    private int _partCount;

    private char[] _text = [];
    private int[] _starts = new int[16];
    private int[] _rows = new int[16];
    private int _length;
    private int _count;

    // Whether the text of a line given changed since they were written, and whether they are to be chosen anew.
    private bool _stale;
    private bool _anew = true;

    /// <summary>Gets the first line given.</summary>
    public int First => _parts[0].First;

    /// <summary>Gets the lines' text.</summary>
    public ReadOnlySpan<char> Text => _text.AsSpan(0, _length);

    /// <summary>Gets where each line starts in <see cref="Text"/>.</summary>
    public ReadOnlySpan<int> Starts => _starts.AsSpan(0, _count);

    /// <summary>
    /// Gets how many lines of the text each line given is below the first; for a line that stands for others, the first of them.
    /// </summary>
    public ReadOnlySpan<int> Rows => _rows.AsSpan(0, _count);

    /// <summary>Gets the part the last step wrote (<see cref="ITextRunLines.Step"/>).</summary>
    public (int Start, int End, int ReplacedEnd)? Step { get; private set; }

    private bool Cuts => buffer.Length > Whole;

    /// <summary>
    /// Follows a change of the text.
    /// </summary>
    /// <param name="lines">The lines it touched.</param>
    public void Changed(in LineChange lines)
    {
        foreach (ref Part part in _parts.AsSpan(0, _partCount))
        {
            if (lines.OldLast < part.First)
            {
                part = new Part(part.First + lines.Added, part.Last + lines.Added);
            }
            else if (lines.First >= part.First && lines.OldLast <= part.Last)
            {
                part = part with { Last = part.Last + lines.Added };
            }
            else if (lines.First <= part.Last)
            {
                _anew = true;
            }
        }

        _stale = true;
    }

    /// <summary>
    /// Takes one step to the lines to give (<see cref="ITextRunLines.Advance"/>).
    /// </summary>
    /// <param name="top">The first line on the screen.</param>
    /// <param name="bottom">The last line on the screen.</param>
    /// <param name="caret">The caret's line.</param>
    /// <returns><see langword="true"/> when another step is to follow.</returns>
    public bool Advance(int top, int bottom, int caret)
    {
        Step = null;
        if (_stale && !_anew)
        {
            Write();
            return !Suits(top, bottom, caret);
        }

        if (!_anew && Suits(top, bottom, caret))
        {
            return false;
        }

        Span<Part> wanted = stackalloc Part[2];
        wanted = wanted[..Rooms(top, bottom, caret, 1, wanted)];
        if (_anew || !Meets(wanted))
        {
            wanted.CopyTo(_parts);
            _partCount = wanted.Length;
            Write();
            return false;
        }

        if (wanted.SequenceEqual(_parts.AsSpan(0, _partCount)))
        {
            return false;
        }

        Move(wanted);
        return !wanted.SequenceEqual(_parts.AsSpan(0, _partCount));
    }

    /// <summary>
    /// Returns which of the lines given a line of the text is.
    /// </summary>
    /// <param name="line">The line of the text.</param>
    /// <returns>
    /// The line given; for one left out, the line that stands for it, -1 before the first given, or the count of the lines after the last.
    /// </returns>
    public int IndexOf(int line)
    {
        int index = 0;
        for (int i = 0; i < _partCount; i++)
        {
            Part part = _parts[i];
            if (line < part.First)
            {
                return index - 1;
            }

            if (line <= part.Last)
            {
                return index + line - part.First;
            }

            // The lines of the part, and the one that stands for those up to the next.
            index += part.Count + 1;
        }

        return _count;
    }

    /// <summary>
    /// Returns where a place of the whole text is in <see cref="Text"/>: the nearest there for one that is not.
    /// </summary>
    /// <param name="offset">The place in the whole text.</param>
    /// <returns>The place in <see cref="Text"/>.</returns>
    public int FromBuffer(int offset)
    {
        int at = buffer.LineAt(offset);
        int line = IndexOf(at);
        if (line < 0 || _count == 0)
        {
            return 0;
        }

        return line >= _count ? _length
            : IsGap(line) ? _starts[line]
            : _starts[line] + Math.Min(offset - buffer.LineStart(at), Drawn(line));
    }

    /// <summary>
    /// Returns where a place of <see cref="Text"/> is in the whole text.
    /// </summary>
    /// <param name="offset">The place in <see cref="Text"/>.</param>
    /// <returns>
    /// The place in the whole text; past a line's cut, the end of the line, and in a line that stands for others, the start of the first
    /// of them.
    /// </returns>
    public int ToBuffer(int offset)
    {
        int found = Starts.BinarySearch(offset);
        int line = found >= 0 ? found : ~found - 1;
        int at = First + _rows[line];
        if (at >= buffer.LineCount)
        {
            // Asked with runs made before the lines were taken away.
            return buffer.Length;
        }

        int start = buffer.LineStart(at);
        if (IsGap(line))
        {
            return start;
        }

        int into = offset - _starts[line];
        return into <= Drawn(line) ? Math.Min(start + into, buffer.Length) : Math.Max(start, EndOf(at) - (EndIn(line) - offset));
    }

    // Whether a line given stands for others.
    private bool IsGap(int line)
    {
        int index = 0;
        for (int i = 0; i < _partCount - 1; i++)
        {
            index += _parts[i].Count;
            if (line <= index)
            {
                return line == index;
            }

            index++;
        }

        return false;
    }

    // Takes one step to the parts wanted: leaves out or adds the first lines that differ.
    private void Move(ReadOnlySpan<Part> wanted)
    {
        // Each line between two of these edges is given or not, and wanted or not, as the others there.
        Span<int> edges = stackalloc int[2 * (MostParts + 2)];
        int count = 0;
        foreach (Part part in (ReadOnlySpan<Part>)_parts.AsSpan(0, _partCount))
        {
            edges[count++] = part.First;
            edges[count++] = part.Last + 1;
        }

        foreach (Part part in wanted)
        {
            edges[count++] = part.First;
            edges[count++] = part.Last + 1;
        }

        edges = edges[..count];
        edges.Sort();
        ReadOnlySpan<Part> given = _parts.AsSpan(0, _partCount);
        int from = 0;
        while (Holds(given, edges[from]) == Holds(wanted, edges[from]))
        {
            from++;
        }

        bool adds = Holds(wanted, edges[from]);
        int to = from + 1;
        while (to < count - 1 && Holds(given, edges[to]) != adds && Holds(wanted, edges[to]) == adds)
        {
            to++;
        }

        // What stays before the lines and after them, in the text as it was.
        (int first, int end) = (edges[from], edges[to]);
        int start = 0;
        int next = -1;
        foreach (Part part in given)
        {
            if (part.First < first)
            {
                start = EndIn(IndexOf(Math.Min(part.Last, first - 1)));
            }

            if (part.Last >= end && next < 0)
            {
                next = Math.Max(part.First, end);
            }
        }

        int replacedEnd = next < 0 ? _length : _starts[IndexOf(next)];
        Span<Part> moved = stackalloc Part[MostParts];
        int parts = 0;
        for (int i = 0; i < count - 1; i++)
        {
            if (edges[i] == edges[i + 1] || !Holds(i >= from && i < to ? wanted : given, edges[i]))
            {
                continue;
            }

            if (parts > 0 && moved[parts - 1].Last + 1 == edges[i])
            {
                moved[parts - 1] = moved[parts - 1] with { Last = edges[i + 1] - 1 };
            }
            else
            {
                moved[parts++] = new Part(edges[i], edges[i + 1] - 1);
            }
        }

        moved[..parts].CopyTo(_parts);
        _partCount = parts;
        Write();
        Step = (start, next < 0 ? _length : _starts[IndexOf(next)], replacedEnd);
    }

    private static bool Holds(ReadOnlySpan<Part> parts, int line)
    {
        foreach (Part part in parts)
        {
            if (line >= part.First && line <= part.Last)
            {
                return true;
            }
        }

        return false;
    }

    // Whether a line given is among those wanted.
    private bool Meets(ReadOnlySpan<Part> wanted)
    {
        foreach (Part part in (ReadOnlySpan<Part>)_parts.AsSpan(0, _partCount))
        {
            foreach (Part other in wanted)
            {
                if (part.First <= other.Last && other.First <= part.Last)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The characters of a line given that are the line's first: all but the line break after a cut.
    private int Drawn(int line)
    {
        int given = EndIn(line) - _starts[line];
        int start = buffer.LineStart(First + _rows[line]);
        return given == EndOf(First + _rows[line]) - start ? given : CutOf(start);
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

    // Whether the lines given leave half of the room around the lines on the screen and around the caret, and are not many more than
    // are asked for.
    private bool Suits(int top, int bottom, int caret)
    {
        ReadOnlySpan<Part> given = _parts.AsSpan(0, _partCount);
        Span<Part> least = stackalloc Part[2];
        least = least[..Rooms(top, bottom, caret, 2, least)];
        int characters = 0;
        foreach (Part room in least)
        {
            characters -= EndOf(room.Last) - buffer.LineStart(room.First);
        }

        int held = 0;
        int last = -3;
        foreach (Part part in given)
        {
            if (part.Last >= buffer.LineCount || part.First <= last + 2)
            {
                return false;
            }

            int before = held;
            foreach (Part room in least)
            {
                held += part.First <= room.First && part.Last >= room.Last ? 1 : 0;
            }

            if (held == before)
            {
                return false;
            }

            last = part.Last;
            characters += EndOf(part.Last) - buffer.LineStart(part.First);
        }

        return held == least.Length && characters <= 2 * Whole;
    }

    // Writes the lines to give: those on the screen and the caret's, each with its room or a part of it, in order. Returns 1 for one
    // part, where the two meet or are a single line apart, and 2 for two.
    private int Rooms(int top, int bottom, int caret, int share, Span<Part> rooms)
    {
        if (!Cuts)
        {
            rooms[0] = new Part(0, buffer.LineCount - 1);
            return 1;
        }

        Part screen = Room(top, bottom, share);
        Part around = Room(caret, caret, share * 2);
        around = new Part(Math.Min(around.First, Math.Max(0, caret - Near)), Math.Max(around.Last, Math.Min(buffer.LineCount - 1, caret + Near)));
        (Part first, Part second) = screen.First <= around.First ? (screen, around) : (around, screen);
        if (second.First <= first.Last + 2)
        {
            rooms[0] = first with { Last = Math.Max(first.Last, second.Last) };
            return 1;
        }

        (rooms[0], rooms[1]) = (first, second);
        return 2;
    }

    // Some lines with the room around them, or a share of it.
    private Part Room(int top, int bottom, int share)
    {
        int lines = Around / share;
        int characters = Whole / 2 / share;
        int start = buffer.LineStart(top);
        int end = EndOf(bottom);

        // The whole lines in the characters before and after; the last line is one when the text ends in reach.
        int first = start <= characters ? 0 : Math.Min(top, buffer.LineAt(start - characters - 1) + 1);
        int last = buffer.Length - end <= characters ? buffer.LineCount - 1 : Math.Max(bottom, buffer.LineAt(end + characters) - 1);
        return new Part(Math.Max(first, top - lines), Math.Min(last, bottom + lines));
    }

    // Writes the text of the lines, their starts, and their rows.
    private void Write()
    {
        _stale = false;
        _anew = false;
        int count = _partCount - 1;
        foreach (Part part in (ReadOnlySpan<Part>)_parts.AsSpan(0, _partCount))
        {
            count += part.Count;
        }

        if (_starts.Length < count)
        {
            int room = Math.Max(count, _starts.Length * 2);
            _starts = new int[room];
            _rows = new int[room];
        }

        _length = 0;
        _count = 0;
        for (int i = 0; i < _partCount; i++)
        {
            if (i > 0)
            {
                Add(_length, _parts[i - 1].Last + 1);
                Reserve(Gap.Length);
                Gap.CopyTo(_text.AsSpan(_length));
                _length += Gap.Length;
            }

            Write(_parts[i]);
        }
    }

    private void Write(Part part)
    {
        bool cuts = Cuts;
        int from = buffer.LineStart(part.First);
        int start = from;
        for (int line = part.First; line <= part.Last; line++)
        {
            Add(_length + start - from, line);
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

    private void Add(int start, int line)
    {
        _starts[_count] = start;
        _rows[_count++] = line - First;
    }

    private void Reserve(int length)
    {
        if (_text.Length < _length + length)
        {
            Array.Resize(ref _text, Math.Max(_length + length, _text.Length * 2));
        }
    }

    private void Copy(int from, int to)
    {
        int length = to - from;
        Reserve(length);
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

    // Lines that follow one another.
    private readonly record struct Part(int First, int Last)
    {
        public int Count => Last - First + 1;

        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Part";
            }

            var text = RecordText.Begin("Part");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
