using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the expander, accordion, and group box pages (design §13.1, "入れ物").
/// </summary>
internal static class ExpanderSamples
{
    private static readonly ExpandDirection[] Directions = [ExpandDirection.Down, ExpandDirection.Up];

    private static readonly AccordionSize[] AccordionSizes =
    [
        AccordionSize.Small,
        AccordionSize.Medium,
        AccordionSize.Large,
        AccordionSize.ExtraLarge,
    ];

    /// <summary>
    /// Makes an expander with a header and a body of text, and a select that sets the way it opens.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element TextExpander()
    {
        var direction = Signal.Create(ExpandDirection.Down);
        return Column(
                Fluent.Select(direction, Directions, static d => Text(d.ToString())),
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<ExpandDirection>>(Directions),
                    static d => d,
                    direction,
                    static d =>
                        Box(
                                Fluent.Expander(
                                    Signal.Create(false),
                                    Text("This text is in the header"),
                                    static () => Text("This is in the content"),
                                    new ExpanderOptions { Direction = d.Get() }
                                )
                            )
                            .Width(360)
                )
            )
            .Gap(16)
            .AlignItems(AlignItems.FlexStart);
    }

    /// <summary>
    /// Makes an expander whose body holds controls at its start.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element ControlsExpander()
    {
        return Box(
                Fluent.Expander(Signal.Create(true), Text("Notifications"), static () =>
                    Column(
                            Fluent.Switch(Text("Show banners"), Signal.Create(true)),
                            Fluent.Checkbox(Text("Play a sound"), Signal.Create(false)),
                            Fluent.Button(Text("Reset"), static () => { })
                        )
                        .Gap(8)
                        .AlignItems(AlignItems.FlexStart)
                )
            )
            .Width(360);
    }

    /// <summary>
    /// Makes an accordion of three sections, one open at a time, with a checkbox that lets all close and a select of its size.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Sections()
    {
        string[] sections = ["General", "Privacy", "About"];
        var open = Signal.Create<string?>("General");
        var collapsible = Signal.Create(true);
        var size = Signal.Create(AccordionSize.Medium);
        var look = Computed.Create(() => (collapsible.Get(), size.Get()));
        (bool, AccordionSize)[] looks = [.. AccordionSizes.Select(static s => (true, s)), .. AccordionSizes.Select(static s => (false, s))];
        return Column(
                Row(Fluent.Checkbox(Text("Let all sections close"), collapsible), Fluent.Select(size, AccordionSizes, static s => Text(s.ToString())))
                    .Gap(16)
                    .AlignItems(AlignItems.Center),
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<(bool, AccordionSize)>>(looks),
                    static l => l,
                    look,
                    l =>
                        Box(
                                Fluent.Accordion(
                                    Signal.Create<IReadOnlyList<string>>(sections),
                                    static s => s,
                                    open,
                                    static s => Text(s),
                                    static item => Text(() => "The " + item.Get().ToLowerInvariant() + " settings."),
                                    new AccordionOptions { Collapsible = l.Get().Item1 },
                                    l.Get().Item2
                                )
                            )
                            .Width(360)
                )
            )
            .Gap(16);
    }

    /// <summary>
    /// Makes a group box of three checkboxes under a header.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Notifications()
    {
        return Box(
                Fluent.GroupBox(
                    Text("Notifications"),
                    Column(
                            Fluent.Checkbox(Text("Messages"), Signal.Create(true)),
                            Fluent.Checkbox(Text("Mentions"), Signal.Create(true)),
                            Fluent.Checkbox(Text("Updates"), Signal.Create(false))
                        )
                        .Gap(4)
                )
            )
            .Width(320);
    }
}
