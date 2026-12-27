using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Inspected;

/// <summary>
/// The app: a button and the text it counts in.
/// </summary>
public static class InspectedApp
{
    /// <summary>
    /// Makes the root.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var saved = Signal.Create(0);
        return Column(
                Fluent.Button(Text("Save"), () => saved.Set(saved.Get() + 1)).TestId("save"),
                Text((ref text) => text.Write($"saved {saved.Get()} times"))
            )
            .Padding(16)
            .Gap(8)
            .AlignItems(AlignItems.Start);
    }
}
