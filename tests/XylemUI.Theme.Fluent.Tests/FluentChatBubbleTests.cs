using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The bubble of what the user said in a chat (design §13.1, "チャットの見本と吹き出し").
public sealed class FluentChatBubbleTests
{
    private const string Short = "Any indoor places if it rains?";

    private const string Long =
        "Show me the shops near the place in this photo that I can walk to from the station, and tell me which of them open before noon.";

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
    /// A bubble of a short text sits at the end of the row, as wide as its text with 16 at each side, on the theme's
    /// <c>ColorNeutralBackground3</c>, with the text in <c>Body1</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 with a bubble of a short text, in the light theme, on WARP.
    ///
    /// Steps:
    /// - Read the boxes of the row, the bubble, and the text; read the pixel 4 into the bubble from its top left corner past the
    ///   corner's curve; read the text's size and line height.
    ///
    /// Expected:
    /// - The row is 400 wide; the bubble's right edge is the row's; the bubble is the text's width plus 32 and its height plus 16
    ///   (and the borders of 1); the pixel is <c>ColorNeutralBackground3</c>; the text is 14 on 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShortText_SitsAtTheEnd_WithFluentsLook()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(row = Fluent.ChatBubble(Elements.Text(Short))).Width(400),
            Options(Light) with
            {
                Width = 400,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle text = app.Find(Short).Node;
        NodeHandle bubble = app.Tree.Nodes.GetRef(text).Parent;
        Rect rowBox = app.Frames.WindowBox(row.Node);
        Rect bubbleBox = app.Frames.WindowBox(bubble);
        Rect textBox = app.Frames.WindowBox(text);

        Assert.Equal(400, rowBox.Width);
        Assert.Equal(rowBox.X + rowBox.Width, bubbleBox.X + bubbleBox.Width);
        Assert.Equal(textBox.Width + 32 + 2, bubbleBox.Width, 0.01f);
        Assert.Equal(textBox.Height + 16 + 2, bubbleBox.Height, 0.01f);
        Assert.Equal(c.ColorNeutralBackground3, Pixel(app, (int)bubbleBox.X + 8, (int)bubbleBox.Y + 4));
        TextStyle style = app.Tree.TextStyleOf(text);
        Assert.Equal(14f, style.Size);
        Assert.Equal(20f, style.Size * style.LineHeight, 0.01f);
    }

    /// <summary>
    /// A bubble of a long text is four fifths of the row's width, the decided largest, at two widths of the row, and its text
    /// wraps there; the fifth left free is the first child of the row, at the row's start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the given width with a bubble of a text longer than the row, in the light theme.
    ///
    /// Steps:
    /// - Read the boxes of the row's first child, the bubble, and the text.
    ///
    /// Expected:
    /// - The free child starts at the row's start and is a fifth of the width; the bubble is four fifths of the width and ends at
    ///   the row's end; the text is taller than one line of 20.
    /// </remarks>
    /// <param name="width">The width of the row.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(400)]
    [InlineData(640)]
    public async Task LongText_TakesFourFifthsOfTheRow_AtTwoWidths(int width)
    {
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(row = Fluent.ChatBubble(Elements.Text(Long))).Width(width),
            Options(Light) with
            {
                Width = width,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle text = app.Find(Long).Node;
        Rect free = app.Frames.WindowBox(app.Tree.Nodes.GetRef(row.Node).FirstChild);
        Rect bubbleBox = app.Frames.WindowBox(app.Tree.Nodes.GetRef(text).Parent);

        Assert.Equal((0f, width * 0.2f), (free.X, free.Width));
        Assert.Equal(width * 0.8f, bubbleBox.Width, 0.01f);
        Assert.Equal(width, bubbleBox.X + bubbleBox.Width, 0.01f);
        Assert.True(app.Frames.WindowBox(text).Height > 20);
    }

    /// <summary>
    /// The bubbles of a short and a long text match their goldens in the light, dark, and high-contrast themes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 with 16 of padding and a gap of 12, holding a bubble of a short text and a bubble of a long text, on WARP.
    ///
    /// Steps:
    /// - Compare the frame with "fluent-chat-bubble-{theme}.png" in each theme.
    ///
    /// Expected:
    /// - The frames match the goldens.
    /// </remarks>
    /// <param name="theme">The theme: light, dark, or high-contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("high-contrast")]
    public async Task Bubbles_MatchTheirGoldens(string theme)
    {
        SystemAppearance appearance = theme switch
        {
            "light" => Light,
            "dark" => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.ChatBubble(Elements.Text(Short)), Fluent.ChatBubble(Elements.Text(Long))).Gap(12).Padding(16),
            Options(appearance) with
            {
                Width = 400,
                Height = 240,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"fluent-chat-bubble-{theme}.png");
    }

    private static Color Pixel(HeadlessApp app, int x, int y)
    {
        Color[] pixels = app.Capture(out int width, out _);
        return pixels[(y * width) + x];
    }
}
