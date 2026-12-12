using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Status;

/// <summary>
/// The app of the real-machine check of row B6's first implementation PR (design §13.1, "状態と知らせの組"): a progress, a meter,
/// and buttons that change the progress's value and state and the meter's value, with a line of text that says each, so that what a
/// screen reader reads can be compared. The looks are plain boxes until the Fluent looks of row B6's sixth PR.
/// </summary>
public static class StatusApp
{
    private static readonly Color Track = Color.FromRgb(0xE0E0E0);
    private static readonly Color Bar = Color.FromRgb(0x0F6CBD);
    private static readonly Color[] Regions = [Color.FromRgb(0x107C10), Color.FromRgb(0xF7630C), Color.FromRgb(0xC50F1F)];

    /// <summary>
    /// Makes the root: the line of the values, the progress and its buttons, then the meter and its buttons.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var progress = Signal.Create<double?>(0.3);
        var state = Signal.Create(ProgressState.Normal);
        var disk = Signal.Create(40.0);

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write(
                            $"progress {(progress.Get() is { } value ? value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "indeterminate")}, "
                        );
                        text.Write($"state {state.Get()}, disk {disk.Get()} GB");
                    }
                ),
                Primitive
                    .Progress(progress, new ProgressOptions { State = state, Indicator = ProgressLook })
                    .Accessible(new AccessibilityInfo { Name = "Copying files" }),
                Row(
                        Fluent.Button(Text("+10%"), () => progress.Set(Math.Min((progress.Get() ?? 0) + 0.1, 1))),
                        Fluent.Button(Text("Indeterminate"), () => progress.Set(null)),
                        Fluent.Button(Text("Normal"), () => state.Set(ProgressState.Normal)),
                        Fluent.Button(Text("Paused"), () => state.Set(ProgressState.Paused)),
                        Fluent.Button(Text("Error"), () => state.Set(ProgressState.Error))
                    )
                    .Gap(8),
                Primitive
                    .Meter(
                        disk,
                        new MeterOptions
                        {
                            Maximum = 100,
                            Low = 60,
                            High = 85,
                            Optimum = 0,
                            Indicator = MeterLook,
                        }
                    )
                    .Accessible(new AccessibilityInfo { Name = "Disk use" }),
                Row(
                        Fluent.Button(Text("-10 GB"), () => disk.Set(Math.Max(disk.Get() - 10, 0))),
                        Fluent.Button(Text("+10 GB"), () => disk.Set(Math.Min(disk.Get() + 10, 100)))
                    )
                    .Gap(8)
            )
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    // A bar of 240 × 6: the value's share filled, or a third of the bar that slides with the phase while indeterminate.
    private static Element ProgressLook(ProgressView view) =>
        Box()
            .Width(240)
            .Height(6)
            .Draw(
                (context, box) =>
                {
                    context.FillRect(box.X, box.Y, box.Width, box.Height, Track);
                    ProgressState state = view.State.Get();
                    Color color =
                        state == ProgressState.Error ? Regions[2]
                        : state == ProgressState.Paused ? Regions[1]
                        : Bar;
                    if (view.Value.Get() is { } value)
                    {
                        context.FillRect(box.X, box.Y, (float)(box.Width * value), box.Height, color);
                    }
                    else
                    {
                        float width = box.Width / 3;
                        float x = box.X - width + ((box.Width + width) * (float)view.Phase.Get());
                        float start = Math.Max(x, box.X);
                        float end = Math.Min(x + width, box.X + box.Width);
                        if (end > start)
                        {
                            context.FillRect(start, box.Y, end - start, box.Height, color);
                        }
                    }
                }
            );

    // A bar of 240 × 6 filled to the value's place in the range, in the region's color.
    private static Element MeterLook(MeterView view) =>
        Box()
            .Width(240)
            .Height(6)
            .Draw(
                (context, box) =>
                {
                    context.FillRect(box.X, box.Y, box.Width, box.Height, Track);
                    context.FillRect(box.X, box.Y, (float)(box.Width * view.Fraction.Get()), box.Height, Regions[(int)view.Region.Get()]);
                }
            );
}
