using System.Buffers;
using System.Text;
using XylemUI.Text.Unicode;

namespace XylemUI.Primitives;

/// <summary>
/// The formatters a text field can run on each edit (design §13.1, "文字の入力の組", "組み込みの formatter"). Each looks only at the
/// text the edit put in: the part where the value after the edit differs from the value before it, found from the two values with
/// the common start ending no later than either selection's start.
/// </summary>
public static class TextFormatters
{
    private static readonly TextFormatter Digits = Allow(static rune => rune.Value is >= '0' and <= '9');

    /// <summary>
    /// Gets a formatter that drops every character an edit puts in but the ASCII digits 0 to 9, as Flutter's
    /// <c>FilteringTextInputFormatter.digitsOnly</c> does (<c>services/text_formatter.dart</c> line 428).
    /// </summary>
    public static TextFormatter DigitsOnly => Digits;

    /// <summary>
    /// Returns a formatter that cuts the text an edit puts in to the room a number of grapheme clusters leaves: the text outside the
    /// edit is kept, and an edit that deletes is always kept. A text field with <see cref="TextFieldOptions.MaxLength"/> runs one after
    /// its <see cref="TextFieldOptions.Formatters"/>.
    /// </summary>
    /// <param name="graphemes">The most grapheme clusters the text holds.</param>
    /// <returns>The formatter.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="graphemes"/> is negative.</exception>
    public static TextFormatter MaxLength(int graphemes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(graphemes);
        return (in TextEdit before, in TextEdit after) => Cut(graphemes, in before, in after);
    }

    /// <summary>
    /// Returns a formatter that keeps the characters an edit puts in for which a test returns <see langword="true"/>, and drops the
    /// others; the selection moves back by the characters dropped before it.
    /// </summary>
    /// <param name="keep">The test of each character (a Unicode scalar value).</param>
    /// <returns>The formatter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keep"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// No overload takes a regular expression (design §13.1, "組み込みの formatter"): a pattern goes inside the test. Against a test
    /// written as a predicate, a source-generated one added 11 KB to a NativeAOT binary, and one built at run time
    /// (<c>new Regex(…)</c>) 393 KB.
    /// </remarks>
    /// <example>
    /// Keep the Latin letters, with a source-generated regular expression that reads the character from the stack:
    /// <code>
    /// [GeneratedRegex("[A-Za-z]")]
    /// private static partial Regex Letter();
    ///
    /// TextFormatter letters = TextFormatters.Allow(static rune =>
    /// {
    ///     Span&lt;char&gt; chars = stackalloc char[2];
    ///     return Letter().IsMatch(chars[..rune.EncodeToUtf16(chars)]);
    /// });
    /// </code>
    /// </example>
    public static TextFormatter Allow(Func<Rune, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        return (in TextEdit before, in TextEdit after) => Filter(keep, true, in before, in after);
    }

    /// <summary>
    /// Returns a formatter that drops the characters an edit puts in for which a test returns <see langword="true"/>, and keeps the
    /// others; the selection moves back by the characters dropped before it.
    /// </summary>
    /// <param name="drop">The test of each character (a Unicode scalar value).</param>
    /// <returns>The formatter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="drop"/> is <see langword="null"/>.</exception>
    public static TextFormatter Deny(Func<Rune, bool> drop)
    {
        ArgumentNullException.ThrowIfNull(drop);
        return (in TextEdit before, in TextEdit after) => Filter(drop, false, in before, in after);
    }

    /// <summary>
    /// Returns the number of grapheme clusters of a text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of clusters.</returns>
    internal static int Clusters(ReadOnlySpan<char> text)
    {
        int count = 0;
        for (int position = 0; position < text.Length; count++)
        {
            position = Graphemes.NextBoundary(text, position);
        }

        return count;
    }

    /// <summary>
    /// Returns the length of a text's first grapheme clusters.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="clusters">How many clusters to take.</param>
    /// <returns>Their length in UTF-16 code units.</returns>
    internal static int TakeLength(ReadOnlySpan<char> text, int clusters)
    {
        int end = 0;
        for (int i = 0; i < clusters && end < text.Length; i++)
        {
            end = Graphemes.NextBoundary(text, end);
        }

        return end;
    }

    private static TextEdit Cut(int max, in TextEdit before, in TextEdit after)
    {
        // A text no longer than the limit in code units holds no more clusters than that.
        string text = after.Text;
        if (text.Length <= max)
        {
            return after;
        }

        int total = Clusters(text);
        if (total <= max)
        {
            return after;
        }

        EditSpan part = EditSpan.Of(in before, in after);
        ReadOnlySpan<char> inserted = text.AsSpan(part.Start, part.AfterEnd - part.Start);
        int room = max - (total - Clusters(inserted));
        int kept = room <= 0 ? 0 : TakeLength(inserted, room);
        if (kept == inserted.Length)
        {
            return after;
        }

        string cut = string.Concat(text.AsSpan(0, part.Start + kept), text.AsSpan(part.AfterEnd));
        TextSelection selection = after.Selection;
        return new TextEdit(cut, new TextSelection(part.Shorten(selection.Anchor, kept), part.Shorten(selection.Caret, kept)));
    }

    // Keeps the characters of the edit's part whose test answers `want`. A lone surrogate is tested as U+FFFD and kept or dropped
    // with its one code unit.
    private static TextEdit Filter(Func<Rune, bool> test, bool want, in TextEdit before, in TextEdit after)
    {
        EditSpan part = EditSpan.Of(in before, in after);
        string text = after.Text;
        ReadOnlySpan<char> inserted = text.AsSpan(part.Start, part.AfterEnd - part.Start);
        int dropped = -1;
        for (int i = 0; i < inserted.Length; )
        {
            _ = Rune.DecodeFromUtf16(inserted[i..], out Rune rune, out int used);
            if (test(rune) != want)
            {
                dropped = i;
                break;
            }

            i += used;
        }

        if (dropped < 0)
        {
            return after;
        }

        // Builds the kept part, and the places of the selection's ends inside it.
        char[] buffer = ArrayPool<char>.Shared.Rent(inserted.Length);
        try
        {
            TextSelection selection = after.Selection;
            int anchor = selection.Anchor;
            int caret = selection.Caret;
            int kept = 0;
            for (int i = 0; i < inserted.Length; )
            {
                _ = Rune.DecodeFromUtf16(inserted[i..], out Rune rune, out int used);
                if (i >= dropped && test(rune) != want)
                {
                    // The selection's ends past this character move back by its length.
                    int at = part.Start + i;
                    anchor = Back(selection.Anchor, anchor, at, used);
                    caret = Back(selection.Caret, caret, at, used);
                }
                else
                {
                    inserted.Slice(i, used).CopyTo(buffer.AsSpan(kept));
                    kept += used;
                }

                i += used;
            }

            string filtered = string.Concat(text.AsSpan(0, part.Start), buffer.AsSpan(0, kept), text.AsSpan(part.AfterEnd));
            return new TextEdit(filtered, new TextSelection(anchor, caret));
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    // Moves a position of the edit's value back by a character dropped at `at`: by its length when the position is at or past its
    // end, to the character's start when the position is inside it.
    private static int Back(int original, int moved, int at, int length) =>
        original >= at + length ? moved - length
        : original > at ? moved - (original - at)
        : moved;
}
