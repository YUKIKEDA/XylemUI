using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the button page (design §13.1, "The button group"). A card shows the body of each method as its code (design
/// §13.3, "ソースコード").
/// </summary>
internal static class ButtonSamples
{
    /// <summary>
    /// Makes a button that counts its clicks.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Simple()
    {
        var clicks = Signal.Create(0);
        return Row(Fluent.Button(Text("Standard button"), () => clicks.Set(clicks.Get() + 1)), Text(() => $"Clicked {clicks.Get()} times"))
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes one button of each of Fluent's looks.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Appearances()
    {
        return Row(
                Fluent.Button(Text("Standard"), static () => { }),
                Fluent.Button(Text("Primary"), static () => { }, ButtonAppearance.Primary),
                Fluent.Button(Text("Outline"), static () => { }, ButtonAppearance.Outline),
                Fluent.Button(Text("Subtle"), static () => { }, ButtonAppearance.Subtle),
                Fluent.Button(Text("Transparent"), static () => { }, ButtonAppearance.Transparent)
            )
            .Gap(8);
    }

    /// <summary>
    /// Makes a button with an icon before its text, and a button of an icon alone, whose label is its name and its tooltip.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element WithIcon()
    {
        return Row(
                Fluent.Button(Text("Save"), static () => { }, icon: FluentIcons.Save20Regular),
                Fluent.IconButton(FluentIcons.Delete20Regular, "Delete", static () => { })
            )
            .Gap(8);
    }
}
