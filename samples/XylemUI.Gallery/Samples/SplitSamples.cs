using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static Gallery.Samples.SampleNames;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the split view and viewbox pages (design §13.1, "入れ物").
/// </summary>
internal static class SplitSamples
{
    private static readonly ImageFit[] Fits = [ImageFit.Contain, ImageFit.Fill, ImageFit.Cover, ImageFit.None];

    /// <summary>
    /// Makes a split view of a list and its content, whose splitter the user drags, and a switch that collapses the list.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element TwoPanes()
    {
        var collapsed = Signal.Create(false);
        var list = new SplitPane(Signal.Create(160d))
        {
            Name = "List",
            Minimum = 100,
            Maximum = 300,
            KeepsPixels = true,
            Collapsible = true,
            IsCollapsed = collapsed,
        };
        var content = new SplitPane(Signal.Create(1d)) { Name = "Content", Minimum = 120 };
        return Column(
                Fluent.Switch(Text("Hide the list"), collapsed),
                Fluent
                    .SplitView(
                        Signal.Create<IReadOnlyList<string>>(["List", "Content"]),
                        static p => p,
                        p => p == "List" ? list : content,
                        static item =>
                            item.Get() == "List"
                                ? Column(Text("Inbox"), Text("Sent"), Text("Drafts")).Gap(8).Padding(12)
                                : Text("The message you chose.").Padding(12)
                    )
                    .Width(560)
                    .Height(160)
            )
            .Gap(16);
    }

    /// <summary>
    /// Makes a split view of three panes that share the width.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element ThreePanes()
    {
        return Fluent
            .SplitView(
                Signal.Create<IReadOnlyList<string>>(["Folders", "Files", "Preview"]),
                static p => p,
                static p => new SplitPane(Signal.Create(1d)) { Name = p, Minimum = 80 },
                static item => Text(() => item.Get()).Padding(12)
            )
            .Width(560)
            .Height(120);
    }

    /// <summary>
    /// Makes a viewbox that scales a picture to its size, with a slider of the size and a select of the way the picture fits.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Scaled()
    {
        var side = Signal.Create(100.0);
        var fit = Signal.Create(ImageFit.Contain);
        return Row(
                Column(
                        Words(static s => s.NameSide),
                        Box(
                                Fluent
                                    .Slider(
                                        side,
                                        new SliderOptions
                                        {
                                            Minimum = 50,
                                            Maximum = 200,
                                            Step = 10,
                                        }
                                    )
                                    .Named(static s => s.NameSide)
                            )
                            .Width(200),
                        Text("Fit"),
                        Fluent.Select(fit, Fits, static f => Text(f.ToString()))
                    )
                    .Gap(8)
                    .AlignItems(AlignItems.FlexStart),
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<ImageFit>>(Fits),
                    static f => f,
                    fit,
                    f =>
                    {
                        Element box = Viewbox(Picture(), f.Get()).Background(new Color(0x80, 0x80, 0x80, 0x20));
                        _ = Effect.Create(() => box.Width((float)side.Get()).Height((float)side.Get()));
                        return box;
                    }
                )
            )
            .Gap(32)
            .AlignItems(AlignItems.Center);
    }

    // A picture of 120 by 60: a blue box with a line of text in it.
    private static Element Picture()
    {
        return Box(Text("XylemUI").FontSize(20).Foreground(Color.FromRgb(0xFFFFFF)))
            .Width(120)
            .Height(60)
            .Padding(12)
            .CornerRadius(8)
            .Background(Color.FromRgb(0x0078D4));
    }
}
