using System.Buffers;
using System.Globalization;
using System.Text;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Finds a query in a text (design §13.1, "文書とコードの表示", "検索の欄"). It reads a snapshot, on any thread.
/// </summary>
internal static class TextSearch
{
    private const int WindowLength = 16 * 1024;

    /// <summary>
    /// Finds the matches of a query, from the start of the text. They do not overlap: the next is looked for after the end of the one
    /// before.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="query">The query, which is not empty.</param>
    /// <param name="matchCase">Whether an uppercase letter and its lowercase one differ.</param>
    /// <param name="wholeWord">Whether a match must not have a letter, a digit, or an underscore next to one of its own.</param>
    /// <param name="room">How many matches there is room for at first: as many as the search before found, which an edit changes little.</param>
    /// <param name="stopped">Asked now and then; the search ends early when it returns <see langword="true"/>.</param>
    /// <param name="count">The number of matches.</param>
    /// <returns>Where each match starts, in order; there may be room after the first <paramref name="count"/>.</returns>
    public static int[] Find(TextBufferSnapshot text, string query, bool matchCase, bool wholeWord, int room, Func<bool> stopped, out int count)
    {
        StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int[] starts = room > 0 ? new int[room] : [];
        count = 0;
        int at = 0;
        int length = (int)Math.Min(text.Length, Math.Max(WindowLength, query.Length * 4L));
        char[] window = ArrayPool<char>.Shared.Rent(length);
        while (text.Length - at >= query.Length && !stopped())
        {
            Span<char> read = window.AsSpan(0, Math.Min(length, text.Length - at));
            text.CopyTo(at, read);
            int from = 0;
            while (read[from..].IndexOf(query, comparison) is >= 0 and var found)
            {
                int start = at + from + found;
                if (wholeWord && !IsWhole(text, start, query))
                {
                    from += found + 1;
                    continue;
                }

                if (count == starts.Length)
                {
                    Array.Resize(ref starts, Math.Max(16, count * 2));
                }

                starts[count++] = start;
                from += found + query.Length;
            }

            // A match may start in the end of this window that is shorter than the query.
            at += Math.Max(from, read.Length - query.Length + 1);
        }

        ArrayPool<char>.Shared.Return(window);

        return starts;
    }

    /// <summary>
    /// Returns whether a text has a letter, a digit, or an underscore.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it has one.</returns>
    public static bool HasWord(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (IsWord(rune))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWhole(TextBufferSnapshot text, int start, string query)
    {
        _ = Rune.DecodeFromUtf16(query, out Rune first, out _);
        _ = Rune.DecodeLastFromUtf16(query, out Rune last, out _);
        int end = start + query.Length;
        Span<char> around = stackalloc char[2];
        if (start > 0 && IsWord(first))
        {
            Span<char> before = around[..Math.Min(2, start)];
            text.CopyTo(start - before.Length, before);
            _ = Rune.DecodeLastFromUtf16(before, out Rune left, out _);
            if (IsWord(left))
            {
                return false;
            }
        }

        if (end < text.Length && IsWord(last))
        {
            Span<char> after = around[..Math.Min(2, text.Length - end)];
            text.CopyTo(end, after);
            _ = Rune.DecodeFromUtf16(after, out Rune right, out _);
            return !IsWord(right);
        }

        return true;
    }

    private static bool IsWord(Rune rune) =>
        Rune.IsLetterOrDigit(rune)
        || rune.Value == '_'
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
}
