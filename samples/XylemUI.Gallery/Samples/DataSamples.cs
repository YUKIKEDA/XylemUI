using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the flip view, property grid, and settings card pages (design §13.1, "一覧とデータ").
/// </summary>
internal static class DataSamples
{
    private static readonly string[] Slides = ["Blue", "Green", "Red", "Purple", "Teal"];

    private static readonly string[] Colors = ["Blue", "Green", "Red"];

    private static readonly string[] Themes = ["Use system setting", "Light", "Dark"];

    /// <summary>
    /// Makes a flip view of five colored pages, which its buttons turn across.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Flip()
    {
        return Pages(SemanticsOrientation.Horizontal);
    }

    /// <summary>
    /// Makes a flip view of five colored pages, which its buttons turn up and down.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element FlipUp()
    {
        return Pages(SemanticsOrientation.Vertical);
    }

    /// <summary>
    /// Makes a property grid of one shape's name, width, whether it is enabled, and color, in their categories.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Shape()
    {
        var name = Signal.Create("Rectangle 1");
        var width = Signal.Create<double?>(120);
        var enabled = Signal.Create(true);
        var color = Signal.Create("Blue");
        PropertyItem[] items =
        [
            new("Name", "Common", () => Fluent.TextField(name)),
            new("Enabled", "Common", () => Fluent.Switch(Text(() => enabled.Get() ? "On" : "Off"), enabled)),
            new("Width", "Layout", () => Fluent.NumberBox(width)) { Reset = () => width.Set(120) },
            new("Color", "Appearance", () => Fluent.Select(color, Colors, static c => Text(c))),
        ];
        return Fluent.PropertyGrid(Signal.Create<IReadOnlyList<PropertyItem>>(items), static i => i.Name).Width(640).Height(560);
    }

    /// <summary>
    /// Makes a settings card with a switch.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Switched()
    {
        var on = Signal.Create(true);
        return Fluent
            .SettingsCard(
                Text("Notifications"),
                () => Fluent.Switch(Text(() => on.Get() ? "On" : "Off"), on),
                new SettingsCardOptions { Description = Text("Get alerts from apps and other senders") }
            )
            .Width(720);
    }

    /// <summary>
    /// Makes a settings card with a select.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Chosen()
    {
        var theme = Signal.Create(Themes[0]);
        return Fluent
            .SettingsCard(
                Text("App theme"),
                () => Fluent.Select(theme, Themes, static t => Text(t)),
                new SettingsCardOptions { Description = Text("Select which app theme to show") }
            )
            .Width(720);
    }

    /// <summary>
    /// Makes a settings expander whose rows show when it opens.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Expanded()
    {
        var sound = Signal.Create(true);
        var banners = Signal.Create(true);
        return Fluent
            .SettingsExpander(
                Signal.Create(true),
                Text("Sound"),
                () =>
                    [
                        Fluent.SettingsCard(Text("Play a sound"), () => Fluent.Switch(Text(() => sound.Get() ? "On" : "Off"), sound)),
                        Fluent.SettingsCard(Text("Show banners"), () => Fluent.Switch(Text(() => banners.Get() ? "On" : "Off"), banners)),
                    ],
                null,
                new SettingsCardOptions { Description = Text("Choose how apps tell you about events") }
            )
            .Width(720);
    }

    private static Element Pages(SemanticsOrientation orientation)
    {
        return Fluent
            .FlipView(
                Signal.Create<IReadOnlyList<string>>(Slides),
                static s => s,
                Signal.Create(Slides[0]),
                static page =>
                    Column(Text(() => page.Get()).FontSize(28).Foreground(Color.FromRgb(0xFFFFFF)))
                        .AlignItems(AlignItems.Center)
                        .JustifyContent(JustifyContent.Center)
                        .Background(Computed.Create<Paint>(() => ColorOf(page.Get()))),
                new FlipViewOptions<string> { Orientation = orientation }
            )
            .Width(400)
            .Height(240);
    }

    private static Color ColorOf(string name) =>
        name switch
        {
            "Blue" => Color.FromRgb(0x0078D4),
            "Green" => Color.FromRgb(0x107C10),
            "Red" => Color.FromRgb(0xD13438),
            "Purple" => Color.FromRgb(0x8764B8),
            _ => Color.FromRgb(0x038387),
        };
}
