using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the checkbox, radio, and switch pages (design §13.1, "選ぶ").
/// </summary>
internal static class ChoiceSamples
{
    /// <summary>
    /// Makes a checkbox of two states and a line of its state.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element TwoState()
    {
        var isChecked = Signal.Create(false);
        return Row(
                Fluent.Checkbox(Text("Two-state checkbox"), isChecked),
                Text(() => isChecked.Get() ? "You checked the box." : "You cleared the box.")
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a checkbox of three states that selects three options, mixed while only some are selected.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element ThreeState()
    {
        Signal<bool>[] options = [Signal.Create(false), Signal.Create(true), Signal.Create(false)];
        var all = Signal.Create<bool?>(null);
        _ = Effect.Create(() =>
        {
            int count = options.Count(static o => o.Get());
            all.Set(
                count == 0 ? false
                : count == options.Length ? true
                : null
            );
        });
        _ = Effect.Create(() =>
        {
            if (all.Get() is bool value)
            {
                foreach (Signal<bool> option in options)
                {
                    option.Set(value);
                }
            }
        });
        return Column(
                Fluent.Checkbox(Text("Select all"), all),
                Column(
                        Fluent.Checkbox(Text("Option 1"), options[0]),
                        Fluent.Checkbox(Text("Option 2"), options[1]),
                        Fluent.Checkbox(Text("Option 3"), options[2])
                    )
                    .Padding(24, 0, 0, 0)
                    .Gap(4)
            )
            .Gap(4)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a group of three radios and a line of the chosen one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element RadioGroup()
    {
        var chosen = Signal.Create<string?>(null);
        return Column(
                Primitive.RadioGroup(chosen, () =>
                    Column(
                            Fluent.Radio("Option 1", Text("Option 1")),
                            Fluent.Radio("Option 2", Text("Option 2")),
                            Fluent.Radio("Option 3", Text("Option 3"))
                        )
                        .Gap(4)
                ),
                Text(() => chosen.Get() is { } value ? "You selected " + value + "." : "Nothing is selected.")
            )
            .Gap(12)
            .AlignItems(AlignItems.Start);
    }

    /// <summary>
    /// Makes a row of radios that chooses a color, with a swatch of it.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element HorizontalRadios()
    {
        var chosen = Signal.Create<string?>("Green");
        return Row(
                Primitive.RadioGroup(
                    chosen,
                    () => Row(Fluent.Radio("Red", Text("Red")), Fluent.Radio("Green", Text("Green")), Fluent.Radio("Blue", Text("Blue"))).Gap(16),
                    new RadioGroupOptions { Orientation = SemanticsOrientation.Horizontal }
                ),
                Box()
                    .Width(32)
                    .Height(32)
                    .CornerRadius(4)
                    .Background(
                        Computed.Create<Paint>(() =>
                            chosen.Get() switch
                            {
                                "Red" => Color.FromRgb(0xD13438),
                                "Blue" => Color.FromRgb(0x0078D4),
                                _ => Color.FromRgb(0x107C10),
                            }
                        )
                    )
            )
            .Gap(24)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a switch and a line of its state.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Switch()
    {
        var isOn = Signal.Create(true);
        return Row(Fluent.Switch(Text("Wi-Fi"), isOn), Text(() => isOn.Get() ? "On" : "Off")).Gap(16).AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a switch that starts a piece of work, with a progress ring while it runs.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element SwitchWithWork()
    {
        var isOn = Signal.Create(false);
        return Row(
                Fluent.Switch(Text("Work"), isOn),
                Text(() => isOn.Get() ? "Working" : "Do work"),
                Show(isOn, () => Fluent.ProgressRing(Signal.Create<double?>(null), size: ProgressRingSize.Small).Named(static s => s.NameLoading))
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }
}
