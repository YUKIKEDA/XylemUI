using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What a Fluent color picker shows besides its area, its hue slider, its hex field, and its number fields (design §13.1,
/// "色の選択のテーマ", Issue #1595's decision 17).
/// </summary>
public sealed record ColorPickerOptions
{
    /// <summary>
    /// Gets a value indicating whether the picker shows the box of the color, 44 wide at the right of the area, on a checkerboard
    /// where the color is not opaque; <see langword="true"/>, the default, as WinUI's <c>IsColorPreviewVisible</c>.
    /// </summary>
    public bool ShowsPreview { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the picker shows the opacity's slider and number field and writes the alpha in the hex field;
    /// <see langword="false"/>, the default, as WinUI's <c>IsAlphaEnabled</c>. The color's alpha stays either way.
    /// </summary>
    public bool IncludeAlpha { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColorPickerOptions";
        }

        var text = RecordText.Begin("ColorPickerOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
