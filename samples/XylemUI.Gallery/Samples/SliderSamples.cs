using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the slider and dial pages (design §13.1, "選ぶ").
/// </summary>
internal static class SliderSamples
{
    /// <summary>
    /// Makes a slider from 0 to 100 and a line of its value.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Simple()
    {
        var value = Signal.Create(50.0);
        return Row(Box(Fluent.Slider(value).Named(static s => s.NameValue)).Width(240), Text(() => value.Get().ToString("0")))
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a slider from 500 to 1,000 in steps of 10.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element RangeAndStep()
    {
        var value = Signal.Create(800.0);
        return Row(
                Box(
                        Fluent
                            .Slider(
                                value,
                                new SliderOptions
                                {
                                    Minimum = 500,
                                    Maximum = 1000,
                                    Step = 10,
                                }
                            )
                            .Named(static s => s.NameValue)
                    )
                    .Width(240),
                Text(() => value.Get().ToString("0"))
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a slider with a tick mark every 20, outside the track.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element TickMarks()
    {
        var value = Signal.Create(40.0);
        return Box(
                Fluent
                    .Slider(value, new SliderOptions { Step = 20 }, tickFrequency: 20, tickPlacement: TickPlacement.Outside)
                    .Named(static s => s.NameValue)
            )
            .Width(240);
    }

    /// <summary>
    /// Makes a vertical slider from -50 to 50 with tick marks.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Vertical()
    {
        var value = Signal.Create(0.0);
        return Box(
                Fluent
                    .Slider(
                        value,
                        new SliderOptions
                        {
                            Minimum = -50,
                            Maximum = 50,
                            Orientation = SemanticsOrientation.Vertical,
                        },
                        tickFrequency: 10,
                        tickPlacement: TickPlacement.Outside
                    )
                    .Named(static s => s.NameValue)
            )
            .Height(160);
    }

    /// <summary>
    /// Makes a slider of a range, with two thumbs, and a line of the range.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Range()
    {
        var range = Signal.Create(new SliderRange(20, 70));
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        IReadOnlySignal<LocaleData> locale = Localization.Data.Use();

        // The names of a range's thumbs are read when the slider is made, so it is made again in the other language.
        return Row(
                Box(Show(Computed.Create(() => locale.Get() == CldrLocales.Ja), Slider, Slider)).Width(240),
                Text(() => range.Get().Start.ToString("0") + " to " + range.Get().End.ToString("0"))
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);

        Element Slider() =>
            Fluent.Slider(range, new SliderOptions { StartName = strings.Get().NameLowestPrice, EndName = strings.Get().NameHighestPrice });
    }

    /// <summary>
    /// Makes a dial of an angle and a line of its value.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Dial()
    {
        var angle = Signal.Create(90.0);
        return Row(
                Fluent
                    .Dial(
                        angle,
                        new DialOptions
                        {
                            Minimum = 0,
                            Maximum = 360,
                            StartAngle = 0,
                            EndAngle = 360,
                            Wrap = true,
                            ValueText = static v => v.ToString("0") + " degrees",
                        }
                    )
                    .Named(static s => s.NameAngle),
                Text(() => angle.Get().ToString("0") + "°")
            )
            .Gap(16)
            .AlignItems(AlignItems.Center);
    }
}
