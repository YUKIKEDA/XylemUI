using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the toggle button, the segmented button, and the toggle split button pages (design §13.1, "The button group").
/// </summary>
internal static class ToggleSamples
{
    /// <summary>
    /// Makes a toggle button and a line of whether it is on.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Toggle()
    {
        var isOn = Signal.Create(false);
        return Row(Fluent.ToggleButton(Text("Toggle button"), isOn), Text(() => isOn.Get() ? "On" : "Off")).Gap(16).AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a toggle button of an icon alone, which pins and unpins: the filled pin while it is on, and a line of whether it is.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Pin()
    {
        var pinned = Signal.Create(false);
        return Row(
                Fluent.ToggleIconButton(FluentIcons.Pin20Regular, "Pin", pinned, checkedIcon: FluentIcons.Pin20Filled),
                Text(() => pinned.Get() ? "Pinned" : "Not pinned")
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a segmented button that chooses one view.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element SingleSegment()
    {
        var view = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Week" });
        return Column(
                Fluent.SegmentedButton(view, ["Day", "Week", "Month"], static name => Text(name)),
                Text(() => "View: " + string.Join(", ", view.Get()))
            )
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a segmented button that chooses any of three styles of text.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element MultipleSegments()
    {
        var styles = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        return Column(
                Fluent.SegmentedButton(
                    styles,
                    ["Bold", "Italic", "Underline"],
                    static name => Text(name),
                    new SegmentedButtonOptions<string> { MultiSelect = true, AllowEmpty = true }
                ),
                Text(() => "Styles: " + (styles.Get().Count == 0 ? "none" : string.Join(", ", styles.Get())))
            )
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a toggle split button: its first part turns bold on and off, and its second opens the weights to choose from.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element ToggleSplit()
    {
        var bold = Signal.Create(false);
        var open = Signal.Create(false);
        var weight = Signal.Create("Bold");
        return Row(
                Fluent.ToggleSplitButton(Text("Bold"), bold, open, () =>
                    Fluent.MenuList(
                        Fluent.MenuItem(Text("Bold"), () => weight.Set("Bold")),
                        Fluent.MenuItem(Text("Heavy"), () => weight.Set("Heavy"))
                    )
                ),
                Text(() => (bold.Get() ? "On" : "Off") + ", " + weight.Get())
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }
}
