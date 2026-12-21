using System.Buffers;
using System.Text;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A masked text box's mask, read in the grammar of WinForms' <c>MaskedTextProvider</c> (design §13.1, "MaskedTextBox", question 55;
/// dotnet/runtime v10.0.0's MaskedTextProvider.cs lines 304 to 420 and 2160 to 2340), and the edits of its text. The mask is a row of
/// positions: a literal position holds one character of the mask's text (a separator of the locale is one position for each of its
/// characters, as the provider's test string has), and an edit position holds one character the user types, or none.
/// </summary>
/// <remarks>
/// The field's text holds the positions from the first up to the last one it covers: each literal's character, each filled edit
/// position's character, and a space for an edit position left empty below the last filled one, as the provider's text without its
/// prompt writes one (MaskedTextProvider.cs lines 2563 to 2665). The positions after the text are the prompt, which the box draws as
/// a ghost text and keeps out of the field's text (design §13.1, question 56). The text covers a literal after its last filled
/// position only where the caret has passed it.
/// </remarks>
internal sealed class MaskPattern
{
    // The value of an edit position left empty.
    private const int Blank = -1;

    private readonly Position[] _positions;
    private readonly char _prompt;
    private readonly bool _asciiOnly;
    private string[]? _ghosts;
    private string[]? _hiddenGhosts;

    private MaskPattern(Position[] positions, char prompt, bool asciiOnly)
    {
        _positions = positions;
        _prompt = prompt;
        _asciiOnly = asciiOnly;
        foreach (Position position in positions)
        {
            if (position.Slot != MaskSlot.Literal)
            {
                EditCount++;
                if (position.Required)
                {
                    RequiredCount++;
                }
            }
        }
    }

    /// <summary>
    /// Gets the number of the mask's positions.
    /// </summary>
    public int Length => _positions.Length;

    /// <summary>
    /// Gets the number of the edit positions.
    /// </summary>
    public int EditCount { get; }

    /// <summary>
    /// Gets the number of the edit positions that must be filled.
    /// </summary>
    public int RequiredCount { get; }

    /// <summary>
    /// Reads a mask (MaskedTextProvider.cs lines 304 to 420): <c>0</c>, <c>9</c>, <c>#</c>, <c>L</c>, <c>?</c>, <c>&amp;</c>,
    /// <c>C</c>, <c>A</c>, and <c>a</c> are edit positions; <c>.</c>, <c>,</c>, <c>:</c>, <c>/</c>, and <c>$</c> are the locale's
    /// separators; <c>&lt;</c>, <c>&gt;</c>, and <c>|</c> change the case of the letters that follow; <c>\</c> makes the next
    /// character a literal; any other character is a literal.
    /// </summary>
    /// <param name="mask">The mask.</param>
    /// <param name="symbols">The separators of the locale.</param>
    /// <param name="prompt">The character that shows an empty edit position.</param>
    /// <param name="asciiOnly">Whether the letters and the characters the mask takes are ASCII only.</param>
    /// <returns>The mask's positions.</returns>
    public static MaskPattern Parse(string mask, in MaskSymbols symbols, char prompt, bool asciiOnly)
    {
        var positions = new List<Position>(mask.Length);
        MaskCase casing = MaskCase.None;
        bool escaped = false;
        foreach (char ch in mask)
        {
            if (escaped)
            {
                escaped = false;
                positions.Add(new Position(ch, MaskSlot.Literal, false, MaskCase.None));
                continue;
            }

            string? separator = ch switch
            {
                '.' => symbols.Decimal,
                ',' => symbols.Group,
                ':' => symbols.Time,
                '/' => symbols.Date,
                '$' => symbols.Currency,
                _ => null,
            };
            if (separator is not null)
            {
                foreach (char literal in separator)
                {
                    positions.Add(new Position(literal, MaskSlot.Literal, false, MaskCase.None));
                }

                continue;
            }

            switch (ch)
            {
                case '<':
                    casing = MaskCase.Lower;
                    continue;
                case '>':
                    casing = MaskCase.Upper;
                    continue;
                case '|':
                    casing = MaskCase.None;
                    continue;
                case '\\':
                    escaped = true;
                    continue;
            }

            (MaskSlot slot, bool required) = ch switch
            {
                '0' => (MaskSlot.Digit, true),
                '9' => (MaskSlot.Digit, false),
                '#' => (MaskSlot.SignedDigit, false),
                'L' => (MaskSlot.Letter, true),
                '?' => (MaskSlot.Letter, false),
                '&' => (MaskSlot.Any, true),
                'C' => (MaskSlot.Any, false),
                'A' => (MaskSlot.Alphanumeric, true),
                'a' => (MaskSlot.Alphanumeric, false),
                _ => (MaskSlot.Literal, false),
            };
            positions.Add(new Position(ch, slot, required, slot == MaskSlot.Literal ? MaskCase.None : casing));
        }

        return new MaskPattern([.. positions], prompt, asciiOnly);
    }

    /// <summary>
    /// The edit of a text field holding this mask's text (design §13.1, questions 57, 58, and 77), as a formatter: the part the edit
    /// replaced is taken out, the characters it put in are placed one at a time from where it starts, and the filled positions after it
    /// move into the edit positions that follow. A character goes to the first edit position from where the last one went, the caret
    /// after it; one that is the literal at that position passes it; a space or the prompt leaves the edit position empty; one the
    /// position does not take, or that would push a filled position past the end or into a position that does not take it, is
    /// dropped and told to <paramref name="rejected"/>. An edit of one character that places nothing is refused, as WinForms' key
    /// press leaves the text and the selection (MaskedTextBox.cs lines 1981 to 2010). An edit that takes out literals only moves the
    /// caret: Backspace to before them, Delete past them (MaskedTextBox.cs lines 1539 to 1585). Taking out filled positions that the
    /// ones after them cannot move into is refused, as the provider's RemoveAt refuses it (MaskedTextProvider.cs lines 1552 to 1612).
    /// </summary>
    /// <param name="before">The value before the edit, a text of this mask.</param>
    /// <param name="after">The value the edit made.</param>
    /// <param name="rejected">Told of each character dropped; or <see langword="null"/>.</param>
    /// <returns>The text of this mask, with its caret.</returns>
    public TextEdit Edit(in TextEdit before, in TextEdit after, Action<MaskRejection>? rejected)
    {
        EditSpan part = EditSpan.Of(in before, in after);
        string text = before.Text;
        int length = _positions.Length;
        int[] cells = ArrayPool<int>.Shared.Rent(length);
        int[] starts = ArrayPool<int>.Shared.Rent(length + 1);
        int[] right = ArrayPool<int>.Shared.Rent(length);
        try
        {
            int covered = Decode(text, cells, starts);
            int from = covered;
            for (int p = 0; p < covered; p++)
            {
                if (starts[p + 1] > part.Start)
                {
                    from = p;
                    break;
                }
            }

            int to = covered;
            for (int p = from; p < covered; p++)
            {
                if (starts[p] >= part.BeforeEnd)
                {
                    to = p;
                    break;
                }
            }

            ReadOnlySpan<char> inserted = after.Text.AsSpan(part.Start, part.AfterEnd - part.Start);
            int removed = 0;
            for (int p = from; p < to; p++)
            {
                removed += _positions[p].Slot != MaskSlot.Literal ? 1 : 0;
            }

            // Literals taken out alone: the caret moves, the text stays.
            if (inserted.IsEmpty && removed == 0)
            {
                bool forward = before.Selection.IsCollapsed && before.Selection.Caret == part.Start;
                return new TextEdit(text, TextSelection.Collapsed(forward ? starts[to] : Math.Min(part.Start, text.Length)));
            }

            int rights = 0;
            for (int p = to; p < covered; p++)
            {
                if (_positions[p].Slot != MaskSlot.Literal)
                {
                    right[rights++] = cells[p];
                }
            }

            for (int p = from; p < length; p++)
            {
                cells[p] = Blank;
            }

            int last = LastEdit(from);
            int cursor = from;
            bool placed = false;
            bool one = IsOneRune(inserted);
            for (int i = 0; i < inserted.Length; )
            {
                _ = Rune.DecodeFromUtf16(inserted[i..], out Rune rune, out int used);
                i += used;
                if (cursor < length && _positions[cursor].Slot == MaskSlot.Literal && rune.Value == _positions[cursor].Literal)
                {
                    cursor++;
                    placed = true;
                    continue;
                }

                int at = NextEdit(cursor);
                if (at < 0)
                {
                    rejected?.Invoke(new MaskRejection(cursor, MaskRejectionReason.NoEditPosition));
                    continue;
                }

                int value;
                if (rune.Value == ' ' || rune.Value == _prompt)
                {
                    value = Blank;
                }
                else if (Test(rune, _positions[at].Slot) is { } reason)
                {
                    rejected?.Invoke(new MaskRejection(at, reason));
                    continue;
                }
                else
                {
                    value = Cased(rune, _positions[at].Case).Value;
                }

                if (!Fits(at + 1, right.AsSpan(0, rights), out int failed, out MaskRejectionReason why))
                {
                    rejected?.Invoke(new MaskRejection(failed, why));
                    continue;
                }

                cells[at] = value;
                last = at;
                cursor = at + 1;
                placed = true;
            }

            if (one && !placed)
            {
                return before;
            }

            if (!Fits(cursor, right.AsSpan(0, rights), out int failure, out MaskRejectionReason cause))
            {
                rejected?.Invoke(new MaskRejection(failure, cause));
                return before;
            }

            int into = cursor;
            for (int r = 0; r < rights; r++)
            {
                into = NextEdit(into);
                cells[into] = right[r];
                last = into;
                into++;
            }

            int count = Math.Max(last + 1, cursor);
            string written = Encode(cells, count, out int caret, cursor, after.Text);
            return new TextEdit(written, TextSelection.Collapsed(caret));
        }
        finally
        {
            ArrayPool<int>.Shared.Return(cells);
            ArrayPool<int>.Shared.Return(starts);
            ArrayPool<int>.Shared.Return(right);
        }
    }

    /// <summary>
    /// The text of a raw value: its characters, in order, in the edit positions, a space leaving one empty; a character its position
    /// does not take is dropped. The raw value of that text is the value normalized.
    /// </summary>
    /// <param name="raw">The raw value.</param>
    /// <returns>The text.</returns>
    public string FromRaw(string raw)
    {
        int length = _positions.Length;
        int[] cells = ArrayPool<int>.Shared.Rent(length);
        try
        {
            cells.AsSpan(0, length).Fill(Blank);
            int last = -1;
            int cursor = 0;
            foreach (Rune rune in raw.EnumerateRunes())
            {
                int at = NextEdit(cursor);
                if (at < 0)
                {
                    break;
                }

                if (rune.Value == ' ')
                {
                    cursor = at + 1;
                    continue;
                }

                if (Test(rune, _positions[at].Slot) is not null)
                {
                    continue;
                }

                cells[at] = Cased(rune, _positions[at].Case).Value;
                last = at;
                cursor = at + 1;
            }

            return last < 0 ? string.Empty : Encode(cells, last + 1, out _, 0, null);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(cells);
        }
    }

    /// <summary>
    /// The raw value of a text of this mask: the characters of its edit positions up to the last filled one, a space for each empty
    /// one below it, without the literals (WinForms' ExcludePromptAndLiterals; MaskedTextProvider.cs lines 2563 to 2665).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The raw value.</returns>
    public string RawOf(string text) => Written(text, literals: false);

    /// <summary>
    /// The formatted text of a text of this mask: the text up to its last filled position, the literals among it, a space for each
    /// empty position below it, and no prompt (design §13.1, question 41).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The formatted text.</returns>
    public string FormattedOf(string text) => Written(text, literals: true);

    /// <summary>
    /// Whether a text of this mask fills each edit position that must be filled.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool IsComplete(string text)
    {
        int filled = 0;
        int position = 0;
        for (int i = 0; i < text.Length && position < _positions.Length; position++)
        {
            Position at = _positions[position];
            _ = Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int used);
            i += at.Slot == MaskSlot.Literal ? 1 : used;
            if (at.Required && rune.Value != ' ')
            {
                filled++;
            }
        }

        return filled == RequiredCount;
    }

    /// <summary>
    /// The number of positions a text of this mask covers.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of positions.</returns>
    public int CoveredBy(string text)
    {
        int position = 0;
        for (int i = 0; i < text.Length && position < _positions.Length; position++)
        {
            if (_positions[position].Slot == MaskSlot.Literal)
            {
                i++;
            }
            else
            {
                _ = Rune.DecodeFromUtf16(text.AsSpan(i), out _, out int used);
                i += used;
            }
        }

        return position;
    }

    /// <summary>
    /// The prompt of the positions from one on: each literal's character and the prompt character for each edit position, or a space
    /// for it when <paramref name="hidden"/> (WinForms' HidePromptOnLeave). Made once for each position.
    /// </summary>
    /// <param name="from">The first position.</param>
    /// <param name="hidden">Whether the prompt character is hidden.</param>
    /// <returns>The text, empty past the last position.</returns>
    public string Ghost(int from, bool hidden)
    {
        string[] ghosts = hidden ? (_hiddenGhosts ??= Ghosts(' ')) : (_ghosts ??= Ghosts(_prompt));
        return ghosts[Math.Clamp(from, 0, _positions.Length)];
    }

    // The ghost texts from each position on, and an empty one past the last.
    private string[] Ghosts(char prompt)
    {
        var ghosts = new string[_positions.Length + 1];
        var builder = new StringBuilder(_positions.Length);
        ghosts[_positions.Length] = string.Empty;
        for (int p = _positions.Length - 1; p >= 0; p--)
        {
            _ = builder.Insert(0, _positions[p].Slot == MaskSlot.Literal ? _positions[p].Literal : prompt);
            ghosts[p] = builder.ToString();
        }

        return ghosts;
    }

    // Reads a text of this mask into its positions' values and the starts of the positions in the text; returns the positions it
    // covers. A literal's position takes one character of the text and an edit position one rune, a space for an empty one.
    private int Decode(string text, int[] cells, int[] starts)
    {
        int position = 0;
        int i = 0;
        for (; i < text.Length && position < _positions.Length; position++)
        {
            starts[position] = i;
            if (_positions[position].Slot == MaskSlot.Literal)
            {
                i++;
                continue;
            }

            _ = Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int used);
            cells[position] = rune.Value == ' ' ? Blank : rune.Value;
            i += used;
        }

        starts[position] = i;
        return position;
    }

    // Writes the first positions of the values as text: literals as they are, each empty edit position as a space; the caret is the
    // start of a position in the text written. A position takes two characters at most. A text equal to the one given is that one,
    // so that an edit the mask keeps as it is makes no second string.
    private string Encode(int[] cells, int count, out int caret, int caretPosition, string? same)
    {
        char[] buffer = ArrayPool<char>.Shared.Rent(Math.Max(1, 2 * count));
        try
        {
            int length = 0;
            caret = -1;
            for (int p = 0; p < count; p++)
            {
                if (p == caretPosition)
                {
                    caret = length;
                }

                if (_positions[p].Slot == MaskSlot.Literal)
                {
                    buffer[length++] = _positions[p].Literal;
                }
                else if (cells[p] == Blank)
                {
                    buffer[length++] = ' ';
                }
                else
                {
                    length += new Rune(cells[p]).EncodeToUtf16(buffer.AsSpan(length));
                }
            }

            if (caret < 0)
            {
                caret = length;
            }

            return same is not null && buffer.AsSpan(0, length).SequenceEqual(same) ? same : new string(buffer, 0, length);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    // The raw value or the formatted text of a text: up to its last filled edit position.
    private string Written(string text, bool literals)
    {
        int last = -1;
        int end = 0;
        int position = 0;
        for (int i = 0; i < text.Length && position < _positions.Length; position++)
        {
            if (_positions[position].Slot == MaskSlot.Literal)
            {
                i++;
                continue;
            }

            _ = Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int used);
            i += used;
            if (rune.Value != ' ')
            {
                last = position;
                end = i;
            }
        }

        if (last < 0)
        {
            return string.Empty;
        }

        if (literals)
        {
            return end == text.Length ? text : text[..end];
        }

        char[] buffer = ArrayPool<char>.Shared.Rent(end);
        try
        {
            int length = 0;
            position = 0;
            for (int i = 0; i < end; position++)
            {
                if (_positions[position].Slot == MaskSlot.Literal)
                {
                    i++;
                    continue;
                }

                _ = Rune.DecodeFromUtf16(text.AsSpan(i), out _, out int used);
                text.AsSpan(i, used).CopyTo(buffer.AsSpan(length));
                length += used;
                i += used;
            }

            return new string(buffer, 0, length);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    // The last edit position below one, or -1: the text before an edit fills each edit position it covers, filled or empty.
    private int LastEdit(int below)
    {
        for (int p = below - 1; p >= 0; p--)
        {
            if (_positions[p].Slot != MaskSlot.Literal)
            {
                return p;
            }
        }

        return -1;
    }

    // The first edit position from one on, or -1.
    private int NextEdit(int from)
    {
        for (int p = Math.Max(from, 0); p < _positions.Length; p++)
        {
            if (_positions[p].Slot != MaskSlot.Literal)
            {
                return p;
            }
        }

        return -1;
    }

    // Whether the values after an edit move into the edit positions from one on: each filled one into a position that takes it.
    private bool Fits(int from, ReadOnlySpan<int> values, out int failed, out MaskRejectionReason reason)
    {
        int at = from;
        foreach (int value in values)
        {
            at = NextEdit(at);
            if (at < 0)
            {
                (failed, reason) = (_positions.Length, MaskRejectionReason.NoEditPosition);
                return false;
            }

            if (value != Blank && Test(new Rune(value), _positions[at].Slot) is { } why)
            {
                (failed, reason) = (at, why);
                return false;
            }

            at++;
        }

        (failed, reason) = (0, default);
        return true;
    }

    // Why a position does not take a character, or null when it does (MaskedTextProvider.cs lines 2160 to 2340): a character that is
    // not printable is taken by none; '#' takes a digit or a sign; with AsciiOnly, a letter, an alphanumeric, or any character
    // outside ASCII is refused as such.
    private MaskRejectionReason? Test(Rune rune, MaskSlot slot)
    {
        if (!IsPrintable(rune))
        {
            return MaskRejectionReason.InvalidInput;
        }

        bool ascii = rune.IsAscii;
        switch (slot)
        {
            case MaskSlot.Digit:
                return Rune.IsDigit(rune) ? null : MaskRejectionReason.DigitExpected;
            case MaskSlot.SignedDigit:
                return Rune.IsDigit(rune) || rune.Value is '+' or '-' ? null : MaskRejectionReason.SignedDigitExpected;
            case MaskSlot.Letter:
                return !Rune.IsLetter(rune) ? MaskRejectionReason.LetterExpected
                    : _asciiOnly && !ascii ? MaskRejectionReason.AsciiExpected
                    : null;
            case MaskSlot.Alphanumeric:
                return !Rune.IsLetterOrDigit(rune) ? MaskRejectionReason.AlphanumericExpected
                    : _asciiOnly && !ascii ? MaskRejectionReason.AsciiExpected
                    : null;
            default:
                return _asciiOnly && !ascii ? MaskRejectionReason.AsciiExpected : null;
        }
    }

    // A letter, a digit, a punctuation, a symbol, or a space (the provider's IsPrintableChar).
    private static bool IsPrintable(Rune rune) => Rune.IsLetterOrDigit(rune) || Rune.IsPunctuation(rune) || Rune.IsSymbol(rune) || rune.Value == ' ';

    private static Rune Cased(Rune rune, MaskCase casing) =>
        casing switch
        {
            MaskCase.Upper => Rune.ToUpperInvariant(rune),
            MaskCase.Lower => Rune.ToLowerInvariant(rune),
            _ => rune,
        };

    private static bool IsOneRune(ReadOnlySpan<char> text) =>
        !text.IsEmpty && Rune.DecodeFromUtf16(text, out _, out int used) == OperationStatus.Done && used == text.Length;

    // One position of the mask: a literal's character, or an edit position's kind, whether it must be filled, and the case it
    // writes letters in.
    private readonly record struct Position(char Literal, MaskSlot Slot, bool Required, MaskCase Case)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Position";
            }

            var text = RecordText.Begin("Position");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}

/// <summary>
/// The separators of a locale that a mask's <c>.</c>, <c>,</c>, <c>:</c>, <c>/</c>, and <c>$</c> stand for.
/// </summary>
/// <param name="Decimal">The decimal separator.</param>
/// <param name="Group">The group separator.</param>
/// <param name="Time">The time separator.</param>
/// <param name="Date">The date separator.</param>
/// <param name="Currency">The currency symbol.</param>
internal readonly record struct MaskSymbols(string Decimal, string Group, string Time, string Date, string Currency)
{
    /// <summary>
    /// Gets the separators that are the mask's own characters.
    /// </summary>
    public static MaskSymbols Invariant { get; } = new(".", ",", ":", "/", "$");

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MaskSymbols";
        }

        var text = RecordText.Begin("MaskSymbols");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The kind of a position of a mask: a literal, or what an edit position takes.
/// </summary>
internal enum MaskSlot : byte
{
    /// <summary>
    /// A literal: the mask's own character or a separator's.
    /// </summary>
    Literal,

    /// <summary>
    /// A digit: <c>0</c> and <c>9</c>.
    /// </summary>
    Digit,

    /// <summary>
    /// A digit, <c>+</c>, or <c>-</c>: <c>#</c>.
    /// </summary>
    SignedDigit,

    /// <summary>
    /// A letter: <c>L</c> and <c>?</c>.
    /// </summary>
    Letter,

    /// <summary>
    /// Any printable character: <c>&amp;</c> and <c>C</c>.
    /// </summary>
    Any,

    /// <summary>
    /// A letter or a digit: <c>A</c> and <c>a</c>.
    /// </summary>
    Alphanumeric,
}

/// <summary>
/// The case an edit position writes letters in: <c>&gt;</c>, <c>&lt;</c>, and <c>|</c> of a mask.
/// </summary>
internal enum MaskCase : byte
{
    /// <summary>
    /// As typed.
    /// </summary>
    None,

    /// <summary>
    /// In upper case.
    /// </summary>
    Upper,

    /// <summary>
    /// In lower case.
    /// </summary>
    Lower,
}
