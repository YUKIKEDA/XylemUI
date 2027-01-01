using XylemUI.Platform.Windows;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent.Tests;

// The content widths of a text leaf in a system font of Windows, where the Debug build checks them against the lines laid out at
// them (Issue #2019). The test fonts of the text layer cannot give the one font unit of Yu Gothic UI that found it.
public sealed class TextContentWidthTests
{
    /// <summary>
    /// A text leaf in a row, whose min-content width the row reads, lays out in a Debug build: at its min-content width, the line
    /// that Pass2 shapes again one font unit wider (under the line breaking's tolerance) does not fail the check of the content
    /// widths (Issue #2019).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 820 × 200 (WARP, DirectWrite): a column with a gap of 14 and a padding of 20, holding a row of a 230 px
    ///   wide text in Yu Gothic UI at 13 px and "XylemUIは.NET 10で動きます。" in Yu Gothic UI at 24 px. At its min-content width
    ///   (87.19922 px), the line "10で動き" lays out 87.21094 px wide.
    ///
    /// Steps:
    /// - Start the app and settle it.
    ///
    /// Expected:
    /// - No invariant fails. The row has room for the text's max-content width, so it is one line 302.9414 px wide.
    /// </remarks>
    [UiFact]
    public async Task TextLeaf_WhoseLineIsOneFontUnitWiderAtItsMinContentWidth_LaysOut()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () =>
                Column(
                        Row(
                            Elements.Text("B 八分（1/8 em）").FontFamily("Yu Gothic UI").FontSize(13).Width(230),
                            Elements.Text("XylemUIは.NET 10で動きます。").FontFamily("Yu Gothic UI").FontSize(24).TestId("text")
                        )
                    )
                    .Gap(14)
                    .Padding(20),
            new HeadlessOptions
            {
                Width = 820,
                Height = 200,
                Renderer = static () => new WarpRenderer(),
                Fonts = static () => new DirectWriteFontProvider(),
            }
        );

        _ = app.PumpAndSettle();
        Rect text = app.Tree.GetRect(app.Find("text").Node);

        Assert.Equal(302.9414f, text.Width, 0.01f);
    }

    /// <summary>
    /// A URL in a row narrower than it, whose min-content width the row reads, lays out in a Debug build: at its min-content width,
    /// its widest piece, which Pass2 lays out without the kerning across its end that Pass1 counts, is narrower than the
    /// min-content width, and does not fail the check of the content widths (Issue #2288).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 400 × 400 with its test fonts: a column holding a row 120 px wide of
    ///   "https://example.com/trips/2027/summer/the-coast/beaches/the-long-beach-by-the-old-harbour/photos/morning.png" at 14 px,
    ///   the text of the chat bubble's test that found it. Its content widths are (93.1, 769.13184) px, and its widest piece lays
    ///   out 93.00201 px wide.
    ///
    /// Steps:
    /// - Start the app and settle it.
    ///
    /// Expected:
    /// - No invariant fails. The text is no wider than the row, on more than one line.
    /// </remarks>
    [UiFact]
    public async Task Url_WhosePieceLaysOutNarrowerThanItsMinContentWidth_LaysOut()
    {
        const string Url = "https://example.com/trips/2027/summer/the-coast/beaches/the-long-beach-by-the-old-harbour/photos/morning.png";
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () => Column(Row(Elements.Text(Url).FontSize(14).TestId("text")).Width(120)),
            new HeadlessOptions { Width = 400, Height = 400 }
        );

        _ = app.PumpAndSettle();
        Rect text = app.Tree.GetRect(app.Find("text").Node);

        Assert.True(text.Width <= 120.01f, $"The text is {text.Width} wide.");
        Assert.True(text.Height > 20, $"The text is {text.Height} high.");
    }
}
