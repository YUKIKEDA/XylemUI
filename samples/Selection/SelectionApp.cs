using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Selection;

/// <summary>
/// The app of the real-machine check of row B2a (design §13.1, "選ぶ組"): one of each Fluent part of the row, and a line of text
/// that says each value, so that what a screen reader reads and what each key does can be compared; then row B2b's transfer.
/// </summary>
public static class SelectionApp
{
    private static readonly string[] Fruits = ["Apple", "Banana", "Cherry", "Date", "Elderberry"];

    private static readonly Color[] Colors =
    [
        Color.FromRgb(0xD13438),
        Color.FromRgb(0x00A36C),
        Color.FromRgb(0x0078D4),
        Color.FromRgb(0xFFB900),
        Color.FromRgb(0x8764B8),
    ];

    /// <summary>
    /// Makes the root: the line of the values, then the parts in the order of the design's table of roles.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var wrap = Signal.Create(false);
        var mixed = Signal.Create<bool?>(null);
        var size = Signal.Create<string?>("Medium");
        var volume = Signal.Create(40.0);
        var price = Signal.Create(new SliderRange(20, 80));
        var rating = Signal.Create<double?>(3);
        var color = Signal.Create<Color?>(Colors[2]);
        var angle = Signal.Create(25.0);
        var chosen = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Date" });

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write(
                            $"wrap {(wrap.Get() ? "on" : "off")}, all {(mixed.Get() is { } all ? (all ? "on" : "off") : "mixed")}, size {size.Get()}; "
                        );
                        SliderRange range = price.Get();
                        text.Write($"volume {volume.Get()}, price {range.Start}-{range.End}, rating {rating.Get() ?? 0}, dial {angle.Get()}");
                    }
                ),
                Fluent.Checkbox(Text("Wrap lines"), wrap),
                Fluent.Checkbox(Text("Select all"), mixed, new CheckboxOptions { ThreeState = true }),
                Primitive.RadioGroup(size, () =>
                    Column(
                        Fluent.Radio("Small", Text("Small")),
                        Fluent.Radio("Medium", Text("Medium")),
                        Fluent.Radio("Large", Text("Large"), enabled: false)
                    )
                ),
                Fluent.Slider(volume, new SliderOptions { Step = 1 }).Width(240).Accessible(new AccessibilityInfo { Name = "Volume" }),
                Fluent
                    .Slider(price, new SliderOptions { Step = 5 }, tickFrequency: 10)
                    .Width(240)
                    .Accessible(new AccessibilityInfo { Name = "Price" }),
                Fluent.Rating(rating).Accessible(new AccessibilityInfo { Name = "Rating" }),
                Fluent.ColorSwatchPicker(color, Colors).Accessible(new AccessibilityInfo { Name = "Color" }),
                Fluent.Dial(angle).Accessible(new AccessibilityInfo { Name = "Angle" }),
                Fluent
                    .Transfer(
                        Signal.Create<IReadOnlyList<string>>(Fruits),
                        static s => s,
                        chosen,
                        static s => s,
                        static look => Text(() => look.Item.Get()),
                        new TransferOptions<string>
                        {
                            Search = true,
                            IsEnabled = static s => s != "Cherry",
                            SourceTitle = Text("Available"),
                            TargetTitle = Text("Chosen"),
                        }
                    )
                    .Width(512)
                    .Height(240)
            )
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }
}
