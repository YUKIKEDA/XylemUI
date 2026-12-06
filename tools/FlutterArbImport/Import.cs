using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using XylemUI.Generators;

namespace XylemUI.Tools.FlutterArbImport;

/// <summary>
/// Makes the ARB files of the primitives' translations from Flutter's (design §4.11, "取り込みの道具"): for each locale, the keys that
/// the template marks with <c>x-xylem-flutter</c>, with the text of the marked group's file, the keys written by hand kept as they are,
/// and <c>@@x-xylem-untranslated</c>.
/// </summary>
internal sealed class Import
{
    /// <summary>
    /// The attribute of a key that names the group of Flutter's files it is taken from, in the template and in the files the tool
    /// writes; a key in a translation without it is written by hand.
    /// </summary>
    public const string FlutterAttribute = "x-xylem-flutter";

    /// <summary>
    /// The attribute of a key written by hand in a translation in place of Flutter's text of a key the template marks, with the
    /// reason: Flutter's fr_CA swaps Page Up and Page Down (PR #1076's review, the owner's decision on Issue #1058). The tool keeps
    /// the key as it is; a key written by hand without it, of a key the template marks, stops the tool.
    /// </summary>
    public const string ReplacesAttribute = "x-xylem-replaces-flutter";

    private const string UntranslatedAttribute = "@@x-xylem-untranslated";
    private const string Prefix = "primitives_";

    private static readonly JavaScriptEncoder Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;

    // The regions whose script Flutter's tool takes as Hant (localizations_utils.dart, LocaleInfo.fromString): the data of the first
    // of them, in the order of the file names, is also the data of zh_Hant, which Flutter adds when no file names it.
    private static readonly string[] HantRegions = ["HK", "MO", "TW"];

    private readonly List<(string Key, string? Group)> _template;
    private readonly Dictionary<string, string> _english;
    private readonly Dictionary<(string Group, string Locale), FlutterArb> _flutter;
    private readonly Dictionary<string, Existing> _existing;

    /// <summary>
    /// Initializes the import.
    /// </summary>
    /// <param name="template">The bytes of the template ARB (primitives_en.arb).</param>
    /// <param name="flutter">The bytes of Flutter's ARB files, by their names (material_ja.arb).</param>
    /// <param name="existing">The bytes of the translations' ARB files there are now, by their names (primitives_ja.arb).</param>
    /// <exception cref="InvalidDataException">A file cannot be read, a key written by hand is marked in the template, or the
    /// template marks a key whose group has no English file.</exception>
    public Import(byte[] template, IReadOnlyDictionary<string, byte[]> flutter, IReadOnlyDictionary<string, byte[]> existing)
    {
        (_template, _english) = ReadTemplate(template);
        _flutter = [];
        foreach ((string name, byte[] bytes) in flutter)
        {
            string stem = Path.GetFileNameWithoutExtension(name);
            int underscore = stem.IndexOf('_', StringComparison.Ordinal);
            _flutter[(stem[..underscore], stem[(underscore + 1)..])] = FlutterArb.Read(name, bytes);
        }

        foreach ((string key, string? group) in _template)
        {
            if (group is not null && !_flutter.ContainsKey((group, "en")))
            {
                throw new InvalidDataException("The template takes " + key + " from " + group + ", which has no file " + group + "_en.arb.");
            }
        }

        _existing = [];
        foreach ((string name, byte[] bytes) in existing)
        {
            var file = Existing.Read(name, bytes);
            foreach (string key in file.HandWritten.Keys)
            {
                if (_template.Exists(entry => entry.Key == key && entry.Group is not null) && !file.HandWritten[key].Replaces)
                {
                    throw new InvalidDataException(
                        name
                            + ": "
                            + key
                            + " is written by hand, and the template now takes it from Flutter ("
                            + FlutterAttribute
                            + "). Keep one of the two: remove the key from the file, or the attribute from the template; or give the key "
                            + ReplacesAttribute
                            + " with the reason, to keep it in place of Flutter's text."
                    );
                }
            }

            _existing[LocaleName(name)] = file;
        }
    }

    /// <summary>
    /// Makes the files: the text of each file to write, by its name, and the names of the files there are now that the import does not
    /// write, which are to be deleted.
    /// </summary>
    /// <returns>The files to write, in the order of their names, and the files to delete.</returns>
    public (SortedDictionary<string, string> Write, List<string> Delete) Run()
    {
        // The values of the marked keys, by locale as Flutter's files name it.
        var values = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (string locale in _flutter.Keys.Select(file => file.Locale).Distinct())
        {
            if (locale != "en")
            {
                values[locale] = Values(locale, locale);
            }
        }

        // zh_Hant from the first region of Hant, of each group, when no file names it.
        if (!values.ContainsKey("zh_Hant"))
        {
            var hant = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string key, string? group) in _template)
            {
                string? first = _flutter
                    .Keys.Where(file => file.Group == group && IsHantRegion(file.Locale))
                    .Select(file => file.Locale)
                    .Order(StringComparer.Ordinal)
                    .FirstOrDefault();
                if (group is not null && first is not null && Value(group, first, key, "zh_Hant") is { } text)
                {
                    hant[key] = text;
                }
            }

            if (hant.Count > 0)
            {
                values["zh_Hant"] = hant;
            }
        }

        // A file that Flutter has no locale of stays while it has keys written by hand.
        foreach ((string locale, Existing file) in _existing)
        {
            if (file.HandWritten.Count > 0)
            {
                _ = values.TryAdd(locale, []);
            }
        }

        var write = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var own = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        // The languages first, then the scripts, then the regions: a script's file is read against its language's, and a region's
        // against both.
        foreach ((string locale, Dictionary<string, string> flutter) in values.OrderBy(entry => Rank(Tag(entry.Key))))
        {
            LocaleTag tag = Tag(locale);
            Existing? existing = _existing.GetValueOrDefault(locale);

            // A key written by hand in place of Flutter's text takes the file's value, not Flutter's (ReplacesAttribute).
            Dictionary<string, string> found = existing is null
                ? flutter
                : flutter.Where(entry => !existing.HandWritten.ContainsKey(entry.Key)).ToDictionary(StringComparer.Ordinal);

            Dictionary<string, string> written;
            List<string> untranslated;
            if (tag.Script is null && tag.Region is null)
            {
                written = found;
                untranslated =
                [
                    .. _template.Select(entry => entry.Key).Where(key => !found.ContainsKey(key) && existing?.HandWritten.ContainsKey(key) != true),
                ];
            }
            else
            {
                // The class of a region or a script derives from its language's (design §4.11, "子クラスの継ぎ方"): it writes the values
                // that differ from its language's. A region whose values are all those of the locale it would be found at without its
                // file (its script's file, else its language's) is not written.
                Dictionary<string, string> language = tag.Language == "en" ? _english : Effective(own, tag.Language);
                written = found.Where(entry => language.GetValueOrDefault(entry.Key) != entry.Value).ToDictionary(StringComparer.Ordinal);
                Dictionary<string, string> fallback = language;
                if (tag.Script is null && CldrLocaleMap.LikelyScript(tag) is { } script && own.ContainsKey(tag.Language + "_" + script))
                {
                    fallback = Effective(own, tag.Language + "_" + script);
                }

                bool same = found.All(entry => fallback.GetValueOrDefault(entry.Key) == entry.Value);
                if (same && existing is not { HandWritten.Count: > 0 })
                {
                    continue;
                }

                // A key falls to English only when neither the file nor its language's has it; a locale of the template's language
                // never does, as its language's values are the template's, which has every key.
                untranslated =
                [
                    .. _template
                        .Select(entry => entry.Key)
                        .Where(key => !written.ContainsKey(key) && existing?.HandWritten.ContainsKey(key) != true && !language.ContainsKey(key)),
                ];
            }

            var mine = new Dictionary<string, string>(written, StringComparer.Ordinal);
            if (existing is not null)
            {
                foreach ((string key, Existing.Entry entry) in existing.HandWritten)
                {
                    if (entry.Value.ValueKind == JsonValueKind.String)
                    {
                        mine[key] = entry.Value.GetString()!;
                    }
                }
            }

            own[locale] = mine;
            write[Prefix + locale + ".arb"] = Text(written, untranslated, existing);
        }

        List<string> delete = [.. _existing.Keys.Select(locale => Prefix + locale + ".arb").Where(name => !write.ContainsKey(name))];
        return (write, delete);
    }

    // The values a locale's file writes and its language's file, merged: what a region's class of the language finds.
    private static Dictionary<string, string> Effective(Dictionary<string, Dictionary<string, string>> own, string locale)
    {
        string language = locale.Split('_')[0];
        var merged = new Dictionary<string, string>(own.GetValueOrDefault(language) ?? [], StringComparer.Ordinal);
        if (locale != language && own.TryGetValue(locale, out Dictionary<string, string>? mine))
        {
            foreach ((string key, string value) in mine)
            {
                merged[key] = value;
            }
        }

        return merged;
    }

    private static int Rank(LocaleTag tag) =>
        tag.Region is not null ? 2
        : tag.Script is not null ? 1
        : 0;

    private static bool IsHantRegion(string locale)
    {
        string[] parts = locale.Split('_');
        return parts.Length == 2 && parts[0] == "zh" && HantRegions.Contains(parts[1]);
    }

    private static LocaleTag Tag(string locale) =>
        LocaleTag.TryParse(locale.Replace('_', '-')) ?? throw new InvalidDataException("The locale " + locale + " is not a well-formed tag.");

    private static string LocaleName(string name)
    {
        string stem = Path.GetFileNameWithoutExtension(name);
        return stem.StartsWith(Prefix, StringComparison.Ordinal)
            ? stem[Prefix.Length..]
            : throw new InvalidDataException(name + " is not named " + Prefix + "<locale>.arb.");
    }

    private static (List<(string Key, string? Group)> Template, Dictionary<string, string> English) ReadTemplate(byte[] bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes);
        var keys = new List<(string Key, string? Group)>();
        var english = new Dictionary<string, string>(StringComparer.Ordinal);
        JsonElement root = document.RootElement;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (property.Name.StartsWith('@'))
            {
                continue;
            }

            string? group = null;
            if (
                root.TryGetProperty("@" + property.Name, out JsonElement attributes)
                && attributes.ValueKind == JsonValueKind.Object
                && attributes.TryGetProperty(FlutterAttribute, out JsonElement value)
            )
            {
                group = value.GetString();
                if (group is not ("material" or "widgets" or "cupertino"))
                {
                    throw new InvalidDataException(
                        "The template takes " + property.Name + " from " + group + ", not material, widgets, or cupertino."
                    );
                }
            }

            keys.Add((property.Name, group));
            english[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        return (keys, english);
    }

    // The values of the marked keys in a locale's files. Flutter's Pashto puts new text in English (the README of its l10n folder,
    // lines 191 to 201): a value of ps that is the English of its group is no translation.
    private Dictionary<string, string> Values(string file, string locale)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string key, string? group) in _template)
        {
            if (group is not null && Value(group, file, key, locale) is { } text)
            {
                if (locale.Split('_')[0] == "ps" && text == Value(group, "en", key, "en"))
                {
                    continue;
                }

                values[key] = text;
            }
        }

        return values;
    }

    private string? Value(string group, string file, string key, string locale) =>
        _flutter.TryGetValue((group, file), out FlutterArb? arb) ? arb.Text(key, _flutter[(group, "en")].PluralOf(key), Tag(locale)) : null;

    // The text of a file: @@x-xylem-untranslated and the other global attributes of the file there is now, then the keys in the
    // template's order, then the keys written by hand that the template does not have, in their order.
    private string Text(Dictionary<string, string> written, List<string> untranslated, Existing? existing)
    {
        var lines = new List<string>();
        if (untranslated.Count > 0)
        {
            lines.Add(Quote(UntranslatedAttribute) + ": [" + string.Join(", ", untranslated.Select(Quote)) + "]");
        }

        if (existing is not null)
        {
            lines.AddRange(existing.Globals.Select(entry => Quote(entry.Key) + ": " + entry.Value.GetRawText()));
        }

        foreach ((string key, string? group) in _template)
        {
            if (written.TryGetValue(key, out string? value))
            {
                lines.Add(Quote(key) + ": " + Quote(value));
                lines.Add(Quote("@" + key) + ": {" + Quote(FlutterAttribute) + ": " + Quote(group!) + "}");
            }
            else if (existing is not null && existing.HandWritten.TryGetValue(key, out Existing.Entry entry))
            {
                lines.AddRange(entry.Lines(key));
            }
        }

        if (existing is not null)
        {
            foreach ((string key, Existing.Entry entry) in existing.HandWritten)
            {
                if (!_template.Exists(item => item.Key == key))
                {
                    lines.AddRange(entry.Lines(key));
                }
            }
        }

        var text = new StringBuilder("{\n");
        for (int i = 0; i < lines.Count; i++)
        {
            _ = text.Append("  ").Append(lines[i]).Append(i + 1 < lines.Count ? ",\n" : "\n");
        }

        return text.Append("}\n").ToString();
    }

    private static string Quote(string text) => "\"" + JsonEncodedText.Encode(text, Encoder).ToString() + "\"";

    /// <summary>
    /// A translation's ARB file there is now: its global attributes but <c>@@x-xylem-untranslated</c>, and the keys written by hand
    /// (the ones whose attributes do not have <c>x-xylem-flutter</c>) with their attributes, in their order.
    /// </summary>
    private sealed class Existing
    {
        private Existing(List<KeyValuePair<string, JsonElement>> globals, Dictionary<string, Entry> handWritten)
        {
            Globals = globals;
            HandWritten = handWritten;
        }

        public List<KeyValuePair<string, JsonElement>> Globals { get; }

        // A Dictionary keeps the order of its entries while none is removed.
        public Dictionary<string, Entry> HandWritten { get; }

        public static Existing Read(string name, byte[] bytes)
        {
            JsonElement root;
            try
            {
                using JsonDocument document = JsonDocument.Parse(bytes);
                root = document.RootElement.Clone();
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException(name + " is not JSON: " + exception.Message, exception);
            }

            var globals = new List<KeyValuePair<string, JsonElement>>();
            var handWritten = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (JsonProperty property in root.EnumerateObject())
            {
                if (property.Name.StartsWith("@@", StringComparison.Ordinal))
                {
                    if (property.Name != UntranslatedAttribute)
                    {
                        globals.Add(new(property.Name, property.Value));
                    }
                }
                else if (!property.Name.StartsWith('@'))
                {
                    JsonElement? attributes = root.TryGetProperty("@" + property.Name, out JsonElement found) ? found : null;
                    bool imported = attributes is { ValueKind: JsonValueKind.Object } a && a.TryGetProperty(FlutterAttribute, out _);
                    if (!imported)
                    {
                        handWritten[property.Name] = new Entry(property.Value, attributes);
                    }
                }
            }

            return new Existing(globals, handWritten);
        }

        public readonly record struct Entry(JsonElement Value, JsonElement? Attributes)
        {
            public bool Replaces =>
                Attributes is { ValueKind: JsonValueKind.Object } attributes && attributes.TryGetProperty(ReplacesAttribute, out _);

            public IEnumerable<string> Lines(string key)
            {
                yield return Quote(key) + ": " + Value.GetRawText();
                if (Attributes is { } attributes)
                {
                    yield return Quote("@" + key) + ": " + attributes.GetRawText();
                }
            }
        }
    }
}
