using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace FlipViewSample;

/// <summary>
/// The app of the check of row B4's Fluent flip view (design §13.1, "FlipView の値"): a horizontal and a vertical flip view of five
/// pages, each 400 by 270 as the WinUI Gallery's (microsoft/WinUI-Gallery 4b8855ba, WinUIGallery/Samples/FlipView/FlipViewPage.xaml
/// lines 25 to 27 and 80 to 82), with a line of text that says each one's page, so that what a screen reader reads can be compared.
/// </summary>
public static class FlipViewApp
{
    // The pages: a name and the color that stands for its picture.
    private static readonly (string Name, uint Color)[] Pages =
    [
        ("Sunrise", 0xF2A65A),
        ("Forest", 0x4F7F52),
        ("Harbor", 0x3C6E91),
        ("Desert", 0xD9B77E),
        ("Glacier", 0xA9D3E0),
    ];

    private static readonly IReadOnlyList<string> Names = [.. Pages.Select(p => p.Name)];

    /// <summary>
    /// Makes the root: the line of the pages, then the horizontal and the vertical flip view side by side.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        Signal<string> across = Signal.Create("Sunrise");
        Signal<string> down = Signal.Create("Sunrise");
        return Column(
                Text((ref text) => text.Write($"horizontal {across.Get()}, vertical {down.Get()}")),
                Row(Flip(across, SemanticsOrientation.Horizontal), Flip(down, SemanticsOrientation.Vertical)).Gap(24)
            )
            .Padding(24)
            .Gap(12);
    }

    /// <summary>
    /// Makes a Fluent flip view of the five pages, 400 by 270: each page is the color of its picture, 230 high, with its name under it.
    /// </summary>
    /// <param name="current">The name of the page shown.</param>
    /// <param name="orientation">Which way the pages run.</param>
    /// <returns>The flip view.</returns>
    public static Element Flip(Signal<string> current, SemanticsOrientation orientation) =>
        Fluent
            .FlipView(
                Signal.Create(Names),
                static s => s,
                current,
                static item =>
                    Column(
                        Box().Height(230).Background(Computed.Create<Paint>(() => Color.FromRgb(Pages.First(p => p.Name == item.Get()).Color))),
                        Box(Text(() => item.Get())).Padding(12, 8)
                    ),
                new FlipViewOptions<string> { Orientation = orientation, TextOf = static s => s }
            )
            .Width(400)
            .Height(270);
}
