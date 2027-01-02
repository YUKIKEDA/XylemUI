using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// A Fluent button cut to a star (roadmap row R5, design §5.0, "An element's clip to a path"), with its goldens: its focus ring is seen whole.
public sealed class FluentClipTests
{
    // Windows' black high-contrast theme, for the golden images.
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// Buttons cut to a star match their goldens in light, dark, and high contrast (WARP), the first with the ring of keyboard focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 300 x 140 with WARP: two primary buttons of 110 x 100, cut to a star of their size. The OS's appearance is light,
    ///   dark, or Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Press Tab; pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-clip-light.png, fluent-clip-dark.png, or fluent-clip-high-contrast.png: the first star with a whole
    ///   rectangular ring around it, the second without.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-clip-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-clip-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-clip-high-contrast.png")]
    public async Task Button_CutToAStar_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(Star("One"), Star("Two")).Padding(20).Gap(30),
            Options(os) with
            {
                Width = 300,
                Height = 140,
                Renderer = () => new WarpRenderer(),
            }
        );

        app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);

        static Element Star(string text) =>
            Fluent
                .Button(Elements.Text(text), () => { }, ButtonAppearance.Primary)
                .Width(110)
                .Height(100)
                .ClipToSize(
                    (path, size) =>
                    {
                        for (int i = 0; i < 10; i++)
                        {
                            float radius = (i & 1) == 0 ? 0.5f : 0.24f;
                            (float sin, float cos) = MathF.SinCos(MathF.Tau * i / 10);
                            float x = size.Width * (0.5f + (radius * sin));
                            float y = size.Height * (0.5f - (radius * cos));
                            _ = i == 0 ? path.MoveTo(x, y) : path.LineTo(x, y);
                        }

                        _ = path.Close();
                    }
                );
    }
}
