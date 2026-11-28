using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace ThemeFollow;

/// <summary>
/// The app of the real-machine record of row TH1 (design §13.2, "OS の見た目"): the OS's appearance as the window read it, the
/// theme the Fluent root made from it, and two Fluent buttons that take that theme.
/// </summary>
public static class ThemeFollowApp
{
    /// <summary>
    /// Makes the root: a column of the line of the appearance, the line of the theme, and a standard and a primary button.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        IReadOnlySignal<SystemAppearance> system = SystemAppearance.Current.Use();
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        var clicks = Signal.Create(0);

        return Column(
                Text(
                    (ref text) =>
                    {
                        SystemAppearance read = system.Get();
                        text.Write(
                            $"OS: {read.Scheme}, high contrast {(read.HighContrast ? "on" : "off")}, accent {Hex(read.Accent)}"
                        );
                    }
                ),
                Text(
                    (ref text) =>
                    {
                        FluentTheme shown = theme.Get();
                        text.Write($"theme: {shown.Variant}, {shown.Density}; clicks {clicks.Get()}");
                    }
                ),
                Fluent.Button(Text("Standard"), () => clicks.Set(clicks.Get() + 1)),
                Fluent.Button(Text("Primary"), () => clicks.Set(clicks.Get() + 1), ButtonAppearance.Primary)
            )
            .Padding(16)
            .Gap(12);
    }

    // "#RRGGBB", or "none" when the OS gave no accent color.
    private static string Hex(Color? color) => color is { } value ? $"#{value.R:X2}{value.G:X2}{value.B:X2}" : "none";
}
