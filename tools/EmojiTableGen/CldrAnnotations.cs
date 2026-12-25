using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace XylemUI.Tools.EmojiTableGen;

/// <summary>
/// Reads the annotations of cldr-json's json-full zip (cldr-annotations-full and cldr-annotations-derived-full) and the locales they
/// are inherited from (cldr-core's parentLocales, likelySubtags, and aliases), without extracting the zip.
/// </summary>
internal sealed class CldrAnnotations : IDisposable
{
    // The names of characterLabels.json for the groups of EmojiList, in their order: annotations has none.
    private static readonly string[] GroupKeys =
    [
        "smileys_people",
        "animals_nature",
        "food_drink",
        "travel_places",
        "activities",
        "objects",
        "symbols",
        "flags",
    ];

    private readonly ZipArchive _zip;
    private readonly Dictionary<string, string> _parents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _likely = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, Annotation>> _read = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="CldrAnnotations"/> class.
    /// </summary>
    /// <param name="zip">The bytes of the zip.</param>
    public CldrAnnotations(byte[] zip)
    {
        _zip = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        foreach (JsonProperty parent in Supplemental("parentLocales").GetProperty("parentLocales").GetProperty("parentLocale").EnumerateObject())
        {
            _parents.Add(parent.Name, parent.Value.GetString()!);
        }

        foreach (JsonProperty likely in Supplemental("likelySubtags").GetProperty("likelySubtags").EnumerateObject())
        {
            _likely.Add(likely.Name, likely.Value.GetString()!);
        }

        JsonElement aliases = Supplemental("aliases").GetProperty("metadata").GetProperty("alias").GetProperty("languageAlias");
        foreach (JsonProperty alias in aliases.EnumerateObject())
        {
            _aliases.Add(alias.Name, alias.Value.GetProperty("_replacement").GetString()!);
        }

        License = Text("LICENSE");
        Version = Json("cldr-core/package.json").GetProperty("version").GetString() ?? string.Empty;
    }

    /// <summary>
    /// Gets the text of the data's license.
    /// </summary>
    public string License { get; }

    /// <summary>
    /// Gets the version of CLDR the zip states.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Returns the locales whose annotations a locale's emoji are named from, the nearest first: the locale, and those it inherits
    /// from up to the root, as CLDR names them. <c>tl</c> reads as <c>fil</c> (CLDR's alias), and <c>zh-TW</c> as <c>zh-Hant-TW</c>,
    /// whose script is not that of <c>zh</c>.
    /// </summary>
    /// <param name="tag">The locale's tag.</param>
    /// <returns>The tags of the locales with annotations; empty when CLDR has none for the language.</returns>
    public IReadOnlyList<string> ChainOf(string tag)
    {
        string? at = _aliases.GetValueOrDefault(tag, tag);
        string language = at.Split('-')[0];
        if (_likely.TryGetValue(at, out string? likely) && at != language && likely.Split('-')[1] != _likely[language].Split('-')[1])
        {
            at = likely;
        }

        var chain = new List<string>();
        while (at is not null)
        {
            if (_zip.GetEntry(PathOf(at, derived: false)) is not null)
            {
                chain.Add(at);
            }

            int dash = at.LastIndexOf('-');
            string parent = _parents.GetValueOrDefault(at, dash < 0 ? "und" : at[..dash]);
            at = parent == "und" ? null : parent;
        }

        return chain;
    }

    /// <summary>
    /// Returns what a locale's own files say of an emoji.
    /// </summary>
    /// <param name="tag">The locale's tag, one of <see cref="ChainOf"/>.</param>
    /// <param name="emoji">The emoji's sequence.</param>
    /// <returns>The annotation, or <see langword="null"/> when the files have none.</returns>
    public Annotation? Of(string tag, string emoji)
    {
        if (!_read.TryGetValue(tag, out Dictionary<string, Annotation>? all))
        {
            all = new Dictionary<string, Annotation>(StringComparer.Ordinal);
            Add(all, PathOf(tag, derived: false), "annotations");
            Add(all, PathOf(tag, derived: true), "annotationsDerived");
            _read.Add(tag, all);
        }

        // The files name an emoji without its variation selectors.
        return all.GetValueOrDefault(emoji) ?? all.GetValueOrDefault(emoji.Replace("\uFE0F", string.Empty, StringComparison.Ordinal));
    }

    /// <summary>
    /// Returns the pattern a locale joins a name and its skin tone with, such as <c>{0}: {1}</c>.
    /// </summary>
    /// <param name="tag">The locale's tag.</param>
    /// <returns>The pattern.</returns>
    public string TonePattern(string tag) => Labels(tag).GetProperty("characterLabelPatterns").GetProperty("category-list").GetString()!;

    /// <summary>
    /// Returns a locale's names of the groups, as headings.
    /// </summary>
    /// <param name="tag">The locale's tag.</param>
    /// <returns>The names, in the order of the emoji's groups.</returns>
    public IReadOnlyList<string> GroupsOf(string tag)
    {
        JsonElement labels = Labels(tag).GetProperty("characterLabels");
        return [.. GroupKeys.Select(key => Heading(Clean(labels.GetProperty(key).GetString()!), tag))];
    }

    /// <inheritdoc/>
    public void Dispose() => _zip.Dispose();

    private static string PathOf(string tag, bool derived) =>
        derived
            ? "cldr-annotations-derived-full/annotationsDerived/" + tag + "/annotations.json"
            : "cldr-annotations-full/annotations/" + tag + "/annotations.json";

    // CLDR writes most of the names as in the middle of a sentence; a heading starts with a capital letter. Turkish and Azerbaijani
    // have a dotted capital I. Georgian writes no capital at a sentence's start (the Unicode title case leaves its letters).
    private static string Heading(string name, string tag)
    {
        Rune first = name.EnumerateRunes().First();
        string capital =
            first.Value == 'i' && tag.Split('-')[0] is "tr" or "az" ? "\u0130"
            : first.Value is >= 0x10D0 and <= 0x10FF ? first.ToString()
            : Rune.ToUpperInvariant(first).ToString();
        return capital + name[first.Utf16SequenceLength..];
    }

    private JsonElement Labels(string tag) => Json("cldr-misc-full/main/" + tag + "/characterLabels.json").GetProperty("main").GetProperty(tag);

    // A word is written on a line of its own.
    private static string Clean(string word) => word.Replace('\n', ' ').Trim();

    private void Add(Dictionary<string, Annotation> all, string path, string root)
    {
        if (_zip.GetEntry(path) is null)
        {
            return;
        }

        foreach (JsonProperty entry in Json(path).GetProperty(root).GetProperty("annotations").EnumerateObject())
        {
            // An emoji with words and no name is named by the locale's parent.
            if (!entry.Value.TryGetProperty("tts", out JsonElement names))
            {
                continue;
            }

            string name = Clean(names[0].GetString()!);
            string[] words = entry.Value.TryGetProperty("default", out JsonElement found)
                ?
                [
                    .. found
                        .EnumerateArray()
                        .Select(static word => Clean(word.GetString()!))
                        .Where(word => word.Length > 0 && word != name)
                        .Distinct(),
                ]
                : [];
            all[entry.Name] = new Annotation(name, words);
        }
    }

    private JsonElement Supplemental(string name) => Json("cldr-core/supplemental/" + name + ".json").GetProperty("supplemental");

    private JsonElement Json(string path)
    {
        using var document = JsonDocument.Parse(Text(path));
        return document.RootElement.Clone();
    }

    private string Text(string path)
    {
        ZipArchiveEntry entry = _zip.GetEntry(path) ?? throw new InvalidDataException("The zip has no " + path + ".");
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
