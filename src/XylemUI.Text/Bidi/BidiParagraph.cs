using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XylemUI.RecordTextSwitches.Text;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.Bidi;

/// <summary>
/// A run of a line whose characters have one embedding level, in the order it is drawn (UAX #9's rule L2).
/// </summary>
/// <param name="Start">The first code unit.</param>
/// <param name="Length">The number of code units.</param>
/// <param name="Level">The embedding level; an odd one is drawn right to left.</param>
internal readonly record struct BidiRun(int Start, int Length, byte Level)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "BidiRun";
        }

        var text = RecordText.Begin("BidiRun");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The Unicode Bidirectional Algorithm (UAX #9) for one paragraph at a time: the embedding levels of its code units, and the order
/// the runs of a line are drawn in. Written from the annex alone. The arrays are kept and reused, so a steady state allocates
/// nothing, and every step takes time linear in the text.
/// </summary>
internal sealed class BidiParagraph
{
    private const int MaxDepth = 125;
    private const int MaxOpeners = 63;
    private const byte NoOverride = 0xFF;
    private const int Unmatched = int.MaxValue;
    private const int MatchedPdi = -1;
    private const byte JoinedSeparator = (byte)BidiClass.WS | 0x80;

    private const uint Explicit =
        (1u << (int)BidiClass.LRE)
        | (1u << (int)BidiClass.RLE)
        | (1u << (int)BidiClass.LRO)
        | (1u << (int)BidiClass.RLO)
        | (1u << (int)BidiClass.PDF)
        | (1u << (int)BidiClass.LRI)
        | (1u << (int)BidiClass.RLI)
        | (1u << (int)BidiClass.FSI)
        | (1u << (int)BidiClass.PDI);

    private const uint Rtl = (1u << (int)BidiClass.R) | (1u << (int)BidiClass.AL) | (1u << (int)BidiClass.AN);

    // By code unit: the class with its bracket bits, and the level the algorithm gives.
    private byte[] _classes = [];
    private byte[] _levels = [];

    // By character left after rule X9: its type, its explicit level, its place in the text, and what an isolate initiator or a PDI
    // is matched with.
    private byte[] _types = [];
    private byte[] _explicit = [];
    private int[] _places = [];
    private int[] _links = [];

    // An isolating run sequence of more than one level run, put together.
    private byte[] _joinedTypes = [];
    private int[] _joinedPlaces = [];

    // By an opening bracket's index in its sequence: the index of its closing one, and two bits for the strong types between them.
    private uint[] _pairs = [];
    private BidiRun[] _runs = [];
    private int _length;
    private uint _seen;

    /// <summary>
    /// Gets the paragraph's embedding level: 0 left to right, 1 right to left.
    /// </summary>
    public byte Level { get; private set; }

    /// <summary>
    /// Gets the level of each code unit of the paragraph, before rule L1's change at the ends of its lines, which
    /// <see cref="LineRuns"/> makes.
    /// </summary>
    public ReadOnlySpan<byte> Levels => _levels.AsSpan(0, _length);

    /// <summary>
    /// Returns whether a text can have a character drawn right to left in a paragraph that runs left to right: false for a text
    /// with no character of a right-to-left script and no formatting character that turns text around. Most texts end here.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether the algorithm has to run.</returns>
    public static bool CanTurn(ReadOnlySpan<char> text)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i + Vector128<ushort>.Count <= text.Length; i += Vector128<ushort>.Count)
            {
                Vector128<ushort> units = Vector128.Create(MemoryMarshal.Cast<char, ushort>(text[i..]));

                // Below U+0590 and in the CJK ranges, most text is turned down by two comparisons.
                Vector128<ushort> low = Vector128.LessThanOrEqual(
                    units - Vector128.Create((ushort)0x0590),
                    Vector128.Create((ushort)(0x08FF - 0x0590))
                );
                Vector128<ushort> marks = Vector128.LessThanOrEqual(
                    units - Vector128.Create((ushort)0x200F),
                    Vector128.Create((ushort)(0x2067 - 0x200F))
                );
                Vector128<ushort> high = Vector128.GreaterThanOrEqual(units, Vector128.Create((ushort)0xD802));
                if ((low | marks | high) != Vector128<ushort>.Zero && AnyTurns(text.Slice(i, Vector128<ushort>.Count)))
                {
                    return true;
                }
            }
        }

        return AnyTurns(text[i..]);
    }

    /// <summary>
    /// Returns the direction the paragraph's first strong character gives it (rules P2 and P3).
    /// </summary>
    /// <param name="text">The paragraph.</param>
    /// <returns>0 left to right, 1 right to left, and -1 when no character outside an isolate is strong.</returns>
    public static int FirstStrong(ReadOnlySpan<char> text)
    {
        int isolates = 0;
        for (int i = 0; i < text.Length; )
        {
            var type = (BidiClass)(BidiData.Of(UnicodeData.CodePointAt(text, i, out int length)) & BidiData.ClassMask);
            i += length;
            switch (type)
            {
                case BidiClass.L when isolates == 0:
                    return 0;
                case BidiClass.R or BidiClass.AL when isolates == 0:
                    return 1;
                case BidiClass.LRI or BidiClass.RLI or BidiClass.FSI:
                    isolates++;
                    break;
                case BidiClass.PDI when isolates > 0:
                    isolates--;
                    break;
                default:
                    break;
            }
        }

        return -1;
    }

    /// <summary>
    /// Finds the embedding levels of a paragraph (rules X1 to I2, and L1 for its separators).
    /// </summary>
    /// <param name="text">The paragraph, a paragraph separator at its end at most.</param>
    /// <param name="level">The paragraph's embedding level, 0 or 1.</param>
    /// <param name="joined">Whether the text is paragraphs shown on one line, as one paragraph (design §4.13): a separator is a space
    /// that ends the embeddings, overrides, and isolates open before it.</param>
    public void Resolve(ReadOnlySpan<char> text, int level, bool joined = false)
    {
        Debug.Assert(level is 0 or 1, "A paragraph's level is 0 or 1.");
        Level = (byte)level;
        _length = text.Length;
        Ensure(text.Length);
        _seen = Classify(text);
        if (joined && (_seen & (1u << (int)BidiClass.B)) != 0)
        {
            JoinParagraphs();
        }

        // Every character is on the paragraph's level: nothing is right to left, and nothing opens a level.
        if (level == 0 && (_seen & (Rtl | Explicit)) == 0)
        {
            _levels.AsSpan(0, text.Length).Clear();
            return;
        }

        if ((_seen & (Explicit | (1u << (int)BidiClass.BN))) == 0)
        {
            // One level run, which is the text itself: its types are worked on in place.
            Span<byte> types = _types.AsSpan(0, text.Length);
            ReadOnlySpan<byte> classes = _classes.AsSpan(0, text.Length);
            for (int i = 0; i < types.Length; i++)
            {
                types[i] = (byte)(classes[i] & BidiData.ClassMask);
            }

            BidiClass side = SideOf(level);
            ResolveSequence(text, types, default, (byte)level, side, side);
        }
        else
        {
            ResolveRuns(text, ExplicitLevels());
        }

        if ((_seen & ((1u << (int)BidiClass.S) | (1u << (int)BidiClass.B))) != 0)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if ((BidiClass)(_classes[i] & BidiData.ClassMask) is BidiClass.S or BidiClass.B)
                {
                    _levels[i] = Level;
                    ResetSpaces(_levels.AsSpan(0, i), 0);
                }
            }
        }
    }

    /// <summary>
    /// Returns the runs of a line of the paragraph from left to right (rules L1 and L2). The span is valid until the next call.
    /// </summary>
    /// <param name="start">The line's first code unit.</param>
    /// <param name="end">The end of the line.</param>
    /// <returns>The runs in the order they are drawn.</returns>
    public ReadOnlySpan<BidiRun> LineRuns(int start, int end)
    {
        if (start >= end)
        {
            return default;
        }

        // The spaces at the line's end go to the paragraph's level (rule L1).
        int spaces = end;
        while (spaces > start && IsSpaceForL1(_classes[spaces - 1]))
        {
            spaces--;
        }

        int count = 0;
        byte highest = 0;
        byte lowestOdd = byte.MaxValue;
        for (int i = start; i < end; )
        {
            byte level = i < spaces ? _levels[i] : Level;
            int next = i + 1;
            while (next < end && (next < spaces ? _levels[next] : Level) == level)
            {
                next++;
            }

            if (count == _runs.Length)
            {
                Array.Resize(ref _runs, Math.Max(8, count * 2));
            }

            _runs[count++] = new BidiRun(i, next - i, level);
            highest = Math.Max(highest, level);
            if ((level & 1) != 0)
            {
                lowestOdd = Math.Min(lowestOdd, level);
            }

            i = next;
        }

        Span<BidiRun> line = _runs.AsSpan(0, count);
        Reorder(line, highest, lowestOdd);
        return line;
    }

    /// <summary>
    /// Puts the runs of a line in the order they are drawn, from left to right (rule L2).
    /// </summary>
    /// <param name="runs">The runs in the order of the text.</param>
    /// <param name="highest">The highest level of them.</param>
    /// <param name="lowestOdd">The lowest odd level of them; above <paramref name="highest"/> when they have none.</param>
    public static void Reorder(Span<BidiRun> runs, byte highest, byte lowestOdd)
    {
        for (int level = highest; level >= lowestOdd; level--)
        {
            for (int i = 0; i < runs.Length; i++)
            {
                if (runs[i].Level < level)
                {
                    continue;
                }

                int next = i + 1;
                while (next < runs.Length && runs[next].Level >= level)
                {
                    next++;
                }

                runs[i..next].Reverse();
                i = next;
            }
        }
    }

    /// <summary>
    /// Returns whether a character goes to the paragraph's level at the end of a line (rule L1): white space, a separator, or a
    /// formatting character.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool HangsAtLineEnd(char character) =>
        (BidiClass)(BidiData.Of(character) & BidiData.ClassMask) is BidiClass.WS or BidiClass.S or BidiClass.B or >= BidiClass.LRI;

    private static bool AnyTurns(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case >= '\u0590' and <= '\u08FF':
                case '\u200F' or '\u202B' or '\u202E' or '\u2067':
                case >= '\uFB1D' and <= '\uFDFF':
                case >= '\uFE70' and <= '\uFEFE':
                    return true;

                // The high surrogates of U+10800 to U+10FFF and of U+1E800 to U+1EFFF.
                case '\uD802'
                or '\uD803'
                or '\uD83A'
                or '\uD83B':
                    return true;
                default:
                    break;
            }
        }

        return false;
    }

    private static BidiClass SideOf(int level) => (level & 1) == 0 ? BidiClass.L : BidiClass.R;

    // Rule L1's spaces: white space, the isolates' formatting characters, and those rule X9 takes out.
    private static bool IsSpaceForL1(byte value) => (BidiClass)(value & BidiData.ClassMask) is BidiClass.WS or >= BidiClass.LRI;

    // Puts the spaces at the end of a part of the levels, which starts at `start` of the text, on the paragraph's level.
    private void ResetSpaces(Span<byte> levels, int start)
    {
        for (int i = levels.Length - 1; i >= 0 && IsSpaceForL1(_classes[start + i]); i--)
        {
            levels[i] = Level;
        }
    }

    // The class of each code unit. Both halves of a surrogate pair have the pair's: no character outside the Basic Multilingual
    // Plane is a separator of numbers or a bracket (tools/UnicodeTableGen checks it), the only classes that count characters.
    // Returns the classes the text has, a bit for each; bit 31 for a bracket.
    private uint Classify(ReadOnlySpan<char> text)
    {
        Span<byte> classes = _classes.AsSpan(0, text.Length);
        uint seen = 0;
        for (int i = 0; i < classes.Length; i++)
        {
            char c = text[i];
            if (char.IsSurrogate(c))
            {
                byte pair = BidiData.Of(UnicodeData.CodePointAt(text, i, out int length));
                classes[i] = pair;
                seen |= 1u << (pair & BidiData.ClassMask);
                if (length == 2)
                {
                    classes[++i] = pair;
                }

                continue;
            }

            byte value = BidiData.Of(c);
            classes[i] = value;
            seen |= (1u << (value & BidiData.ClassMask)) | ((value & BidiData.BracketMask) != 0 ? 1u << 31 : 0);
        }

        return seen;
    }

    // A separator of joined paragraphs is a space, marked for rule X8.
    private void JoinParagraphs()
    {
        foreach (ref byte value in _classes.AsSpan(0, _length))
        {
            if ((BidiClass)(value & BidiData.ClassMask) == BidiClass.B)
            {
                value = JoinedSeparator;
            }
        }

        _seen = (_seen & ~(1u << (int)BidiClass.B)) | (1u << (int)BidiClass.WS);
    }

    // Rule X5c for every FSI in one walk: an FSI becomes the RLI or the LRI that the first strong character of its isolate makes it.
    // The nested isolates are walked once, whatever their depth.
    private void DecideFirstStrongIsolates()
    {
        int open = 0;
        for (int i = 0; i < _length; i++)
        {
            if (_classes[i] == JoinedSeparator)
            {
                open = 0;
            }

            switch ((BidiClass)(_classes[i] & BidiData.ClassMask))
            {
                case BidiClass.FSI:
                    _classes[i] = (byte)BidiClass.LRI;
                    _links[open++] = i;
                    break;
                case BidiClass.LRI or BidiClass.RLI:
                    _links[open++] = -1;
                    break;
                case BidiClass.PDI when open > 0:
                    open--;
                    break;
                case BidiClass.L when open > 0:
                    _links[open - 1] = -1;
                    break;
                case BidiClass.R or BidiClass.AL when open > 0:
                    if (_links[open - 1] >= 0)
                    {
                        _classes[_links[open - 1]] = (byte)BidiClass.RLI;
                        _links[open - 1] = -1;
                    }

                    break;
                case BidiClass.B:
                    open = 0;
                    break;
                default:
                    break;
            }
        }
    }

    // Rules X1 to X9: the explicit level of each character, those of embeddings and BN taken out. Returns how many are left.
    private int ExplicitLevels()
    {
        if ((_seen & (1u << (int)BidiClass.FSI)) != 0)
        {
            DecideFirstStrongIsolates();
        }

        Span<byte> levels = stackalloc byte[MaxDepth + 2];
        Span<byte> overrides = stackalloc byte[MaxDepth + 2];
        Span<bool> isolates = stackalloc bool[MaxDepth + 2];
        Span<int> initiators = stackalloc int[MaxDepth + 2];
        int top = 0;
        levels[0] = Level;
        overrides[0] = NoOverride;
        isolates[0] = false;
        int overflowIsolates = 0;
        int overflowEmbeddings = 0;
        int validIsolates = 0;
        int count = 0;
        for (int i = 0; i < _length; i++)
        {
            var type = (BidiClass)(_classes[i] & BidiData.ClassMask);
            if (_classes[i] == JoinedSeparator)
            {
                top = 0;
                overflowIsolates = 0;
                overflowEmbeddings = 0;
                validIsolates = 0;
            }

            switch (type)
            {
                case BidiClass.LRE or BidiClass.RLE or BidiClass.LRO or BidiClass.RLO:
                {
                    int next = NextLevel(levels[top], type is BidiClass.RLE or BidiClass.RLO);
                    if (next <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                    {
                        top++;
                        levels[top] = (byte)next;
                        overrides[top] = type switch
                        {
                            BidiClass.LRO => (byte)BidiClass.L,
                            BidiClass.RLO => (byte)BidiClass.R,
                            _ => NoOverride,
                        };
                        isolates[top] = false;
                    }
                    else if (overflowIsolates == 0)
                    {
                        overflowEmbeddings++;
                    }

                    continue;
                }

                case BidiClass.PDF:
                    if (overflowIsolates > 0)
                    {
                        continue;
                    }

                    if (overflowEmbeddings > 0)
                    {
                        overflowEmbeddings--;
                    }
                    else if (top > 0 && !isolates[top])
                    {
                        top--;
                    }

                    continue;
                case BidiClass.BN:
                    continue;
                case BidiClass.LRI or BidiClass.RLI:
                {
                    Put(count, i, type, levels[top], overrides[top], Unmatched);
                    int next = NextLevel(levels[top], type == BidiClass.RLI);
                    if (next <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                    {
                        initiators[validIsolates++] = count;
                        top++;
                        levels[top] = (byte)next;
                        overrides[top] = NoOverride;
                        isolates[top] = true;
                    }
                    else
                    {
                        overflowIsolates++;
                    }

                    count++;
                    continue;
                }

                case BidiClass.PDI:
                {
                    int link = 0;
                    if (overflowIsolates > 0)
                    {
                        overflowIsolates--;
                    }
                    else if (validIsolates > 0)
                    {
                        overflowEmbeddings = 0;
                        while (!isolates[top])
                        {
                            top--;
                        }

                        top--;
                        _links[initiators[--validIsolates]] = count;
                        link = MatchedPdi;
                    }

                    Put(count++, i, type, levels[top], overrides[top], link);
                    continue;
                }

                case BidiClass.B:
                    // A paragraph separator ends every embedding, override, and isolate (rule X8).
                    top = 0;
                    overflowIsolates = 0;
                    overflowEmbeddings = 0;
                    validIsolates = 0;
                    Put(count++, i, type, Level, NoOverride, 0);
                    continue;
                default:
                    Put(count++, i, type, levels[top], overrides[top], 0);
                    continue;
            }
        }

        return count;
    }

    private static int NextLevel(int level, bool rightToLeft) => rightToLeft ? (level + 1) | 1 : (level + 2) & ~1;

    private void Put(int index, int place, BidiClass type, byte level, byte forced, int link)
    {
        _types[index] = forced == NoOverride ? (byte)type : forced;
        _explicit[index] = level;
        _places[index] = place;
        _links[index] = link;
    }

    // Rule X10: each isolating run sequence, its start and end taken from the levels beside it, and then the levels of the characters
    // rule X9 took out, each that of the character before it.
    private void ResolveRuns(ReadOnlySpan<char> text, int count)
    {
        Span<byte> levels = _levels.AsSpan(0, text.Length);
        levels.Fill(byte.MaxValue);
        for (int start = 0; start < count; )
        {
            int end = RunEnd(start, count);
            if (_links[start] == MatchedPdi)
            {
                // It goes on the sequence of its initiator, which came before it.
                start = end;
                continue;
            }

            byte level = _explicit[start];
            BidiClass sos = SideOf(Math.Max(level, start > 0 ? _explicit[start - 1] : Level));
            int last = end;
            if (_links[last - 1] is > 0 and < Unmatched)
            {
                int joined = 0;
                int from = start;
                while (true)
                {
                    int length = last - from;
                    _types.AsSpan(from, length).CopyTo(_joinedTypes.AsSpan(joined));
                    _places.AsSpan(from, length).CopyTo(_joinedPlaces.AsSpan(joined));
                    joined += length;
                    int link = _links[last - 1];
                    if (link is <= 0 or Unmatched)
                    {
                        break;
                    }

                    from = link;
                    last = RunEnd(from, count);
                }

                ResolveSequence(text, _joinedTypes.AsSpan(0, joined), _joinedPlaces.AsSpan(0, joined), level, sos, SideAfter(last, count, level));
            }
            else
            {
                ResolveSequence(
                    text,
                    _types.AsSpan(start, end - start),
                    _places.AsSpan(start, end - start),
                    level,
                    sos,
                    SideAfter(last, count, level)
                );
            }

            start = end;
        }

        byte before = Level;
        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i] == byte.MaxValue)
            {
                levels[i] = before;
            }

            before = levels[i];
        }
    }

    private int RunEnd(int start, int count)
    {
        byte level = _explicit[start];
        int end = start + 1;
        while (end < count && _explicit[end] == level)
        {
            end++;
        }

        return end;
    }

    private BidiClass SideAfter(int last, int count, byte level) =>
        SideOf(Math.Max(level, last < count && _links[last - 1] != Unmatched ? _explicit[last] : Level));

    // Rules W1 to I2 for one isolating run sequence. `places` are its characters' places in the text; empty when they are the same.
    private void ResolveSequence(ReadOnlySpan<char> text, Span<byte> types, ReadOnlySpan<int> places, byte level, BidiClass sos, BidiClass eos)
    {
        ResolveWeak(types, sos);
        if ((_seen & (1u << 31)) != 0)
        {
            ResolveBrackets(text, types, places, level, sos);
        }

        // Rules N1, N2, I1, and I2.
        BidiClass side = SideOf(level);
        byte toLeft = (byte)(level + ((level & 1) == 0 ? 0 : 1));
        byte toRight = (byte)(level + ((level & 1) == 0 ? 1 : 0));
        byte toNumber = (byte)(level + ((level & 1) == 0 ? 2 : 1));
        BidiClass before = sos;
        for (int i = 0; i < types.Length; )
        {
            var type = (BidiClass)types[i];
            if (type < BidiClass.NSM)
            {
                _levels[places.IsEmpty ? i : places[i]] = type switch
                {
                    BidiClass.L => toLeft,
                    BidiClass.R => toRight,
                    _ => toNumber,
                };
                before = type == BidiClass.L ? BidiClass.L : BidiClass.R;
                i++;
                continue;
            }

            int end = i + 1;
            while (end < types.Length && (BidiClass)types[end] >= BidiClass.NSM)
            {
                end++;
            }

            BidiClass after =
                end == types.Length ? eos
                : (BidiClass)types[end] == BidiClass.L ? BidiClass.L
                : BidiClass.R;
            byte own = (before == after ? before : side) == BidiClass.L ? toLeft : toRight;
            if (places.IsEmpty)
            {
                _levels.AsSpan(i, end - i).Fill(own);
            }
            else
            {
                foreach (int place in places[i..end])
                {
                    _levels[place] = own;
                }
            }

            i = end;
        }
    }

    // Rules W1 to W7. The first walk does W1 to W3, the second W4 to W7. A character both leave neutral has a type from NSM up.
    private static void ResolveWeak(Span<byte> types, BidiClass sos)
    {
        BidiClass before = sos;
        bool arabic = false;
        for (int i = 0; i < types.Length; i++)
        {
            var type = (BidiClass)types[i];
            if (type == BidiClass.NSM)
            {
                type = before is BidiClass.LRI or BidiClass.RLI or BidiClass.PDI ? BidiClass.ON : before;
            }

            before = type;
            switch (type)
            {
                case BidiClass.L or BidiClass.R:
                    arabic = false;
                    break;
                case BidiClass.AL:
                    arabic = true;
                    type = BidiClass.R;
                    break;
                case BidiClass.EN when arabic:
                    type = BidiClass.AN;
                    break;
                default:
                    break;
            }

            types[i] = (byte)type;
        }

        bool latin = sos == BidiClass.L;

        // The type before the current one as rule W4 reads it, before W5 and W7 change it.
        BidiClass previous = BidiClass.ON;
        for (int i = 0; i < types.Length; i++)
        {
            var type = (BidiClass)types[i];
            switch (type)
            {
                case BidiClass.L or BidiClass.R:
                    latin = type == BidiClass.L;
                    break;
                case BidiClass.EN when latin:
                    types[i] = (byte)BidiClass.L;
                    break;
                case BidiClass.ES or BidiClass.CS:
                    // W4: one separator between two numbers of a kind; W6 for the others.
                    BidiClass next = i + 1 < types.Length ? (BidiClass)types[i + 1] : BidiClass.ON;
                    if (next != previous || (next != BidiClass.EN && (next != BidiClass.AN || type != BidiClass.CS)))
                    {
                        type = BidiClass.ON;
                    }
                    else
                    {
                        type = next;
                    }

                    types[i] = (byte)(type == BidiClass.EN && latin ? BidiClass.L : type);
                    break;
                case BidiClass.ET:
                {
                    // W5: a sequence of terminators beside a European number; W6 for the others.
                    int end = i + 1;
                    while (end < types.Length && (BidiClass)types[end] == BidiClass.ET)
                    {
                        end++;
                    }

                    bool number = previous == BidiClass.EN || (end < types.Length && (BidiClass)types[end] == BidiClass.EN);
                    BidiClass own =
                        !number ? BidiClass.ON
                        : latin ? BidiClass.L
                        : BidiClass.EN;
                    types[i..end].Fill((byte)own);
                    i = end - 1;
                    break;
                }

                default:
                    break;
            }

            previous = type;
        }
    }

    // Rules BD16 and N0. A pair's strong types are gathered while its brackets are matched, so the text inside nested pairs is read
    // once and not once for each pair around it.
    private void ResolveBrackets(ReadOnlySpan<char> text, Span<byte> types, ReadOnlySpan<int> places, byte level, BidiClass sos)
    {
        const uint LeftInside = 1;
        const uint RightInside = 2;
        Span<char> closers = stackalloc char[MaxOpeners];
        Span<int> openers = stackalloc int[MaxOpeners];
        Span<uint> inside = stackalloc uint[MaxOpeners];
        int depth = 0;
        bool any = false;
        for (int i = 0; i < types.Length; i++)
        {
            var type = (BidiClass)types[i];
            if (type < BidiClass.NSM)
            {
                if (depth > 0)
                {
                    inside[depth - 1] |= type == BidiClass.L ? LeftInside : RightInside;
                }

                continue;
            }

            if (type != BidiClass.ON)
            {
                continue;
            }

            int place = places.IsEmpty ? i : places[i];
            int bracket = _classes[place] & BidiData.BracketMask;
            if (bracket == BidiData.Opener)
            {
                if (depth == MaxOpeners)
                {
                    return;
                }

                _pairs[i] = 0;
                closers[depth] = BidiData.CloserOf(text[place]);
                openers[depth] = i;
                inside[depth++] = 0;
            }
            else if (bracket == BidiData.Closer)
            {
                char closer = BidiData.Canonical(text[place]);
                int found = depth - 1;
                while (found >= 0 && closers[found] != closer)
                {
                    found--;
                }

                if (found < 0)
                {
                    continue;
                }

                uint strong = 0;
                for (int k = found; k < depth; k++)
                {
                    strong |= inside[k];
                }

                _pairs[openers[found]] = ((uint)i << 2) | strong;
                any = true;
                depth = found;
                if (depth > 0)
                {
                    inside[depth - 1] |= strong;
                }
            }
        }

        if (!any)
        {
            return;
        }

        BidiClass side = SideOf(level);
        uint sideInside = side == BidiClass.L ? LeftInside : RightInside;
        BidiClass before = sos;
        for (int i = 0; i < types.Length; i++)
        {
            var type = (BidiClass)types[i];
            if (type == BidiClass.ON && (_classes[places.IsEmpty ? i : places[i]] & BidiData.BracketMask) == BidiData.Opener)
            {
                uint pair = _pairs[i];
                uint strong = pair & (LeftInside | RightInside);
                if (strong != 0)
                {
                    // One of the paragraph's side inside wins; with only the other side inside, the text before decides.
                    type = (strong & sideInside) != 0 ? side : before;
                    SetBracket(types, places, i, type);
                    SetBracket(types, places, (int)(pair >> 2), type);
                }
            }

            if (type < BidiClass.NSM)
            {
                before = type == BidiClass.L ? BidiClass.L : BidiClass.R;
            }
        }
    }

    // Gives a bracket its side, and the marks on it, which rule W1 had given the bracket's own type.
    private void SetBracket(Span<byte> types, ReadOnlySpan<int> places, int index, BidiClass side)
    {
        types[index] = (byte)side;
        for (int i = index + 1; i < types.Length && (BidiClass)types[i] == BidiClass.ON; i++)
        {
            if ((BidiClass)(_classes[places.IsEmpty ? i : places[i]] & BidiData.ClassMask) != BidiClass.NSM)
            {
                break;
            }

            types[i] = (byte)side;
        }
    }

    private void Ensure(int length)
    {
        if (_classes.Length >= length)
        {
            return;
        }

        int size = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(length, 64));
        _classes = new byte[size];
        _levels = new byte[size];
        _types = new byte[size];
        _explicit = new byte[size];
        _places = new int[size];
        _links = new int[size];
        _joinedTypes = new byte[size];
        _joinedPlaces = new int[size];
        _pairs = new uint[size];
    }
}
