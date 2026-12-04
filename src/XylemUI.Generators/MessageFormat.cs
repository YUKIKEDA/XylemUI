using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;

namespace XylemUI.Generators;

/// <summary>
/// The format a placeholder's value is written with (design §4.11, "数値の書式", "日付の書式"): the C# that makes it from the tables
/// of the object, and whether the object keeps it in a field of its own.
/// </summary>
internal sealed class MessageFormat : IEquatable<MessageFormat>
{
    private const int DateSkeletons = 28;
    private const string Formatter = "global::XylemUI.NumberFormatter";
    private const string Dates = "global::XylemUI.DateFormatter";

    // Flutter's 41 date skeletons (gen_l10n_types.dart, validDateFormats), in DateFormatter's order: 28 of the date, then 13 of the
    // time, of which the last of the hours (jmv, jmz, jv, jz) write a time zone.
    private static readonly string[] Skeletons =
    [
        "d",
        "E",
        "EEEE",
        "LLL",
        "LLLL",
        "M",
        "Md",
        "MEd",
        "MMM",
        "MMMd",
        "MMMEd",
        "MMMM",
        "MMMMd",
        "MMMMEEEEd",
        "QQQ",
        "QQQQ",
        "y",
        "yM",
        "yMd",
        "yMEd",
        "yMMM",
        "yMMMd",
        "yMMMEd",
        "yMMMM",
        "yMMMMd",
        "yMMMMEEEEd",
        "yQQQ",
        "yQQQQ",
        "H",
        "Hm",
        "Hms",
        "j",
        "jm",
        "jms",
        "jmv",
        "jmz",
        "jv",
        "jz",
        "m",
        "ms",
        "s",
    ];

    // Flutter's 11 number formats (gen_l10n_types.dart, _validNumberFormats) and the options each takes in intl 0.20.3's NumberFormat
    // (number_format.dart: decimalPatternDigits and decimalPercentPattern take decimalDigits; currency takes name, symbol,
    // decimalDigits, and customPattern; simpleCurrency takes name and decimalDigits; compact and compactLong take explicitSign).
    private static readonly Dictionary<string, string[]> NumberOptions = new(StringComparer.Ordinal)
    {
        ["decimalPattern"] = [],
        ["decimalPatternDigits"] = ["decimalDigits"],
        ["percentPattern"] = [],
        ["decimalPercentPattern"] = ["decimalDigits"],
        ["currency"] = ["name", "decimalDigits"],
        ["simpleCurrency"] = ["name", "decimalDigits"],
        ["compact"] = [],
        ["compactLong"] = [],
    };

    // The formats and options of intl that NumberFormatter has no counterpart of (design §4.11, "数値の書式").
    private static readonly string[] NumberFormatsWithout = ["compactCurrency", "compactSimpleCurrency", "scientificPattern"];

    private static readonly Dictionary<string, string[]> OptionsWithout = new(StringComparer.Ordinal)
    {
        ["currency"] = ["symbol", "customPattern"],
        ["compact"] = ["explicitSign"],
        ["compactLong"] = ["explicitSign"],
    };

    private MessageFormat(string create, bool isField, bool usesHours, string fieldType)
    {
        Create = create;
        IsField = isField;
        UsesHours = usesHours;
        FieldType = fieldType;
    }

    /// <summary>
    /// Gets the format of a number with no format: the decimal format of the tables (design §4.11, "書式を書かない数の差し込み").
    /// </summary>
    public static MessageFormat Decimal { get; } = new("this.Tables.DecimalFormat", false, false, Formatter);

    private static MessageFormat Percent { get; } = new("this.Tables.PercentFormat", false, false, Formatter);

    /// <summary>
    /// Gets the C# that makes the format: of <c>tables</c> and <c>use24HourFormat</c> when it is a field's, else an expression read
    /// where the value is written.
    /// </summary>
    public string Create { get; }

    /// <summary>
    /// Gets a value indicating whether the object makes the format once and keeps it in a field; else <see cref="Create"/> reads a
    /// format the tables keep.
    /// </summary>
    public bool IsField { get; }

    /// <summary>
    /// Gets a value indicating whether the format reads the OS's 24-hour setting: a skeleton with <c>j</c> (design §4.11, "12 時間と
    /// 24 時間").
    /// </summary>
    public bool UsesHours { get; }

    /// <summary>
    /// Gets the type of the format, for a field.
    /// </summary>
    public string FieldType { get; }

    /// <summary>
    /// Reads the format of a placeholder of a type.
    /// </summary>
    /// <param name="format">The format its metadata gives, or <see langword="null"/> for none.</param>
    /// <param name="type">The placeholder's type.</param>
    /// <param name="error">What makes the format one the generator cannot write, for the message of XYLEM022; else
    /// <see langword="null"/>.</param>
    /// <returns>The format; <see langword="null"/> for a string, which has none, and when <paramref name="error"/> is set.</returns>
    public static MessageFormat? Read(ArbFormat? format, MessageType type, out string? error)
    {
        error = null;
        if (format is not null && format.IsCustomDateFormat)
        {
            // Flutter's isCustomDateFormat writes a pattern of the app's own (design §4.11, "isCustomDateFormat").
            error =
                "has \"isCustomDateFormat\": true, a date pattern of its own, which the generator does not take; write one of Flutter's 41 date skeletons";
            return null;
        }

        if (type.IsDate)
        {
            return ReadDate(format, type, out error);
        }

        if (!type.IsNumber)
        {
            if (format?.Name is not null || format?.Options.Count > 0)
            {
                error = "has the type '" + type.Name + "' and a format, which only a number or a date takes";
            }

            return null;
        }

        if (format is null || (format.Name is null && format.Options.Count == 0))
        {
            return Decimal;
        }

        return ReadNumber(format, type, out error);
    }

    /// <inheritdoc/>
    public bool Equals(MessageFormat? other) => other is not null && Create == other.Create;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is MessageFormat other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Create);

    private static MessageFormat? ReadNumber(ArbFormat format, MessageType type, out string? error)
    {
        error = null;
        string? name = format.Name;
        if (name is null)
        {
            error = "has \"optionalParameters\" and no \"format\"";
            return null;
        }

        if (Array.IndexOf(NumberFormatsWithout, name) >= 0)
        {
            error = "has the format \"" + name + "\", which XylemUI's NumberFormatter has no counterpart of";
            return null;
        }

        if (!NumberOptions.TryGetValue(name, out string[]? taken))
        {
            error =
                Array.IndexOf(Skeletons, name) >= 0 || name.IndexOf('+') >= 0
                    ? "has the type '" + type.Name + "' and the date format \"" + name + "\""
                    : "has the format \"" + name + "\", which is not one of Flutter's number formats";
            return null;
        }

        int? digits = null;
        string? currency = null;
        foreach (ArbOption option in format.Options)
        {
            if (OptionsWithout.TryGetValue(name, out string[]? without) && Array.IndexOf(without, option.Name) >= 0)
            {
                error =
                    "has the optional parameter \""
                    + option.Name
                    + "\" of the format \""
                    + name
                    + "\", which XylemUI's NumberFormatter has no counterpart of";
                return null;
            }

            if (Array.IndexOf(taken, option.Name) < 0)
            {
                error = "has the optional parameter \"" + option.Name + "\", which the format \"" + name + "\" does not take";
                return null;
            }

            if (option.Name == "decimalDigits")
            {
                // NumberFormatter takes up to 999 digits, ICU's bound (design §4.11, "桁の数の上限").
                if (option.IsString || !int.TryParse(option.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value > 999)
                {
                    error = "has the decimalDigits " + option.Value + ", which is not a whole number from 0 to 999";
                    return null;
                }

                digits = value;
            }
            else if (!IsCurrencyCode(option.Value))
            {
                // NumberFormatter.Currency takes three upper-case ASCII letters, which no JSON number, true, false, or null is.
                error = "has the currency name " + option.Value + ", which is not an ISO 4217 code of three upper-case letters";
                return null;
            }
            else
            {
                currency = option.Value;
            }
        }

        string options = digits is null
            ? string.Empty
            : ", new global::XylemUI.NumberOptions { MinimumFractionDigits = "
                + digits.Value.ToString(CultureInfo.InvariantCulture)
                + ", MaximumFractionDigits = "
                + digits.Value.ToString(CultureInfo.InvariantCulture)
                + " }";
        switch (name)
        {
            case "decimalPattern":
                return Decimal;
            case "percentPattern":
                return Percent;
            case "decimalPatternDigits":
                return digits is null ? Decimal : Field(Formatter + ".Decimal(tables" + options + ")");
            case "decimalPercentPattern":
                return digits is null ? Percent : Field(Formatter + ".Percent(tables" + options + ")");
            case "compact":
                return Field(Formatter + ".Compact(tables, global::XylemUI.CompactStyle.Short)");
            case "compactLong":
                return Field(Formatter + ".Compact(tables, global::XylemUI.CompactStyle.Long)");
        }

        if (currency is null)
        {
            // intl takes the locale's default currency; XylemUI's tables have none (design §4.11, "name の無い通貨").
            error =
                "has the format \"" + name + "\" and no \"name\" in its optionalParameters; XylemUI's tables have no default currency of a locale";
            return null;
        }

        string code = SymbolDisplay.FormatLiteral(currency, quote: true);
        if (name == "simpleCurrency")
        {
            // simpleCurrency is the narrow symbol of Currency (design §4.11, "数値の書式").
            string narrow = digits is null
                ? ", new global::XylemUI.NumberOptions { NarrowCurrencySymbol = true }"
                : options.Substring(0, options.Length - 2) + ", NarrowCurrencySymbol = true }";
            return Field(Formatter + ".Currency(tables, " + code + narrow + ")");
        }

        return Field(Formatter + ".Currency(tables, " + code + options + ")");
    }

    private static MessageFormat? ReadDate(ArbFormat? format, MessageType type, out string? error)
    {
        error = null;
        if (format?.Name is null)
        {
            // A default skeleton would drop the fields it does not have (design §4.11, "format の無い日付").
            error = "has the type '" + type.Name + "' and no \"format\", which a date or a time needs";
            return null;
        }

        string name = format.Name;
        if (format.Options.Count > 0)
        {
            error = "has \"optionalParameters\", which no date format takes";
            return null;
        }

        string[] parts = name.Split('+');
        int[] indices = [.. parts.Select(static p => Array.IndexOf(Skeletons, p))];
        if (indices.Any(static i => i < 0))
        {
            string wrong = parts[Array.IndexOf(indices, -1)];
            error =
                NumberOptions.ContainsKey(name) || Array.IndexOf(NumberFormatsWithout, name) >= 0
                    ? "has the type '" + type.Name + "' and the number format \"" + name + "\""
                    : "has the format \"" + name + "\", whose \"" + wrong + "\" is not one of Flutter's 41 date skeletons";
            return null;
        }

        // A format joined with + is a date skeleton and a time skeleton (design §4.11, "+ の連結"), which DateFormatter.FromSkeletons
        // joins with the locale's pattern.
        if (parts.Length > 2 || (parts.Length == 2 && (indices[0] >= DateSkeletons || indices[1] < DateSkeletons)))
        {
            error = "has the format \"" + name + "\", which joins with + other than one date skeleton and one time skeleton after it";
            return null;
        }

        bool hasDate = indices[0] < DateSkeletons;
        bool hasTime = indices[indices.Length - 1] >= DateSkeletons;
        bool hasZone = parts.Any(static p => p is "jmv" or "jmz" or "jv" or "jz");
        string? misfit = type.Name switch
        {
            "DateOnly" when hasTime => "writes a time, which a DateOnly has not",
            "TimeOnly" when hasDate => "writes a date, which a TimeOnly has not",
            "DateTime" or "DateOnly" or "TimeOnly" when hasZone => "writes a time zone, which only a DateTimeOffset has",
            _ => null,
        };
        if (misfit is not null)
        {
            error = "has the type '" + type.Name + "' and the format \"" + name + "\", which " + misfit;
            return null;
        }

        bool hours = parts.Any(static p => p.IndexOf('j') >= 0);
        string clock = hours ? "use24HourFormat" : "false";
        string create =
            parts.Length == 1
                ? Dates + ".FromSkeleton(tables, " + Quote(parts[0]) + ", " + clock + ")"
                : Dates + ".FromSkeletons(tables, " + Quote(parts[0]) + ", " + Quote(parts[1]) + ", " + clock + ")";
        return new MessageFormat(create, true, hours, Dates);
    }

    private static MessageFormat Field(string create) => new(create, true, false, Formatter);

    private static bool IsCurrencyCode(string value) => value.Length == 3 && value.All(static c => c is >= 'A' and <= 'Z');

    private static string Quote(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}
