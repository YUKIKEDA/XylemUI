using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace XylemUI.Generators;

/// <summary>
/// Reads an ARB file (design §4.11, "ARB を読む所"): a JSON object whose keys are the messages, the <c>@key</c> entries of their
/// metadata, and the global attributes that start with <c>@@</c>. The JSON is read by a small reader of RFC 8259, with no dependency,
/// so that an error names its line and column.
/// </summary>
internal static class ArbReader
{
    private const string LocaleAttribute = "@@locale";
    private const string UntranslatedAttribute = "@@x-xylem-untranslated";

    /// <summary>
    /// Reads one file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellation">The token that stops the read.</param>
    /// <returns>What the file holds, or the first error found in it.</returns>
    public static ArbFile Read(AdditionalText file, CancellationToken cancellation)
    {
        SourceText? text = file.GetText(cancellation);
        if (text is null)
        {
            return ArbFile.Failed(file.Path, "the file cannot be read", Location(file.Path, null, 0, 0));
        }

        return Read(file.Path, text);
    }

    /// <summary>
    /// Reads the text of one file.
    /// </summary>
    /// <param name="path">The file's path.</param>
    /// <param name="text">Its text.</param>
    /// <returns>What the file holds, or the first error found in it.</returns>
    public static ArbFile Read(string path, SourceText text)
    {
        string source = text.ToString();
        var parser = new JsonParser(source);
        JsonNode root;
        try
        {
            root = parser.ReadDocument();
        }
        catch (JsonException error)
        {
            return ArbFile.Failed(path, error.Message, Location(path, text, error.Position, 0));
        }

        if (root is not JsonObjectNode document)
        {
            return ArbFile.Failed(path, "the file is not a JSON object", Location(path, text, root.Start, root.Length));
        }

        var messages = ImmutableArray.CreateBuilder<ArbMessage>();
        var metadata = ImmutableArray.CreateBuilder<ArbMetadata>();
        ArbValue? locale = null;
        ArbList? untranslated = null;
        foreach (JsonMember member in document.Members)
        {
            if (member.Key.StartsWith("@@", StringComparison.Ordinal))
            {
                if (member.Key == LocaleAttribute)
                {
                    if (member.Value is not JsonStringNode value)
                    {
                        return Shape(path, text, member.Value, "the value of @@locale is not a string");
                    }

                    locale = new ArbValue(value.Value, Location(path, text, value.Start, value.Length));
                }
                else if (member.Key == UntranslatedAttribute)
                {
                    // A value that is not a list of strings is an error, not dropped: the keys it meant to list would be warned of as
                    // untranslated, with no reason given (design §4.11, "独自の属性").
                    if (member.Value is not JsonArrayNode array)
                    {
                        return Shape(path, text, member.Value, "the value of @@x-xylem-untranslated is not an array of strings");
                    }

                    var keys = ImmutableArray.CreateBuilder<string>();
                    foreach (JsonNode item in array.Items)
                    {
                        if (item is not JsonStringNode key)
                        {
                            return Shape(path, text, item, "the value of @@x-xylem-untranslated is not an array of strings");
                        }

                        keys.Add(key.Value);
                    }

                    untranslated = new ArbList(new EquatableArray<string>(keys.ToImmutable()), Location(path, text, array.Start, array.Length));
                }

                // The other global attributes (@@last_modified, @@author, @@x-...) are the translation tools'.
                continue;
            }

            if (member.Key.StartsWith("@", StringComparison.Ordinal))
            {
                ArbMetadata? entry = ReadMetadata(path, text, member, out ArbFile? failed);
                if (failed is not null)
                {
                    return failed;
                }

                metadata.Add(entry!);
                continue;
            }

            if (member.Value is not JsonStringNode message)
            {
                return Shape(path, text, member.Value, "the value of the message '" + member.Key + "' is not a string");
            }

            messages.Add(new ArbMessage(member.Key, message.Value, Location(path, text, message.Start, message.Length)));
        }

        return new ArbFile(
            path,
            null,
            null,
            locale,
            untranslated,
            new EquatableArray<ArbMessage>(messages.ToImmutable()),
            new EquatableArray<ArbMetadata>(metadata.ToImmutable())
        );
    }

    // The metadata of a message: an object whose placeholders are an object of objects, each with a string type and a format.
    private static ArbMetadata? ReadMetadata(string path, SourceText text, JsonMember member, out ArbFile? failed)
    {
        failed = null;
        string key = member.Key.Substring(1);
        if (member.Value is not JsonObjectNode value)
        {
            failed = Shape(path, text, member.Value, "the metadata of '" + key + "' is not an object");
            return null;
        }

        var placeholders = ImmutableArray.CreateBuilder<ArbPlaceholder>();
        foreach (JsonMember field in value.Members)
        {
            if (field.Key != "placeholders")
            {
                continue;
            }

            if (field.Value is not JsonObjectNode list)
            {
                failed = Shape(path, text, field.Value, "the placeholders of '" + key + "' are not an object");
                return null;
            }

            foreach (JsonMember placeholder in list.Members)
            {
                if (placeholder.Value is not JsonObjectNode fields)
                {
                    failed = Shape(path, text, placeholder.Value, "the placeholder '" + placeholder.Key + "' of '" + key + "' is not an object");
                    return null;
                }

                string? type = null;
                foreach (JsonMember property in fields.Members)
                {
                    if (property.Key == "type")
                    {
                        if (property.Value is not JsonStringNode typeName)
                        {
                            failed = Shape(path, text, property.Value, "the type of the placeholder '" + placeholder.Key + "' is not a string");
                            return null;
                        }

                        type = typeName.Value;
                    }
                }

                if (!ReadFormat(path, text, placeholder, fields, out ArbFormat? format, out failed))
                {
                    return null;
                }

                placeholders.Add(
                    new ArbPlaceholder(
                        placeholder.Key,
                        type,
                        format,
                        Location(path, text, placeholder.KeyStart, placeholder.Value.Start + placeholder.Value.Length - placeholder.KeyStart)
                    )
                );
            }
        }

        string? description = null;
        foreach (JsonMember field in value.Members)
        {
            if (field.Key == "description" && field.Value is JsonStringNode said)
            {
                description = said.Value;
            }
        }

        return new ArbMetadata(key, description, new EquatableArray<ArbPlaceholder>(placeholders.ToImmutable()));
    }

    // The format of a placeholder (design §4.11, "書式の指定"): Flutter's format, optionalParameters, and isCustomDateFormat. Their
    // shapes are Flutter's: a string, an object of strings and numbers, and a boolean or the string "true" or "false". Which names
    // and values the generator can write is checked where the placeholder's type is known.
    private static bool ReadFormat(
        string path,
        SourceText text,
        JsonMember placeholder,
        JsonObjectNode fields,
        out ArbFormat? format,
        out ArbFile? failed
    )
    {
        format = null;
        failed = null;
        string? name = null;
        var options = ImmutableArray.CreateBuilder<ArbOption>();
        bool custom = false;
        bool any = false;
        foreach (JsonMember property in fields.Members)
        {
            switch (property.Key)
            {
                case "format":
                    if (property.Value is not JsonStringNode value)
                    {
                        failed = Shape(path, text, property.Value, "the format of the placeholder '" + placeholder.Key + "' is not a string");
                        return false;
                    }

                    name = value.Value;
                    any = true;
                    break;
                case "optionalParameters":
                    if (property.Value is not JsonObjectNode list)
                    {
                        failed = Shape(
                            path,
                            text,
                            property.Value,
                            "the optionalParameters of the placeholder '" + placeholder.Key + "' are not an object"
                        );
                        return false;
                    }

                    foreach (JsonMember option in list.Members)
                    {
                        bool isString = option.Value is JsonStringNode;
                        string optionValue = option.Value is JsonStringNode s ? s.Value : Raw(text, option.Value);
                        if (option.Value is not (JsonStringNode or JsonLiteralNode))
                        {
                            failed = Shape(
                                path,
                                text,
                                option.Value,
                                "the optional parameter '" + option.Key + "' of the placeholder '" + placeholder.Key + "' is not a string or a number"
                            );
                            return false;
                        }

                        options.Add(
                            new ArbOption(
                                option.Key,
                                isString,
                                optionValue,
                                Location(path, text, option.KeyStart, option.Value.Start + option.Value.Length - option.KeyStart)
                            )
                        );
                    }

                    any = true;
                    break;
                case "isCustomDateFormat":
                    string written = property.Value is JsonStringNode said ? said.Value : Raw(text, property.Value);
                    if (written is not ("true" or "false"))
                    {
                        failed = Shape(
                            path,
                            text,
                            property.Value,
                            "the isCustomDateFormat of the placeholder '" + placeholder.Key + "' is not true or false"
                        );
                        return false;
                    }

                    custom = written == "true";
                    any = true;
                    break;
            }
        }

        if (any)
        {
            format = new ArbFormat(
                name,
                new EquatableArray<ArbOption>(options.ToImmutable()),
                custom,
                Location(path, text, placeholder.KeyStart, placeholder.Value.Start + placeholder.Value.Length - placeholder.KeyStart)
            );
        }

        return true;
    }

    // The JSON text of a value as the file writes it.
    private static string Raw(SourceText text, JsonNode node) => text.ToString(new TextSpan(node.Start, node.Length));

    private static ArbFile Shape(string path, SourceText text, JsonNode node, string message) =>
        ArbFile.Failed(path, message, Location(path, text, node.Start, node.Length));

    private static LocationInfo Location(string path, SourceText? text, int start, int length)
    {
        var span = new TextSpan(start, length);
        return new LocationInfo(path, span, text is null ? default : text.Lines.GetLinePositionSpan(span));
    }

    // A JSON value and where it is in the text.
    private abstract class JsonNode(int start, int length)
    {
        public int Start { get; } = start;

        public int Length { get; } = length;
    }

    private sealed class JsonStringNode(int start, int length, string value) : JsonNode(start, length)
    {
        public string Value { get; } = value;
    }

    private sealed class JsonObjectNode(int start, int length, List<JsonMember> members) : JsonNode(start, length)
    {
        public List<JsonMember> Members { get; } = members;
    }

    private sealed class JsonArrayNode(int start, int length, List<JsonNode> items) : JsonNode(start, length)
    {
        public List<JsonNode> Items { get; } = items;
    }

    // A number, true, false, or null: the ARB reads none of their values.
    private sealed class JsonLiteralNode(int start, int length) : JsonNode(start, length);

    private sealed class JsonMember(string key, int keyStart, JsonNode value)
    {
        public string Key { get; } = key;

        public int KeyStart { get; } = keyStart;

        public JsonNode Value { get; } = value;
    }

    private sealed class JsonException(string message, int position) : Exception(message)
    {
        public int Position { get; } = position;
    }

    // RFC 8259, with a key given twice in one object refused: a translation tool would keep one of the two, and which is not said.
    private sealed class JsonParser(string text)
    {
        // An ARB file is an object of strings and of objects a few levels deep; a reader that recursed without a limit would let a file
        // of nested brackets overflow the compiler's stack.
        private const int DeepestNesting = 64;

        private int _position;
        private int _depth;

        public JsonNode ReadDocument()
        {
            // A byte order mark that the text kept.
            if (_position < text.Length && text[_position] == '﻿')
            {
                _position++;
            }

            SkipWhitespace();
            JsonNode value = ReadValue();
            SkipWhitespace();
            if (_position < text.Length)
            {
                throw new JsonException("the JSON value ends before the end of the file", _position);
            }

            return value;
        }

        private JsonNode ReadValue()
        {
            if (_position >= text.Length)
            {
                throw new JsonException("the JSON ends where a value is expected", _position);
            }

            char c = text[_position];
            switch (c)
            {
                case '{':
                    return ReadObject();
                case '[':
                    return ReadArray();
                case '"':
                    int start = _position;
                    string value = ReadString();
                    return new JsonStringNode(start, _position - start, value);
                case 't':
                    return ReadWord("true");
                case 'f':
                    return ReadWord("false");
                case 'n':
                    return ReadWord("null");
                default:
                    if (c == '-' || (c >= '0' && c <= '9'))
                    {
                        return ReadNumber();
                    }

                    throw new JsonException("the character '" + c + "' starts no JSON value", _position);
            }
        }

        private JsonObjectNode ReadObject()
        {
            int start = Enter();
            var members = new List<JsonMember>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            SkipWhitespace();
            if (Peek() == '}')
            {
                _position++;
                _depth--;
                return new JsonObjectNode(start, _position - start, members);
            }

            while (true)
            {
                SkipWhitespace();
                if (Peek() != '"')
                {
                    throw new JsonException("a key of the JSON object is not a string", _position);
                }

                int keyStart = _position;
                string key = ReadString();
                if (!keys.Add(key))
                {
                    throw new JsonException("the key '" + key + "' is given twice in one object", keyStart);
                }

                SkipWhitespace();
                Expect(':');
                SkipWhitespace();
                members.Add(new JsonMember(key, keyStart, ReadValue()));
                SkipWhitespace();
                if (Peek() == ',')
                {
                    _position++;
                    continue;
                }

                Expect('}');
                _depth--;
                return new JsonObjectNode(start, _position - start, members);
            }
        }

        private JsonArrayNode ReadArray()
        {
            int start = Enter();
            var items = new List<JsonNode>();
            SkipWhitespace();
            if (Peek() == ']')
            {
                _position++;
                _depth--;
                return new JsonArrayNode(start, _position - start, items);
            }

            while (true)
            {
                SkipWhitespace();
                items.Add(ReadValue());
                SkipWhitespace();
                if (Peek() == ',')
                {
                    _position++;
                    continue;
                }

                Expect(']');
                _depth--;
                return new JsonArrayNode(start, _position - start, items);
            }
        }

        private string ReadString()
        {
            int start = _position++;
            var value = new StringBuilder();
            while (true)
            {
                if (_position >= text.Length)
                {
                    throw new JsonException("the JSON string has no closing quote", start);
                }

                char c = text[_position++];
                if (c == '"')
                {
                    if (HasUnpairedSurrogate(value))
                    {
                        throw new JsonException("the JSON string holds a surrogate that is not one of a pair", start);
                    }

                    return value.ToString();
                }

                if (c < ' ')
                {
                    throw new JsonException("a JSON string holds a control character that is not escaped", _position - 1);
                }

                if (c != '\\')
                {
                    _ = value.Append(c);
                    continue;
                }

                if (_position >= text.Length)
                {
                    throw new JsonException("the JSON string has no closing quote", start);
                }

                char escape = text[_position++];
                switch (escape)
                {
                    case '"' or '\\' or '/':
                        _ = value.Append(escape);
                        break;
                    case 'b':
                        _ = value.Append('\b');
                        break;
                    case 'f':
                        _ = value.Append('\f');
                        break;
                    case 'n':
                        _ = value.Append('\n');
                        break;
                    case 'r':
                        _ = value.Append('\r');
                        break;
                    case 't':
                        _ = value.Append('\t');
                        break;
                    case 'u':
                        if (
                            _position + 4 > text.Length
                            || !ushort.TryParse(
                                text.Substring(_position, 4),
                                NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture,
                                out ushort code
                            )
                        )
                        {
                            throw new JsonException("the escape \\u is not followed by 4 hexadecimal digits", _position - 2);
                        }

                        _ = value.Append((char)code);
                        _position += 4;
                        break;
                    default:
                        throw new JsonException("the escape \\" + escape + " is not one of JSON's", _position - 2);
                }
            }
        }

        private JsonLiteralNode ReadWord(string word)
        {
            if (string.CompareOrdinal(text, _position, word, 0, word.Length) != 0)
            {
                throw new JsonException("the character '" + text[_position] + "' starts no JSON value", _position);
            }

            int start = _position;
            _position += word.Length;
            return new JsonLiteralNode(start, word.Length);
        }

        // number = [ minus ] int [ frac ] [ exp ]
        private JsonLiteralNode ReadNumber()
        {
            int start = _position;
            if (Peek() == '-')
            {
                _position++;
            }

            if (Peek() == '0')
            {
                _position++;
            }
            else if (!Digits())
            {
                throw new JsonException("the JSON number has no digits", start);
            }

            if (Peek() == '.')
            {
                _position++;
                if (!Digits())
                {
                    throw new JsonException("the JSON number has no digits after its point", start);
                }
            }

            if (Peek() is 'e' or 'E')
            {
                _position++;
                if (Peek() is '+' or '-')
                {
                    _position++;
                }

                if (!Digits())
                {
                    throw new JsonException("the JSON number has no digits in its exponent", start);
                }
            }

            return new JsonLiteralNode(start, _position - start);
        }

        private bool Digits()
        {
            int start = _position;
            while (Peek() is >= '0' and <= '9')
            {
                _position++;
            }

            return _position > start;
        }

        // A JSON escape names a UTF-16 unit, and a high surrogate with no low one after it (or a low one alone) is no character.
        private static bool HasUnpairedSurrogate(StringBuilder value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                }
                else if (char.IsSurrogate(value[i]))
                {
                    return true;
                }
            }

            return false;
        }

        // Moves past the bracket that opens an object or an array, one level deeper.
        private int Enter()
        {
            if (++_depth > DeepestNesting)
            {
                throw new JsonException("the JSON nests objects and arrays deeper than 64 levels", _position);
            }

            return _position++;
        }

        private char Peek() => _position < text.Length ? text[_position] : '\0';

        private void Expect(char c)
        {
            if (Peek() != c)
            {
                throw new JsonException(
                    _position < text.Length ? "'" + c + "' is expected where '" + text[_position] + "' is" : "'" + c + "' is expected at the end",
                    _position
                );
            }

            _position++;
        }

        private void SkipWhitespace()
        {
            while (Peek() is ' ' or '\t' or '\n' or '\r')
            {
                _position++;
            }
        }
    }
}

/// <summary>
/// What an ARB file holds, or the first error in it (design §4.11). Every part compares by value, so that a step of the generator
/// whose files did not change is not run again.
/// </summary>
/// <param name="Path">The file's path.</param>
/// <param name="Error">The first error in the file, which makes it unreadable; <see langword="null"/> when it was read.</param>
/// <param name="ErrorLocation">Where the error is.</param>
/// <param name="Locale">The value of <c>@@locale</c>, when the file has one.</param>
/// <param name="Untranslated">The value of <c>@@x-xylem-untranslated</c>, when the file has one.</param>
/// <param name="Messages">The messages, in the file's order.</param>
/// <param name="Metadata">The <c>@key</c> entries, in the file's order.</param>
internal sealed record ArbFile(
    string Path,
    string? Error,
    LocationInfo? ErrorLocation,
    ArbValue? Locale,
    ArbList? Untranslated,
    EquatableArray<ArbMessage> Messages,
    EquatableArray<ArbMetadata> Metadata
)
{
    /// <summary>
    /// Makes the result of a file that cannot be read.
    /// </summary>
    /// <param name="path">The file's path.</param>
    /// <param name="error">What is wrong.</param>
    /// <param name="location">Where.</param>
    /// <returns>The result.</returns>
    public static ArbFile Failed(string path, string error, LocationInfo location) => new(path, error, location, null, null, default, default);
}

/// <summary>
/// A string value of an ARB file and where it is.
/// </summary>
/// <param name="Value">The value.</param>
/// <param name="Location">Where the value is.</param>
internal sealed record ArbValue(string Value, LocationInfo Location);

/// <summary>
/// A list of strings of an ARB file and where it is.
/// </summary>
/// <param name="Values">The strings.</param>
/// <param name="Location">Where the list is.</param>
internal sealed record ArbList(EquatableArray<string> Values, LocationInfo Location);

/// <summary>
/// A message of an ARB file.
/// </summary>
/// <param name="Key">The key.</param>
/// <param name="Text">The text, with JSON's escapes read.</param>
/// <param name="Location">Where the text's JSON string is.</param>
internal sealed record ArbMessage(string Key, string Text, LocationInfo Location);

/// <summary>
/// The metadata of a message (<c>@key</c>).
/// </summary>
/// <param name="Key">The message's key.</param>
/// <param name="Description">The description, when there is one.</param>
/// <param name="Placeholders">The placeholders, in the file's order.</param>
internal sealed record ArbMetadata(string Key, string? Description, EquatableArray<ArbPlaceholder> Placeholders);

/// <summary>
/// A placeholder of a message's metadata.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Type">The type as the file writes it, when it has one.</param>
/// <param name="Format">Its <c>format</c>, <c>optionalParameters</c>, and <c>isCustomDateFormat</c>; <see langword="null"/> when it
/// has none of them.</param>
/// <param name="Location">Where the placeholder is.</param>
internal sealed record ArbPlaceholder(string Name, string? Type, ArbFormat? Format, LocationInfo Location);

/// <summary>
/// The format a placeholder's metadata gives (design §4.11, "書式の指定"): Flutter's <c>format</c>, <c>optionalParameters</c>, and
/// <c>isCustomDateFormat</c>.
/// </summary>
/// <param name="Name">The value of <c>format</c>, when the placeholder has one.</param>
/// <param name="Options">The members of <c>optionalParameters</c>, in the file's order.</param>
/// <param name="IsCustomDateFormat">Whether <c>isCustomDateFormat</c> is <c>true</c>.</param>
/// <param name="Location">Where the placeholder is.</param>
internal sealed record ArbFormat(string? Name, EquatableArray<ArbOption> Options, bool IsCustomDateFormat, LocationInfo Location);

/// <summary>
/// A member of a placeholder's <c>optionalParameters</c>.
/// </summary>
/// <param name="Name">The member's key.</param>
/// <param name="IsString">Whether the value is a JSON string.</param>
/// <param name="Value">The string's value, or the JSON text of a number, <c>true</c>, <c>false</c>, or <c>null</c>.</param>
/// <param name="Location">Where the member is.</param>
internal sealed record ArbOption(string Name, bool IsString, string Value, LocationInfo Location);
