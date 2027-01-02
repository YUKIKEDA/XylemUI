using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the select, rating, and font picker pages (design §13.1, "選ぶ").
/// </summary>
internal static class PickerSamples
{
    /// <summary>
    /// Makes a select of four colors and a swatch of the chosen one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Colors()
    {
        var color = Signal.Create("Blue");
        return Row(
                Box(Fluent.Select(color, ["Blue", "Green", "Red", "Yellow"], static name => Text(name))).Width(200),
                Box()
                    .Width(100)
                    .Height(32)
                    .CornerRadius(4)
                    .Background(
                        Computed.Create<Paint>(() =>
                            color.Get() switch
                            {
                                "Green" => Color.FromRgb(0x107C10),
                                "Red" => Color.FromRgb(0xD13438),
                                "Yellow" => Color.FromRgb(0xFFB900),
                                _ => Color.FromRgb(0x0078D4),
                            }
                        )
                    )
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a select of font families with a placeholder, and a line of text in the chosen one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Fonts()
    {
        var family = Signal.Create<string?>(null);
        string?[] families = ["Arial", "Comic Sans MS", "Courier New", "Segoe UI", "Times New Roman"];
        Element text = Text("You can set the font of this text.");
        _ = Effect.Create(() => text.FontFamily(family.Get()));
        return Column(
                Box(
                        Fluent.Select(
                            family,
                            families,
                            static name => Text(name ?? string.Empty),
                            new SelectOptions<string?> { Placeholder = "Pick a font" }
                        )
                    )
                    .Width(200),
                text
            )
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a rating that can be cleared, and a line of the rating.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Rating()
    {
        var rating = Signal.Create<double?>(null);
        return Row(
                Fluent.Rating(rating, new RatingOptions { AllowClear = true }).Named(static s => s.NameRating),
                Text(() => rating.Get() is { } value ? "Your rating: " + value.ToString("0.#") : "No rating")
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a rating that shows the average of others until one is given.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element RatingPlaceholder()
    {
        var rating = Signal.Create<double?>(null);
        return Fluent.Rating(rating, new RatingOptions { Placeholder = 3.5 }).Named(static s => s.NameRating);
    }

    /// <summary>
    /// Makes a font picker and a line of text in the chosen family.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element FontPicker()
    {
        var family = Signal.Create<string?>(null);
        Element text = Text("The quick brown fox jumps over the lazy dog.").FontSize(20);
        _ = Effect.Create(() => text.FontFamily(family.Get()));
        return Column(Box(Fluent.FontPicker(family, new FontPickerOptions { Placeholder = "Pick a font" })).Width(240), text)
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }
}
