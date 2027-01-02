namespace XylemUI.Primitives;

/// <summary>
/// The places a query was found in a text, in their order (design §13.1, "文書とコードの表示", "検索の欄"). They follow the edits made since:
/// one that an edit touched is gone, and the ones after it move. The moves wait until an edit at another place passes the matches, so
/// that typing at one place costs the same for any number of them.
/// </summary>
/// <remarks>
/// The matches of plain text all have the query's length, which is kept once; those of a regular expression each have their own, which
/// may be 0 (row CE1b). Only this type and <see cref="FoundText"/> know that: whoever reads a match takes its start and its end. The ends
/// are in order as the starts are, since matches do not overlap.
/// </remarks>
internal sealed class FindMatches
{
    // Those from _gap on are _shift code units after what is written here.
    private int[] _starts = [];
    private int _gap;
    private int _shift;
    private int _length;

    // The length of each match when they differ; null when all have _length.
    private int[]? _lengths;

    /// <summary>
    /// Gets the number of matches.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Gets a match.
    /// </summary>
    /// <param name="index">The match, from 0.</param>
    /// <returns>Where it starts and ends, as a selection of it.</returns>
    public TextSelection this[int index]
    {
        get
        {
            int start = StartOf(index);
            return new TextSelection(start, start + LengthOf(index));
        }
    }

    /// <summary>
    /// Takes the matches of a new search.
    /// </summary>
    /// <param name="found">What it found; its array is kept.</param>
    public void Take(in FoundText found)
    {
        (_starts, Count, _length, _lengths) = (found.Starts, found.Count, found.Length, found.Lengths);
        (_gap, _shift) = (0, 0);
    }

    /// <summary>
    /// Returns the first match that starts at an offset or after it.
    /// </summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The match; <see cref="Count"/> when there is none.</returns>
    public int FirstFrom(int offset)
    {
        int low = 0;
        int high = Count;
        while (low < high)
        {
            int middle = (int)(((uint)low + (uint)high) / 2);
            if (StartOf(middle) < offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>
    /// Returns the first match that ends after an offset: the one around it, or else the next.
    /// </summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The match; <see cref="Count"/> when there is none.</returns>
    public int FirstEndingAfter(int offset)
    {
        if (_lengths is null)
        {
            return FirstFrom(offset - _length + 1);
        }

        int low = 0;
        int high = Count;
        while (low < high)
        {
            int middle = (int)(((uint)low + (uint)high) / 2);
            if (StartOf(middle) + _lengths[middle] <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>
    /// Follows a change of the text.
    /// </summary>
    /// <param name="start">Where it starts.</param>
    /// <param name="oldEnd">Where what it replaced ended.</param>
    /// <param name="newEnd">Where what it wrote ends.</param>
    public void Changed(int start, int oldEnd, int newEnd)
    {
        // The matches with a code unit that was replaced, or with the insertion inside.
        int first = FirstEndingAfter(start);
        int after = FirstFrom(oldEnd);
        MoveGap(first);
        if (after > first)
        {
            Array.Copy(_starts, after, _starts, first, Count - after);
            if (_lengths is not null)
            {
                Array.Copy(_lengths, after, _lengths, first, Count - after);
            }

            Count -= after - first;
        }

        _shift += newEnd - oldEnd;
    }

    private int LengthOf(int index) => _lengths is null ? _length : _lengths.AsSpan(0, Count)[index];

    private int StartOf(int index) => _starts.AsSpan(0, Count)[index] + (index >= _gap ? _shift : 0);

    private void MoveGap(int to)
    {
        for (; _gap < to; _gap++)
        {
            _starts[_gap] += _shift;
        }

        for (; _gap > to; _gap--)
        {
            _starts[_gap - 1] -= _shift;
        }
    }
}
