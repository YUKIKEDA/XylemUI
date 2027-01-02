using System.Runtime.InteropServices;
using System.Text;
using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text.Bidi;
using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI;

/// <summary>
/// The text runs of a text in AccessKit's form (design §4.4.1, "The shape P02g2 adds", row P02g2): one run for each visual line, a
/// line longer than 255 characters, or of more than one direction (design §4.2), split into runs that continue it; each run's value in UTF-8, the UTF-8 length of each of its
/// characters, the characters at which its words start, and, from a laid-out leaf, its box and where each character starts and how
/// wide it is. A character is a grapheme cluster, the unit the caret moves by. An empty text, and the empty line after a text's last
/// line break, have one empty run. The builder keeps its buffers, so building the runs of a text again allocates nothing once they are
/// large enough.
/// <para>
/// An edit builds the runs of the paragraphs it changed alone (<see cref="Build(TextLeaf, bool, int, int, int)"/>). Their values and
/// characters are appended to the buffers, and those of the runs they replace are packed away once they are the larger half. The runs
/// after them keep their places in the text less one shift, so that a character typed touches no run below it.
/// </para>
/// </summary>
internal sealed partial class TextRuns
{
    /// <summary>The most characters a run holds, and the most bytes a character takes: AccessKit counts both in a byte.</summary>
    public const int MaxCharacters = 255;

    private Run[] _runs = new Run[4];
    private byte[] _utf8 = new byte[256];
    private byte[] _lengths = new byte[256];
    private int[] _starts = new int[256];
    private float[] _positions = new float[256];
    private float[] _widths = new float[256];
    private byte[] _words = new byte[64];
    private int[] _wordOffsets = new int[64];
    private int[] _lineStarts = new int[16];

    // The places of the characters of the line being given places, from the line's start.
    private int[] _lineOffsets = [];

    // The levels of a line given that has something right to left, and its text with the tabs as spaces; none until there is one.
    private BidiParagraph? _bidi;
    private char[] _spaced = [];
    private int _utf8Count;
    private int _characterCount;
    private int _wordCount;
    private int _runStart;
    private int _runBytes;
    private int _runCharacters;
    private int _runWords;
    private byte _runLevel;

    // The runs replaced last: their hashes, which the tree matches the new runs to.
    private int[] _replaced = new int[4];
    private int _replacedCount;

    // The runs in the order of their places in the buffers, and those places, while they are packed.
    private int[] _packRuns = [];
    private int[] _packKeys = [];

    // The length of the text the runs were made from, and what the runs from _split on add to their Start and End.
    private int _length;
    private int _split;
    private int _shift;

    // Whether the lines last built had none left out between them.
    private bool _together;

    // The characters and bytes of the buffers that a run refers to; the rest are those of the runs replaced.
    private int _liveCharacters;
    private int _liveBytes;

    /// <summary>
    /// Gets the number of times the runs were built from a leaf, which the tests count to see that a move of the caret builds none.
    /// </summary>
    public int Builds { get; private set; }

    /// <summary>
    /// Gets the number of runs that the builds have made or written again one by one, which the tests count to see that a character
    /// typed takes as many in a long text as in a short one.
    /// </summary>
    public int Touched { get; private set; }

    /// <summary>
    /// Gets the number of runs of the text.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Gets the index of the first run that the last build made.
    /// </summary>
    public int First { get; private set; }

    /// <summary>
    /// Gets the number of runs that the last build made, from <see cref="First"/> on.
    /// </summary>
    public int Added { get; private set; }

    /// <summary>
    /// Gets the hashes (<see cref="Run.Hash"/>) of the runs that the last build replaced, which were at <see cref="First"/> and after.
    /// </summary>
    public ReadOnlySpan<int> Replaced => _replaced.AsSpan(0, _replacedCount);

    /// <summary>
    /// Gets a value indicating whether the last build moved the runs after those it made up or down.
    /// </summary>
    public bool RestMoved { get; private set; }

    /// <summary>
    /// Returns a run of the text.
    /// </summary>
    /// <param name="index">The run's index, in the text's order.</param>
    /// <returns>The run.</returns>
    public Run this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            Run run = _runs[index];
            return index < _split || _shift == 0 ? run : run with { Start = run.Start + _shift, End = run.End + _shift };
        }
    }

    /// <summary>
    /// Returns a run's value, in UTF-8.
    /// </summary>
    /// <param name="run">The run, from this builder's last build.</param>
    /// <returns>The bytes, valid until the next build.</returns>
    public ReadOnlySpan<byte> Value(in Run run) => _utf8.AsSpan(run.ByteStart, run.ByteCount);

    /// <summary>
    /// Returns the UTF-8 length of each character of a run, AccessKit's <c>character_lengths</c>.
    /// </summary>
    /// <param name="run">The run, from this builder's last build.</param>
    /// <returns>One length for each character, valid until the next build.</returns>
    public ReadOnlySpan<byte> CharacterLengths(in Run run) => _lengths.AsSpan(run.CharacterStart, run.CharacterCount);

    /// <summary>
    /// Returns where each character of a run starts along its line, from the side of the run's box it is read from, AccessKit's <c>character_positions</c>.
    /// </summary>
    /// <param name="run">The run, from this builder's last build from a leaf.</param>
    /// <returns>One position for each character, valid until the next build.</returns>
    public ReadOnlySpan<float> CharacterPositions(in Run run) => _positions.AsSpan(run.CharacterStart, run.CharacterCount);

    /// <summary>
    /// Returns how wide each character of a run is, AccessKit's <c>character_widths</c>.
    /// </summary>
    /// <param name="run">The run, from this builder's last build from a leaf.</param>
    /// <returns>One width for each character, valid until the next build.</returns>
    public ReadOnlySpan<float> CharacterWidths(in Run run) => _widths.AsSpan(run.CharacterStart, run.CharacterCount);

    /// <summary>
    /// Returns the characters of a run at which a word starts, AccessKit's <c>word_starts</c>.
    /// </summary>
    /// <param name="run">The run, from this builder's last build.</param>
    /// <returns>The characters' indices in the run, in order, valid until the next build.</returns>
    public ReadOnlySpan<byte> WordStarts(in Run run) => _words.AsSpan(run.WordStart, run.WordCount);

    /// <summary>
    /// Makes the runs of a laid-out text leaf: its text by the lines its last layout committed, with each run's box in the leaf's
    /// border box and each character's place and width from the glyphs. A leaf with no committed lines makes its text one line with no
    /// box.
    /// </summary>
    /// <param name="leaf">The leaf.</param>
    /// <param name="words">Whether to give the words' starts (<see cref="Build(ReadOnlySpan{char}, ReadOnlySpan{int}, bool)"/>).</param>
    public void Build(TextLeaf leaf, bool words) => Build(leaf, words, 0, leaf.Length, _length);

    /// <summary>
    /// Makes the runs of a part of a laid-out text leaf's text again, and keeps the others: the result is the one that a build of the
    /// whole leaf gives. The caller answers for the parts before and after: their text and their glyphs are those the runs were built
    /// from last, by the same call (<see cref="AccessibilityTextRuns.Build(TextLeaf, string?, Rect)"/>).
    /// </summary>
    /// <param name="leaf">The leaf.</param>
    /// <param name="words">Whether to give the words' starts, as in the last build.</param>
    /// <param name="start">Where the part starts: 0, or after a line feed that ends neither this text nor the one built last.</param>
    /// <param name="end">Where it ends in the leaf's text: the text's end, or after a line feed before it.</param>
    /// <param name="replacedEnd">Where the part it replaces ended in the text the runs were built from.</param>
    public void Build(TextLeaf leaf, bool words, int start, int end, int replacedEnd)
    {
        Builds++;
        Masked = false;
        ReadOnlySpan<char> text = leaf.Text;
        LineLayoutResult? layout = TextCaret.CommittedLayout(leaf);
        ReadOnlySpan<LaidLine> lines = layout is null ? default : layout.Lines;
        int count = 0;
        if (!text.IsEmpty)
        {
            if (lines.IsEmpty)
            {
                Grow(ref _lineStarts, 1);
                _lineStarts[count++] = 0;
            }
            else
            {
                for (int line = LineOf(lines, start); line < lines.Length && lines[line].Span.Start < end; line++)
                {
                    Grow(ref _lineStarts, count + 1);
                    _lineStarts[count++] = lines[line].Span.Start;
                }
            }
        }

        float top = Open(start, replacedEnd);
        AddLines(text, _lineStarts.AsSpan(0, count), words, end, EndsEmpty(text), leaf);
        if (layout is not null && !lines.IsEmpty)
        {
            top = Place(leaf, layout, top);
        }

        Close(text.Length, top, leaf.PaddingBorder.Top);
    }

    /// <summary>
    /// Gets a value indicating whether the last build was of a password field's bullets (<see cref="BuildMasked"/>): its runs give no
    /// characters' places.
    /// </summary>
    public bool Masked { get; private set; }

    /// <summary>
    /// Makes the runs of a password field's bullets: one line, no word starts, and each run the box given, so that neither the places
    /// nor the widths of the characters tell what they are (design §4.4.1, question 9).
    /// </summary>
    /// <param name="bullets">One bullet for each cluster of the field's text.</param>
    /// <param name="box">The runs' box, in the container's coordinates, which does not depend on the text.</param>
    public void BuildMasked(string bullets, Rect box)
    {
        Builds++;
        Masked = true;
        Grow(ref _lineStarts, 1);
        _lineStarts[0] = 0;
        _ = Open(0, _length);
        AddLines(bullets, _lineStarts.AsSpan(0, bullets.Length == 0 ? 0 : 1), words: false, bullets.Length, lastEmpty: false);
        for (int i = Count; i < Count + Added; i++)
        {
            _runs[i] = _runs[i] with { Bounds = box };
        }

        Close(bullets.Length, 0, 0);
    }

    /// <summary>
    /// Makes the runs of a text, with no boxes.
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="lineStarts">
    /// Where each visual line starts in the text, in order: the first is 0, and a line ends where the next starts or at the text's end.
    /// A hard line break belongs to the line it ends. Empty for an empty text.
    /// </param>
    /// <param name="words">
    /// Whether to give the words' starts: where Ctrl+Left stops in a field (design §4.9, "The key commands"), the start of each segment
    /// between word boundaries that is not spaces and punctuation alone. A hidden text gives none, so that the breaks of the text it
    /// hides are not read.
    /// </param>
    /// <exception cref="ArgumentException">A line start is out of order, outside the text, or the first is not 0.</exception>
    public void Build(ReadOnlySpan<char> text, ReadOnlySpan<int> lineStarts, bool words)
    {
        _ = Open(0, _length);
        AddLines(text, lineStarts, words, text.Length, EndsEmpty(text));
        Close(text.Length, 0, 0);
    }

    /// <summary>
    /// Makes the runs of a part of lines of one height (<see cref="ITextRunLines"/>) again, and keeps the others. The characters of the
    /// runs made have no places until <see cref="PlaceLine"/> gives them.
    /// </summary>
    /// <param name="text">The lines' text.</param>
    /// <param name="lineStarts">Where each line starts; an empty last line starts at the text's end.</param>
    /// <param name="rows">How many line heights each line is below the first (<see cref="ITextRunLines.Rows"/>).</param>
    /// <param name="start">Where the part starts, at a line's start.</param>
    /// <param name="end">Where it ends: the text's end, or a line's start.</param>
    /// <param name="replacedEnd">Where the part it replaces ended in the text the runs were built from.</param>
    /// <param name="lineHeight">The height of each line.</param>
    public void Build(
        ReadOnlySpan<char> text,
        ReadOnlySpan<int> lineStarts,
        ReadOnlySpan<int> rows,
        int start,
        int end,
        int replacedEnd,
        float lineHeight
    )
    {
        Builds++;
        Masked = false;
        int firstLine = LineOf(lineStarts, start);
        int endLine = end == text.Length ? lineStarts.Length : LineOf(lineStarts, end);
        bool lastEmpty = lineStarts[^1] == text.Length;
        ReadOnlySpan<int> part = start == end ? default : lineStarts[firstLine..(lastEmpty && end == text.Length ? endLine - 1 : endLine)];
        _ = Open(start, replacedEnd);
        AddLines(text, part, words: true, end, lastEmpty, given: true);
        int rest = First + _replacedCount;
        Close(text.Length, rest < Count ? _runs[rest].Top : 0, 0);

        // The lines are of one height, so a line's top is its row's: summed heights would drift from where the lines are drawn. The lines
        // after the part moved all alike or not at all, unless lines are left out between them, or were.
        bool together = rows[^1] == rows.Length - 1;
        bool alike = together && _together;
        _together = together;
        int line = firstLine;
        for (int i = First; i < Count; i++)
        {
            ref Run run = ref _runs[i];
            float top = rows[line] * lineHeight;
            if (i >= First + Added)
            {
                if (run.Top == top && run.Bounds.Height == lineHeight)
                {
                    if (alike)
                    {
                        break;
                    }

                    line += run.ContinuesOnNext ? 0 : 1;
                    continue;
                }

                RestMoved = true;
                Touched++;
            }

            run = run with { Top = top, Bounds = new Rect(run.Bounds.X, top, run.Bounds.Width, lineHeight) };
            line += run.ContinuesOnNext ? 0 : 1;
        }
    }

    /// <summary>
    /// Gives the characters of a line their places (<see cref="ITextRunLines.PlaceCharacters"/>), when they have none.
    /// </summary>
    /// <param name="index">The line's first run.</param>
    /// <param name="lines">The lines.</param>
    /// <param name="line">The line.</param>
    /// <param name="next">The index after the line's last run.</param>
    /// <returns>Whether the runs were given places now.</returns>
    public bool PlaceLine(int index, ITextRunLines lines, int line, out int next)
    {
        // The end of a line of many runs is searched for, not walked to: each move of the caret asks this of every line on the screen, and
        // a line of 10,000 characters of both directions can have 840 runs.
        next =
            !_runs[index].ContinuesOnNext ? index + 1
            : line + 1 < lines.Starts.Length ? IndexAt(lines.Starts[line + 1])
            : Count;

        if (_runs[index].Placed)
        {
            return false;
        }

        // The runs of a line are made together, so their characters follow one another in the buffers.
        int from = _runs[index].CharacterStart;
        int count = _runs[next - 1].CharacterStart + _runs[next - 1].CharacterCount - from;
        int lineStart = StartOf(index);
        Grow(ref _lineOffsets, count);
        for (int i = index; i < next; i++)
        {
            Run run = _runs[i];
            int start = StartOf(i) - lineStart;
            AddTo(_starts.AsSpan(run.CharacterStart, run.CharacterCount), start, _lineOffsets.AsSpan(run.CharacterStart - from));
        }

        Span<float> positions = _positions.AsSpan(from, count);
        lines.PlaceCharacters(line, _lineOffsets.AsSpan(0, count), this[next - 1].End - lineStart, positions, _widths.AsSpan(from, count));
        bool turned = false;
        for (int i = index; i < next; i++)
        {
            turned |= _runs[i].RightToLeft;
        }

        for (int i = index; i < next; i++)
        {
            ref Run run = ref _runs[i];
            float left = 0;
            float right = 0;
            if (turned)
            {
                (left, right) = Box(run);
                PlaceFrom(run with { Bounds = new Rect(left, 0, right - left, 0) });
            }
            else if (run.CharacterCount > 0)
            {
                int last = run.CharacterStart + run.CharacterCount - 1;
                left = _positions[run.CharacterStart];
                right = _positions[last] + _widths[last];
                Span<float> own = _positions.AsSpan(run.CharacterStart, run.CharacterCount);
                AddTo(own, -left, own);
            }

            run = run with
            {
                Placed = true,
                Bounds = new Rect(left, run.Bounds.Y, right - left, run.Bounds.Height),
                Hash = turned ? HashOfPlaces(run, run.Hash) : HashOfLine(run, run.Hash, right),
            };
        }

        Touched += next - index;
        return true;
    }

    // The left and the right of a run whose characters have their places from the line's left. A run with nothing drawn is at the left.
    private (float Left, float Right) Box(in Run run)
    {
        float left = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        for (int c = run.CharacterStart; c < run.CharacterStart + run.CharacterCount; c++)
        {
            if (!float.IsNaN(_positions[c]))
            {
                left = Math.Min(left, _positions[c]);
                right = Math.Max(right, _positions[c] + _widths[c]);
            }
        }

        return left <= right ? (left, right) : (0, 0);
    }

    // Makes the places of a run's characters from the line's left those from the side of its box where it starts. One with no glyph,
    // NaN, is where the one before it is.
    private void PlaceFrom(in Run run)
    {
        float last = 0;
        for (int c = run.CharacterStart; c < run.CharacterStart + run.CharacterCount; c++)
        {
            float left = _positions[c] - run.Bounds.X;
            last =
                float.IsNaN(left) ? last
                : run.RightToLeft ? run.Bounds.Width - left - _widths[c]
                : left;
            _positions[c] = last;
        }
    }

    /// <summary>
    /// Finds the run and the character in it of a place in the text: the caret's place, or an end of the selection.
    /// </summary>
    /// <param name="offset">The place, in UTF-16 code units, from 0 to the length of the text the runs were made from.</param>
    /// <returns>
    /// The run's index and the character's index in it. A place at a run's start is in that run; a place inside a character is at
    /// that character; the text's end is after the last character of the last run.
    /// </returns>
    public (int Run, int Character) Locate(int offset)
    {
        int low = 0;
        int high = Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (StartOf(middle) <= offset)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        Run run = this[low];
        if (offset >= run.End)
        {
            return (low, run.CharacterCount);
        }

        int index = Array.BinarySearch(_starts, run.CharacterStart, run.CharacterCount, offset - run.Start);
        return (low, (index >= 0 ? index : ~index - 1) - run.CharacterStart);
    }

    /// <summary>
    /// Returns the place in the text of a character of a run: the inverse of <see cref="Locate"/>.
    /// </summary>
    /// <param name="run">The run's index.</param>
    /// <param name="character">The character's index in the run; the run's character count is the run's end.</param>
    /// <returns>The place, in UTF-16 code units; -1 for a run or a character the runs do not hold.</returns>
    public int OffsetOf(int run, int character)
    {
        if ((uint)run >= (uint)Count || (uint)character > (uint)_runs[run].CharacterCount)
        {
            return -1;
        }

        Run held = this[run];
        return character == held.CharacterCount ? held.End : held.Start + _starts[held.CharacterStart + character];
    }

    // Takes out the runs from a place to the end of the part replaced, keeping their hashes, and makes ready to add the runs of the
    // new part, which are written after the others until Close puts them in their place. Returns the top of the first line replaced,
    // from the first line's.
    private float Open(int start, int replacedEnd)
    {
        bool rest = replacedEnd < _length;
        if (start == 0 && !rest)
        {
            _utf8Count = 0;
            _characterCount = 0;
            _wordCount = 0;
        }
        else if (_characterCount > (2 * _liveCharacters) + 1024 || _utf8Count > (2 * _liveBytes) + 4096)
        {
            Pack();
        }

        First = IndexAt(start);
        int end = rest ? IndexAt(replacedEnd) : Count;
        MoveSplit(rest ? end : Count);
        _replacedCount = end - First;
        Grow(ref _replaced, _replacedCount);
        for (int i = First; i < end; i++)
        {
            _replaced[i - First] = _runs[i].Hash;
            _liveBytes -= _runs[i].ByteCount;
            _liveCharacters -= _runs[i].CharacterCount;
        }

        Added = 0;
        return First == 0 ? 0 : _runs[First].Top;
    }

    // Puts the runs added in the place of those taken out, and moves the runs after them by the text's change of length and, when
    // the lines before them are now of another height, to their new tops. The tops are summed line by line as Place sums them, so
    // that they are those of a whole build to the last bit.
    private void Close(int length, float bottom, float edge)
    {
        int from = Count;
        for (int i = from; i < from + Added; i++)
        {
            _runs[i] = _runs[i] with { Hash = HashOf(_runs[i]) };
            _liveBytes += _runs[i].ByteCount;
            _liveCharacters += _runs[i].CharacterCount;
        }

        Touched += Added;
        int rest = First + _replacedCount;
        int restCount = Count - rest;
        int next = First + Added;
        if (next > rest)
        {
            int to = from + next - rest;
            Grow(ref _runs, to + Added);
            Array.Copy(_runs, from, _runs, to, Added);
            from = to;
        }

        Array.Copy(_runs, rest, _runs, next, restCount);
        Array.Copy(_runs, from, _runs, First, Added);
        Count = next + restCount;
        _split = next;
        _shift = restCount == 0 ? 0 : _shift + length - _length;
        _length = length;
        RestMoved = restCount > 0 && _runs[next].Top != bottom;
        if (!RestMoved)
        {
            return;
        }

        float top = bottom;
        float was = _runs[next].Top;
        for (int i = next; i < Count; i++)
        {
            ref Run run = ref _runs[i];

            // Runs of one line have one top.
            if (run.Top != was)
            {
                was = run.Top;
                top += _runs[i - 1].Bounds.Height;
            }

            Rect bounds = run.Bounds;
            run = run with { Top = top, Bounds = new Rect(bounds.X, edge + top, bounds.Width, bounds.Height) };
        }

        Touched += restCount;
    }

    // Moves the values and characters of the runs down over those of the runs replaced, in the buffers themselves: new ones as large
    // as these would be 30 MB for forty lines of 10,000 characters, at each page they are scrolled by (Issue #2150). The runs are taken
    // in the order of their places in the buffers, which is not the order of the text. It runs once as many characters were replaced as
    // the text has, so a character typed pays for one character of it.
    private void Pack()
    {
        Grow(ref _packKeys, Count);
        Grow(ref _packRuns, Count);
        for (int i = 0; i < Count; i++)
        {
            _packKeys[i] = _runs[i].CharacterStart;
            _packRuns[i] = i;
        }

        Array.Sort(_packKeys, _packRuns, 0, Count);
        int bytes = 0;
        int characters = 0;
        int words = 0;
        foreach (int index in _packRuns.AsSpan(0, Count))
        {
            Run run = _runs[index];
            Array.Copy(_utf8, run.ByteStart, _utf8, bytes, run.ByteCount);
            Array.Copy(_lengths, run.CharacterStart, _lengths, characters, run.CharacterCount);
            Array.Copy(_starts, run.CharacterStart, _starts, characters, run.CharacterCount);
            Array.Copy(_positions, run.CharacterStart, _positions, characters, run.CharacterCount);
            Array.Copy(_widths, run.CharacterStart, _widths, characters, run.CharacterCount);
            Array.Copy(_words, run.WordStart, _words, words, run.WordCount);
            _runs[index] = run with { ByteStart = bytes, CharacterStart = characters, WordStart = words };
            bytes += run.ByteCount;
            characters += run.CharacterCount;
            words += run.WordCount;
        }

        (_utf8Count, _characterCount, _wordCount) = (bytes, characters, words);
        Touched += Count;
    }

    // Moves the first run that the shift is for: the runs between take the shift, or give it back. An edit near the last one passes
    // few runs.
    private void MoveSplit(int index)
    {
        if (_shift != 0)
        {
            int by = index > _split ? _shift : -_shift;
            int from = Math.Min(index, _split);
            int to = Math.Max(index, _split);
            for (int i = from; i < to; i++)
            {
                _runs[i] = _runs[i] with { Start = _runs[i].Start + by, End = _runs[i].End + by };
            }

            Touched += to - from;
        }

        _split = index;
    }

    private int StartOf(int index) => _runs[index].Start + (index < _split ? 0 : _shift);

    // The first run that starts at a place or after it.
    private int IndexAt(int offset)
    {
        int low = 0;
        int high = Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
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

    // Each run's box, and its characters' places from the box's left and widths: the glyphs of the run's line, a cluster's advances
    // summed into the character that holds it, and a character with no glyph (a line break) at the pen with no width.
    // It places the runs added, `top` being the top of the first one's line, and returns the bottom of the last one's.
    private float Place(TextLeaf leaf, LineLayoutResult layout, float top)
    {
        ReadOnlySpan<LaidLine> lines = layout.Lines;
        ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs;
        Edges edges = leaf.PaddingBorder;
        int line = LineOf(lines, _runs[Count].Start) - 1;
        float height = 0;
        float pen = 0;
        int glyph = 0;
        int glyphEnd = 0;
        bool turned = false;
        for (int i = Count; i < Count + Added; i++)
        {
            ref Run run = ref _runs[i];
            int index = LineOf(lines, run.Start);
            if (index != line)
            {
                // The lines between are stacked on the way, so that placing every run walks the lines once.
                for (; line < index; line++)
                {
                    top += height;
                    height = TextCaret.LineHeight(leaf, lines[line + 1]);
                }

                LaidLine laid = lines[line];
                pen = leaf.FirstPen(laid);
                turned = laid.Span.Turned;
                glyph = laid.GlyphStart;
                glyphEnd = laid.GlyphStart + laid.GlyphCount;
                if (turned)
                {
                    int end = i + 1;
                    while (end < Count + Added && _runs[end].Start < laid.Span.End)
                    {
                        end++;
                    }

                    PlaceTurned(i, end, glyphs[glyph..glyphEnd], pen);
                }
            }

            if (turned)
            {
                run = run with { Placed = true, Top = top, Bounds = new Rect(edges.Left + run.Bounds.X, edges.Top + top, run.Bounds.Width, height) };
                continue;
            }

            float left = pen;
            for (int c = run.CharacterStart; c < run.CharacterStart + run.CharacterCount; c++)
            {
                int next = c + 1 < run.CharacterStart + run.CharacterCount ? run.Start + _starts[c + 1] : run.End;
                _positions[c] = pen - left;
                float width = 0;
                while (glyph < glyphEnd && glyphs[glyph].Cluster < next)
                {
                    width += glyphs[glyph].Advance;
                    glyph++;
                }

                _widths[c] = width;
                pen += width;
            }

            run = run with { Placed = true, Top = top, Bounds = new Rect(edges.Left + left, edges.Top + top, pen - left, height) };
        }

        return top + height;
    }

    // The places and boxes of the runs of a line that is not drawn in the text's order, from `first` to `end`, in one walk of its glyphs
    // from left to right. A run right to left counts its places from its right side. A character with no glyph is where the one before
    // it is, and a run with none is at the line's end.
    private void PlaceTurned(int first, int end, ReadOnlySpan<LaidGlyph> glyphs, float pen)
    {
        for (int i = first; i < end; i++)
        {
            Run run = _runs[i];
            _positions.AsSpan(run.CharacterStart, run.CharacterCount).Fill(float.NaN);
            _widths.AsSpan(run.CharacterStart, run.CharacterCount).Clear();
            _runs[i] = run with { Bounds = new Rect(float.NaN, 0, 0, 0) };
        }

        foreach (LaidGlyph glyph in glyphs)
        {
            int low = first;
            int high = end - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                (low, high) = _runs[middle].Start <= glyph.Cluster ? (middle, high) : (low, middle - 1);
            }

            ref Run run = ref _runs[low];
            if (glyph.Cluster >= run.Start && glyph.Cluster < run.End && run.CharacterCount > 0)
            {
                int at = Array.BinarySearch(_starts, run.CharacterStart, run.CharacterCount, glyph.Cluster - run.Start);
                at = at < 0 ? Math.Max(~at - 1, run.CharacterStart) : at;
                _positions[at] = float.IsNaN(_positions[at]) ? pen : _positions[at];
                _widths[at] += glyph.Advance;
                float left = float.IsNaN(run.Bounds.X) ? pen : run.Bounds.X;
                run = run with { Bounds = new Rect(left, 0, pen + glyph.Advance - left, 0) };
            }

            pen += glyph.Advance;
        }

        for (int i = first; i < end; i++)
        {
            ref Run run = ref _runs[i];
            if (float.IsNaN(run.Bounds.X))
            {
                run = run with { Bounds = new Rect(pen, 0, 0, 0) };
            }

            PlaceFrom(run);
        }
    }

    // The line that holds a place: the last whose start is at or before it, and the last line for the text's end.
    private static int LineOf(ReadOnlySpan<LaidLine> lines, int offset)
    {
        int low = 0;
        int high = lines.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (lines[middle].Span.Start <= offset)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    // Whether the text ends with a hard line break, after which the layout has an empty line (ShapingResult.Wrap).
    private static bool EndsEmpty(ReadOnlySpan<char> text) => !text.IsEmpty && ShapingResult.IsHardBreak(text[^1]);

    // Adds the runs of the lines of a part of the text, which starts at the first line start and ends at `end`, and of the empty line
    // after the text's last line break. A leaf gives the levels of a text with something right to left; those of lines given
    // (ITextRunLines), most of which are laid out nowhere, are found from their text.
    private void AddLines(
        ReadOnlySpan<char> text,
        ReadOnlySpan<int> lineStarts,
        bool words,
        int end,
        bool lastEmpty,
        TextLeaf? leaf = null,
        bool given = false
    )
    {
        if (text.IsEmpty)
        {
            Add(new Run(0, 0, _utf8Count, 0, _characterCount, 0, _wordCount, 0, false));
            return;
        }

        int offsets = 0;
        if (words && !lineStarts.IsEmpty)
        {
            // A word never goes over a line feed, so the boundaries from a paragraph's start are those from the text's. The walk
            // cuts each run of Thai, Lao, Khmer, or Burmese once (design §4.15).
            var run = default(WordRun);
            for (int start = lineStarts[0]; start < end; )
            {
                Grow(ref _wordOffsets, offsets + end - start);
                start = Words.AsciiStarts(text, start, end, _wordOffsets, ref offsets);
                if (start >= end)
                {
                    break;
                }

                int next = Words.NextBoundary(text, start, ref run);
                if (!Words.IsSpaceOrPunctuation(text[start..next]))
                {
                    _wordOffsets[offsets++] = start;
                }

                start = next;
            }
        }

        int word = 0;
        for (int line = 0; line < lineStarts.Length; line++)
        {
            int start = lineStarts[line];
            int lineEnd = line + 1 < lineStarts.Length ? lineStarts[line + 1] : end;
            if (lineEnd <= start || lineEnd > text.Length)
            {
                throw new ArgumentException("The line starts must rise and stay inside the text.", nameof(lineStarts));
            }

            word = AddLine(
                text,
                start,
                lineEnd,
                _wordOffsets.AsSpan(0, offsets),
                word,
                given ? LevelsOf(text, start, lineEnd) : LevelsOf(leaf, start)
            );
        }

        // The caret after a last hard line break is on the empty line there, which only an empty run holds.
        if (end == text.Length && lastEmpty)
        {
            Add(new Run(end, end, _utf8Count, 0, _characterCount, 0, _wordCount, 0, false));
        }
    }

    // The levels of the line at a place of a leaf that is not drawn in the text's order; none for another line.
    private static RunLevels LevelsOf(TextLeaf? leaf, int start)
    {
        if (leaf?.Shaped?.Result is not { IsBidi: true } result || TextCaret.CommittedLayout(leaf) is not { Lines.Length: > 0 } layout)
        {
            return default;
        }

        LineSpan span = layout.Lines[LineOf(layout.Lines, start)].Span;
        return span.Turned
            ? new RunLevels(new LineLevels(result, TextCaret.CommittedTrim(leaf), span, span.RightToLeft ? (byte)1 : (byte)0))
            : default;
    }

    // The levels of a line given, which runs left to right whatever it holds (design §4.2, "コードの行"); none for one in the text's
    // order. A tab is drawn as spaces.
    private RunLevels LevelsOf(ReadOnlySpan<char> text, int start, int end)
    {
        ReadOnlySpan<char> line = text[start..end];
        if (!BidiParagraph.CanTurn(line))
        {
            return default;
        }

        if (_spaced.Length < line.Length)
        {
            _spaced = new char[Math.Max(line.Length, _spaced.Length * 2)];
        }

        line.Replace(_spaced, '\t', ' ');
        _bidi ??= new BidiParagraph();
        _bidi.Resolve(_spaced.AsSpan(0, line.Length), 0);
        int spaces = line.Length;
        while (spaces > 0 && BidiParagraph.HangsAtLineEnd(line[spaces - 1]))
        {
            spaces--;
        }

        return new RunLevels(_bidi.Levels, start, spaces);
    }

    private int AddLine(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<int> wordStarts, int word, RunLevels levels)
    {
        // A run is of one level, so that its characters are next to each other on the screen, in the direction it gives.
        int font = levels.IsEmpty ? 0 : levels.RunAt(start);
        _runLevel = levels.IsEmpty ? (byte)0 : levels.LevelAt(start, ref font);
        _runStart = start;
        _runBytes = _utf8Count;
        _runCharacters = _characterCount;
        _runWords = _wordCount;
        int position = start;
        while (position < end)
        {
            // Of a line with something right to left, each character is asked its level.
            int ascii = levels.IsEmpty ? AsciiAhead(text[position..end]) : 0;
            if (ascii > 0)
            {
                word = AddAscii(text.Slice(position, ascii), position, wordStarts, word);
                position += ascii;
                continue;
            }

            int next = Math.Min(Graphemes.NextBoundary(text, position), end);
            ReadOnlySpan<char> cluster = text[position..next];
            if (!levels.IsEmpty && levels.LevelAt(position, ref font) is var level && level != _runLevel)
            {
                EndRun(position, continues: true);
                _runLevel = level;
            }

            int bytes = Encoding.UTF8.GetByteCount(cluster);

            // A cluster that fits a run is not cut between runs: it starts the next run when this one has no room for it.
            int pieces = bytes <= MaxCharacters ? 1 : Pieces(cluster);
            if (_characterCount > _runCharacters && pieces <= MaxCharacters && _characterCount - _runCharacters + pieces > MaxCharacters)
            {
                EndRun(position, continues: true);
            }

            while (word < wordStarts.Length && wordStarts[word] < position)
            {
                word++;
            }

            if (word < wordStarts.Length && wordStarts[word] == position)
            {
                Grow(ref _words, _wordCount + 1);
                _words[_wordCount++] = (byte)(_characterCount - _runCharacters);
                word++;
            }

            if (bytes <= MaxCharacters)
            {
                AddPiece(cluster, bytes, position);
            }
            else
            {
                // A character of more than 255 bytes (a cluster of many combining marks) is split at its code points, each counted as
                // a character, so that each length fits in a byte; one of more than 255 code points goes on in the next runs (proposal,
                // waiting for the owner, design §4.4.1, question 3).
                for (int index = 0; index < cluster.Length; )
                {
                    if (_characterCount - _runCharacters == MaxCharacters)
                    {
                        EndRun(position + index, continues: true);
                    }

                    int length = char.IsHighSurrogate(cluster[index]) && index + 1 < cluster.Length ? 2 : 1;
                    ReadOnlySpan<char> point = cluster.Slice(index, length);
                    AddPiece(point, Encoding.UTF8.GetByteCount(point), position + index);
                    index += length;
                }
            }

            position = next;
        }

        EndRun(end, continues: false);
        return word;
    }

    private static int LineOf(ReadOnlySpan<int> lineStarts, int offset)
    {
        int found = lineStarts.BinarySearch(offset);
        return found >= 0 ? found : ~found - 1;
    }

    // Adds the run from the start kept to a place, and starts the next there.
    private void EndRun(int end, bool continues)
    {
        Add(
            new Run(
                _runStart,
                end,
                _runBytes,
                _utf8Count - _runBytes,
                _runCharacters,
                _characterCount - _runCharacters,
                _runWords,
                _wordCount - _runWords,
                continues
            )
            {
                RightToLeft = (_runLevel & 1) != 0,
            }
        );
        _runStart = end;
        _runBytes = _utf8Count;
        _runCharacters = _characterCount;
        _runWords = _wordCount;
    }

    private void AddPiece(ReadOnlySpan<char> chars, int bytes, int offset)
    {
        Grow(ref _utf8, _utf8Count + bytes);
        _utf8Count += Encoding.UTF8.GetBytes(chars, _utf8.AsSpan(_utf8Count));
        int needed = _characterCount + 1;
        Grow(ref _lengths, needed);
        Grow(ref _starts, needed);
        Grow(ref _positions, needed);
        Grow(ref _widths, needed);
        _lengths[_characterCount] = (byte)bytes;
        _starts[_characterCount] = offset - _runStart;
        _positions[_characterCount] = 0;
        _widths[_characterCount] = 0;
        _characterCount++;
    }

    // The characters a cluster counts as: 1, or its code points when it takes more than 255 bytes (AddLine).
    private static int Pieces(ReadOnlySpan<char> cluster)
    {
        if (Encoding.UTF8.GetByteCount(cluster) <= MaxCharacters)
        {
            return 1;
        }

        int count = 0;
        for (int index = 0; index < cluster.Length; index += char.IsHighSurrogate(cluster[index]) && index + 1 < cluster.Length ? 2 : 1)
        {
            count++;
        }

        return count;
    }

    private void Add(Run run)
    {
        Grow(ref _runs, Count + Added + 1);
        _runs[Count + Added++] = run;
    }

    private static void Grow<T>(ref T[] buffer, int needed)
    {
        if (needed > buffer.Length)
        {
            Array.Resize(ref buffer, Math.Max(needed, buffer.Length * 2));
        }
    }

    /// <summary>
    /// A run: its part of the text, where its value, characters, and word starts are in the builder's buffers, and its box.
    /// </summary>
    /// <param name="Start">Where the run starts in the text, in UTF-16 code units.</param>
    /// <param name="End">Where it ends.</param>
    /// <param name="ByteStart">Where its value starts in the UTF-8 buffer.</param>
    /// <param name="ByteCount">Its value's length in bytes.</param>
    /// <param name="CharacterStart">Where its characters start in the characters' buffers.</param>
    /// <param name="CharacterCount">Its number of characters.</param>
    /// <param name="WordStart">Where its word starts start in the words buffer.</param>
    /// <param name="WordCount">Its number of word starts.</param>
    /// <param name="ContinuesOnNext">
    /// Whether the next run continues its visual line (AccessKit's <c>next_on_line</c>): the line was longer than 255 characters, or the
    /// next run is of another direction.
    /// </param>
    internal readonly record struct Run(
        int Start,
        int End,
        int ByteStart,
        int ByteCount,
        int CharacterStart,
        int CharacterCount,
        int WordStart,
        int WordCount,
        bool ContinuesOnNext
    )
    {
        /// <summary>
        /// Gets the run's box in its leaf's border box; empty for runs made from a text alone.
        /// </summary>
        public Rect Bounds { get; init; }

        /// <summary>
        /// Gets a value indicating whether the run is drawn right to left (design §4.2): its characters' places are from its box's right.
        /// </summary>
        public bool RightToLeft { get; init; }

        /// <summary>
        /// Gets a value indicating whether the run's characters have places and widths: not those of a text alone or of a line that has
        /// not been on the screen.
        /// </summary>
        public bool Placed { get; init; }

        /// <summary>
        /// Gets the top of the run's line from the first line's, the sum of the heights of the lines above it.
        /// </summary>
        public float Top { get; init; }

        /// <summary>
        /// Gets the hash of what the run shows assistive technology but its box: two runs with the same hash are taken for the same run.
        /// </summary>
        public int Hash { get; init; }

        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Run";
            }

            var text = RecordText.Begin("Run");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // The levels of a line: those it is drawn with, or those found from the text of a line given.
    private readonly ref struct RunLevels
    {
        private readonly LineLevels _drawn;
        private readonly ReadOnlySpan<byte> _found;
        private readonly int _start;
        private readonly int _spaces;

        public RunLevels(LineLevels drawn) => _drawn = drawn;

        public RunLevels(ReadOnlySpan<byte> found, int start, int spaces)
        {
            _found = found;
            _start = start;
            _spaces = spaces;
        }

        public bool IsEmpty => _drawn.IsEmpty && _found.IsEmpty;

        public int RunAt(int position) => _drawn.IsEmpty ? 0 : _drawn.RunAt(position);

        // The spaces at the line's end are on the paragraph's level (rule L1), 0 for a line given.
        public byte LevelAt(int position, ref int run) =>
            _found.IsEmpty ? _drawn.LevelAt(position, ref run)
            : position - _start >= _spaces ? (byte)0
            : _found[position - _start];
    }
}
