using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Text;
using XylemUI.Text.Unicode;
using static XylemUI.Text.Unicode.LineBreakClass;

namespace XylemUI.Text.LineBreak;

/// <summary>
/// A place where a line may end (UAX #14): before the character at <see cref="Position"/>, or at the end of the text.
/// </summary>
/// <param name="Position">The position, in UTF-16 code units, after the last character of the line.</param>
/// <param name="Mandatory">Whether the line must end here (rules LB3, LB4, LB5).</param>
internal readonly record struct LineBreakOpportunity(int Position, bool Mandatory)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LineBreakOpportunity";
        }

        var text = RecordText.Begin("LineBreakOpportunity");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Finds the line break opportunities of a text with the default rules of UAX #14 (Unicode 18.0.0; design §4.1, "Line breaking and
/// grapheme clusters"). Small kana (CJ) resolve to NS, as rule LB1 does by default (strict).
/// </summary>
/// <remarks>
/// The characters are first taken into units: a base character and the combining marks and ZWJs rule LB9 attaches to it, or a mark
/// rule LB10 makes a letter of. The rules LB4 to LB31 are then tried in order at each boundary between units, where some of them
/// read a few units before or after. The arrays are kept and grow only when a text needs more, so a steady state allocates
/// nothing; the opportunities are valid until the next call. An instance is not shared between threads: each thread that breaks
/// lines (the UI thread's measure functions, a glyph worker) keeps its own.
/// </remarks>
internal sealed class LineBreaker
{
    private const int DottedCircle = 0x25CC;
    private const char NoBreakSpace = '\u00A0';
    private const byte Pictographic = 1;
    private const byte EastAsian = 2;
    private const byte Dotted = 4;
    private const byte EndsWithZwj = 8;

    private int[] _starts = new int[64];
    private LineBreakClass[] _classes = new LineBreakClass[64];
    private CategoryOfInterest[] _categories = new CategoryOfInterest[64];
    private byte[] _flags = new byte[64];
    private LineBreakOpportunity[] _breaks = new LineBreakOpportunity[64];
    private bool[] _gaps = [];
    private int[] _dictionaryBreaks = [];
    private int _dictionaryBreakCount;
    private int _count;

    /// <summary>
    /// Gets a value indicating whether the text of the last <see cref="Find(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{int})"/> has two characters next to each other that may be a
    /// pair of punctuation marks whose space is trimmed (design §4.14, "費用"): both have a class other than "other", and not both
    /// are middle or narrow marks, which never pair. Which dots, colons, and quotes pair depends on the font, so they count here
    /// whatever their class in it. A text without such two characters, as most sentences with a comma and a full stop between words,
    /// pays nothing for the trimming. The walk that finds the opportunities reads it from the properties it reads anyway.
    /// </summary>
    public bool HasPunctuationPair { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the text of the last <see cref="Find(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{int})"/> has a character that may be a close mark in some font
    /// (design §4.14, "行の終わり"): a full-width close bracket, a dot, a colon, a semicolon, or a close quote. Only these may be halved
    /// at a line's end, so a text without one asks for no line's last mark. Read from the properties the walk reads anyway.
    /// </summary>
    public bool HasCloseMark { get; private set; }

    /// <summary>
    /// Returns the line break opportunities of a text, in order, the end of the text last.
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <returns>The opportunities; empty for an empty text. Valid until the next call.</returns>
    public ReadOnlySpan<LineBreakOpportunity> Find(ReadOnlySpan<char> text) => Find(text, default, default);

    /// <summary>
    /// Gets the word breaks that the dictionaries found inside the runs of Thai, Lao, Khmer, and Burmese of the text of the last
    /// <see cref="Find(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{int})"/>, in order (design §4.15). Valid until the next
    /// call.
    /// </summary>
    public ReadOnlySpan<int> WordBreaks => _dictionaryBreaks.AsSpan(0, _dictionaryBreakCount);

    /// <summary>
    /// Gets the number of runs of Thai, Lao, Khmer, and Burmese whose breaks the last call asked a dictionary for: the runs that
    /// were not the same as in the text before.
    /// </summary>
    public int RunsCut { get; private set; }

    /// <summary>
    /// Returns the line break opportunities of a text, as <see cref="Find(ReadOnlySpan{char})"/>, when the text is an edit of one
    /// whose dictionary breaks are known (design §4.15, "1 字打った時"): a run of Thai, Lao, Khmer, or Burmese that the edit left as
    /// it was, in the text's common start or common end, keeps its breaks, and only the other runs are cut.
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="previous">The text before the edit; empty when there is none.</param>
    /// <param name="previousBreaks">The <see cref="WordBreaks"/> of the text before the edit.</param>
    /// <returns>The opportunities; empty for an empty text. Valid until the next call.</returns>
    public ReadOnlySpan<LineBreakOpportunity> Find(ReadOnlySpan<char> text, ReadOnlySpan<char> previous, ReadOnlySpan<int> previousBreaks)
    {
        HasPunctuationPair = false;
        HasCloseMark = false;
        _dictionaryBreakCount = 0;
        RunsCut = 0;
        if (text.IsEmpty)
        {
            return default;
        }

        TakeUnits(text);
        int dictionaryBreaks = FindDictionaryBreaks(text, previous, previousBreaks);
        _dictionaryBreakCount = dictionaryBreaks;
        int nextDictionaryBreak = 0;
        int breaks = 0;
        int regional = 0;
        for (int i = 1; i < _count; i++)
        {
            regional = _classes[i - 1] == RI ? regional + 1 : 0;
            Decision decision = Decide(i, regional);

            // Between two characters of a run of Thai, Lao, Khmer, or Burmese, which the rules take as letters (AL, or CM for a
            // mark), the dictionary's word breaks are the opportunities (design §4.15).
            while (nextDictionaryBreak < dictionaryBreaks && _dictionaryBreaks[nextDictionaryBreak] < _starts[i])
            {
                nextDictionaryBreak++;
            }

            if (decision == Decision.None && nextDictionaryBreak < dictionaryBreaks && _dictionaryBreaks[nextDictionaryBreak] == _starts[i])
            {
                decision = Decision.Allowed;
            }

            if (decision != Decision.None)
            {
                if (breaks == _breaks.Length)
                {
                    Array.Resize(ref _breaks, breaks * 2);
                }

                _breaks[breaks++] = new LineBreakOpportunity(_starts[i], decision == Decision.Mandatory);
            }
        }

        if (breaks == _breaks.Length)
        {
            Array.Resize(ref _breaks, breaks * 2);
        }

        // LB3: always break at the end of the text.
        _breaks[breaks++] = new LineBreakOpportunity(text.Length, true);
        return _breaks.AsSpan(0, breaks);
    }

    /// <summary>
    /// Returns the places of a text that widen in a justified line (design §4.12, "Justified text"): after a word space (U+0020,
    /// U+00A0), and where a line may break next to a Japanese or Chinese character, a full-width one, or an emoji. A small kana and
    /// an iteration mark count as a kana there, though no line starts with one; the other characters no line starts with (the
    /// middle dot, the full-width colon, the wave dash) keep both their neighbors.
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <returns>For each code unit, whether the gap before it widens. Valid until the next call.</returns>
    public ReadOnlySpan<bool> FindGaps(ReadOnlySpan<char> text)
    {
        if (_gaps.Length < text.Length)
        {
            _gaps = new bool[Math.Max(text.Length, _gaps.Length * 2)];
        }

        Span<bool> gaps = _gaps.AsSpan(0, text.Length);
        gaps.Clear();
        TakeUnits(text, kanaBreaks: true);
        int regional = 0;
        for (int i = 1; i < _count; i++)
        {
            regional = _classes[i - 1] == RI ? regional + 1 : 0;
            gaps[_starts[i]] =
                _classes[i - 1] == SP
                || text[_starts[i - 1]] == NoBreakSpace
                || ((IsCjk(i - 1) || IsCjk(i)) && _classes[i - 1] != NS && Decide(i, regional) == Decision.Allowed);
        }

        return gaps;
    }

    // Whether a unit is a Japanese or Chinese character or mark, a full-width character, or an emoji. Hangul is spaced by words.
    private bool IsCjk(int unit) =>
        _classes[unit] is ID or EB or EM or RI || ((_flags[unit] & EastAsian) != 0 && _classes[unit] is not (H2 or H3 or JL or JV or JT));

    /// <summary>
    /// Returns whether a class of punctuation is one a font can make a close mark, which may be halved at a line's end.
    /// </summary>
    /// <param name="type">The class, before the font resolves it.</param>
    /// <returns><see langword="true"/> for a close bracket, a close quote, a dot, a colon, or a semicolon.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool MayClose(PunctuationClass type) =>
        type is PunctuationClass.Close or PunctuationClass.CloseQuote or PunctuationClass.Dot or PunctuationClass.Colon or PunctuationClass.Semicolon;

    // Whether two characters next to each other may be a trimmed pair, in some font (design §4.14, "詰める組"): every pair has an open
    // or a close mark, or a dot, a colon, or a quote, which a font may make one, and a neighbor of a class other than "other".
    private static bool MayPair(PunctuationClass last, PunctuationClass type) =>
        last != PunctuationClass.Other && type != PunctuationClass.Other && !(NeverTrims(last) && NeverTrims(type));

    private static bool NeverTrims(PunctuationClass type) =>
        type is PunctuationClass.Middle or PunctuationClass.OpenNarrow or PunctuationClass.CloseNarrow;

    // The iteration marks of kanji and kana, which UAX #14 keeps off a line's start as it does small kana (CJ).
    private static bool IsIterationMark(int codePoint) => codePoint is 0x3005 or 0x303B or 0x309D or 0x309E or 0x30FD or 0x30FE;

    private enum Decision : byte
    {
        None,
        Allowed,
        Mandatory,
    }

    // The word breaks of the runs of the languages whose words a dictionary finds (class SA, design §4.15), in order; their count.
    // A text without such a character pays one vectorized search.
    private int FindDictionaryBreaks(ReadOnlySpan<char> text, ReadOnlySpan<char> previous, ReadOnlySpan<int> previousBreaks)
    {
        // The start and the end that the edit left: a run that ends before the common start, or starts after the common end, has
        // the characters on both its sides as before, so it is the same run with the same breaks.
        int prefix = text.CommonPrefixLength(previous);
        int suffix = CommonSuffix(text[prefix..], previous[prefix..]);
        int shift = previous.Length - text.Length;
        int count = 0;
        int position = 0;
        while (position < text.Length)
        {
            int found = text[position..].IndexOfAny(WordDictionaries.Characters);
            if (found < 0)
            {
                break;
            }

            position += found;
            WordDictionary dictionary = WordDictionaries.Of(text[position]);
            int end = DictionaryBreaks.RunEnd(text, position, dictionary);
            if (end < prefix || (end == text.Length && prefix == text.Length && prefix == previous.Length))
            {
                Copy(previousBreaks, position, end, 0, ref count);
            }
            else if (position > text.Length - suffix)
            {
                Copy(previousBreaks, position + shift, end + shift, -shift, ref count);
            }
            else
            {
                DictionaryBreaks.Find(dictionary, text, position, end, ref _dictionaryBreaks, ref count);
                RunsCut++;
            }

            position = end;
        }

        return count;
    }

    // The number of characters at the ends of two texts that are the same.
    private static int CommonSuffix(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        int length = Math.Min(a.Length, b.Length);
        int same = 0;
        while (same < length && a[a.Length - 1 - same] == b[b.Length - 1 - same])
        {
            same++;
        }

        return same;
    }

    // Adds the breaks of the text before that are inside a run of it, moved by `shift`.
    private void Copy(ReadOnlySpan<int> breaks, int start, int end, int shift, ref int count)
    {
        int first = breaks.BinarySearch(start + 1);
        for (int k = first < 0 ? ~first : first; k < breaks.Length && breaks[k] < end; k++)
        {
            if (count == _dictionaryBreaks.Length)
            {
                Array.Resize(ref _dictionaryBreaks, Math.Max(16, count * 2));
            }

            _dictionaryBreaks[count++] = breaks[k] + shift;
        }
    }

    // The units of the text, with rules LB1, LB9, and LB10 applied. With kanaBreaks, a small kana and an iteration mark are taken as
    // the ideograph a kana is, for the gaps of a justified line.
    private void TakeUnits(ReadOnlySpan<char> text, bool kanaBreaks = false)
    {
        _count = 0;
        PunctuationClass last = PunctuationClass.Other;
        for (int position = 0; position < text.Length; )
        {
            int start = position;
            int codePoint = UnicodeData.CodePointAt(text, position, out int length);
            position += length;
            uint properties = UnicodeData.Properties(codePoint);
            PunctuationClass punctuation = UnicodeData.Punctuation(properties);
            HasPunctuationPair |= MayPair(last, punctuation);
            HasCloseMark |= MayClose(punctuation);
            last = punctuation;
            CategoryOfInterest category = UnicodeData.Category(properties);
            LineBreakClass original = UnicodeData.LineBreak(properties);
            LineBreakClass resolved = kanaBreaks && (original == CJ || IsIterationMark(codePoint)) ? ID : Resolve(original, category);
            if (resolved is CM or ZWJ)
            {
                // LB9: X (CM | ZWJ)* is X, for any X but BK, CR, LF, NL, SP, and ZW.
                if (_count > 0 && _classes[_count - 1] is not (BK or CR or LF or NL or SP or ZW))
                {
                    _flags[_count - 1] = (byte)((_flags[_count - 1] & ~EndsWithZwj) | (resolved == ZWJ ? EndsWithZwj : 0));
                    continue;
                }

                // LB10: a remaining CM or ZWJ has the properties of U+0041 A: AL, Lu, East_Asian_Width Na, not pictographic.
                Add(start, AL, CategoryOfInterest.Other, resolved == ZWJ ? EndsWithZwj : (byte)0);
                continue;
            }

            byte flags = (byte)(
                (UnicodeData.IsPictographic(properties) ? Pictographic : 0)
                | (UnicodeData.IsEastAsian(properties) ? EastAsian : 0)
                | (codePoint == DottedCircle ? Dotted : 0)
            );
            Add(start, resolved, category, flags);
        }
    }

    // LB1, with no criteria from outside the algorithm: AI, SG, and XX are AL; SA is CM for Mn and Mc and AL otherwise; CJ is NS.
    private static LineBreakClass Resolve(LineBreakClass original, CategoryOfInterest category) =>
        original switch
        {
            AI or SG or XX => AL,
            SA => category is CategoryOfInterest.Mn or CategoryOfInterest.Mc ? CM : AL,
            CJ => NS,
            _ => original,
        };

    private void Add(int start, LineBreakClass resolved, CategoryOfInterest category, byte flags)
    {
        if (_count == _starts.Length)
        {
            int size = _count * 2;
            Array.Resize(ref _starts, size);
            Array.Resize(ref _classes, size);
            Array.Resize(ref _categories, size);
            Array.Resize(ref _flags, size);
        }

        _starts[_count] = start;
        _classes[_count] = resolved;
        _categories[_count] = category;
        _flags[_count] = flags;
        _count++;
    }

    // The rules LB4 to LB31, in order, at the boundary before unit `i`, between `a` (unit i - 1) and `b` (unit i).
    // `regional` is the number of regional indicators that end the units before `i`, counted as Find goes, so that a run of them
    // is not walked again at each of its units (Issue #1190).
    private Decision Decide(int i, int regional)
    {
        LineBreakClass a = _classes[i - 1];
        LineBreakClass b = _classes[i];

        // LB4, LB5: hard line breaks.
        if (a == BK)
        {
            return Decision.Mandatory;
        }

        if (a == CR && b == LF)
        {
            return Decision.None;
        }

        if (a is CR or LF or NL)
        {
            return Decision.Mandatory;
        }

        // LB6, LB7.
        if (b is BK or CR or LF or NL or SP or ZW)
        {
            return Decision.None;
        }

        // LB8: ZW SP* ÷
        if (LastBeforeSpaces(i - 1) is int z && _classes[z] == ZW)
        {
            return Decision.Allowed;
        }

        // LB8a: ZWJ ×
        if ((_flags[i - 1] & EndsWithZwj) != 0)
        {
            return Decision.None;
        }

        // LB11, LB12, LB12a.
        if (a == WJ || b == WJ || a == GL || (b == GL && a is not (SP or HY or HH)))
        {
            return Decision.None;
        }

        // LB13: × CL, × CP, × EX, × SY.
        if (b is CL or CP or EX or SY)
        {
            return Decision.None;
        }

        int beforeSpaces = LastBeforeSpaces(i - 1) ?? -1;
        LineBreakClass? beforeSpacesClass = beforeSpaces >= 0 ? _classes[beforeSpaces] : null;

        // LB14: OP SP* ×
        if (beforeSpacesClass == OP)
        {
            return Decision.None;
        }

        // LB15a: (sot | BK | CR | LF | NL | OP | QU | GL | SP | ZW) [\p{Pi}&QU] SP* ×
        if (beforeSpacesClass == QU && _categories[beforeSpaces] == CategoryOfInterest.Pi)
        {
            if (beforeSpaces == 0 || _classes[beforeSpaces - 1] is BK or CR or LF or NL or OP or QU or GL or SP or ZW)
            {
                return Decision.None;
            }
        }

        // LB15b: × [\p{Pf}&QU] ( SP | GL | WJ | CL | QU | CP | EX | IS | SY | BK | CR | LF | NL | ZW | eot )
        if (b == QU && _categories[i] == CategoryOfInterest.Pf)
        {
            if (i + 1 == _count || _classes[i + 1] is SP or GL or WJ or CL or QU or CP or EX or IS or SY or BK or CR or LF or NL or ZW)
            {
                return Decision.None;
            }
        }

        // LB15c: SP ÷ IS NU
        if (a == SP && b == IS && i + 1 < _count && _classes[i + 1] == NU)
        {
            return Decision.Allowed;
        }

        // LB15d: × IS
        if (b == IS)
        {
            return Decision.None;
        }

        // LB16: (CL | CP) SP* × NS; LB17: B2 SP* × B2
        if ((b == NS && beforeSpacesClass is CL or CP) || (b == B2 && beforeSpacesClass == B2))
        {
            return Decision.None;
        }

        // LB18: SP ÷
        if (a == SP)
        {
            return Decision.Allowed;
        }

        // LB19: × [ QU - \p{Pi} ], [ QU - \p{Pf} ] ×
        if ((b == QU && _categories[i] != CategoryOfInterest.Pi) || (a == QU && _categories[i - 1] != CategoryOfInterest.Pf))
        {
            return Decision.None;
        }

        // LB19a: unless surrounded by East Asian characters, do not break on either side of a quotation mark.
        if (b == QU)
        {
            if (!IsEastAsian(i - 1) || i + 1 == _count || !IsEastAsian(i + 1))
            {
                return Decision.None;
            }
        }

        if (a == QU)
        {
            if (!IsEastAsian(i) || i - 1 == 0 || !IsEastAsian(i - 2))
            {
                return Decision.None;
            }
        }

        // LB20: ÷ CB, CB ÷
        if (a == CB || b == CB)
        {
            return Decision.Allowed;
        }

        // LB20a: ( sot | BK | CR | LF | NL | SP | ZW | CB | GL ) ( HY | HH ) × ( AL | HL )
        if (a is HY or HH && b is AL or HL && (i - 1 == 0 || _classes[i - 2] is BK or CR or LF or NL or SP or ZW or CB or GL))
        {
            return Decision.None;
        }

        // LB21: × BA, × HH, × HY, × NS, BB ×
        if (b is BA or HH or HY or NS || a == BB)
        {
            return Decision.None;
        }

        // LB21a: HL (HY | HH) × [^HL]; LB21b: SY × HL; LB22: × IN
        if ((a is HY or HH && i >= 2 && _classes[i - 2] == HL && b != HL) || (a == SY && b == HL) || b == IN)
        {
            return Decision.None;
        }

        // LB23, LB23a, LB24.
        bool letters = (a is AL or HL && b == NU) || (a == NU && b is AL or HL);
        bool ideographic = (a == PR && b is ID or EB or EM) || (a is ID or EB or EM && b == PO);
        bool prefixed = (a is PR or PO && b is AL or HL) || (a is AL or HL && b is PR or PO);
        if (letters || ideographic || prefixed || IsNumber(i, a, b))
        {
            return Decision.None;
        }

        // LB26, LB27: Korean syllable blocks.
        bool hangul =
            (a == JL && b is JL or JV or H2 or H3)
            || (a is JV or H2 && b is JV or JT)
            || (a is JT or H3 && b == JT)
            || (a is JL or JV or JT or H2 or H3 && b == PO)
            || (a == PR && b is JL or JV or JT or H2 or H3);
        if (hangul)
        {
            return Decision.None;
        }

        // LB28: (AL | HL) × (AL | HL)
        if (a is AL or HL && b is AL or HL)
        {
            return Decision.None;
        }

        // LB28a: the orthographic syllables of Brahmic scripts.
        if (IsBrahmic(i))
        {
            return Decision.None;
        }

        // LB29: IS × (AL | HL); LB30: (AL | HL | NU) × [OP-$EastAsian], [CP-$EastAsian] × (AL | HL | NU)
        if (
            (a == IS && b is AL or HL)
            || (a is AL or HL or NU && b == OP && !IsEastAsian(i))
            || (a == CP && !IsEastAsian(i - 1) && b is AL or HL or NU)
        )
        {
            return Decision.None;
        }

        // LB30a: sot (RI RI)* RI × RI, [^RI] (RI RI)* RI × RI
        if (a == RI && b == RI && regional % 2 == 1)
        {
            return Decision.None;
        }

        // LB30b: EB × EM, [\p{Extended_Pictographic}&\p{Cn}] × EM
        if (b == EM && (a == EB || ((_flags[i - 1] & Pictographic) != 0 && _categories[i - 1] == CategoryOfInterest.Cn)))
        {
            return Decision.None;
        }

        // LB31: break everywhere else.
        return Decision.Allowed;
    }

    // The last unit at or before `k` that is not SP, or null when only spaces lie between it and the start.
    private int? LastBeforeSpaces(int k)
    {
        while (k >= 0 && _classes[k] == SP)
        {
            k--;
        }

        return k >= 0 ? k : null;
    }

    private bool IsEastAsian(int k) => (_flags[k] & EastAsian) != 0;

    // LB25: do not break numbers.
    private bool IsNumber(int i, LineBreakClass a, LineBreakClass b)
    {
        // NU ( SY | IS )* ( CL | CP )? × ( PO | PR ), and NU ( SY | IS )* × NU
        if (b is PO or PR or NU)
        {
            int k = i - 1;
            if (b != NU && _classes[k] is CL or CP)
            {
                k--;
            }

            while (k >= 0 && _classes[k] is SY or IS)
            {
                k--;
            }

            if (k >= 0 && _classes[k] == NU && (b != NU || _classes[i - 1] is SY or IS or NU))
            {
                return true;
            }
        }

        // ( PO | PR ) × OP NU, ( PO | PR ) × OP IS NU, ( PO | PR ) × NU
        if (a is PO or PR)
        {
            if (b == NU)
            {
                return true;
            }

            if (b == OP && i + 1 < _count)
            {
                LineBreakClass next = _classes[i + 1];
                if (next == NU || (next == IS && i + 2 < _count && _classes[i + 2] == NU))
                {
                    return true;
                }
            }
        }

        // HY × NU, IS × NU
        return b == NU && a is HY or IS;
    }

    // LB28a: AP × (AK | ◌ | AS); (AK | ◌ | AS) × (VF | VI); (AK | ◌ | AS) VI × (AK | ◌); (AK | ◌ | AS) × (AK | ◌ | AS) VF
    private bool IsBrahmic(int i)
    {
        bool aksara = IsAksara(i - 1, withStacker: true);
        LineBreakClass b = _classes[i];
        if (_classes[i - 1] == AP && IsAksara(i, withStacker: true))
        {
            return true;
        }

        if (aksara && b is VF or VI)
        {
            return true;
        }

        if (_classes[i - 1] == VI && i >= 2 && IsAksara(i - 2, withStacker: true) && IsAksara(i, withStacker: false))
        {
            return true;
        }

        return aksara && IsAksara(i, withStacker: true) && i + 1 < _count && _classes[i + 1] == VF;
    }

    // AK, the dotted circle U+25CC, or (with the stacker) AS.
    private bool IsAksara(int k, bool withStacker) => _classes[k] == AK || (_flags[k] & Dotted) != 0 || (withStacker && _classes[k] == AS);
}
