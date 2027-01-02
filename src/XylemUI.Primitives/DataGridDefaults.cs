using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The parts a grid's theme makes its default editors of (design §13.1, "列の型ごとの既定の編集の部品"), from
/// <see cref="DataGridOptions{T, TKey, TColumnKey}"/>; <see langword="null"/> for the primitive's own.
/// </summary>
/// <param name="Text">The text field of a column of <see cref="string"/>.</param>
/// <param name="Number">The number box of a column of <see cref="int"/> or <see cref="double"/>.</param>
/// <param name="Decimal">The number box of a column of <see cref="decimal"/>.</param>
/// <param name="Date">The date picker of a column of <see cref="DateOnly"/>.</param>
/// <param name="DateTime">The date and time field of a column of <see cref="System.DateTime"/>.</param>
internal readonly record struct DataGridEditors(
    Func<Signal<string>, TextFieldOptions, Element>? Text,
    Func<Signal<double?>, NumberBoxOptions, Element>? Number,
    Func<Signal<decimal?>, NumberBoxOptions, Element>? Decimal,
    Func<Signal<DateOnly?>, CalendarDatePickerOptions, Element>? Date,
    Func<Signal<DateTime?>, DateTimeFieldOptions, Element>? DateTime
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridEditors";
        }

        var text = RecordText.Begin("DataGridEditors");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The text and the editor of a column of a type the grid knows, when the app gives none (design §13.1, "列の型ごとの既定の編集の部品";
/// the owner's answers on Issue #1822's comments 8087929688, 8087929977, 8087930299, and 8087930676): <see cref="int"/>,
/// <see cref="double"/>, <see cref="decimal"/>, <see cref="DateOnly"/>, and <see cref="DateTime"/>, and their nullable types, whose
/// <see langword="null"/> shows as no text. The checks are on the type argument, which each instantiation of a value type folds, and
/// the value is reinterpreted, not boxed.
/// </summary>
internal static class DataGridDefaults
{
    /// <summary>
    /// Gets what makes the check box of a cell of <see cref="bool"/> or <see cref="Nullable{T}"/> of it with no <c>Format</c>, which a
    /// grid provides to its cells from <see cref="DataGridOptions{T, TKey, TColumnKey}.CheckCell"/>; <see langword="null"/> for
    /// <see cref="Primitive.Checkbox(Element, Signal{bool?}, CheckboxOptions?)"/>.
    /// </summary>
    public static Context<Func<Signal<bool?>, CheckboxOptions, Element>?> CheckCell { get; } = new(null);

    /// <summary>
    /// Gets whether a column's type shows as a check box, which a press or Space turns.
    /// </summary>
    /// <typeparam name="TValue">The type of the column's value.</typeparam>
    /// <returns>Whether it is <see cref="bool"/> or <see cref="Nullable{T}"/> of it.</returns>
    public static bool Checks<TValue>() => typeof(TValue) == typeof(bool) || typeof(TValue) == typeof(bool?);

    /// <summary>
    /// Gets the check box's state of a value of a column that <see cref="Checks{TValue}"/>.
    /// </summary>
    /// <typeparam name="TValue">The type of the column's value.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The state; <see langword="null"/> for neither.</returns>
    public static bool? CheckOf<TValue>(TValue value) =>
        typeof(TValue) == typeof(bool) ? Unsafe.As<TValue, bool>(ref value) : Unsafe.As<TValue, bool?>(ref value);

    /// <summary>
    /// Gets the value a press or Space turns a check box's value to: a <see cref="bool"/> to the other; a <see cref="Nullable{T}"/> of
    /// it from off to on, from on to neither, and from neither to off, as a check box of three states turns (WCT's
    /// DataGridCheckBoxColumn.cs lines 178 to 189, which turns its CheckBox of IsThreeState).
    /// </summary>
    /// <typeparam name="TValue">The type of the column's value, one that <see cref="Checks{TValue}"/>.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The turned value.</returns>
    public static TValue Turned<TValue>(TValue value)
    {
        if (typeof(TValue) == typeof(bool))
        {
            bool next = !Unsafe.As<TValue, bool>(ref value);
            return Unsafe.As<bool, TValue>(ref next);
        }

        bool? turned = Unsafe.As<TValue, bool?>(ref value) switch
        {
            false => true,
            true => null,
            null => false,
        };
        return Unsafe.As<bool?, TValue>(ref turned);
    }

    /// <summary>
    /// The most fraction digits a cell of <see cref="double"/> or <see cref="decimal"/> shows (the owner's answer, Issue #1822's
    /// comment 8087930299); its editor shows every digit.
    /// </summary>
    public const int CellFractionDigits = 3;

    /// <summary>
    /// Gets whether the grid has a text for a column's type.
    /// </summary>
    /// <typeparam name="TValue">The type of the column's value.</typeparam>
    /// <returns>Whether <see cref="Text{TValue}"/> writes it.</returns>
    public static bool Knows<TValue>() =>
        typeof(TValue) == typeof(int)
        || typeof(TValue) == typeof(int?)
        || typeof(TValue) == typeof(double)
        || typeof(TValue) == typeof(double?)
        || typeof(TValue) == typeof(decimal)
        || typeof(TValue) == typeof(decimal?)
        || typeof(TValue) == typeof(DateOnly)
        || typeof(TValue) == typeof(DateOnly?)
        || typeof(TValue) == typeof(DateTime)
        || typeof(TValue) == typeof(DateTime?);

    /// <summary>
    /// Writes a value of a type the grid knows as the text of its cell.
    /// </summary>
    /// <typeparam name="TValue">The type of the column's value, one that <see cref="Knows{TValue}"/>.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="formats">The column's formats, made again when the locale or the form of the hours changes.</param>
    /// <param name="locale">The locale.</param>
    /// <param name="use24HourFormat">Whether a time shows the hours from 0 to 23.</param>
    /// <returns>The text; empty for <see langword="null"/>.</returns>
    public static string Text<TValue>(TValue value, ref CellFormats formats, LocaleData locale, bool use24HourFormat)
    {
        if (typeof(TValue) == typeof(int) || typeof(TValue) == typeof(int?))
        {
            int? number = typeof(TValue) == typeof(int) ? Unsafe.As<TValue, int>(ref value) : Unsafe.As<TValue, int?>(ref value);
            return number is { } n ? formats.Whole(locale).Format(n) : string.Empty;
        }

        if (typeof(TValue) == typeof(double) || typeof(TValue) == typeof(double?))
        {
            double? number = typeof(TValue) == typeof(double) ? Unsafe.As<TValue, double>(ref value) : Unsafe.As<TValue, double?>(ref value);
            return number is { } n ? formats.Fraction(locale).Format(n) : string.Empty;
        }

        if (typeof(TValue) == typeof(decimal) || typeof(TValue) == typeof(decimal?))
        {
            decimal? number = typeof(TValue) == typeof(decimal) ? Unsafe.As<TValue, decimal>(ref value) : Unsafe.As<TValue, decimal?>(ref value);
            return number is { } n ? formats.Fraction(locale).Format(n) : string.Empty;
        }

        if (typeof(TValue) == typeof(DateOnly) || typeof(TValue) == typeof(DateOnly?))
        {
            DateOnly? day = typeof(TValue) == typeof(DateOnly) ? Unsafe.As<TValue, DateOnly>(ref value) : Unsafe.As<TValue, DateOnly?>(ref value);
            return day is { } d ? formats.Day(locale).Of(d).ToString() : string.Empty;
        }

        if (typeof(TValue) == typeof(DateTime) || typeof(TValue) == typeof(DateTime?))
        {
            DateTime? time = typeof(TValue) == typeof(DateTime) ? Unsafe.As<TValue, DateTime>(ref value) : Unsafe.As<TValue, DateTime?>(ref value);
            return time is { } t ? formats.Time(locale, use24HourFormat).Format(t) : string.Empty;
        }

        throw new InvalidOperationException("A data grid's column of a type it has no text for gives its Format.");
    }

    /// <summary>
    /// Writes a value as a copy of the grid's rows gives it (design §13.1, "表のコピー"; the owner's decisions on Issue #1822's comment
    /// 8087930978 and Issue #2331's comment 8285285821): the text of its cell, but every digit of a fraction, and <c>True</c> or
    /// <c>False</c> for a <see cref="bool"/>. <see langword="null"/>, and a type the grid has no text for, write nothing.
    /// </summary>
    /// <typeparam name="TValue">The type of the column's value.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="formats">The column's formats.</param>
    /// <param name="text">What the text is written to, with the locale and the form of the hours.</param>
    public static void WriteCopy<TValue>(TValue value, ref CellFormats formats, ref CopyWriter text)
    {
        if (typeof(TValue) == typeof(string))
        {
            text.Write(Unsafe.As<TValue, string?>(ref value));
        }
        else if (Checks<TValue>())
        {
            text.Write(CheckOf(value) is { } check ? (check ? bool.TrueString : bool.FalseString) : null);
        }
        else if (typeof(TValue) == typeof(int) || typeof(TValue) == typeof(int?))
        {
            int? number = typeof(TValue) == typeof(int) ? Unsafe.As<TValue, int>(ref value) : Unsafe.As<TValue, int?>(ref value);
            if (number is { } n)
            {
                text.Write(formats.Whole(text.Locale).Of(n));
            }
        }
        else if (typeof(TValue) == typeof(double) || typeof(TValue) == typeof(double?))
        {
            double? number = typeof(TValue) == typeof(double) ? Unsafe.As<TValue, double>(ref value) : Unsafe.As<TValue, double?>(ref value);
            if (number is { } n)
            {
                text.Write(formats.AllDigits(text.Locale).Of(n));
            }
        }
        else if (typeof(TValue) == typeof(decimal) || typeof(TValue) == typeof(decimal?))
        {
            decimal? number = typeof(TValue) == typeof(decimal) ? Unsafe.As<TValue, decimal>(ref value) : Unsafe.As<TValue, decimal?>(ref value);
            if (number is { } n)
            {
                text.Write(formats.AllDigits(text.Locale).Of(n));
            }
        }
        else if (typeof(TValue) == typeof(DateOnly) || typeof(TValue) == typeof(DateOnly?))
        {
            DateOnly? day = typeof(TValue) == typeof(DateOnly) ? Unsafe.As<TValue, DateOnly>(ref value) : Unsafe.As<TValue, DateOnly?>(ref value);
            if (day is { } d)
            {
                text.Write(formats.Day(text.Locale).Of(d));
            }
        }
        else if (typeof(TValue) == typeof(DateTime) || typeof(TValue) == typeof(DateTime?))
        {
            DateTime? time = typeof(TValue) == typeof(DateTime) ? Unsafe.As<TValue, DateTime>(ref value) : Unsafe.As<TValue, DateTime?>(ref value);
            if (time is { } t)
            {
                text.Write(formats.Time(text.Locale, text.Use24HourFormat).Of(t));
            }
        }
    }

    /// <summary>
    /// Makes the default editor of a column of a type the grid knows, which edits the look's value and commits on Enter.
    /// </summary>
    /// <typeparam name="TValue">The type of the column's value, one that <see cref="Knows{TValue}"/>.</typeparam>
    /// <param name="look">What the grid gives the editor.</param>
    /// <param name="editors">The theme's parts.</param>
    /// <param name="sync">What writes the part's value to the look's before a commit, when the part holds a value of another type;
    /// <see langword="null"/> when it edits the look's value itself.</param>
    /// <returns>The editor.</returns>
    public static Element Editor<TValue>(DataGridEditorLook<TValue> look, DataGridEditors editors, out Action? sync)
    {
        Action commit = look.Commit;
        sync = null;
        if (typeof(TValue) == typeof(int) || typeof(TValue) == typeof(int?))
        {
            bool nullable = typeof(TValue) == typeof(int?);
            Signal<double?> number = Bridge<TValue, int, double>(
                look.Value,
                nullable,
                static n => n,
                static n => n is { } d ? (int)d : null,
                out sync
            );
            var options = new NumberBoxOptions
            {
                Min = int.MinValue,
                Max = int.MaxValue,
                Required = !nullable,
                InputError = look.InputError,
                Submitted = commit,
            };
            return editors.Number?.Invoke(number, options) ?? Primitive.NumberBox(number, options);
        }

        if (typeof(TValue) == typeof(double) || typeof(TValue) == typeof(double?))
        {
            bool nullable = typeof(TValue) == typeof(double?);
            Signal<double?> number = nullable
                ? Unsafe.As<Signal<double?>>(look.Value)
                : Bridge<TValue, double, double>(look.Value, nullable, static n => n, static n => n, out sync);
            var options = new NumberBoxOptions
            {
                AllDigits = true,
                Required = !nullable,
                InputError = look.InputError,
                Submitted = commit,
            };
            return editors.Number?.Invoke(number, options) ?? Primitive.NumberBox(number, options);
        }

        if (typeof(TValue) == typeof(decimal) || typeof(TValue) == typeof(decimal?))
        {
            bool nullable = typeof(TValue) == typeof(decimal?);
            Signal<decimal?> number = nullable
                ? Unsafe.As<Signal<decimal?>>(look.Value)
                : Bridge<TValue, decimal, decimal>(look.Value, nullable, static n => n, static n => n, out sync);
            var options = new NumberBoxOptions
            {
                AllDigits = true,
                Required = !nullable,
                InputError = look.InputError,
                Submitted = commit,
            };
            return editors.Decimal?.Invoke(number, options) ?? Primitive.NumberBox(number, options);
        }

        if (typeof(TValue) == typeof(DateOnly) || typeof(TValue) == typeof(DateOnly?))
        {
            bool nullable = typeof(TValue) == typeof(DateOnly?);
            Signal<DateOnly?> day = nullable
                ? Unsafe.As<Signal<DateOnly?>>(look.Value)
                : Bridge<TValue, DateOnly, DateOnly>(look.Value, nullable, static d => d, static d => d, out sync);
            var options = new CalendarDatePickerOptions
            {
                Required = !nullable,
                InputError = look.InputError,
                Submitted = commit,
            };
            return editors.Date?.Invoke(day, options) ?? Primitive.CalendarDatePicker(day, options);
        }

        if (typeof(TValue) == typeof(DateTime) || typeof(TValue) == typeof(DateTime?))
        {
            bool nullable = typeof(TValue) == typeof(DateTime?);
            Signal<DateTime?> time = nullable
                ? Unsafe.As<Signal<DateTime?>>(look.Value)
                : Bridge<TValue, DateTime, DateTime>(look.Value, nullable, static t => t, static t => t, out sync);
            var options = new DateTimeFieldOptions
            {
                Required = !nullable,
                InputError = look.InputError,
                Submitted = commit,
            };
            return editors.DateTime?.Invoke(time, options) ?? Primitive.DateTimeField(time, options);
        }

        throw new InvalidOperationException("A data grid's column of a type it has no editor for that edits gives its Editor.");
    }

    // The part's signal of a nullable value over the editing's copy of a column's value: it starts at the copy, and the sync writes
    // the part's value to the copy, as the column's type, before the commit takes it; a non-nullable type takes it only when it is not
    // null (the part refuses an empty text then, since it is required).
    private static Signal<TPart?> Bridge<TValue, TOwn, TPart>(
        Signal<TValue> value,
        bool nullable,
        Func<TOwn?, TPart?> toPart,
        Func<TPart?, TOwn?> toOwn,
        out Action sync
    )
        where TOwn : struct
        where TPart : struct
    {
        TValue start = value.Peek();
        TOwn? own = nullable ? Unsafe.As<TValue, TOwn?>(ref start) : Unsafe.As<TValue, TOwn>(ref start);
        Signal<TPart?> part = Signal.Create(toPart(own));
        sync = () =>
        {
            TOwn? next = toOwn(part.Peek());
            if (nullable)
            {
                value.Set(Unsafe.As<TOwn?, TValue>(ref next));
            }
            else if (next is { } given)
            {
                value.Set(Unsafe.As<TOwn, TValue>(ref given));
            }
        };
        return part;
    }
}

/// <summary>
/// The formats of a column's default text, each made when it is first used and again when the locale or the form of the hours
/// changes, so that a cell's text makes none.
/// </summary>
internal struct CellFormats
{
    private LocaleData? _locale;
    private NumberFormatter? _whole;
    private NumberFormatter? _fraction;
    private NumberFormatter? _allDigits;
    private DateFormatter? _day;
    private DateFormatter? _time;
    private bool _use24HourFormat;

    /// <summary>
    /// Gets the format of a whole number: the locale's digits and grouping.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The format.</returns>
    public NumberFormatter Whole(LocaleData locale)
    {
        Follow(locale);
        return _whole ??= NumberFormatter.Decimal(locale, new NumberOptions { MinimumFractionDigits = 0, MaximumFractionDigits = 0 });
    }

    /// <summary>
    /// Gets the format of a fraction: the locale's digits and grouping, with at most
    /// <see cref="DataGridDefaults.CellFractionDigits"/> fraction digits.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The format.</returns>
    public NumberFormatter Fraction(LocaleData locale)
    {
        Follow(locale);
        return _fraction ??= NumberFormatter.Decimal(
            locale,
            new NumberOptions { MinimumFractionDigits = 0, MaximumFractionDigits = DataGridDefaults.CellFractionDigits }
        );
    }

    /// <summary>
    /// Gets the format of a fraction with every digit, as its editor shows it and a copy gives it: the locale's digits and grouping.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The format.</returns>
    public NumberFormatter AllDigits(LocaleData locale)
    {
        Follow(locale);
        return _allDigits ??= NumberFormatter.Decimal(
            locale,
            new NumberOptions { MinimumFractionDigits = 0, MaximumFractionDigits = DoubleNumber.AllDigits }
        );
    }

    /// <summary>
    /// Gets the format of a day: the locale's year, month, and day, as a date picker writes it.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <returns>The format.</returns>
    public DateFormatter Day(LocaleData locale)
    {
        Follow(locale);
        return _day ??= DateFormatter.FromSkeleton(locale, "yMd", use24HourFormat: false);
    }

    /// <summary>
    /// Gets the format of a day and a time: the locale's year, month, day, hour, and minute, as a date and time field writes it.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <param name="use24HourFormat">Whether the hours run from 0 to 23.</param>
    /// <returns>The format.</returns>
    public DateFormatter Time(LocaleData locale, bool use24HourFormat)
    {
        Follow(locale);
        if (_time is null || _use24HourFormat != use24HourFormat)
        {
            (_time, _use24HourFormat) = (DateFormatter.FromSkeletons(locale, "yMd", "jm", use24HourFormat), use24HourFormat);
        }

        return _time;
    }

    private void Follow(LocaleData locale)
    {
        if (!ReferenceEquals(_locale, locale))
        {
            this = default;
            _locale = locale;
        }
    }
}
