using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the repeat button, the hold button, the hyperlink button, the compound button, and the button group pages
/// (design §13.1, "The button group").
/// </summary>
internal static class PressSamples
{
    /// <summary>
    /// Makes a repeat button that counts while it is held.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Repeat()
    {
        var count = Signal.Create(0);
        return Row(Fluent.RepeatButton(Text("Click and hold"), () => count.Set(count.Get() + 1)), Text(() => $"Count: {count.Get()}"))
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a button that erases only when held long enough, with its progress under it.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Hold()
    {
        var progress = Signal.Create(0.0);
        var erased = Signal.Create(false);
        return Row(
                Fluent.HoldButton(Text("Hold to erase"), () => erased.Set(true), progress),
                Text(() => erased.Get() ? "Erased" : $"Held {(int)(progress.Get() * 100)}%")
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a hyperlink button that opens a page in the browser, and one that runs an action.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Hyperlink()
    {
        var clicked = Signal.Create(false);
        return Column(
                Fluent.HyperlinkButton(Text("XylemUI on GitHub"), new Uri("https://github.com/YUKIKEDA/XylemUI")),
                Row(Fluent.HyperlinkButton(Text("Run an action"), () => clicked.Set(true)), Text(() => clicked.Get() ? "Clicked" : string.Empty))
                    .Gap(16)
                    .AlignItems(AlignItems.Center)
            )
            .Gap(8)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a button with a second line of text under its content.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Compound()
    {
        return Fluent.CompoundButton(
            Text("New message"),
            "Write to your team",
            static () => { },
            ButtonAppearance.Primary,
            icon: FluentIcons.Mail20Regular
        );
    }

    /// <summary>
    /// Makes three buttons joined as one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Group()
    {
        return Fluent.ButtonGroup(
            Fluent.Button(Text("Cut"), static () => { }),
            Fluent.Button(Text("Copy"), static () => { }),
            Fluent.Button(Text("Paste"), static () => { })
        );
    }
}
