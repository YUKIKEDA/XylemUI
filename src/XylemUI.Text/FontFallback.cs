using System.Reflection;
using XylemUI.Text.Bidi;

namespace XylemUI.Text;

/// <summary>
/// The end of the font fallback (design §4.5): the bundled font for what no font of the OS renders, and the split of a text
/// into font runs.
/// </summary>
public static class FontFallback
{
    // Opened once, whichever thread asks first: with `??=`, two threads asking together each opened one, and the font that
    // lost had an id of its own (Issue #303).
    private static readonly Lazy<Font> BundledFont = new(OpenBundled, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Gets the bundled fallback font, opened from the assembly the first time: printable ASCII and a <c>.notdef</c> glyph one em
    /// wide (<c>Fonts/README.md</c>). It is opened once, when threads ask for it together too. It lives as long as the process
    /// and is shared by every caller, so do not dispose it.
    /// </summary>
    public static Font Bundled => BundledFont.Value;

    /// <summary>
    /// Returns the font for the characters of <paramref name="text"/> from <paramref name="start"/>: the provider's, or the
    /// bundled font where no font of the OS renders them. The fallback always ends: every match covers at least one character.
    /// </summary>
    /// <param name="provider">The fonts of the OS.</param>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the first character to match.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="request">The font the text asks for.</param>
    /// <returns>A match whose font is never <see langword="null"/>.</returns>
    public static FontMatch ResolveWithFallback(
        IFontProvider provider,
        ReadOnlySpan<char> text,
        int start,
        TextLanguage language,
        in FontRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(provider);
        FontMatch match = provider.ResolveFont(text, start, language, request);
        return match.Font is null ? match with { Font = Bundled, Scale = 1 } : match;
    }

    /// <summary>
    /// Splits <paramref name="text"/> into the runs of the fonts that render it, in order, and writes them into
    /// <paramref name="runs"/>, which is cleared first. Neighbouring matches of the same font and scale join one run, cut where the
    /// script changes (UAX #24, <see cref="Unicode.ScriptRuns"/>): HarfBuzz shapes a run by the rules of one script. A run never
    /// ends inside a grapheme cluster (UAX #29): a match that does is taken on to the end of the cluster, so the font of the
    /// cluster's base character draws the whole cluster (design §4.1, "Line breaking and grapheme clusters"). The provider sees one
    /// paragraph at a time, each ended by a line feed, so that the runs of a paragraph do not depend on the others
    /// (<see cref="SplitEdited"/>).
    /// </summary>
    /// <param name="provider">The fonts of the OS.</param>
    /// <param name="text">The text.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="request">The font the text asks for.</param>
    /// <param name="runs">The list to fill; reused, so a text split again into as many runs allocates nothing.</param>
    public static void Split(IFontProvider provider, ReadOnlySpan<char> text, TextLanguage language, in FontRequest request, List<FontRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(provider);
        runs.Clear();
        SplitParagraphs(provider, text, 0, text.Length, language, request, runs);
    }

    /// <summary>
    /// Splits <paramref name="text"/> as <see cref="Split"/> does, but takes the runs of the paragraphs that it has in common with an
    /// earlier text from that text's: those before the first character that differs, and those after the last one. An edit of a long
    /// text asks the provider for the paragraphs it changed alone.
    /// </summary>
    /// <param name="provider">The fonts of the OS, the same as for the earlier text.</param>
    /// <param name="text">The text.</param>
    /// <param name="language">The language of both texts.</param>
    /// <param name="request">The font both texts ask for.</param>
    /// <param name="was">The earlier text.</param>
    /// <param name="known">The runs <see cref="Split"/> gave the earlier text, while the provider had the same fonts.</param>
    /// <param name="runs">The list to fill, which does not hold <paramref name="known"/>.</param>
    internal static void SplitEdited(
        IFontProvider provider,
        ReadOnlySpan<char> text,
        TextLanguage language,
        in FontRequest request,
        ReadOnlySpan<char> was,
        ReadOnlySpan<FontRun> known,
        List<FontRun> runs
    )
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(runs);
        runs.Clear();
        int same = text.CommonPrefixLength(was);
        int start = text[..same].LastIndexOf('\n') + 1;
        int rest = 0;
        int most = Math.Min(text.Length, was.Length) - same;
        while (rest < most && text[^(rest + 1)] == was[^(rest + 1)])
        {
            rest++;
        }

        // The paragraph the last change is in ends after the first line feed that both texts have after it.
        int feed = text[^rest..].IndexOf('\n');
        int end = feed < 0 ? text.Length : text.Length - rest + feed + 1;
        Take(known, 0, start, 0, runs);
        SplitParagraphs(provider, text, start, end, language, request, runs);
        int moved = text.Length - was.Length;

        // Paragraphs with no script of their own take that of the text before them: when it is another one now, so is theirs.
        if (ScriptBefore(known, end - moved) != (runs.Count > 0 ? runs[^1].Script : 0))
        {
            int from = end;
            while (end < text.Length)
            {
                feed = text[end..].IndexOf('\n');
                int next = feed < 0 ? text.Length : end + feed + 1;
                if (Unicode.ScriptRuns.HasScript(text[end..next]))
                {
                    break;
                }

                end = next;
            }

            SplitParagraphs(provider, text, from, end, language, request, runs);
        }

        Take(known, end - moved, was.Length, moved, runs);
    }

    // The script of the run that ends at a place or goes over it; 0 at the start.
    private static uint ScriptBefore(ReadOnlySpan<FontRun> known, int place)
    {
        uint script = 0;
        foreach (FontRun run in known)
        {
            if (run.Start >= place)
            {
                break;
            }

            script = run.Script;
        }

        return script;
    }

    // Adds the parts of the known runs from a place to another, moved by the change of the text's length.
    private static void Take(ReadOnlySpan<FontRun> known, int start, int end, int moved, List<FontRun> runs)
    {
        foreach (FontRun run in known)
        {
            int from = Math.Max(run.Start, start);
            int to = Math.Min(run.Start + run.Length, end);
            if (from < to)
            {
                Add(runs, 0, run with { Start = from + moved, Length = to - from });
            }
        }
    }

    // Splits a part of the text that starts and ends at paragraphs' ends, joining the runs before it.
    private static void SplitParagraphs(
        IFontProvider provider,
        ReadOnlySpan<char> text,
        int start,
        int end,
        TextLanguage language,
        in FontRequest request,
        List<FontRun> runs
    )
    {
        while (start < end)
        {
            int feed = text[start..end].IndexOf('\n');
            int next = feed < 0 ? end : start + feed + 1;
            SplitPart(provider, text[start..next], 0, next - start, start, language, request, runs, 0);
            start = next;
        }
    }

    // Adds a run to the list, or joins it to the last one, when that is at `first` or after it and has the same font, scale, and script.
    private static void Add(List<FontRun> runs, int first, FontRun run)
    {
        if (
            runs.Count > first
            && runs[^1] is var last
            && ReferenceEquals(last.Font, run.Font)
            && last.Scale == run.Scale
            && last.Script == run.Script
        )
        {
            runs[^1] = last with { Length = last.Length + run.Length };
        }
        else
        {
            runs.Add(run);
        }
    }

    /// <summary>
    /// Splits the part of <paramref name="text"/> from <paramref name="start"/> to <paramref name="end"/> into font runs, as
    /// <see cref="Split"/> splits a whole text, and adds them to <paramref name="runs"/>: a range of a text leaf with a font or a
    /// language of its own (design §4.8). The provider sees the whole text; a run ends at the part's end, and does not join the
    /// runs before the part.
    /// </summary>
    /// <param name="provider">The fonts of the OS.</param>
    /// <param name="text">The whole text.</param>
    /// <param name="start">The part's first character.</param>
    /// <param name="end">The character after the part.</param>
    /// <param name="language">The language of the part.</param>
    /// <param name="request">The font the part asks for.</param>
    /// <param name="runs">The list to add to.</param>
    internal static void SplitRange(
        IFontProvider provider,
        ReadOnlySpan<char> text,
        int start,
        int end,
        TextLanguage language,
        in FontRequest request,
        List<FontRun> runs
    )
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(runs);
        SplitPart(provider, text, start, end, 0, language, request, runs, runs.Count);
    }

    // Splits the part of what the provider sees from `start` to `end`, whose first character is at `offset` of the text. The runs
    // join those of the list from `first` on.
    private static void SplitPart(
        IFontProvider provider,
        ReadOnlySpan<char> text,
        int start,
        int end,
        int offset,
        TextLanguage language,
        in FontRequest request,
        List<FontRun> runs,
        int first
    )
    {
        Unicode.ScriptRuns scripts = ScriptsOf(text, start, end, runs);
        while (start < end)
        {
            // The marks of direction show nothing, so the font of the text next to them has them: the one after the marks a match
            // starts with, and else the one before.
            int read = SkipMarks(text, start, end);
            read = read == end ? start : read;
            FontMatch match = ResolveWithFallback(provider, text, read, language, request);
            if (match.Length <= 0 || match.Length > text.Length - read)
            {
                throw new InvalidOperationException($"The font provider matched {match.Length} characters at {read} of {text.Length}.");
            }

            // Checked at the run's end alone, not by walking the run: most texts are one run, which ends at the text's end. A run that
            // ends inside a cluster goes on to the cluster's end, found by walking the cluster forward from its start once, so that a
            // long cluster is not read again at each of its code points (Issue #1190).
            int stop = SkipMarks(text, Math.Min(end, read + match.Length), end);
            if (stop < end && !Unicode.Graphemes.IsBoundary(text, stop))
            {
                stop = Math.Min(end, Unicode.Graphemes.NextBoundary(text, Unicode.Graphemes.PreviousBoundary(text, stop)));
            }

            while (start < stop)
            {
                if (scripts.End <= start && !scripts.MoveNext())
                {
                    // A part of a text with styles can go on in the next paragraph.
                    scripts = ScriptsOf(text, start, end, runs);
                    _ = scripts.MoveNext();
                }

                int cut = Math.Min(stop, scripts.End);
                Add(runs, first, new FontRun(match.Font!, offset + start, cut - start, match.Scale) { Script = scripts.Script });
                start = cut;
            }
        }
    }

    private static int SkipMarks(ReadOnlySpan<char> text, int start, int end)
    {
        while (start < end && BidiParagraph.IsMark(text[start]))
        {
            start++;
        }

        return start;
    }

    // The scripts of the paragraph a place is in, from the place on, as far as the part goes.
    private static Unicode.ScriptRuns ScriptsOf(ReadOnlySpan<char> text, int start, int end, List<FontRun> runs)
    {
        int feed = text[start..end].IndexOf('\n');
        return new Unicode.ScriptRuns(text, start, feed < 0 ? end : start + feed + 1, runs.Count > 0 ? runs[^1].Script : 0);
    }

    private static Font OpenBundled()
    {
        using Stream stream = typeof(FontFallback).Assembly.GetManifestResourceStream("XylemUIFallback.ttf")
            ?? throw new InvalidOperationException("The bundled fallback font is not in the assembly.");
        byte[] data = new byte[stream.Length];
        stream.ReadExactly(data);
        return new Font(data);
    }
}
