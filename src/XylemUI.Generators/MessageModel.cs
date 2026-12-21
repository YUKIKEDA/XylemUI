using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace XylemUI.Generators;

/// <summary>
/// A dictionary read from its attribute and its ARB files, ready to be written.
/// </summary>
/// <param name="Namespace">The namespace of its classes, or <see langword="null"/> for the global one.</param>
/// <param name="Name">The name of its base class.</param>
/// <param name="Template">The bundle of the template's locale.</param>
/// <param name="Bundles">Every bundle, the template's included, in the order of their files' paths.</param>
/// <param name="Messages">The template's messages, in its file's order.</param>
/// <param name="BaseHours">For translations of a dictionary of another assembly, whose base is not written here, whether that base
/// takes the 24-hour setting; <see langword="null"/> for a dictionary the assembly declares.</param>
internal sealed record MessageDictionary(
    string? Namespace,
    string Name,
    Bundle Template,
    List<Bundle> Bundles,
    List<MessageDefinition> Messages,
    bool? BaseHours
)
{
    /// <summary>
    /// Gets a value indicating whether the dictionary is translations of a dictionary of another assembly.
    /// </summary>
    public bool IsTranslations => BaseHours is not null;
}

/// <summary>
/// The messages of one locale: one ARB file, and the class written for it.
/// </summary>
/// <param name="locale">The locale.</param>
/// <param name="file">The file.</param>
/// <param name="localeLocation">Where the file gives its locale.</param>
internal sealed class Bundle(LocaleTag locale, ArbFile file, Location localeLocation)
{
    /// <summary>
    /// Gets the locale.
    /// </summary>
    public LocaleTag Locale { get; } = locale;

    /// <summary>
    /// Gets the file.
    /// </summary>
    public ArbFile File { get; } = file;

    /// <summary>
    /// Gets where the file gives its locale: its <c>@@locale</c>, or else its start.
    /// </summary>
    public Location LocaleLocation { get; } = localeLocation;

    /// <summary>
    /// Gets the locale with its likely script, which the bundle is found by (design §4.11, "束を探す順").
    /// </summary>
    public LocaleTag Key { get; } = CldrLocaleMap.WithLikelyScript(locale);

    /// <summary>
    /// Gets a value indicating whether the locale is a language alone.
    /// </summary>
    public bool IsLanguage => Locale.Script is null && Locale.Region is null;

    /// <summary>
    /// Gets a value indicating whether the locale has a region.
    /// </summary>
    public bool IsRegion => Locale.Region is not null;

    /// <summary>
    /// Gets or sets the bundle of the language alone whose class this one's derives from; <see langword="null"/> for a language.
    /// </summary>
    public Bundle? Parent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the class of another bundle derives from this one's.
    /// </summary>
    public bool HasChildren { get; set; }

    /// <summary>
    /// Gets or sets the index of the entry of <c>CldrLocales</c> the locale is put on, or -1 for none (design §4.11, "ARB のロケールと
    /// CldrLocales").
    /// </summary>
    public int Entry { get; set; } = -1;

    /// <summary>
    /// Gets or sets the keys the generator found the locale leaves in the template's text, for translations declared with
    /// <c>MissingKeysAreUntranslated</c>; <see langword="null"/> when the file's <c>@@x-xylem-untranslated</c> gives them.
    /// </summary>
    public List<string>? FoundUntranslated { get; set; }

    /// <summary>
    /// Gets the messages the file translates: each key and the parts of its text.
    /// </summary>
    public Dictionary<string, List<MessagePart>> Translations { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the formats the file's metadata gives placeholders, by <see cref="FormatKey"/>: the locale's class writes those values
    /// with them.
    /// </summary>
    public Dictionary<string, MessageFormat> Formats { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns the key of a placeholder of a message in <see cref="Formats"/>.
    /// </summary>
    /// <param name="message">The message's key.</param>
    /// <param name="placeholder">The placeholder's name.</param>
    /// <returns>The key.</returns>
    public static string FormatKey(string message, string placeholder) => message + "\n" + placeholder;

    /// <summary>
    /// Returns whether the file translates a message of the template: whether its locale's class writes the message.
    /// </summary>
    /// <param name="key">The message's key.</param>
    /// <returns>Whether the file has the message.</returns>
    public bool Translates(string key) => Translations.ContainsKey(key);
}

/// <summary>
/// A message of the template, and the members written for it.
/// </summary>
/// <param name="Key">The key in the ARB files.</param>
/// <param name="Member">The member's name.</param>
/// <param name="Description">The description of the template's metadata, when it has one.</param>
/// <param name="Text">The template's text as the file writes it.</param>
/// <param name="Parameters">The parameters, in their order.</param>
/// <param name="Parts">The parts of the template's text.</param>
/// <param name="Uses">The placeholders the template's text uses, and how, in its order.</param>
internal sealed record MessageDefinition(
    string Key,
    string Member,
    string? Description,
    string Text,
    List<MessageParameter> Parameters,
    List<MessagePart> Parts,
    List<(string Name, PlaceholderUse Use)> Uses
);

/// <summary>
/// How a message's text uses a placeholder.
/// </summary>
internal enum PlaceholderUse
{
    /// <summary>
    /// Written as it is: <c>{name}</c>.
    /// </summary>
    Plain,

    /// <summary>
    /// The value of a <c>select</c>, which takes a string.
    /// </summary>
    Select,

    /// <summary>
    /// The value of a <c>plural</c>, which takes a whole number or a decimal.
    /// </summary>
    Plural,

    /// <summary>
    /// The value of a <c>selectordinal</c>, which takes a whole number.
    /// </summary>
    Ordinal,
}

/// <summary>
/// A parameter of a message's members.
/// </summary>
/// <param name="Name">The placeholder's name.</param>
/// <param name="Type">Its type.</param>
/// <param name="Format">The template's format of its value; <see langword="null"/> for a string.</param>
internal sealed record MessageParameter(string Name, MessageType Type, MessageFormat? Format);

/// <summary>
/// A type of a placeholder (design §4.11, "差し込みの型"): what an ARB's <c>type</c> names, and the C# type of the parameter.
/// </summary>
internal sealed class MessageType
{
    /// <summary>
    /// The names an ARB's <c>type</c> may give, for the messages that list them.
    /// </summary>
    public const string Names = "int, long, double, num, decimal, String, string, DateTime, DateOnly, TimeOnly, DateTimeOffset, and Element";

    private MessageType(string name, string type, bool isNumber, bool isDate, string? stringType = null)
    {
        Name = name;
        Type = type;
        IsNumber = isNumber;
        IsDate = isDate;
        StringType = stringType ?? type;
    }

    /// <summary>
    /// Gets the type of a <c>string</c>.
    /// </summary>
    public static MessageType String { get; } = new("string", "string", false, false);

    /// <summary>
    /// Gets the C# name of the type, for the messages of the diagnostics.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the type as the generated code names it: of the writer form's parameter, and of the string form's but for an element.
    /// </summary>
    public string Type { get; }

    /// <summary>
    /// Gets the type of the string form's parameter: a string for an element, else <see cref="Type"/>.
    /// </summary>
    public string StringType { get; }

    /// <summary>
    /// Gets a value indicating whether the type is a number, written with the locale's decimal format.
    /// </summary>
    public bool IsNumber { get; }

    /// <summary>
    /// Gets a value indicating whether the type is a date or a time, which needs a format.
    /// </summary>
    public bool IsDate { get; }

    /// <summary>
    /// Gets the type of a whole number, which a plural and a selectordinal take.
    /// </summary>
    public static MessageType Long { get; } = new("long", "long", true, false);

    /// <summary>
    /// Gets the type of a decimal number, which a plural takes with its visible fraction digits.
    /// </summary>
    public static MessageType Decimal { get; } = new("decimal", "decimal", true, false);

    /// <summary>
    /// Gets the type of an element, which the writer form puts in the text as an inline object and the string form takes as a string
    /// (design §4.11, "要素の差し込み").
    /// </summary>
    public static MessageType Element { get; } = new("Element", "global::XylemUI.Element", false, false, "string");

    private static MessageType Double { get; } = new("double", "double", true, false);

    private static MessageType DateTime { get; } = new("DateTime", "global::System.DateTime", false, true);

    private static MessageType DateOnly { get; } = new("DateOnly", "global::System.DateOnly", false, true);

    private static MessageType TimeOnly { get; } = new("TimeOnly", "global::System.TimeOnly", false, true);

    private static MessageType DateTimeOffset { get; } = new("DateTimeOffset", "global::System.DateTimeOffset", false, true);

    /// <summary>
    /// Reads the type an ARB's <c>type</c> names, by the design's table: Dart's and C#'s names.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The type, or <see langword="null"/> for a name the table does not have.</returns>
    public static MessageType? Read(string name) =>
        name switch
        {
            "int" or "long" => Long,
            "double" => Double,
            "num" or "decimal" => Decimal,
            "String" or "string" => String,
            "DateTime" => DateTime,
            "DateOnly" => DateOnly,
            "TimeOnly" => TimeOnly,
            "DateTimeOffset" => DateTimeOffset,
            "Element" => Element,
            _ => null,
        };
}
