using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the color picker and swatch picker pages (design §13.1, "選ぶ").
/// </summary>
internal static class ColorSamples
{
    /// <summary>
    /// Makes a color picker and a line of the chosen color.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Picker()
    {
        var color = Signal.Create(HsvColor.FromColor(Color.FromRgb(0x0078D4)));
        return Column(Box(Fluent.ColorPicker(color)).Width(320), Text(() => Hex(color.Get().ToColor()))).Gap(12).AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a color picker with the alpha channel and the preview of the old and the new color.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element PickerWithAlpha()
    {
        var color = Signal.Create(new HsvColor(120, 0.6f, 0.8f, 0.5f));
        return Box(Fluent.ColorPicker(color, new ColorPickerOptions { IncludeAlpha = true, ShowsPreview = true })).Width(320);
    }

    /// <summary>
    /// Makes a swatch picker of eight colors and a line of the chosen one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Swatches()
    {
        var chosen = Signal.Create<Color?>(null);
        Color[] colors =
        [
            Color.FromRgb(0xD13438),
            Color.FromRgb(0xF7630C),
            Color.FromRgb(0xFFB900),
            Color.FromRgb(0x107C10),
            Color.FromRgb(0x00B7C3),
            Color.FromRgb(0x0078D4),
            Color.FromRgb(0x8764B8),
            Color.FromRgb(0x69797E),
        ];
        return Column(
                Fluent.ColorSwatchPicker(chosen, colors),
                Text(() => chosen.Get() is { } color ? "You chose " + Hex(color) + "." : "No color is chosen.")
            )
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a swatch picker of round swatches that hold a size's letters rather than a color.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element SizeSwatches()
    {
        var size = Signal.Create<string?>("M");
        return Row(
                Fluent.SwatchPicker(
                    size,
                    ["S", "M", "L", "XL"],
                    static name => Column(Text(name)).HeightFraction(1).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center),
                    size: SwatchSize.Large,
                    shape: SwatchShape.Circular
                ),
                Text(() => "Size: " + (size.Get() ?? "none"))
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    private static string Hex(Color color) => "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
}
