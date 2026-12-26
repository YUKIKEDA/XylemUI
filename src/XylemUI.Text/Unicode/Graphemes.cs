namespace XylemUI.Text.Unicode;

/// <summary>
/// Extended grapheme clusters (UAX #29, Unicode 18.0.0; design §4.1, "Line breaking and grapheme clusters"): the units a font run,
/// a caret, and an emergency break never cut.
/// </summary>
internal static class Graphemes
{
#if DEBUG
    // The code points the rules looking back have read on this thread, added once a call: tests count the work of a walk with it.
    // Only a debug build counts, so that the shipped build has none of it.
    [ThreadStatic]
    private static long _lookedBack;
#endif

    /// <summary>
    /// Returns the end of the grapheme cluster that starts at a position.
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="start">The start of a cluster: 0, or the end of the cluster before it.</param>
    /// <returns>The position after the cluster; the text's length at its end.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is not inside the text.</exception>
    public static int NextBoundary(ReadOnlySpan<char> text, int start)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(start, text.Length);
        int position = start;
        uint previous = UnicodeData.Properties(UnicodeData.CodePointAt(text, position, out int length));
        position += length;

        // What the rules that look back read: the regional indicators that end the cluster so far (GB12, GB13), whether it ends with
        // an extended pictographic and Extend* (GB11) or with that and a ZWJ, and whether it ends with an InCB linker and InCB
        // Extend* (GB9c).
        int regional = UnicodeData.Grapheme(previous) == GraphemeClusterBreak.Regional_Indicator ? 1 : 0;
        bool pictographic = UnicodeData.IsPictographic(previous);
        bool pictographicZwj = false;
        bool linker = UnicodeData.Indic(previous) == IndicConjunctBreak.Linker;
        while (position < text.Length)
        {
            uint next = UnicodeData.Properties(UnicodeData.CodePointAt(text, position, out length));
            if (IsBreak(previous, next, regional, pictographicZwj, linker))
            {
                break;
            }

            GraphemeClusterBreak kind = UnicodeData.Grapheme(next);
            regional = kind == GraphemeClusterBreak.Regional_Indicator ? regional + 1 : 0;
            pictographicZwj = pictographic && kind == GraphemeClusterBreak.ZWJ;
            pictographic = UnicodeData.IsPictographic(next) || (pictographic && kind == GraphemeClusterBreak.Extend);
            IndicConjunctBreak indic = UnicodeData.Indic(next);
            linker = indic == IndicConjunctBreak.Linker || (linker && indic == IndicConjunctBreak.Extend);
            previous = next;
            position += length;
        }

        return position;
    }

    /// <summary>
    /// Returns whether a position is a grapheme cluster boundary, from the code points around it: the two on its sides, and those
    /// before it that the rules looking back read (the regional indicators before it for GB12 and GB13, the Extend* before a ZWJ
    /// for GB11, and the InCB Extend* after a linker for GB9c). It does not walk the text from its start, so a font run's end is
    /// checked in the time of the cluster around it (PR #285's review).
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="index">The position, from 0 to the text's length.</param>
    /// <returns><see langword="true"/> at the start, the end, and between two clusters; <see langword="false"/> inside a cluster and
    /// between the two halves of a surrogate pair.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the text.</exception>
    public static bool IsBoundary(ReadOnlySpan<char> text, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, text.Length);
        var runs = default(Runs);
        return IsBoundary(text, index, ref runs);
    }

#if DEBUG
    /// <summary>
    /// Gets the code points the rules looking back have read on this thread, for the tests that check that a walk reads each run
    /// once; in a debug build only.
    /// </summary>
    internal static long LookedBack => _lookedBack;
#endif

    /// <summary>
    /// Returns the start of the grapheme cluster that ends at a position: the boundary before it.
    /// </summary>
    /// <remarks>
    /// It takes time in proportion to the cluster before the position and the runs that end it: the runs of regional indicators
    /// and of InCB Extend that the positions it tries read are walked once, not once a position (Issue #1190).
    /// </remarks>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="index">The position, from 1 to the text's length.</param>
    /// <returns>The last boundary before the position: 0 if there is none other.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not from 1 to the text's length.</exception>
    public static int PreviousBoundary(ReadOnlySpan<char> text, int index)
    {
        var runs = default(Runs);
        return PreviousBoundary(text, index, ref runs);
    }

    /// <summary>
    /// Returns the start of the grapheme cluster that ends at a position, with the runs an earlier call on the same text found: a
    /// walk back that keeps them reads each run of regional indicators or InCB Extend once for the whole walk, not once a step
    /// (Issue #1772).
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="index">The position, from 1 to the text's length.</param>
    /// <param name="runs">The runs of the earlier calls on this text, which this call updates; a default for a text not read yet.</param>
    /// <returns>The last boundary before the position: 0 if there is none other.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not from 1 to the text's length.</exception>
    internal static int PreviousBoundary(ReadOnlySpan<char> text, int index, ref Runs runs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(index, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, text.Length);
        for (int position = index - 1; position > 0; position--)
        {
            if (IsBoundary(text, position, ref runs))
            {
                return position;
            }
        }

        return 0;
    }

    /// <summary>
    /// Returns whether a position of a text is a boundary of grapheme clusters, with the runs an earlier call on the same text found:
    /// a walk that keeps them, back or forward, reads each run of regional indicators or InCB Extend once for the whole walk
    /// (Issue #1772).
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="index">The position, from 0 to the text's length.</param>
    /// <param name="runs">The runs of the earlier calls on this text, which this call updates; a default for a text not read yet.</param>
    /// <returns><see langword="true"/> when a cluster starts or ends at the position.</returns>
    internal static bool IsBoundary(ReadOnlySpan<char> text, int index, ref Runs runs)
    {
        if (index == 0 || index == text.Length)
        {
            return true; // GB1, GB2
        }

        if (char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
        {
            return false;
        }

#if DEBUG
        int read = 0;
#endif
        int before = PreviousStart(text, index);
        uint previous = UnicodeData.Properties(UnicodeData.CodePointAt(text, before, out _));
        uint next = UnicodeData.Properties(UnicodeData.CodePointAt(text, index, out _));

        // The regional indicators that end the text before the position. A run found for a later position holds them when the
        // position is in it: every regional indicator takes two UTF-16 units. A run found for an earlier position goes on to this one
        // when the walk back reaches its end: its start is then this run's start.
        if (!(runs.RegionalFrom <= index && index <= runs.RegionalTo))
        {
            int k = index;
            while (k > 0)
            {
                if (k == runs.RegionalTo && k < index)
                {
                    k = runs.RegionalFrom;
                    break;
                }

                int start = PreviousStart(text, k);
                if (
                    UnicodeData.Grapheme(UnicodeData.Properties(UnicodeData.CodePointAt(text, start, out _)))
                    != GraphemeClusterBreak.Regional_Indicator
                )
                {
                    break;
                }

                k = start;
#if DEBUG
                read++;
#endif
            }

            (runs.RegionalFrom, runs.RegionalTo) = (k, index);
        }

        int regional = (index - runs.RegionalFrom) / 2;

        // An extended pictographic, Extend*, and a ZWJ just before the position (GB11).
        bool pictographicZwj = false;
        if (UnicodeData.Grapheme(previous) == GraphemeClusterBreak.ZWJ)
        {
            int k = before;
            uint properties = 0;
            while (k > 0)
            {
                k = PreviousStart(text, k);
#if DEBUG
                read++;
#endif
                properties = UnicodeData.Properties(UnicodeData.CodePointAt(text, k, out _));
                if (UnicodeData.Grapheme(properties) != GraphemeClusterBreak.Extend)
                {
                    break;
                }
            }

            pictographicZwj = k < before && UnicodeData.IsPictographic(properties);
        }

        // An InCB linker and InCB Extend* just before the position (GB9c). A run of InCB Extend found for a later position gives the
        // same answer when the position is in it.
        if (!(runs.ExtendFrom <= index && index <= runs.ExtendTo))
        {
            int k = index;
            bool linker = false;
            while (k > 0)
            {
                if (k == runs.ExtendTo && k < index)
                {
                    // The run found for an earlier position goes on to this one, with the linker before it.
                    k = runs.ExtendFrom;
                    linker = runs.Linker;
                    break;
                }

                int start = PreviousStart(text, k);
                IndicConjunctBreak indic = UnicodeData.Indic(UnicodeData.Properties(UnicodeData.CodePointAt(text, start, out _)));
                if (indic != IndicConjunctBreak.Extend)
                {
                    linker = indic == IndicConjunctBreak.Linker;
                    break;
                }

                k = start;
#if DEBUG
                read++;
#endif
            }

            (runs.ExtendFrom, runs.ExtendTo, runs.Linker) = (k, index, linker);
        }

#if DEBUG
        _lookedBack += read;
#endif
        return IsBreak(previous, next, regional, pictographicZwj, runs.Linker);
    }

    /// <summary>
    /// The runs that end a text before a position, for the rules that look back: regional indicators from RegionalFrom to
    /// RegionalTo, and InCB Extend from ExtendFrom to ExtendTo with whether an InCB linker is just before them. They hold for that
    /// text alone. A default holds only position 0, which IsBoundary answers before it reads them.
    /// </summary>
    internal struct Runs
    {
        /// <summary>The start of the run of regional indicators.</summary>
        public int RegionalFrom;

        /// <summary>The end of the run of regional indicators: the position the run was read back from.</summary>
        public int RegionalTo;

        /// <summary>The start of the run of InCB Extend.</summary>
        public int ExtendFrom;

        /// <summary>The end of the run of InCB Extend: the position the run was read back from.</summary>
        public int ExtendTo;

        /// <summary>Whether an InCB linker is just before the run of InCB Extend.</summary>
        public bool Linker;

        /// <summary>
        /// Keeps the runs for a text that an edit changed from a position on: a run holds the code points before its end and the one
        /// before its start, so the part of it before the first change still holds, and a run that starts after the change is
        /// forgotten. A held Backspace keeps the runs it found (Issue #1772).
        /// </summary>
        /// <param name="text">The text after the edit.</param>
        /// <param name="same">How many UTF-16 units at the text's start the edit left as they were.</param>
        public void Cut(ReadOnlySpan<char> text, int same)
        {
            // A change in the low half of a surrogate pair changes the code point its high half starts.
            if (same > 0 && same <= text.Length && char.IsHighSurrogate(text[same - 1]))
            {
                same--;
            }

            (RegionalFrom, RegionalTo) = RegionalFrom <= same ? (RegionalFrom, Math.Min(RegionalTo, same)) : (0, 0);
            (ExtendFrom, ExtendTo, Linker) = ExtendFrom <= same ? (ExtendFrom, Math.Min(ExtendTo, same), Linker) : (0, 0, false);
        }
    }

    // The start of the code point that ends at `index`.
    private static int PreviousStart(ReadOnlySpan<char> text, int index) =>
        index >= 2 && char.IsLowSurrogate(text[index - 1]) && char.IsHighSurrogate(text[index - 2]) ? index - 2 : index - 1;

    // Rules GB3 to GB999 between two code points, with what the rules that look back need.
    private static bool IsBreak(uint previous, uint next, int regional, bool pictographicZwj, bool linker)
    {
        GraphemeClusterBreak left = UnicodeData.Grapheme(previous);
        GraphemeClusterBreak right = UnicodeData.Grapheme(next);
        if (left == GraphemeClusterBreak.CR && right == GraphemeClusterBreak.LF)
        {
            return false; // GB3
        }

        if (left is GraphemeClusterBreak.Control or GraphemeClusterBreak.CR or GraphemeClusterBreak.LF)
        {
            return true; // GB4
        }

        if (right is GraphemeClusterBreak.Control or GraphemeClusterBreak.CR or GraphemeClusterBreak.LF)
        {
            return true; // GB5
        }

        bool hangul = (left, right) switch
        {
            (GraphemeClusterBreak.L, GraphemeClusterBreak.L or GraphemeClusterBreak.V or GraphemeClusterBreak.LV or GraphemeClusterBreak.LVT) => true, // GB6
            (GraphemeClusterBreak.LV or GraphemeClusterBreak.V, GraphemeClusterBreak.V or GraphemeClusterBreak.T) => true, // GB7
            (GraphemeClusterBreak.LVT or GraphemeClusterBreak.T, GraphemeClusterBreak.T) => true, // GB8
            _ => false,
        };
        if (hangul)
        {
            return false;
        }

        if (right is GraphemeClusterBreak.Extend or GraphemeClusterBreak.ZWJ or GraphemeClusterBreak.SpacingMark)
        {
            return false; // GB9, GB9a
        }

        if (left == GraphemeClusterBreak.Prepend)
        {
            return false; // GB9b
        }

        if (linker && UnicodeData.Indic(next) == IndicConjunctBreak.Consonant)
        {
            return false; // GB9c: \p{InCB=Linker} \p{InCB=Extend}* × \p{InCB=Consonant}
        }

        if (pictographicZwj && UnicodeData.IsPictographic(next))
        {
            return false; // GB11
        }

        // GB12, GB13: a pair of regional indicators is one cluster.
        return !(right == GraphemeClusterBreak.Regional_Indicator && regional % 2 == 1);
    }
}
