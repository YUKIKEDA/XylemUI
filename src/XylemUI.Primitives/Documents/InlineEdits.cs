using System.Runtime.InteropServices;

namespace XylemUI.Primitives;

/// <summary>
/// Makes the text of a block from another with a part replaced, cut, joined, or marked (design §13.1, "編集の仕組み"). Each writes
/// its runs into a list the caller keeps, so that an edit allocates the new text, its runs, and no list; runs that touch and have
/// the same format become one, and an image's run stays apart.
/// </summary>
internal static class InlineEdits
{
    /// <summary>
    /// Returns the format of the character at an offset; plain when no run covers it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="offset">The offset of the character.</param>
    /// <returns>The format.</returns>
    public static InlineFormat FormatAt(InlineText text, int offset)
    {
        IReadOnlyList<InlineRun> runs = text.Runs;
        for (int i = 0; i < runs.Count; i++)
        {
            InlineRun run = runs[i];
            if (offset < run.Start)
            {
                break;
            }

            if (offset < run.Start + run.Length)
            {
                return InlineFormat.Of(in run);
            }
        }

        return default;
    }

    /// <summary>
    /// Returns the format that text typed at a caret takes (design §13.1, "境で続く物"): that of the character before it, without
    /// its link unless the character after it has the same link. At the start of the text, it is that of the first character,
    /// without its link.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="offset">The caret's offset.</param>
    /// <returns>The format.</returns>
    public static InlineFormat Continued(InlineText text, int offset)
    {
        if (text.Text.Length == 0)
        {
            return default;
        }

        InlineFormat before = FormatAt(text, offset == 0 ? 0 : offset - 1);
        if (offset > 0 && before.Link is { } link && offset < text.Text.Length)
        {
            if (string.Equals(FormatAt(text, offset).Link, link, StringComparison.Ordinal))
            {
                return before;
            }
        }

        return before with
        {
            Link = null,
        };
    }

    /// <summary>
    /// Returns the text with the part from one offset to another replaced by text of a format.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The start of the part.</param>
    /// <param name="end">The end of the part.</param>
    /// <param name="insert">The text to put in its place.</param>
    /// <param name="format">The format of the text put in.</param>
    /// <param name="runs">The list to write the runs into.</param>
    /// <returns>The new text.</returns>
    public static InlineText Replace(InlineText text, int start, int end, string insert, InlineFormat format, List<InlineRun> runs)
    {
        string source = text.Text;
        string result = string.Concat(source.AsSpan(0, start), insert, source.AsSpan(end));
        IReadOnlyList<InlineRun> old = text.Runs;
        runs.Clear();
        for (int i = 0; i < old.Count && old[i].Start < start; i++)
        {
            InlineRun run = old[i];
            Add(runs, run.Start, Math.Min(run.Start + run.Length, start) - run.Start, InlineFormat.Of(in run), run.Image);
        }

        Add(runs, start, insert.Length, format, null);
        int shift = insert.Length - (end - start);
        for (int i = 0; i < old.Count; i++)
        {
            InlineRun run = old[i];
            int runEnd = run.Start + run.Length;
            if (runEnd > end)
            {
                int from = Math.Max(run.Start, end);
                Add(runs, from + shift, runEnd - from, InlineFormat.Of(in run), run.Image);
            }
        }

        return new InlineText(result, CollectionsMarshal.AsSpan(runs));
    }

    /// <summary>
    /// Returns the part of the text from one offset to another.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The start of the part.</param>
    /// <param name="end">The end of the part.</param>
    /// <param name="runs">The list to write the runs into.</param>
    /// <returns>The part.</returns>
    public static InlineText Slice(InlineText text, int start, int end, List<InlineRun> runs)
    {
        if (start == 0 && end == text.Text.Length)
        {
            return text;
        }

        runs.Clear();
        AddPart(runs, text, start, end, -start);
        return new InlineText(text.Text.Substring(start, end - start), CollectionsMarshal.AsSpan(runs));
    }

    /// <summary>
    /// Returns the text of the part of one text before an offset, followed by the part of another from an offset on.
    /// </summary>
    /// <param name="first">The first text.</param>
    /// <param name="firstEnd">The end of its part.</param>
    /// <param name="second">The second text.</param>
    /// <param name="secondStart">The start of its part.</param>
    /// <param name="runs">The list to write the runs into.</param>
    /// <returns>The joined text.</returns>
    public static InlineText Join(InlineText first, int firstEnd, InlineText second, int secondStart, List<InlineRun> runs)
    {
        runs.Clear();
        AddPart(runs, first, 0, firstEnd, 0);
        AddPart(runs, second, secondStart, second.Text.Length, firstEnd - secondStart);
        string text = string.Concat(first.Text.AsSpan(0, firstEnd), second.Text.AsSpan(secondStart));
        return new InlineText(text, CollectionsMarshal.AsSpan(runs));
    }

    /// <summary>
    /// Returns whether every character from one offset to another has all of the marks; an empty part has them.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The start of the part.</param>
    /// <param name="end">The end of the part.</param>
    /// <param name="marks">The marks.</param>
    /// <returns>Whether the part has the marks.</returns>
    public static bool Has(InlineText text, int start, int end, InlineMarks marks)
    {
        IReadOnlyList<InlineRun> runs = text.Runs;
        int at = start;
        for (int i = 0; i < runs.Count && at < end; i++)
        {
            InlineRun run = runs[i];
            if (run.Start + run.Length <= at)
            {
                continue;
            }

            if (run.Start > at || (run.Marks & marks) != marks)
            {
                return false;
            }

            at = run.Start + run.Length;
        }

        return at >= end;
    }

    /// <summary>
    /// Returns whether no character from one offset to another has any of the marks.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The start of the part.</param>
    /// <param name="end">The end of the part.</param>
    /// <param name="marks">The marks.</param>
    /// <returns>Whether the part lacks the marks.</returns>
    public static bool Lacks(InlineText text, int start, int end, InlineMarks marks)
    {
        IReadOnlyList<InlineRun> runs = text.Runs;
        for (int i = 0; i < runs.Count; i++)
        {
            InlineRun run = runs[i];
            if (run.Start < end && run.Start + run.Length > start && (run.Marks & marks) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns the text with marks put on, or taken off, the characters from one offset to another.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The start of the part.</param>
    /// <param name="end">The end of the part.</param>
    /// <param name="marks">The marks.</param>
    /// <param name="on">Whether to put the marks on.</param>
    /// <param name="runs">The list to write the runs into.</param>
    /// <returns>The new text.</returns>
    public static InlineText Mark(InlineText text, int start, int end, InlineMarks marks, bool on, List<InlineRun> runs)
    {
        IReadOnlyList<InlineRun> old = text.Runs;
        runs.Clear();
        int at = 0;
        for (int i = 0; i < old.Count; i++)
        {
            InlineRun run = old[i];
            MarkPart(runs, at, run.Start, default, null, start, end, marks, on);
            MarkPart(runs, run.Start, run.Start + run.Length, InlineFormat.Of(in run), run.Image, start, end, marks, on);
            at = run.Start + run.Length;
        }

        MarkPart(runs, at, text.Text.Length, default, null, start, end, marks, on);
        return new InlineText(text.Text, CollectionsMarshal.AsSpan(runs));
    }

    // Adds the part of a range of one format that falls before, in, and after the part to mark, the middle one with the marks
    // changed.
    private static void MarkPart(
        List<InlineRun> runs,
        int from,
        int to,
        InlineFormat format,
        InlineImage? image,
        int start,
        int end,
        InlineMarks marks,
        bool on
    )
    {
        if (from >= to)
        {
            return;
        }

        int middleStart = Math.Clamp(start, from, to);
        int middleEnd = Math.Clamp(end, middleStart, to);
        Add(runs, from, middleStart - from, format, image);
        InlineMarks changed = on ? format.Marks | marks : format.Marks & ~marks;
        Add(runs, middleStart, middleEnd - middleStart, format with { Marks = changed }, image);
        Add(runs, middleEnd, to - middleEnd, format, image);
    }

    // Adds the runs of a part of a text, moved by a shift.
    private static void AddPart(List<InlineRun> runs, InlineText text, int start, int end, int shift)
    {
        IReadOnlyList<InlineRun> old = text.Runs;
        for (int i = 0; i < old.Count; i++)
        {
            InlineRun run = old[i];
            int from = Math.Max(run.Start, start);
            int to = Math.Min(run.Start + run.Length, end);
            if (from < to)
            {
                Add(runs, from + shift, to - from, InlineFormat.Of(in run), run.Image);
            }
        }
    }

    // Adds a run after the last one, or makes the last one longer when it ends where this starts with the same format; plain text
    // has no run.
    private static void Add(List<InlineRun> runs, int start, int length, InlineFormat format, InlineImage? image)
    {
        if (length <= 0 || (image is null && format.IsPlain))
        {
            return;
        }

        if (image is null && runs.Count > 0)
        {
            InlineRun last = runs[^1];
            if (last.Image is null && last.Start + last.Length == start && InlineFormat.Of(in last) == format)
            {
                runs[^1] = last with { Length = last.Length + length };
                return;
            }
        }

        runs.Add(new InlineRun(start, length, format.Marks, format.Link, image, format.Style));
    }
}
