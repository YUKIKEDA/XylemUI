using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text;

/// <summary>
/// A family of the fonts the OS has, as <see cref="IFontProvider.FontFamilies"/> lists it (design §4.5, roadmap row B2b).
/// </summary>
/// <param name="Name">The family's English name: the value a <see cref="FontRequest.Family"/> asks for.</param>
/// <param name="DisplayName">The family's name in the language asked for, or its English name when it has none in that language
/// ("メイリオ" in Japanese, "Meiryo" in English).</param>
/// <param name="IsMonospace">Whether every glyph of the family's regular face has the same advance.</param>
public readonly record struct FontFamilyName(string Name, string DisplayName, bool IsMonospace)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FontFamilyName";
        }

        var text = RecordText.Begin("FontFamilyName");
        return RecordText.End(text, PrintMembers(text));
    }
}
