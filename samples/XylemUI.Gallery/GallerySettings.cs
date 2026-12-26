using System.Text.Json;
using System.Text.Json.Serialization;
using XylemUI;

namespace Gallery;

/// <summary>
/// The app's theme a user chose (design §13.3, "ダークとライト").
/// </summary>
internal enum GalleryTheme
{
    /// <summary>The OS's appearance, the default.</summary>
    System,

    /// <summary>Light.</summary>
    Light,

    /// <summary>Dark.</summary>
    Dark,
}

/// <summary>
/// The Gallery's language a user chose (design §13.3, "言語").
/// </summary>
internal enum GalleryLanguage
{
    /// <summary>The OS's language, Japanese when it is Japanese and English otherwise; the default.</summary>
    System,

    /// <summary>Japanese.</summary>
    Japanese,

    /// <summary>English.</summary>
    English,
}

/// <summary>
/// The settings the Gallery keeps between runs (design §13.3, "設定の保存"): the theme, the language, the favorite controls, and the
/// controls visited last, as signals the pages read and write. A change of any is written to the file at once.
/// </summary>
internal sealed class GallerySettings
{
    /// <summary>
    /// The most controls the recent list keeps (design §13.3, "ホームのページ"; Issue #1795, proposal 8).
    /// </summary>
    public const int RecentCount = 8;

    private const string FileName = "settings.json";

    private readonly string? _folder;

    private GallerySettings(string? folder, SettingsFile file)
    {
        _folder = folder;
        Theme = Signal.Create(
            file.Theme switch
            {
                "light" => GalleryTheme.Light,
                "dark" => GalleryTheme.Dark,
                _ => GalleryTheme.System,
            }
        );
        Language = Signal.Create(
            file.Language switch
            {
                "ja" => GalleryLanguage.Japanese,
                "en" => GalleryLanguage.English,
                _ => GalleryLanguage.System,
            }
        );
        Favorites = Signal.Create<IReadOnlyList<string>>(Known(file.Favorites, int.MaxValue));
        Recent = Signal.Create<IReadOnlyList<string>>(Known(file.Recent, RecentCount));
    }

    /// <summary>
    /// Gets the theme.
    /// </summary>
    public Signal<GalleryTheme> Theme { get; }

    /// <summary>
    /// Gets the language.
    /// </summary>
    public Signal<GalleryLanguage> Language { get; }

    /// <summary>
    /// Gets the names of the favorite controls, in the order they were added.
    /// </summary>
    public Signal<IReadOnlyList<string>> Favorites { get; }

    /// <summary>
    /// Gets the names of the controls visited last, newest first, at most <see cref="RecentCount"/>.
    /// </summary>
    public Signal<IReadOnlyList<string>> Recent { get; }

    /// <summary>
    /// Gets the folder of the settings of a user: <c>%LOCALAPPDATA%\XylemUI\Gallery</c>.
    /// </summary>
    public static string UserFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XylemUI", "Gallery");

    /// <summary>
    /// Reads the settings of a folder. A file that is missing, cannot be read, or has another shape gives the defaults; a field of a
    /// value the Gallery does not know gives its default, and a name of a control the Gallery does not have is dropped. Nothing is
    /// reported and the file is left as it is (design §13.3; Issue #1795, the answer to proposal 7).
    /// </summary>
    /// <param name="folder">The folder of <c>settings.json</c>; <see langword="null"/> for settings that are kept in memory only.</param>
    /// <returns>The settings.</returns>
    public static GallerySettings Load(string? folder)
    {
        SettingsFile file = new();
        if (folder is not null)
        {
            try
            {
                string text = File.ReadAllText(Path.Combine(folder, FileName));
                file = JsonSerializer.Deserialize(text, SettingsJson.Default.SettingsFile) ?? new SettingsFile();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
            {
                // The defaults.
            }
        }

        return new GallerySettings(folder, file);
    }

    /// <summary>
    /// Makes a control the newest of the recent list, and writes the file when the list changed.
    /// </summary>
    /// <param name="name">The control's name.</param>
    public void Visit(string name)
    {
        IReadOnlyList<string> before = Recent.Get();
        if (before.Count > 0 && before[0] == name)
        {
            return;
        }

        Recent.Set([name, .. before.Where(n => n != name).Take(RecentCount - 1)]);
        Save();
    }

    /// <summary>
    /// Adds a control to the favorites or takes it out, and writes the file.
    /// </summary>
    /// <param name="name">The control's name.</param>
    /// <param name="favorite">Whether it is a favorite now.</param>
    public void SetFavorite(string name, bool favorite)
    {
        IReadOnlyList<string> before = Favorites.Get();
        if (before.Contains(name) == favorite)
        {
            return;
        }

        Favorites.Set(favorite ? [.. before, name] : [.. before.Where(n => n != name)]);
        Save();
    }

    /// <summary>
    /// Writes the settings to the file: to a file beside it first, which then takes its place, so that a write that stops leaves no
    /// broken file. A write that fails is not reported.
    /// </summary>
    public void Save()
    {
        if (_folder is null)
        {
            return;
        }

        var file = new SettingsFile
        {
            Theme = Theme.Get() switch
            {
                GalleryTheme.Light => "light",
                GalleryTheme.Dark => "dark",
                _ => "system",
            },
            Language = Language.Get() switch
            {
                GalleryLanguage.Japanese => "ja",
                GalleryLanguage.English => "en",
                _ => "system",
            },
            Favorites = [.. Favorites.Get()],
            Recent = [.. Recent.Get()],
        };
        string path = Path.Combine(_folder, FileName);
        string temporary = path + ".tmp";
        try
        {
            _ = Directory.CreateDirectory(_folder);
            File.WriteAllText(temporary, JsonSerializer.Serialize(file, SettingsJson.Default.SettingsFile));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not reported (design §13.3, "設定の保存").
        }
    }

    // The names the Gallery has, in their order, without repeats, at most count.
    private static string[] Known(string?[]? names, int count) =>
        names is null ? [] : [.. names.OfType<string>().Where(static n => GalleryCatalog.Find(n) is not null).Distinct().Take(count)];

    /// <summary>
    /// The shape of <c>settings.json</c>: four fields, each read on its own.
    /// </summary>
    internal sealed class SettingsFile
    {
        /// <summary>
        /// Gets or sets the theme: <c>light</c>, <c>dark</c>, or <c>system</c>.
        /// </summary>
        [JsonConverter(typeof(LenientText))]
        public string? Theme { get; set; }

        /// <summary>
        /// Gets or sets the language: <c>ja</c>, <c>en</c>, or <c>system</c>.
        /// </summary>
        [JsonConverter(typeof(LenientText))]
        public string? Language { get; set; }

        /// <summary>
        /// Gets or sets the names of the favorite controls.
        /// </summary>
        [JsonConverter(typeof(LenientNames))]
        public string?[]? Favorites { get; set; }

        /// <summary>
        /// Gets or sets the names of the controls visited last, newest first.
        /// </summary>
        [JsonConverter(typeof(LenientNames))]
        public string?[]? Recent { get; set; }
    }

    /// <summary>
    /// Reads a text, or nothing when the field has another shape, so that one field of another shape leaves the others.
    /// </summary>
    internal sealed class LenientText : JsonConverter<string?>
    {
        /// <inheritdoc/>
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString();
            }

            reader.Skip();
            return null;
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }

    /// <summary>
    /// Reads a list of names, or nothing when the field has another shape, so that one field of another shape leaves the others.
    /// </summary>
    internal sealed class LenientNames : JsonConverter<string?[]?>
    {
        /// <inheritdoc/>
        public override string?[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                reader.Skip();
                return null;
            }

            var names = new List<string?>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType == JsonTokenType.String)
                {
                    names.Add(reader.GetString());
                }
                else
                {
                    reader.Skip();
                }
            }

            return [.. names];
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, string?[]? value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (string? name in value ?? [])
            {
                writer.WriteStringValue(name);
            }

            writer.WriteEndArray();
        }
    }
}

/// <summary>
/// The serializer of <c>settings.json</c>, generated at build time (<c>.cursor/rules/aot.mdc</c>, "Serialization").
/// </summary>
[JsonSerializable(typeof(GallerySettings.SettingsFile))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
internal sealed partial class SettingsJson : JsonSerializerContext;
