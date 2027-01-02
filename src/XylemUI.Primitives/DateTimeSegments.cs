namespace XylemUI.Primitives;

/// <summary>
/// The segments of a segmented date and time field and what the keys do to them (design §13.1, "The date and time group",
/// "区切られた欄"): one segment for each field of the pattern of a format joined from <c>yMd</c> and <c>jm</c> or <c>jms</c>, or of
/// <c>jm</c> or <c>jms</c> alone, each holding a number or nothing. The text between the fields is the pattern's, and the part shows it
/// as it is. Not thread-safe; the part uses it on the UI thread.
/// </summary>
internal sealed class DateTimeSegments
{
    private readonly DatePatternItem[] _items;
    private readonly Segment[] _segments;
    private readonly int[] _segmentOfItem;
    private readonly char _zero;
    private readonly string _am;
    private readonly string _pm;
    private readonly int _periodIndex;

    // The text TextOf gave each segment last, given again while the segment's characters are the same: the accessibility tree reads
    // a segment's text each time it writes the segment's node, which a move of the focus does with no change of the value (Issue
    // #1537).
    private readonly string?[] _texts;

    // The digits typed into the segment that has the focus since it took the focus or a key other than a digit changed it.
    private int _typed;

    /// <summary>
    /// Initializes a new instance of the <see cref="DateTimeSegments"/> class.
    /// </summary>
    /// <param name="format">The format whose pattern the segments follow.</param>
    /// <param name="names">The locale's names, for the am and the pm of a day period field.</param>
    public DateTimeSegments(DateFormatter format, DateNames names)
    {
        ReadOnlySpan<DatePatternItem> items = format.Items;
        _items = items.ToArray();
        _segmentOfItem = new int[_items.Length];
        _zero = format.Zero;
        _am = string.Empty;
        _pm = string.Empty;
        _periodIndex = -1;
        var segments = new List<Segment>(_items.Length);
        for (int i = 0; i < _items.Length; i++)
        {
            DatePatternItem item = _items[i];
            SegmentKind? kind = item.Symbol switch
            {
                'y' => SegmentKind.Year,
                'M' or 'L' => SegmentKind.Month,
                'd' => SegmentKind.Day,
                'a' => SegmentKind.DayPeriod,
                'h' => SegmentKind.Hour12,
                'H' => SegmentKind.Hour24,
                'm' => SegmentKind.Minute,
                's' => SegmentKind.Second,
                _ => null,
            };
            if (kind is not { } k)
            {
                // The formats the field makes have no other field: the joined yMd, jm, and jms patterns are checked by
                // tools/CldrTableGen (design §4.11, "The generator's stop").
                _segmentOfItem[i] = -1;
                continue;
            }

            if (k == SegmentKind.DayPeriod)
            {
                DateNameWidth width = item.Length switch
                {
                    <= 3 => DateNameWidth.Abbreviated,
                    4 => DateNameWidth.Wide,
                    _ => DateNameWidth.Narrow,
                };
                _am = names.DayPeriod(false, width, false);
                _pm = names.DayPeriod(true, width, false);
                _periodIndex = segments.Count;
            }

            _segmentOfItem[i] = segments.Count;
            segments.Add(new Segment(k, item.Length));
        }

        _segments = [.. segments];
        _texts = new string?[_segments.Length];
    }

    /// <summary>
    /// Gets the number of segments.
    /// </summary>
    public int Count => _segments.Length;

    /// <summary>
    /// Gets the pieces of the pattern in their order: a field is a segment (<see cref="SegmentOfItem"/>), the rest is text.
    /// </summary>
    public ReadOnlySpan<DatePatternItem> Items => _items;

    /// <summary>
    /// Gets a value indicating whether every segment is empty.
    /// </summary>
    public bool IsEmpty
    {
        get
        {
            foreach (Segment segment in _segments)
            {
                if (segment.Value is not null)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Returns the segment a piece of the pattern is, or -1 for text.
    /// </summary>
    /// <param name="item">The index of the piece in <see cref="Items"/>.</param>
    /// <returns>The segment's index, or -1.</returns>
    public int SegmentOfItem(int item) => _segmentOfItem[item];

    /// <summary>
    /// Returns what a segment is.
    /// </summary>
    /// <param name="segment">The segment's index.</param>
    /// <returns>The segment's kind.</returns>
    public SegmentKind KindOf(int segment) => _segments[segment].Kind;

    /// <summary>
    /// Returns a segment's number, or <see langword="null"/> while it is empty: 0 for am and 1 for pm in a day period.
    /// </summary>
    /// <param name="segment">The segment's index.</param>
    /// <returns>The number.</returns>
    public int? ValueOf(int segment) => _segments[segment].Value;

    /// <summary>
    /// Returns the least and the greatest number of a segment: for a day, the days of the month the segments hold, or 31 while the
    /// month is empty (29 for February while the year is empty).
    /// </summary>
    /// <param name="segment">The segment's index.</param>
    /// <returns>The least and the greatest number.</returns>
    public (int Min, int Max) RangeOf(int segment) =>
        _segments[segment].Kind switch
        {
            SegmentKind.Year => (1, 9999),
            SegmentKind.Month => (1, 12),
            SegmentKind.Day => (1, DaysOfMonth()),
            SegmentKind.DayPeriod => (0, 1),
            SegmentKind.Hour12 => (1, 12),
            SegmentKind.Hour24 => (0, 23),
            _ => (0, 59),
        };

    /// <summary>
    /// Writes a segment's text: its number in the locale's digits, at least as many as its field's letters, or am or pm; an empty
    /// segment writes nothing.
    /// </summary>
    /// <param name="segment">The segment's index.</param>
    /// <returns>The text, or <see langword="null"/> while the segment is empty: the same string as the last time while the text is
    /// the same, so that reading it again allocates nothing.</returns>
    public string? TextOf(int segment)
    {
        Span<char> text = stackalloc char[32];
        int length = WriteText(segment, text);
        if (length == 0)
        {
            return null;
        }

        string? kept = _texts[segment];
        if (kept is null || !text[..length].SequenceEqual(kept))
        {
            kept = new string(text[..length]);
            _texts[segment] = kept;
        }

        return kept;
    }

    /// <summary>
    /// Writes a segment's text as <see cref="TextOf"/> returns it, without allocating.
    /// </summary>
    /// <param name="segment">The segment's index.</param>
    /// <param name="destination">Where to write it: room for 32 characters is enough for every locale's am and pm.</param>
    /// <returns>The characters written; 0 while the segment is empty.</returns>
    public int WriteText(int segment, Span<char> destination)
    {
        Segment s = _segments[segment];
        if (s.Value is not { } value)
        {
            return 0;
        }

        if (s.Kind == SegmentKind.DayPeriod)
        {
            string name = value == 0 ? _am : _pm;
            name.AsSpan().CopyTo(destination);
            return name.Length;
        }

        destination[0] = (char)(_zero + (value % 10));
        int count = 1;
        for (value /= 10; value > 0; value /= 10)
        {
            destination[count++] = (char)(_zero + (value % 10));
        }

        while (count < s.Length)
        {
            destination[count++] = _zero;
        }

        destination[..count].Reverse();
        return count;
    }

    /// <summary>
    /// Sets the segments from a date and a time; <see langword="null"/> empties them.
    /// </summary>
    /// <param name="value">The date and the time.</param>
    public void Load(DateTime? value)
    {
        _typed = 0;
        for (int i = 0; i < _segments.Length; i++)
        {
            _segments[i].Value = value is not { } v
                ? null
                : _segments[i].Kind switch
                {
                    SegmentKind.Year => v.Year,
                    SegmentKind.Month => v.Month,
                    SegmentKind.Day => v.Day,
                    SegmentKind.DayPeriod => v.Hour >= 12 ? 1 : 0,
                    SegmentKind.Hour12 => v.Hour % 12 == 0 ? 12 : v.Hour % 12,
                    SegmentKind.Hour24 => v.Hour,
                    SegmentKind.Minute => v.Minute,
                    _ => v.Second,
                };
        }
    }

    /// <summary>
    /// Writes a date to the segments of the year, the month, and the day, and leaves those of the time as they are: a day chosen in a
    /// field's calendar (design §13.1, "カレンダーのボタン（行 B12a）", "打ってある時刻").
    /// </summary>
    /// <param name="date">The date.</param>
    public void LoadDate(DateOnly date)
    {
        _typed = 0;
        for (int i = 0; i < _segments.Length; i++)
        {
            switch (_segments[i].Kind)
            {
                case SegmentKind.Year:
                    _segments[i].Value = date.Year;
                    break;
                case SegmentKind.Month:
                    _segments[i].Value = date.Month;
                    break;
                case SegmentKind.Day:
                    _segments[i].Value = date.Day;
                    break;
            }
        }
    }

    /// <summary>
    /// Reads the segments of the year, the month, and the day alone.
    /// </summary>
    /// <param name="date">The date; <see langword="default"/> when there is none.</param>
    /// <returns>Whether the three are filled and make a date; false too for segments of a time alone.</returns>
    public bool ReadDate(out DateOnly date)
    {
        date = default;
        int year = 0;
        int month = 0;
        int day = 0;
        foreach (Segment segment in _segments)
        {
            switch (segment.Kind)
            {
                case SegmentKind.Year:
                    year = segment.Value ?? 0;
                    break;
                case SegmentKind.Month:
                    month = segment.Value ?? 0;
                    break;
                case SegmentKind.Day:
                    day = segment.Value ?? 0;
                    break;
            }
        }

        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return false;
        }

        date = new DateOnly(year, month, day);
        return true;
    }

    /// <summary>
    /// Finds the first segment that is empty.
    /// </summary>
    /// <returns>Its index, or -1 when every segment is filled.</returns>
    public int FirstEmpty()
    {
        for (int i = 0; i < _segments.Length; i++)
        {
            if (_segments[i].Value is null)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Reads the segments: a date and a time with the Kind Unspecified, on 0001-01-01 for segments without a date and with 0
    /// seconds without a second segment.
    /// </summary>
    /// <param name="value">The date and the time; <see langword="default"/> when the result is not <see cref="SegmentsRead.Value"/>.</param>
    /// <returns><see cref="SegmentsRead.Empty"/> when every segment is empty, <see cref="SegmentsRead.Unreadable"/> when one is
    /// empty or the numbers make no date (February 30th, a month of 0), and <see cref="SegmentsRead.Value"/> otherwise.</returns>
    public SegmentsRead Read(out DateTime value)
    {
        value = default;
        if (IsEmpty)
        {
            return SegmentsRead.Empty;
        }

        int year = 1;
        int month = 1;
        int day = 1;
        int hour = 0;
        int minute = 0;
        int second = 0;
        bool pm = false;
        bool twelveHour = false;
        foreach (Segment segment in _segments)
        {
            if (segment.Value is not { } number)
            {
                return SegmentsRead.Unreadable;
            }

            switch (segment.Kind)
            {
                case SegmentKind.Year:
                    year = number;
                    break;
                case SegmentKind.Month:
                    month = number;
                    break;
                case SegmentKind.Day:
                    day = number;
                    break;
                case SegmentKind.DayPeriod:
                    pm = number == 1;
                    break;
                case SegmentKind.Hour12:
                    hour = number;
                    twelveHour = true;
                    break;
                case SegmentKind.Hour24:
                    hour = number;
                    break;
                case SegmentKind.Minute:
                    minute = number;
                    break;
                default:
                    second = number;
                    break;
            }
        }

        bool valid =
            year is >= 1 and <= 9999
            && month is >= 1 and <= 12
            && day >= 1
            && day <= DateTime.DaysInMonth(year, month)
            && (twelveHour ? hour is >= 1 and <= 12 : hour is >= 0 and <= 23)
            && minute is >= 0 and <= 59
            && second is >= 0 and <= 59;
        if (!valid)
        {
            return SegmentsRead.Unreadable;
        }

        hour = twelveHour ? (hour % 12) + (pm ? 12 : 0) : hour;
        value = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
        return SegmentsRead.Value;
    }

    /// <summary>
    /// Starts the typing in a segment afresh: the segment took the focus, or a key other than a digit changed it.
    /// </summary>
    public void ResetTyping() => _typed = 0;

    /// <summary>
    /// Types a digit into a segment (design §13.1, "キーと文字"): the digit follows those typed before it, or starts the number again
    /// when the number would pass the segment's greatest; the typing moves on when the segment's digits are full or no digit after it
    /// could stay in the segment.
    /// </summary>
    /// <param name="segment">The segment's index; a day period takes no digit.</param>
    /// <param name="digit">The digit, 0 to 9.</param>
    /// <returns>Whether the focus moves on to the next segment.</returns>
    public bool TypeDigit(int segment, int digit)
    {
        ref Segment s = ref _segments[segment];
        if (s.Kind == SegmentKind.DayPeriod)
        {
            return false;
        }

        int max = TypingMax(s.Kind);
        int value = _typed == 0 ? digit : (s.Value.GetValueOrDefault() * 10) + digit;
        if (value > max)
        {
            value = digit;
            _typed = 0;
        }

        s.Value = value;
        _typed++;
        bool full = _typed >= MaxDigits(s.Kind) || value * 10 > max;
        if (full)
        {
            _typed = 0;
        }

        return full;
    }

    /// <summary>
    /// Chooses am or pm in a day period segment with a typed character (design §13.1, "キーと文字"): the character at the first
    /// place where the two names differ, compared ignoring case; when one name starts with the other, the shorter one is also chosen
    /// by its first character.
    /// </summary>
    /// <param name="character">The character typed.</param>
    /// <returns>Whether the character chose one.</returns>
    public bool TypeDayPeriod(char character)
    {
        if (_periodIndex < 0 || _am.Length == 0 || _pm.Length == 0)
        {
            return false;
        }

        int differs = 0;
        while (differs < _am.Length && differs < _pm.Length && Same(_am[differs], _pm[differs]))
        {
            differs++;
        }

        int? chosen = null;
        if (differs < _am.Length && Same(character, _am[differs]))
        {
            chosen = 0;
        }
        else if (differs < _pm.Length && Same(character, _pm[differs]))
        {
            chosen = 1;
        }
        else if (differs > 0 && differs == Math.Min(_am.Length, _pm.Length) && Same(character, _am[0]))
        {
            // One name starts with the other: the first character chooses the shorter (ak's AN and ANW).
            chosen = _am.Length < _pm.Length ? 0 : 1;
        }

        if (chosen is null)
        {
            return false;
        }

        _segments[_periodIndex].Value = chosen;
        _typed = 0;
        return true;
    }

    /// <summary>
    /// Steps a segment by one up or down (design §13.1, "キーと文字"): an empty segment starts from the value of the moment given; the
    /// month, the day, the hours, the minutes, the seconds, and the day period wrap at their ends, and the year stops at 1 and 9999.
    /// </summary>
    /// <param name="segment">The segment's index.</param>
    /// <param name="up">Whether the step is up.</param>
    /// <param name="now">The moment an empty segment starts from.</param>
    public void Step(int segment, bool up, DateTime now)
    {
        _typed = 0;
        ref Segment s = ref _segments[segment];
        if (s.Value is null)
        {
            s.Value = s.Kind switch
            {
                SegmentKind.Year => now.Year,
                SegmentKind.Month => now.Month,
                SegmentKind.Day => now.Day,
                SegmentKind.DayPeriod => now.Hour >= 12 ? 1 : 0,
                SegmentKind.Hour12 => now.Hour % 12 == 0 ? 12 : now.Hour % 12,
                SegmentKind.Hour24 => now.Hour,
                SegmentKind.Minute => now.Minute,
                _ => now.Second,
            };
            return;
        }

        (int min, int max) = RangeOf(segment);
        int value = s.Value.Value + (up ? 1 : -1);
        if (s.Kind == SegmentKind.Year)
        {
            value = Math.Clamp(value, min, max);
        }
        else if (value > max)
        {
            // Up past the greatest wraps to the least; down from a number typed past the range (the day 31 of a shorter month) goes to
            // the greatest.
            value = up ? min : max;
        }
        else if (value < min)
        {
            value = max;
        }

        s.Value = value;
    }

    /// <summary>
    /// Empties a segment (Backspace and Delete, design §13.1, "キーと文字").
    /// </summary>
    /// <param name="segment">The segment's index.</param>
    public void Clear(int segment)
    {
        _typed = 0;
        _segments[segment].Value = null;
    }

    // The most digits a segment takes.
    private static int MaxDigits(SegmentKind kind) => kind == SegmentKind.Year ? 4 : 2;

    // The greatest number typing keeps in a segment: a day takes 31 whatever the month, and the read finds a day the month lacks.
    private static int TypingMax(SegmentKind kind) =>
        kind switch
        {
            SegmentKind.Year => 9999,
            SegmentKind.Month => 12,
            SegmentKind.Day => 31,
            SegmentKind.Hour12 => 12,
            SegmentKind.Hour24 => 23,
            _ => 59,
        };

    private static bool Same(char a, char b) => char.ToUpperInvariant(a) == char.ToUpperInvariant(b);

    // The days of the month the segments hold: 31 while the month is empty, and 29 for February while the year is empty.
    private int DaysOfMonth()
    {
        int? month = null;
        int? year = null;
        foreach (Segment segment in _segments)
        {
            if (segment.Kind == SegmentKind.Month)
            {
                month = segment.Value;
            }
            else if (segment.Kind == SegmentKind.Year)
            {
                year = segment.Value;
            }
        }

        if (month is not (>= 1 and <= 12) || month is not { } m)
        {
            return 31;
        }

        if (year is not (>= 1 and <= 9999) || year is not { } y)
        {
            return m == 2 ? 29 : DateTime.DaysInMonth(2001, m);
        }

        return DateTime.DaysInMonth(y, m);
    }

    // A segment: what it is, how many letters its field has, and its number.
    private struct Segment(SegmentKind kind, int length)
    {
        public readonly SegmentKind Kind = kind;
        public readonly int Length = length;
        public int? Value;
    }
}

/// <summary>
/// What a segment of a segmented date and time field holds.
/// </summary>
internal enum SegmentKind : byte
{
    /// <summary>The year, 1 to 9999.</summary>
    Year,

    /// <summary>The month, 1 to 12.</summary>
    Month,

    /// <summary>The day of the month.</summary>
    Day,

    /// <summary>Am (0) or pm (1).</summary>
    DayPeriod,

    /// <summary>The hour of 12, 1 to 12.</summary>
    Hour12,

    /// <summary>The hour of 24, 0 to 23.</summary>
    Hour24,

    /// <summary>The minutes.</summary>
    Minute,

    /// <summary>The seconds.</summary>
    Second,
}

/// <summary>
/// What reading the segments of a segmented field found.
/// </summary>
internal enum SegmentsRead : byte
{
    /// <summary>Every segment is empty.</summary>
    Empty,

    /// <summary>A segment is empty, or the numbers make no date and time.</summary>
    Unreadable,

    /// <summary>The segments make a date and time.</summary>
    Value,
}
