using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Buttons;

/// <summary>
/// The app of the real-machine check of row B1 (design §13.1, "The button group", spike S4): one of each Fluent button of the row,
/// and a line of text that says what the last one did, so that what a screen reader reads and what each action does can be
/// compared.
/// </summary>
public static class ButtonsApp
{
    /// <summary>
    /// Makes the root: the line of the last action, then the buttons in the order of the design's table of roles.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var last = Signal.Create("none");
        var wrap = Signal.Create(false);
        var pin = Signal.Create(false);
        var wifi = Signal.Create(true);
        var progress = Signal.Create(0.0);
        var sortOpen = Signal.Create(false);
        var saveOpen = Signal.Create(false);
        var bold = Signal.Create(false);
        var boldOpen = Signal.Create(false);
        var view = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Week" });
        var align = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Right" });
        int repeats = 0;

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write(
                            $"last: {last.Get()}; wrap {On(wrap.Get())}, pin {On(pin.Get())}, wi-fi {On(wifi.Get())}, bold {On(bold.Get())}; "
                        );
                        text.Write($"view {string.Join(",", view.Get())}, align {string.Join(",", align.Get())}");
                    }
                ),
                Fluent.ToggleButton(Text("Wrap"), wrap, () => last.Set("Wrap clicked")),
                Fluent.ToggleIconButton(FluentIcons.Pin20Regular, "Pin", pin, () => last.Set("Pin clicked"), checkedIcon: FluentIcons.Pin20Filled),
                Fluent.Switch(Text("Wi-Fi"), wifi),
                Fluent.RepeatButton(Text("More"), () => last.Set($"More repeated {++repeats}")),
                Fluent.HoldButton(Text("Erase"), () => last.Set("Erase activated"), progress),
                Fluent.HyperlinkButton(Text("Help"), new Uri("https://example.com/"), () => last.Set("Help clicked")),
                Fluent.DropDownButton(Text("Sort"), sortOpen, () => Choices(last, "Name", "Date")),
                Fluent.SplitButton(Text("Save"), () => last.Set("Save clicked"), saveOpen, () => Choices(last, "Save as", "Save all")),
                Fluent.ToggleSplitButton(Text("Bold"), bold, boldOpen, () => Choices(last, "Strong", "Heavy")),
                Fluent.SegmentedButton(view, ["Day", "Week", "Month"], static name => Text(name)),
                Fluent.SegmentedButton(
                    align,
                    ["Left", "Center", "Right"],
                    static name => Text(name),
                    new SegmentedButtonOptions<string> { MultiSelect = true }
                )
            )
            .Padding(16)
            .Gap(8)
            .AlignItems(AlignItems.Start);
    }

    // A popup in the shape of Fluent's menu (react-menu's MenuPopover): one surface of the neutral background, a transparent
    // stroke, the medium radius, the key shadow of shadow 16 (a node has one shadow), and a padding of 4, which holds two subtle
    // buttons, each of which writes its name as the last action. The theme's menu itself is row B8's.
    private static Element Choices(Signal<string> last, string first, string second)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        FluentTheme now = theme.Get();
        BoxShadow shadow = now.Shadows.Shadow16.Key;
        return Column(
                Fluent.Button(Text(first), () => last.Set($"{first} chosen"), ButtonAppearance.Subtle),
                Fluent.Button(Text(second), () => last.Set($"{second} chosen"), ButtonAppearance.Subtle)
            )
            .Padding(4)
            .Gap(2)
            .Background(Computed.Create<Paint>(() => theme.Get().Colors.ColorNeutralBackground1))
            .Border(1, now.Colors.ColorTransparentStroke)
            .CornerRadius(now.Radii.BorderRadiusMedium)
            .Shadow(shadow);
    }

    private static string On(bool value) => value ? "on" : "off";
}
