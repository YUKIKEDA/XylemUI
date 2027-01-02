using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Selection;

/// <summary>
/// The app of the real-machine check of rows B2a and B2b (design §13.1, "選ぶ組"): one of each Fluent part of the rows, and a line of text
/// that says each value, so that what a screen reader reads and what each key does can be compared. Row B2b's parts are the font
/// picker, the transfer, and at the end the tree select of many (§13.1, "選ぶ組の残り"), whose folder Archive cannot be chosen.
/// </summary>
public static class SelectionApp
{
    private static readonly string[] TransferFruits = ["Apple", "Banana", "Cherry", "Date", "Elderberry"];

    private static readonly Color[] Colors =
    [
        Color.FromRgb(0xD13438),
        Color.FromRgb(0x00A36C),
        Color.FromRgb(0x0078D4),
        Color.FromRgb(0xFFB900),
        Color.FromRgb(0x8764B8),
    ];

    private static readonly Folder[] Folders =
    [
        new("Documents", [new("Reports", [new("2026", [])]), new("Letters", [])]),
        new("Archive", [new("Old", [])]),
        new("Pictures", []),
    ];

    private static readonly string[] Fruits = ["Apple", "Banana", "Cherry"];
    private static readonly string?[] Drinks = ["Tea", "Coffee"];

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
        var font = Signal.Create<string?>("Consolas");

        // Three families that every Windows has, so that the places a screen reader reads are the same on each: one with a sample.
        var fonts = new FontPickerOptions { Filter = static family => family.Name is "Arial" or "Consolas" or "Symbol" };

        var chosen = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Date" });
        var folders = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "2026" });

        // Two selects the app names, one with nothing chosen: the name and what the box shows are both read (Issue #1660).
        var fruit = Signal.Create("Apple");
        var drink = Signal.Create<string?>(null);

        // A range in a field, in a box of the app's own: the field names the group of its two thumbs (Issue #2540).
        var budget = Signal.Create(new SliderRange(30, 70));

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write(
                            $"wrap {(wrap.Get() ? "on" : "off")}, all {(mixed.Get() is { } all ? (all ? "on" : "off") : "mixed")}, size {size.Get()}; "
                        );
                        SliderRange range = price.Get();
                        text.Write($"volume {volume.Get()}, price {range.Start}-{range.End}, rating {rating.Get() ?? 0}, dial {angle.Get()}, ");
                        text.Write($"font {font.Get()}; folders {string.Join(' ', folders.Get().Order(StringComparer.Ordinal))}");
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
                Row(
                        Fluent.Select(fruit, Fruits, static item => Text(item)).MinWidth(200).Accessible(new AccessibilityInfo { Name = "Fruit" }),
                        Fluent
                            .Select(
                                drink,
                                Drinks,
                                static item => Text(item ?? string.Empty),
                                new SelectOptions<string?> { Placeholder = "Choose a drink" }
                            )
                            .MinWidth(200)
                            .Accessible(new AccessibilityInfo { Name = "Drink" })
                    )
                    .Gap(12),
                Fluent.FontPicker(font, fonts).Accessible(new AccessibilityInfo { Name = "Font" }),
                Fluent
                    .Transfer(
                        Signal.Create<IReadOnlyList<string>>(TransferFruits),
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
                    .Height(240),
                Fluent
                    .TreeMultiSelect(
                        Signal.Create<IReadOnlyList<Folder>>(Folders),
                        static f => f.Name,
                        static f => Signal.Create<IReadOnlyList<Folder>>(f.Kids),
                        static f => f.Kids.Length > 0,
                        folders,
                        static f => f.Name,
                        static look => Text(() => look.Item.Get().Name),
                        static f => Text(f.Name),
                        new TreeSelectOptions<Folder, string> { Search = false, IsEnabled = static f => f.Name != "Archive" }
                    )
                    .Accessible(new AccessibilityInfo { Name = "Folders" }),
                Fluent.Field(
                    Text("Budget"),
                    () =>
                        Box(Fluent.Slider(budget, new SliderOptions { StartName = static () => "Lowest", EndName = static () => "Highest" }))
                            .Width(240),
                    new FieldOptions { Required = true }
                )
            )
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    private sealed record Folder(string Name, Folder[] Kids);
}
