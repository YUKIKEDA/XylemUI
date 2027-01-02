namespace XylemUI.Primitives;

/// <summary>
/// The places a query was found in a text, in their order (design §13.1, "文書とコードの表示", "検索の欄"). They follow the edits made since:
/// one that an edit touched is gone, and the ones after it move. The moves wait until an edit at another place passes the matches, so
/// that typing at one place costs the same for any number of them.
/// </summary>
internal sealed class FindMatches
{
    // Those from _gap on are _shift code units after what is written here.
    private int[] _starts = [];
    private int _gap;
    private int _shift;

    /// <summary>
    /// Gets the number of matches.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Gets the length of each, in UTF-16 code units: the query's.
    /// </summary>
    public int Length { get; private set; }

    /// <summary>
    /// Gets where a match starts.
    /// </summary>
    /// <param name="index">The match, from 0.</param>
    /// <returns>The offset of its first code unit.</returns>
    public int this[int index] => _starts.AsSpan(0, Count)[index] + (index >= _gap ? _shift : 0);

    /// <summary>
    /// Takes the matches of a new search.
    /// </summary>
    /// <param name="starts">Where each starts, in order; kept.</param>
    /// <param name="count">The number of them.</param>
    /// <param name="length">The length of each.</param>
    public void Take(int[] starts, int count, int length)
    {
        _starts = starts;
        (Count, Length) = (count, length);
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
            if (this[middle] < offset)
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
        int first = FirstFrom(start - Length + 1);
        int after = FirstFrom(oldEnd);
        MoveGap(first);
        if (after > first)
        {
            Array.Copy(_starts, after, _starts, first, Count - after);
            Count -= after - first;
        }

        _shift += newEnd - oldEnd;
    }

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
