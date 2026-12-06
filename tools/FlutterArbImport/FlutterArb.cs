using System.Text;
using System.Text.Json;
using XylemUI.Generators;

namespace XylemUI.Tools.FlutterArbImport;

/// <summary>
/// One ARB file of Flutter's flutter_localizations: its messages and their attributes, read as Flutter's own tool reads them
/// (dev/tools/localization/localizations_utils.dart, loadMatchingArbsIntoBundleMaps): a key that starts with @ is the attributes of
/// the key after it, any other key a message.
/// </summary>
internal sealed class FlutterArb
{
    // The suffixes of a plural's forms in Flutter's ARB files, in the order of Intl.pluralLogic's arguments.
    private static readonly string[] PluralForms = ["Zero", "One", "Two", "Few", "Many", "Other"];

    private readonly Dictionary<string, string> _messages;

    private FlutterArb(Dictionary<string, string> messages, Dictionary<string, JsonElement> attributes)
    {
        _messages = messages;
        Attributes = attributes;
    }

    /// <summary>
    /// Gets the attributes of each key, by the key without its @.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement> Attributes { get; }

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="name">The file's name, for the messages of errors.</param>
    /// <param name="bytes">The bytes of the file, UTF-8.</param>
    /// <returns>The file.</returns>
    /// <exception cref="InvalidDataException">The file is not a JSON object of strings and attribute objects.</exception>
    public static FlutterArb Read(string name, byte[] bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(name + " is not a JSON object.");
        }

        var messages = new Dictionary<string, string>(StringComparer.Ordinal);
        var attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (property.Name.StartsWith('@'))
            {
                attributes[property.Name[1..]] = property.Value.Clone();
            }
            else if (property.Value.ValueKind == JsonValueKind.String)
            {
                messages[property.Name] = property.Value.GetString()!;
            }
            else
            {
                throw new InvalidDataException(name + ": the message " + property.Name + " is not a string.");
            }
        }

        return new FlutterArb(messages, attributes);
    }

    /// <summary>
    /// Returns the variable a key's plural counts, from the key's attributes in Flutter's English file of its group
    /// (<c>"@selectedRowCountTitle": {"plural": "selectedRowCount"}</c>).
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The variable, or <see langword="null"/> when the key is no plural.</returns>
    public string? PluralOf(string key) =>
        Attributes.TryGetValue(key, out JsonElement attributes)
        && attributes.ValueKind == JsonValueKind.Object
        && attributes.TryGetProperty("plural", out JsonElement plural)
        && plural.ValueKind == JsonValueKind.String
            ? plural.GetString()
            : null;

    /// <summary>
    /// Returns the ICU text of a key, or <see langword="null"/> when the file does not have it. A plain message turns its
    /// placeholders (<c>$name</c>, <c>${name}</c>) into ICU's (<c>{name}</c>); a plural, whose forms Flutter writes as keys with
    /// suffixes (<c>keyZero</c> to <c>keyOther</c>), turns into an ICU <c>plural</c> that selects the same form as Flutter's
    /// <c>Intl.pluralLogic</c>: the forms of zero, one, and two for the exact numbers 0, 1, and 2, then the form of the locale's
    /// category, and <c>other</c> for a category whose form the file does not have.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="plural">The variable the key's plural counts, or <see langword="null"/> when the key is no plural.</param>
    /// <param name="locale">The locale of the file, whose cardinal categories a plural selects among.</param>
    /// <returns>The ICU text.</returns>
    public string? Text(string key, string? plural, LocaleTag locale)
    {
        if (plural is null)
        {
            return _messages.TryGetValue(key, out string? text) ? Convert(text, false) : null;
        }

        if (!_messages.ContainsKey(key + "Other"))
        {
            return null;
        }

        var forms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string form in PluralForms)
        {
            if (_messages.TryGetValue(key + form, out string? text))
            {
                forms[form.ToLowerInvariant()] = Convert(text, true);
            }
        }

        var builder = new StringBuilder("{").Append(plural).Append(", plural,");
        string[] exact = ["zero", "one", "two"];
        for (int i = 0; i < exact.Length; i++)
        {
            if (forms.TryGetValue(exact[i], out string? text))
            {
                _ = builder.Append(" =").Append(i).Append(" {").Append(text).Append('}');
            }
        }

        int entry = CldrLocaleMap.Map(locale);
        string categories = entry < 0 ? CldrLocaleTable.RootCardinalCategories : CldrLocaleTable.CardinalCategories[entry];
        foreach (string category in categories.Split(' '))
        {
            if (category != "other")
            {
                string text = forms.TryGetValue(category, out string? own) ? own : forms["other"];
                _ = builder.Append(' ').Append(category).Append(" {").Append(text).Append('}');
            }
        }

        return builder.Append(" other {").Append(forms["other"]).Append("}}").ToString();
    }

    /// <summary>
    /// Turns Flutter's text into ICU's: <c>$name</c> and <c>${name}</c> into <c>{name}</c>, and the characters that ICU reads with
    /// its apostrophe rule (DOUBLE_OPTIONAL) into quoted text: an apostrophe into two, a curly bracket into <c>'{'</c> or
    /// <c>'}'</c>, and, in a plural's form, # into <c>'#'</c>. A $ that no name follows is text.
    /// </summary>
    /// <param name="text">Flutter's text.</param>
    /// <param name="inPlural">Whether the text is a form of a plural, where # is the number.</param>
    /// <returns>The ICU text.</returns>
    public static string Convert(string text, bool inPlural)
    {
        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '$' && Placeholder(text, i, out string? name, out int end))
            {
                _ = builder.Append('{').Append(name).Append('}');
                i = end - 1;
                continue;
            }

            _ = c switch
            {
                '\'' => builder.Append("''"),
                '{' => builder.Append("'{'"),
                '}' => builder.Append("'}'"),
                '#' when inPlural => builder.Append("'#'"),
                _ => builder.Append(c),
            };
        }

        return builder.ToString();
    }

    // The name of a placeholder at a $ (a Dart identifier without $, alone or in braces), and the index after it.
    private static bool Placeholder(string text, int at, out string? name, out int end)
    {
        bool braced = at + 1 < text.Length && text[at + 1] == '{';
        int start = at + (braced ? 2 : 1);
        int i = start;
        while (i < text.Length && (char.IsAsciiLetter(text[i]) || text[i] == '_' || (i > start && char.IsAsciiDigit(text[i]))))
        {
            i++;
        }

        if (i == start || (braced && (i >= text.Length || text[i] != '}')))
        {
            name = null;
            end = at;
            return false;
        }

        name = text[start..i];
        end = braced ? i + 1 : i;
        return true;
    }
}
