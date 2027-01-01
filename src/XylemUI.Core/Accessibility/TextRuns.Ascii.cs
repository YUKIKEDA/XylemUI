using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace XylemUI;

/// <content>
/// What makes the runs of a very long line in a frame (design §4.4.1, "Very long lines"): printable ASCII taken many characters at a
/// time, the same runs as the rules of clusters give one by one; and the hash of a run.
/// </content>
internal sealed partial class TextRuns
{
    // Odd, with its bits spread: 2^64 over the golden ratio.
    private const ulong Mixer = 0x9E3779B97F4A7C15;

    // Not IndexOfAnyExceptInRange: a Debug build compiles its copy for char without optimizing it, and the copy allocates at each call.
    private static readonly SearchValues<char> Printable = SearchValues.Create(
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~"
    );

    // How many characters at the start of a text are printable ASCII, each a cluster of its own whatever follows: not the last of them
    // before a character that is not ASCII, which may be a mark on it.
    private static int AsciiAhead(ReadOnlySpan<char> text)
    {
        int length = text.IndexOfAnyExcept(Printable);
        return length < 0 ? text.Length
            : length == 0 || char.IsAscii(text[length]) ? length
            : length - 1;
    }

    // Adds the characters AsciiAhead counted, cutting the run where it is full, and the word starts at them. Returns the next word.
    private int AddAscii(ReadOnlySpan<char> text, int offset, ReadOnlySpan<int> wordStarts, int word)
    {
        while (!text.IsEmpty)
        {
            if (_characterCount - _runCharacters == MaxCharacters)
            {
                EndRun(offset, continues: true);
            }

            int count = Math.Min(text.Length, MaxCharacters - (_characterCount - _runCharacters));
            while (word < wordStarts.Length && wordStarts[word] < offset)
            {
                word++;
            }

            Grow(ref _words, _wordCount + count);
            for (; word < wordStarts.Length && wordStarts[word] < offset + count; word++)
            {
                _words[_wordCount++] = (byte)(_characterCount - _runCharacters + wordStarts[word] - offset);
            }

            Grow(ref _utf8, _utf8Count + count);
            _ = Ascii.FromUtf16(text[..count], _utf8.AsSpan(_utf8Count), out _);
            _utf8Count += count;
            int needed = _characterCount + count;
            Grow(ref _lengths, needed);
            Grow(ref _starts, needed);
            Grow(ref _positions, needed);
            Grow(ref _widths, needed);
            _lengths.AsSpan(_characterCount, count).Fill(1);
            _positions.AsSpan(_characterCount, count).Clear();
            _widths.AsSpan(_characterCount, count).Clear();
            Span<int> starts = _starts.AsSpan(_characterCount, count);
            for (int i = 0; i < starts.Length; i++)
            {
                starts[i] = offset - _runStart + i;
            }

            _characterCount = needed;
            text = text[count..];
            offset += count;
        }

        return word;
    }

    // Writes each value with the same number added.
    private static void AddTo<T>(ReadOnlySpan<T> values, T number, Span<T> into)
        where T : struct, INumber<T>
    {
        int done = 0;
        var added = new Vector<T>(number);
        for (; done <= values.Length - Vector<T>.Count; done += Vector<T>.Count)
        {
            (new Vector<T>(values[done..]) + added).CopyTo(into[done..]);
        }

        for (; done < values.Length; done++)
        {
            into[done] = values[done] + number;
        }
    }

    // A hash of what a run shows assistive technology but its box: its value, direction, lengths, and word starts, and its characters' places and
    // widths once it has them. Two runs with the same hash are taken for the same run, which keeps its node and its id.
    private int HashOf(in Run run)
    {
        ulong hash = Mix(Value(run), (run.ContinuesOnNext ? 1UL : 0UL) | (run.RightToLeft ? 2UL : 0UL));
        hash = Mix(CharacterLengths(run), hash);
        int content = Folded(Mix(WordStarts(run), hash));
        return run.Placed ? HashOfPlaces(run, content) : content;
    }

    // The same for a run given its places, from its hash without them.
    private int HashOfPlaces(in Run run, int content)
    {
        ulong hash = Mix(MemoryMarshal.AsBytes(CharacterPositions(run)), (uint)content);
        return Folded(Mix(MemoryMarshal.AsBytes(CharacterWidths(run)), hash));
    }

    // The same for a run of a line whose characters each reach to the next (ITextRunLines.PlaceCharacters): the places and the end tell
    // the widths too.
    private int HashOfLine(in Run run, int content, float end) =>
        Folded(Mix(MemoryMarshal.AsBytes(CharacterPositions(run)), ((ulong)BitConverter.SingleToUInt32Bits(end) << 32) | (uint)content));

    private static int Folded(ulong hash) => (int)(hash ^ (hash >> 32));

    // Four numbers of 64 bits at a time, in place of HashCode, which takes one of 32 bits: of a page of 40 lines of 10,000 characters,
    // the bytes hashed are about 4 MB.
    private static ulong Mix(ReadOnlySpan<byte> bytes, ulong seed)
    {
        ulong a = (seed ^ (ulong)bytes.Length) * Mixer;
        ulong b = a ^ 0x5555555555555555;
        ulong c = a + Mixer;
        ulong d = ~a;
        ReadOnlySpan<ulong> numbers = MemoryMarshal.Cast<byte, ulong>(bytes);
        bytes = bytes[(numbers.Length * sizeof(ulong))..];
        for (; numbers.Length >= 4; numbers = numbers[4..])
        {
            a = Mix(numbers[0], a);
            b = Mix(numbers[1], b);
            c = Mix(numbers[2], c);
            d = Mix(numbers[3], d);
        }

        foreach (ulong number in numbers)
        {
            a = Mix(number, a);
        }

        foreach (byte one in bytes)
        {
            a = Mix(one, a);
        }

        a = Mix(d, Mix(c, Mix(b, a)));
        return a ^ (a >> 29);
    }

    private static ulong Mix(ulong number, ulong into) => BitOperations.RotateLeft(into ^ number, 29) * Mixer;
}
