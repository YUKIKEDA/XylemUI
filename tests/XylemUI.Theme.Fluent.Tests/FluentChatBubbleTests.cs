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
    /// Content that cannot break where the row allows, a word of 300 letters or a URL, still leaves the bubble at four fifths of the
    /// row and inside it: the bubble shrinks below its content's least width, and the text breaks inside the word, as Copilot's
    /// <c>overflow-wrap: anywhere</c> does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 with a bubble of the text, in the light theme.
    ///
    /// Steps:
    /// - Read the boxes of the row, the bubble, and the text.
    ///
    /// Expected:
    /// - The bubble is 320 wide and ends at the row's end; the text is no wider than the bubble's inside (320 less 34) and takes
    ///   more than one line.
    /// </remarks>
    /// <param name="kind">The content: a word of 300 letters, or a URL.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("word")]
    [InlineData("url")]
    public async Task UnbreakableText_BreaksInsideTheBubble(string kind)
    {
        string text =
            kind == "word"
                ? new string('w', 300)
                : "https://example.com/trips/2027/summer/the-coast/beaches/the-long-beach-by-the-old-harbour/photos/morning.png";
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(row = Fluent.ChatBubble(Elements.Text(text))).Width(400),
            Options(Light) with
            {
                Width = 400,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find(text).Node;
        Rect rowBox = app.Frames.WindowBox(row.Node);
        Rect bubbleBox = app.Frames.WindowBox(app.Tree.Nodes.GetRef(node).Parent);
        Rect textBox = app.Frames.WindowBox(node);

        Assert.Equal(320f, bubbleBox.Width, 0.01f);
        Assert.Equal(rowBox.X + rowBox.Width, bubbleBox.X + bubbleBox.Width, 0.01f);
        Assert.True(textBox.Width <= 320 - 34 + 0.01f, $"The text is {textBox.Width} wide.");
        Assert.True(textBox.Height > 20, $"The text is {textBox.Height} high.");
    }

    /// <summary>
    /// An attachment of a fixed width wider than the row leaves the bubble at four fifths of the row and inside it; the bubble
    /// clips what goes past its inside, and the text under it wraps in the bubble.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 440 with a column of 400 and in it a bubble of a column: a red box of 600 by 40, and the short text; in the
    ///   light theme.
    ///
    /// Steps:
    /// - Read the boxes of the row and the bubble; read the pixel 8 past the row's end at the box's height.
    ///
    /// Expected:
    /// - The bubble is 320 wide and ends at the row's end; the pixel past it is the window's white, not the box's red.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WideAttachment_IsClippedByTheBubble()
    {
        Element row = default;
        Element wide = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        row = Fluent.ChatBubble(
                            Column(wide = Box().Width(600).Height(40).Background(new Paint(Color.FromRgb(0xFF0000))), Elements.Text(Short))
                        )
                    )
                    .Width(400),
            Options(Light) with
            {
                Width = 440,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Rect rowBox = app.Frames.WindowBox(row.Node);
        Rect bubbleBox = app.Frames.WindowBox(app.Tree.Nodes.GetRef(row.Node).LastChild);
        Rect wideBox = app.Frames.WindowBox(wide.Node);

        Assert.Equal(320f, bubbleBox.Width, 0.01f);
        Assert.Equal(rowBox.X + rowBox.Width, bubbleBox.X + bubbleBox.Width, 0.01f);
        Assert.Equal(Color.FromRgb(0xFFFFFF), Pixel(app, (int)(rowBox.X + rowBox.Width) + 8, (int)wideBox.Y + 20));
    }

    /// <summary>
    /// The bubble's clip leaves the focus ring of a button inside it whole, also when the button is as wide as the bubble's
    /// content: a focus ring is drawn inside its node (<see cref="InnerRing"/>), and the clip is the bubble's padding box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 400 with a column of 400 and in it a bubble of a white button as wide as the bubble's content (286) and 40
    ///   high, whose focus shows a ring of 2 of <see cref="FluentColors.ColorStrokeFocus2"/>; in the light theme.
    ///
    /// Steps:
    /// - Read the pixels at the button's left and right edges and its top, halfway; press Tab; read them again.
    ///
    /// Expected:
    /// - White before; the ring's color after, at all three.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusRing_OfAButtonInTheBubble_IsWhole()
    {
        Element button = default;
        Color ring = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorStrokeFocus2;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.ChatBubble(
                            button = Primitive
                                .Button(Box().Width(286).Height(40), () => { })
                                .Background(new Paint(Color.FromRgb(0xFFFFFF)))
                                .FocusVisible(new PaintStyle { InnerRing = new InnerRing(ring, 2) })
                        )
                    )
                    .Width(400),
            Options(Light) with
            {
                Width = 400,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Rect box = app.Frames.WindowBox(button.Node);
        (int X, int Y)[] edges =
        [
            ((int)box.X, (int)(box.Y + 20)),
            ((int)(box.X + box.Width) - 1, (int)(box.Y + 20)),
            ((int)(box.X + 143), (int)box.Y),
        ];
        Color[] before = Array.ConvertAll(edges, e => Pixel(app, e.X, e.Y));
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        Color[] after = Array.ConvertAll(edges, e => Pixel(app, e.X, e.Y));

        Assert.Equal(286f, box.Width, 0.01f);
        Assert.All(before, c => Assert.Equal(Color.FromRgb(0xFFFFFF), c));
        Assert.All(after, c => Assert.Equal(ring, c));
    }

    /// <summary>
    /// A bubble of a word wider than the row and one of an attachment of a fixed width wider than the row match their golden: the
    /// word breaks inside the bubble, and the attachment is cut at the bubble's padding box and round corners (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 400 x 320, WARP, of a column 360 wide (so that the cut shows before the window's edge) with a bubble of a word of 120 letters and a bubble of a column of a
    ///   brand-colored box of 600 x 60 and the short text.
    ///
    /// Steps:
    /// - Pump; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-chat-bubble-overflow-light.png.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_MatchesItsGolden()
    {
        Color brand = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorBrandBackground;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.ChatBubble(Elements.Text(new string('w', 120))),
                        Fluent.ChatBubble(Column(Box().Width(600).Height(60).Background(new Paint(brand)), Elements.Text(Short)).Gap(8))
                    )
                    .Width(360)
                    .Padding(0, 16)
                    .Gap(16),
            Options(Light) with
            {
                Width = 400,
                Height = 320,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync("fluent-chat-bubble-overflow-light.png");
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
