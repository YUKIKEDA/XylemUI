using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The shadows of text (row T14, design §4.8, "文字の影") as an app sees them in the theme: the theme's own texts have none.
public sealed class FluentTextShadowTests
{
    private static readonly Color Blue = Color.FromRgb(0x2B88D8);
    private static readonly Color Red = Color.FromRgb(0xD13438);

    /// <summary>
    /// The kinds of shadow match their goldens in light and dark, and in high contrast there is none (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 360 x 280 with WARP, of six texts of 28 px under each other: a shadow without blur at (3, 3), a glow of two
    ///   shadows with blurs of 4 and 16, a blur of 40, an underlined text with a shadow at (2, 4), a text whose last range has a red
    ///   shadow in place of the text's blue one, and a text with the shadow of the box around it. The OS's appearance is light, dark,
    ///   or a high-contrast theme.
    ///
    /// Steps:
    /// - Pump and compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-text-shadows-(light, dark, or high-contrast).png; the high-contrast one has the texts alone.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="look">The variant's part of the golden's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light")]
    [InlineData(ThemeVariant.Dark, "dark")]
    [InlineData(ThemeVariant.HighContrast, "high-contrast")]
    public async Task Shadows_EachVariant_MatchTheirGolden(ThemeVariant variant, string look)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () =>
                Column(
                        Elements.Text("Offset").FontSize(28).TextShadows([new(Blue, new Vector2(3, 3), 0)]),
                        Elements.Text("Glow").FontSize(28).TextShadows([new(Blue, Vector2.Zero, 4), new(Red, Vector2.Zero, 16)]),
                        Elements.Text("Wide blur").FontSize(28).TextShadows([new(Blue, Vector2.Zero, 40)]),
                        Elements
                            .Text(
                                (ref text) =>
                                {
                                    using (text.Style(new SpanStyle(Decoration: new TextDecoration(DecorationLines.Underline))))
                                    {
                                        text.Write("Underlined".AsSpan());
                                    }
                                }
                            )
                            .FontSize(28)
                            .TextShadows([new(Blue, new Vector2(2, 4), 4)]),
                        Elements
                            .Text(
                                (ref text) =>
                                {
                                    text.Write("Text and ".AsSpan());
                                    using (text.Style(new SpanStyle(Shadows: [new(Red, new Vector2(2, 2), 2)])))
                                    {
                                        text.Write("range".AsSpan());
                                    }
                                }
                            )
                            .FontSize(28)
                            .TextShadows([new(Blue, new Vector2(2, 2), 2)]),
                        Box(Elements.Text("From the box").FontSize(28)).TextShadows([new(Red, new Vector2(0, 2), 8)])
                    )
                    .AlignItems(AlignItems.Start)
                    .Gap(4)
                    .Padding(16)
                    .Width(360)
                    .Height(280),
            Options(os) with
            {
                Width = 360,
                Height = 280,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"fluent-text-shadows-{look}.png");
    }
}
