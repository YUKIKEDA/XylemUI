using System.Text;
using XylemUI.Text.Unicode;

namespace XylemUI;

/// <summary>
/// The text runs of a text in AccessKit's form (design §4.4.1, "The shape P02g2 adds", row P02g2): one run for each visual line, a
/// line longer than 255 characters split into runs that continue it; each run's value in UTF-8, the UTF-8 length of each of its
/// characters, and the characters at which its words start. A character is a grapheme cluster, the unit the caret moves by. An empty
/// text has one empty run. The builder keeps its buffers, so building the runs of a text again allocates nothing once they are large
/// enough.
/// </summary>
internal sealed class TextRuns
{
    /// <summary>The most characters a run holds, and the most bytes a character takes: AccessKit counts both in a byte.</summary>
    public const int MaxCharacters = 255;

    private Run[] _runs = new Run[4];
    private byte[] _utf8 = new byte[256];
    private byte[] _lengths = new byte[256];
    private byte[] _words = new byte[64];
    private int _utf8Count;
    private int _lengthCount;
    private int _wordCount;
    private int[] _wordOffsets = new int[64];
    private int _offsetCount;

    /// <summary>
    /// Gets the number of runs that the last <see cref="Build"/> made.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Returns a run that the last <see cref="Build"/> made.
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
    /// <param name="run">The run, from this builder's last <see cref="Build"/>.</param>
    /// <returns>The bytes, valid until the next <see cref="Build"/>.</returns>
    public ReadOnlySpan<byte> Value(in Run run) => _utf8.AsSpan(run.ByteStart, run.ByteCount);

    /// <summary>
    /// Returns the UTF-8 length of each character of a run, AccessKit's <c>character_lengths</c>.
    /// </summary>
    /// <param name="run">The run, from this builder's last <see cref="Build"/>.</param>
    /// <returns>One length for each character, valid until the next <see cref="Build"/>.</returns>
    public ReadOnlySpan<byte> CharacterLengths(in Run run) => _lengths.AsSpan(run.CharacterStart, run.CharacterCount);

    /// <summary>
    /// Returns the characters of a run at which a word starts, AccessKit's <c>word_starts</c>.
    /// </summary>
    /// <param name="run">The run, from this builder's last <see cref="Build"/>.</param>
    /// <returns>The characters' indices in the run, in order, valid until the next <see cref="Build"/>.</returns>
    public ReadOnlySpan<byte> WordStarts(in Run run) => _words.AsSpan(run.WordStart, run.WordCount);

    /// <summary>
    /// Makes the runs of a text.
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
        _lengthCount = 0;
        _wordCount = 0;
        if (text.IsEmpty)
        {
            Add(new Run(0, 0, 0, 0, 0, 0, 0, 0, false));
            return;
        }

        if (lineStarts.IsEmpty || lineStarts[0] != 0)
        {
            throw new ArgumentException("The first line must start at 0.", nameof(lineStarts));
        }

        _offsetCount = 0;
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

        ReadOnlySpan<int> wordStarts = _wordOffsets.AsSpan(0, _offsetCount);
        int word = 0;
        for (int line = 0; line < lineStarts.Length; line++)
        {
            int start = lineStarts[line];
            int end = line + 1 < lineStarts.Length ? lineStarts[line + 1] : text.Length;
            if (end <= start || end > text.Length)
            {
                throw new ArgumentException("The line starts must rise and stay inside the text.", nameof(lineStarts));
            }

            word = AddLine(text, start, end, wordStarts, word);
        }
    }

    /// <summary>
    /// Finds the run and the character in it of a place in the text: the caret's place, or an end of the selection.
    /// </summary>
    /// <param name="text">The text the runs were made from.</param>
    /// <param name="offset">The place, in UTF-16 code units, at a character's start or the text's end.</param>
    /// <returns>
    /// The run's index and the character's index in it. A place at a run's start is in that run; the text's end is after the last
    /// character of the last run.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is outside the text the runs were made from.</exception>
    public (int Run, int Character) Locate(ReadOnlySpan<char> text, int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, text.Length);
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
        int character = 0;
        int position = run.Start;
        while (position < offset && position < run.End)
        {
            int next = Math.Min(Graphemes.NextBoundary(text, position), run.End);
            character += Pieces(text[position..next]);
            position = next;
        }

        return (low, character);
    }

    private int AddLine(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<int> wordStarts, int word)
    {
        int runStart = start;
        int position = start;
        int characters = 0;
        int byteStart = _utf8Count;
        int characterStart = _lengthCount;
        int wordStart = _wordCount;
        while (position < end)
        {
            int next = Math.Min(Graphemes.NextBoundary(text, position), end);
            int pieces = Pieces(text[position..next]);
            if (characters > 0 && characters + pieces > MaxCharacters)
            {
                Add(
                    new Run(
                        runStart,
                        position,
                        byteStart,
                        _utf8Count - byteStart,
                        characterStart,
                        characters,
                        wordStart,
                        _wordCount - wordStart,
                        true
                    )
                );
                runStart = position;
                characters = 0;
                byteStart = _utf8Count;
                characterStart = _lengthCount;
                wordStart = _wordCount;
            }

            while (word < wordStarts.Length && wordStarts[word] < position)
            {
                word++;
            }

            if (word < wordStarts.Length && wordStarts[word] == position)
            {
                Push(ref _words, ref _wordCount, (byte)characters);
                word++;
            }

            AddCharacter(text[position..next]);
            characters += pieces;
            position = next;
        }

        Add(new Run(runStart, end, byteStart, _utf8Count - byteStart, characterStart, characters, wordStart, _wordCount - wordStart, false));
        return word;
    }

    // A character of more than 255 bytes (a cluster of many combining marks) is split at its code points, each counted as a
    // character, so that each length fits in a byte (proposal, waiting for the owner, PR #1596).
    private void AddCharacter(ReadOnlySpan<char> cluster)
    {
        int bytes = Encoding.UTF8.GetByteCount(cluster);
        if (bytes <= MaxCharacters)
        {
            Write(cluster, bytes);
            Push(ref _lengths, ref _lengthCount, (byte)bytes);
            return;
        }

        int index = 0;
        while (index < cluster.Length)
        {
            int length = char.IsHighSurrogate(cluster[index]) && index + 1 < cluster.Length ? 2 : 1;
            ReadOnlySpan<char> point = cluster.Slice(index, length);
            int pointBytes = Encoding.UTF8.GetByteCount(point);
            Write(point, pointBytes);
            Push(ref _lengths, ref _lengthCount, (byte)pointBytes);
            index += length;
        }
    }

    // The characters a cluster counts as: 1, or its code points when it takes more than 255 bytes (AddCharacter).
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

    private void Write(ReadOnlySpan<char> chars, int bytes)
    {
        Grow(ref _utf8, _utf8Count + bytes);
        _utf8Count += Encoding.UTF8.GetBytes(chars, _utf8.AsSpan(_utf8Count));
    }

    private void Add(Run run)
    {
        Grow(ref _runs, Count + 1);
        _runs[Count++] = run;
    }

    private static void Push(ref byte[] buffer, ref int count, byte value)
    {
        Grow(ref buffer, count + 1);
        buffer[count++] = value;
    }

    private static void Grow<T>(ref T[] buffer, int needed)
    {
        if (needed > buffer.Length)
        {
            Array.Resize(ref buffer, Math.Max(needed, buffer.Length * 2));
        }
    }

    /// <summary>
    /// A run: its part of the text, and where its value, lengths, and word starts are in the builder's buffers.
    /// </summary>
    /// <param name="Start">Where the run starts in the text, in UTF-16 code units.</param>
    /// <param name="End">Where it ends.</param>
    /// <param name="ByteStart">Where its value starts in the UTF-8 buffer.</param>
    /// <param name="ByteCount">Its value's length in bytes.</param>
    /// <param name="CharacterStart">Where its lengths start in the lengths buffer.</param>
    /// <param name="CharacterCount">Its number of characters.</param>
    /// <param name="WordStart">Where its word starts start in the words buffer.</param>
    /// <param name="WordCount">Its number of word starts.</param>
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
        bool ContinuesOnNext
    );
}
