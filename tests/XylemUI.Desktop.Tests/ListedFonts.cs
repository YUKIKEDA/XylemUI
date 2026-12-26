using XylemUI.Testing;
using XylemUI.Text;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The fonts of a machine with the families a test names (<see cref="HeadlessOptions.Fonts"/>): a family given a font file draws the
/// characters the file has with it, and all other text takes the test font, as the OS's fallback.
/// </summary>
/// <param name="families">The families, in the machine's order, with their names in Japanese as <see cref="FontFamilyName.DisplayName"/>;
/// every other language shows the English names.</param>
/// <param name="files">The font files of the families that have one, by the family's name.</param>
internal sealed class ListedFonts(IReadOnlyList<FontFamilyName> families, IReadOnlyDictionary<string, string>? files = null)
    : IFontProvider,
        IDisposable
{
    private readonly TestFontProvider _fallback = new();
    private readonly Dictionary<string, Font> _fonts = files?.ToDictionary(file => file.Key, file => Font.FromFile(file.Value)) ?? [];

    /// <inheritdoc/>
    public event Action? FontsChanged;

    /// <summary>
    /// Gets or sets the families, as the machine's fonts are installed or removed; <see cref="RaiseFontsChanged"/> tells the window.
    /// </summary>
    public IReadOnlyList<FontFamilyName> Families { get; set; } = families;

    /// <inheritdoc/>
    public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
    {
        if (request.Family is not { } family || !_fonts.TryGetValue(family, out Font? font) || !font.HasGlyph(text[start]))
        {
            return _fallback.ResolveFont(text, start, language, request);
        }

        int end = start + 1;
        while (end < text.Length && font.HasGlyph(text[end]))
        {
            end++;
        }

        return new FontMatch(font, end - start, 1);
    }

    /// <inheritdoc/>
    public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) =>
        language == TextLanguage.FromTag("ja") ? Families : [.. Families.Select(family => family with { DisplayName = family.Name })];

    /// <summary>
    /// Raises <see cref="FontsChanged"/> on the calling thread, as the OS's fonts changing does.
    /// </summary>
    public void RaiseFontsChanged() => FontsChanged?.Invoke();

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (Font font in _fonts.Values)
        {
            font.Dispose();
        }

        _fallback.Dispose();
    }
}
