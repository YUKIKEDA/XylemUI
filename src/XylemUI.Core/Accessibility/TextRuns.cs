using System.Runtime.InteropServices;
using System.Text;
using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI;

/// <summary>
/// The text runs of a text in AccessKit's form (design §4.4.1, "The shape P02g2 adds", row P02g2): one run for each visual line, a
/// line longer than 255 characters split into runs that continue it; each run's value in UTF-8, the UTF-8 length of each of its
/// characters, the characters at which its words start, and, from a laid-out leaf, its box and where each character starts and how
/// wide it is. A character is a grapheme cluster, the unit the caret moves by. An empty text, and the empty line after a text's last
/// line break, have one empty run. The builder keeps its buffers, so building the runs of a text again allocates nothing once they are
/// large enough.
/// </summary>
internal sealed class TextRuns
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
    private int _utf8Count;
    private int _characterCount;
    private int _wordCount;
    private int _offsetCount;
    private int _runStart;
    private int _runBytes;
    private int _runCharacters;
    private int _runWords;

    /// <summary>
    /// Gets the number of times the runs were built from a leaf, which the tests count to see that a move of the caret builds none.
    /// </summary>
    public int Builds { get; private set; }

    /// <summary>
    /// Gets the number of runs that the last build made.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Returns a run that the last build made.
    /// </summary>
    /// <param name="index">The run's index, in the text's order.</param>
    /// <returns>The run.</returns>
    public Run this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _runs[index];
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
    /// Returns where each character of a run starts along its line, from the run's box, AccessKit's <c>character_positions</c>.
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
    public void Build(TextLeaf leaf, bool words)
    {
        Builds++;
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

            foreach (LaidLine line in lines)
            {
                // A line that holds nothing (the empty line after a last line break) is the empty run at the text's end below.
                if (line.Span.End > line.Span.Start)
                {
                    Grow(ref _lineStarts, count + 1);
                    _lineStarts[count++] = line.Span.Start;
                }
            }
        }

        Build(text, _lineStarts.AsSpan(0, count), words);
        Masked = false;
        if (layout is not null && !lines.IsEmpty)
        {
            Place(leaf, layout);
        }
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
    /// <param name="box">The runs' box, the leaf's in the container's coordinates.</param>
    public void BuildMasked(string bullets, Rect box)
    {
        Builds++;
        Grow(ref _lineStarts, 1);
        _lineStarts[0] = 0;
        Build(bullets, _lineStarts.AsSpan(0, bullets.Length == 0 ? 0 : 1), words: false);
        Masked = true;
        for (int i = 0; i < Count; i++)
        {
            _runs[i] = _runs[i] with { Bounds = box };
        }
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
        Count = 0;
        _utf8Count = 0;
        _characterCount = 0;
        _wordCount = 0;
        _offsetCount = 0;
        if (text.IsEmpty)
        {
            Add(new Run(0, 0, 0, 0, 0, 0, 0, 0, 0, false));
            return;
        }

        if (lineStarts.IsEmpty || lineStarts[0] != 0)
        {
            throw new ArgumentException("The first line must start at 0.", nameof(lineStarts));
        }

        if (words)
        {
            for (int start = 0; start < text.Length; )
            {
                int end = Words.NextBoundary(text, start);
                if (!Words.IsSpaceOrPunctuation(text[start..end]))
                {
                    Grow(ref _wordOffsets, _offsetCount + 1);
                    _wordOffsets[_offsetCount++] = start;
                }

                start = end;
            }
        }

        int word = 0;
        for (int line = 0; line < lineStarts.Length; line++)
        {
            int start = lineStarts[line];
            int end = line + 1 < lineStarts.Length ? lineStarts[line + 1] : text.Length;
            if (end <= start || end > text.Length)
            {
                throw new ArgumentException("The line starts must rise and stay inside the text.", nameof(lineStarts));
            }

            word = AddLine(text, line, start, end, word);
        }

        // The caret after a last line break is on a line of its own, which only an empty run holds.
        if (text[^1] == '\n')
        {
            Add(new Run(text.Length, text.Length, _utf8Count, 0, _characterCount, 0, _wordCount, 0, lineStarts.Length, false));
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
            if (_runs[middle].Start <= offset)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        Run run = _runs[low];
        if (offset >= run.End)
        {
            return (low, run.CharacterCount);
        }

        int index = Array.BinarySearch(_starts, run.CharacterStart, run.CharacterCount, offset);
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

        Run held = _runs[run];
        return character == held.CharacterCount ? held.End : _starts[held.CharacterStart + character];
    }

    /// <summary>
    /// Returns a hash of what a run shows assistive technology but its box: its value, lengths, word starts, places, and widths. Two
    /// runs with the same hash are taken for the same run, which keeps its node and its id.
    /// </summary>
    /// <param name="run">The run, from this builder's last build.</param>
    /// <returns>The hash.</returns>
    public int HashOf(in Run run)
    {
        var hash = default(HashCode);
        hash.AddBytes(Value(run));
        hash.AddBytes(CharacterLengths(run));
        hash.AddBytes(WordStarts(run));
        hash.AddBytes(MemoryMarshal.AsBytes(CharacterPositions(run)));
        hash.AddBytes(MemoryMarshal.AsBytes(CharacterWidths(run)));
        hash.Add(run.ContinuesOnNext);
        return hash.ToHashCode();
    }

    // Each run's box, and its characters' places from the box's left and widths: the glyphs of the run's line, a cluster's advances
    // summed into the character that holds it, and a character with no glyph (a line break) at the pen with no width. Runs are left to
    // right until row P03 (design §4.4.1, question 14).
    private void Place(TextLeaf leaf, LineLayoutResult layout)
    {
        ReadOnlySpan<LaidLine> lines = layout.Lines;
        ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs;
        Edges edges = leaf.PaddingBorder;
        int line = -1;
        float top = 0;
        float height = 0;
        float pen = 0;
        int glyph = 0;
        int glyphEnd = 0;
        for (int i = 0; i < Count; i++)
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
                pen = leaf.LineLeft(laid.Width);
                glyph = laid.GlyphStart;
                glyphEnd = laid.GlyphStart + laid.GlyphCount;
            }

            float left = pen;
            for (int c = run.CharacterStart; c < run.CharacterStart + run.CharacterCount; c++)
            {
                int next = c + 1 < run.CharacterStart + run.CharacterCount ? _starts[c + 1] : run.End;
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

            run = run with { Bounds = new Rect(edges.Left + left, edges.Top + top, pen - left, height) };
        }
    }

    // The line that holds a place: the last whose start is at or before it, the empty line after a last line break for the text's end.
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

    private int AddLine(ReadOnlySpan<char> text, int line, int start, int end, int word)
    {
        ReadOnlySpan<int> wordStarts = _wordOffsets.AsSpan(0, _offsetCount);
        _runStart = start;
        _runBytes = _utf8Count;
        _runCharacters = _characterCount;
        _runWords = _wordCount;
        int position = start;
        while (position < end)
        {
            int next = Math.Min(Graphemes.NextBoundary(text, position), end);
            ReadOnlySpan<char> cluster = text[position..next];
            int bytes = Encoding.UTF8.GetByteCount(cluster);

            // A cluster that fits a run is not cut between runs: it starts the next run when this one has no room for it.
            int pieces = bytes <= MaxCharacters ? 1 : Pieces(cluster);
            if (_characterCount > _runCharacters && pieces <= MaxCharacters && _characterCount - _runCharacters + pieces > MaxCharacters)
            {
                EndRun(line, position, continues: true);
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
                        EndRun(line, position + index, continues: true);
                    }

                    int length = char.IsHighSurrogate(cluster[index]) && index + 1 < cluster.Length ? 2 : 1;
                    ReadOnlySpan<char> point = cluster.Slice(index, length);
                    AddPiece(point, Encoding.UTF8.GetByteCount(point), position + index);
                    index += length;
                }
            }

            position = next;
        }

        EndRun(line, end, continues: false);
        return word;
    }

    // Adds the run from the start kept to a place, and starts the next there.
    private void EndRun(int line, int end, bool continues)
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
                line,
                continues
            )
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
        _starts[_characterCount] = offset;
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
        Grow(ref _runs, Count + 1);
        _runs[Count++] = run;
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
    /// <param name="Line">The index of the visual line it is on.</param>
    /// <param name="ContinuesOnNext">
    /// Whether the next run continues its visual line (AccessKit's <c>next_on_line</c>): the line was longer than 255 characters.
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
        int Line,
        bool ContinuesOnNext
    )
    {
        /// <summary>
        /// Gets the run's box in its leaf's border box; empty for runs made from a text alone.
        /// </summary>
        public Rect Bounds { get; init; }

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
}
