using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// Fluent's tooltip (row B6, design §13.1, "ツールチップ"; Issue #1302's answers): the board of Fluent v9's tooltip at react-tooltip
// library/src/components/Tooltip/useTooltipStyles.styles.ts lines 18 to 37, the public Fluent.Tooltip, the icon button's and the
// command bar's tooltips on it, and the popups' text starting from the theme's color of text (WindowSurface.SetForeground). Unless a
// test says otherwise, a wrapped app of 320 × 160 holds an anchor of 100 × 32 at (16, 16), and the mouse rests on its middle for
// the show delay of 400 ms.
public sealed class FluentTooltipTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    private static readonly FluentTheme LightTheme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);

    private static readonly FluentTheme DarkTheme = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);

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
    /// Fluent's tooltip of a text puts it on Fluent's board: <c>colorNeutralBackground1</c> with the text in
    /// <c>colorNeutralForeground1</c> and <c>caption1</c>, a border of 1 in <c>colorTransparentStroke</c>, the padding 4, 11, 6,
    /// and 11, the corners <c>borderRadiusMedium</c>, and <c>shadow8</c>'s two shadows (useTooltipStyles.styles.ts lines 18 to 37).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, dark, whose anchor has Fluent's tooltip "Save".
    ///
    /// Steps:
    /// - Rest the mouse on the anchor; read the open popups, the board (the node under the box that casts a shadow), its box, and
    ///   its text's node and style.
    ///
    /// Expected:
    /// - One popup. The box casts shadow8's ambient shadow and the board its key one, both with the corners borderRadiusMedium; the
    ///   board's background colorNeutralBackground1, its text colorNeutralForeground1, its border colorTransparentStroke; the text
    ///   at (12, 5) in the board, past the border and the padding; the size 12, the line 16 (a height of 16 / 12 of the size), and the weight regular.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TooltipOfAText_IsOnFluentsBoard_InCaption1()
    {
        await using HeadlessApp app = await StartAsync(Dark, () => Fluent.Tooltip(Anchor(), "Save"));
        Rest(app);
        int popups = app.Popups.Count;
        NodeHandle wrap = Wrap(app);
        NodeHandle board = First(app, wrap);
        NodeHandle text = First(app, board);
        NodeVisual outer = VisualOf(app, wrap);
        NodeVisual inner = VisualOf(app, board);
        Rect boardBox = app.Frames.WindowBox(board);
        Rect textBox = app.Frames.WindowBox(text);
        TextStyle style = app.Tree.TextStyleOf(text);
        FluentColors c = DarkTheme.Colors;
        FluentTextStyle caption = DarkTheme.Typography.Caption1;

        Assert.Equal(1, popups);
        Assert.Equal((DarkTheme.Shadows.Shadow8.Ambient, DarkTheme.Shadows.Shadow8.Key), (outer.Shadow, inner.Shadow));
        Assert.Equal(new CornerRadii(DarkTheme.Radii.BorderRadiusMedium), outer.Radii);
        Assert.Equal(outer.Radii, inner.Radii);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, inner.Background);
        Assert.Equal((Color?)c.ColorNeutralForeground1, inner.Foreground);
        Assert.Equal((Paint?)c.ColorTransparentStroke, inner.BorderPaint);
        Assert.Equal((12f, 5f), (textBox.X - boardBox.X, textBox.Y - boardBox.Y));
        Assert.Equal((caption.FontSize, caption.LineHeight / caption.FontSize, caption.Weight), (style.Size, style.LineHeight, style.Font.Weight));
    }

    /// <summary>
    /// Fluent's tooltip of a content puts the app's content on the board, which is 240 wide at most (useTooltipStyles.styles.ts
    /// line 21), and passes the options to the primitive's tooltip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light, whose anchor has Fluent's tooltip of a box 500 × 10 with a show delay of 100 ms.
    ///
    /// Steps:
    /// - Move the mouse onto the anchor; pump 100 ms and settle; read the open popups, the content's parent, and its box.
    ///
    /// Expected:
    /// - One popup; the content's parent is the board, 240 wide, on colorNeutralBackground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TooltipOfAContent_IsOnTheBoard_240AtMost()
    {
        Element content = default;
        await using HeadlessApp app = await StartAsync(Light, () =>
            Fluent.Tooltip(Anchor(), () => content = Box().Width(500).Height(10), new TooltipOptions { ShowDelay = TimeSpan.FromMilliseconds(100) })
        );
        app.Pointer.Move(66, 32);
        app.Pump(100 * Ms);
        _ = app.PumpAndSettle();
        int popups = app.Popups.Count;
        NodeHandle board = app.Tree.Nodes.GetRef(content.Node).Parent;

        Assert.Equal(1, popups);
        Assert.Equal(240f, app.Tree.GetRect(board).Width);
        Assert.Equal((Paint?)LightTheme.Colors.ColorNeutralBackground1, VisualOf(app, board).Background);
    }

    /// <summary>
    /// Both forms of Fluent's tooltip reject a null content before they look the theme up.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Call Fluent.Tooltip with a null function and with a null text.
    ///
    /// Expected:
    /// - Each throws ArgumentNullException for its parameter.
    /// </remarks>
    [UiFact]
    public void Tooltip_RejectsANullContent()
    {
        ArgumentNullException content = Assert.Throws<ArgumentNullException>(() => Fluent.Tooltip(default, (Func<Element>)null!));
        ArgumentNullException text = Assert.Throws<ArgumentNullException>(() => Fluent.Tooltip(default, (string)null!));

        Assert.Equal(("content", "text"), (content.ParamName, text.ParamName));
    }

    /// <summary>
    /// The icon button's tooltip, its label, and the tooltip of a command bar's button whose label is collapsed, are Fluent's
    /// tooltip: the label on the board, in <c>colorNeutralForeground1</c> on <c>colorNeutralBackground1</c> (PR #1435's PageStack
    /// sample showed them in black on no board).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 × 160, dark: an icon button "Add" at (16, 16), and a command bar with its labels collapsed of one
    ///   button "Cut" with an icon, 60 down the window.
    ///
    /// Steps:
    /// - Rest the mouse on the icon button; read the board's colors and its text; move away and wait 600 ms; rest it on "Cut" and
    ///   read the same.
    ///
    /// Expected:
    /// - Both boards are on colorNeutralBackground1 with the text colorNeutralForeground1; their texts "Add" and "Cut".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IconButtonAndCommandBar_ShowTheirLabels_OnFluentsBoard()
    {
        Element icon = default;
        await using HeadlessApp app = await StartAsync(Dark, () =>
            Column(
                    icon = Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { }),
                    Box().Height(12),
                    Fluent.CommandBar(
                        [new CommandBarButton(() => "Cut", () => { }, () => Primitive.Icon(FluentIcons.Cut20Regular, 20))],
                        labelPosition: CommandBarLabelPosition.Collapsed
                    )
                )
                .AlignItems(AlignItems.FlexStart)
                .Padding(16)
        );
        var seen = new List<(Paint? Background, Color? Foreground, string? Text)>();
        Rect iconBox = app.Frames.WindowBox(icon.Node);
        app.Pointer.Move((int)(iconBox.X + (iconBox.Width / 2)), (int)(iconBox.Y + (iconBox.Height / 2)));
        Rest(app);
        seen.Add(BoardOf(app));
        app.Pointer.Move(300, 150);
        app.Pump(600 * Ms);
        _ = app.PumpAndSettle();
        NodeHandle cut = app.FindByRole(SemanticsRole.Button, "Cut")[0].Node;
        Rect cutBox = app.Frames.WindowBox(cut);
        app.Pointer.Move((int)(cutBox.X + (cutBox.Width / 2)), (int)(cutBox.Y + (cutBox.Height / 2)));
        Rest(app);
        seen.Add(BoardOf(app));

        FluentColors c = DarkTheme.Colors;
        Assert.Equal(
            [(c.ColorNeutralBackground1, c.ColorNeutralForeground1, "Add"), (c.ColorNeutralBackground1, c.ColorNeutralForeground1, "Cut")],
            seen
        );
    }

    /// <summary>
    /// Under FluentRoot, a tooltip of the primitive and the tooltips the parts make themselves (here the command bar's "More"
    /// button, as the back button and the tab strip's buttons do) show their content on Fluent's board: FluentRoot provides it under
    /// <c>Primitive.TooltipFrame</c>, as WinUI's ToolTipService puts content that is not a ToolTip into one
    /// (ToolTipService_Partial.cpp lines 537 to 571; Issue #1302's answer (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 × 160, dark: an anchor of 100 × 32 at (16, 16) with the primitive's tooltip of a bare text "Plain",
    ///   and a command bar of a button "Cut" and a secondary button "Settings", 60 down the window.
    ///
    /// Steps:
    /// - Rest the mouse on the anchor; read the board's colors and its text; move away and wait 600 ms; rest it on "More" and read
    ///   the same.
    ///
    /// Expected:
    /// - Both boards are on colorNeutralBackground1 with the text colorNeutralForeground1; their texts "Plain" and "More".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PrimitiveAndPartsTooltips_UnderFluentRoot_AreOnFluentsBoard()
    {
        await using HeadlessApp app = await StartAsync(Dark, () =>
            Column(
                    Anchor().Tooltip(static () => Elements.Text("Plain")),
                    Box().Height(12),
                    Fluent.CommandBar([new CommandBarButton(() => "Cut", () => { })], [new CommandBarButton(() => "Settings", () => { })])
                )
                .AlignItems(AlignItems.FlexStart)
        );
        var seen = new List<(Paint? Background, Color? Foreground, string? Text)>();
        Rest(app);
        seen.Add(BoardOf(app));
        app.Pointer.Move(300, 150);
        app.Pump(600 * Ms);
        _ = app.PumpAndSettle();
        Rect more = app.Frames.WindowBox(app.FindByRole(SemanticsRole.Button, "More")[0].Node);
        app.Pointer.Move((int)(more.X + (more.Width / 2)), (int)(more.Y + (more.Height / 2)));
        Rest(app);
        seen.Add(BoardOf(app));

        FluentColors c = DarkTheme.Colors;
        Assert.Equal(
            [(c.ColorNeutralBackground1, c.ColorNeutralForeground1, "Plain"), (c.ColorNeutralBackground1, c.ColorNeutralForeground1, "More")],
            seen
        );
    }

    /// <summary>
    /// The text of a popup whose content sets no color starts from the theme's <c>colorNeutralForeground1</c>, which FluentRoot
    /// tells the window (WindowSurface.SetForeground), as Fluent v9's portal takes the provider's class (react-portal,
    /// usePortalMountNode.ts, line 255); a change of the theme draws it in the new color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 × 160 with WARP that asks for the dark theme from a signal: an anchor of 100 × 32 with a popup open
    ///   below it of a bare text "MMMM" in the size 20, which sets no color and paints no background.
    ///
    /// Steps:
    /// - Settle; read the brightest channel of the frame. Set the light theme; settle; read the darkest channel of the frame.
    ///
    /// Expected:
    /// - The brightest 255, the dark theme's white, not the black a popup's root started from; the darkest 0x24, the light theme's
    ///   colorNeutralForeground1, within 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PopupText_StartsFromTheThemesForeground_AndFollowsTheTheme()
    {
        Signal<FluentTheme> window = Signal.Create(DarkTheme);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Column(Anchor().Popup(Signal.Create(true), static () => Elements.Text("MMMM").FontSize(20))).Padding(16);
            },
            Options(Dark) with
            {
                Width = 320,
                Height = 160,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        int brightest = Channels(app).Max();
        window.Set(LightTheme);
        _ = app.PumpAndSettle();
        int darkest = Channels(app).Min();

        Assert.Equal(0xFF, brightest);
        Assert.InRange(darkest, 0x24 - 2, 0x24 + 2);
    }

    /// <summary>
    /// With Fluent's tooltip open, a change of the theme, which tells the window the popups' new color of text and draws the window
    /// and the popup again, allocates nothing (design §13.1, "ツールチップ"; the coordinator's order on Issue #1302's answers).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 × 160 that asks for the light theme from a signal, whose anchor has Fluent's tooltip "Save"; the
    ///   light and the dark theme made before.
    ///
    /// Steps:
    /// - Rest the mouse on the anchor; set the dark theme and settle, set the light theme and settle; then, under
    ///   <c>PerformanceAssert.DoesNotAllocate</c>, 50 runs: set the dark theme and settle, set the light theme and settle. Read the
    ///   open popups.
    ///
    /// Expected:
    /// - 0 bytes in every window; the tooltip is still open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ThemeChange_WithTheTooltipOpen_AllocatesNothing()
    {
        Signal<FluentTheme> window = Signal.Create(LightTheme);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Column(Fluent.Tooltip(Anchor(), "Save")).Padding(16);
            },
            Options(Light) with
            {
                Width = 320,
                Height = 160,
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(66, 32);
        Rest(app);
        window.Set(DarkTheme);
        _ = app.PumpAndSettle();
        window.Set(LightTheme);
        _ = app.PumpAndSettle();

        _ = PerformanceAssert.DoesNotAllocate(50, _ =>
        {
            window.Set(DarkTheme);
            _ = app.PumpAndSettle();
            window.Set(LightTheme);
            _ = app.PumpAndSettle();
        });

        _ = Assert.Single(app.Popups);
    }

    /// <summary>
    /// Fluent's tooltip, of a short text and of a text that the width of 240 breaks, matches its goldens in light, dark, and high
    /// contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with WARP, whose anchor is a Fluent button "Save" with Fluent's tooltip "Save the document to the cloud, where
    ///   the other devices of the account find it". The OS's appearance is light, dark, or Windows' black high-contrast theme, with
    ///   no accent color.
    ///
    /// Steps:
    /// - Rest the mouse on the button; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-tooltip-light.png, fluent-tooltip-dark.png, or fluent-tooltip-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-tooltip-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-tooltip-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-tooltip-high-contrast.png")]
    public async Task Tooltip_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.Tooltip(
                            Fluent.Button(Elements.Text("Save"), () => { }).Width(100).Height(32),
                            "Save the document to the cloud, where the other devices of the account find it"
                        )
                    )
                    .AlignItems(AlignItems.FlexStart)
                    .Padding(16),
            Options(os) with
            {
                Width = 320,
                Height = 160,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(66, 32);
        Rest(app);

        await app.MatchesGoldenAsync(golden);
    }

    // The scene: a wrapped app of 320 × 160 whose column holds the anchor at (16, 16).
    private static async Task<HeadlessApp> StartAsync(SystemAppearance appearance, Func<Element> anchor)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(anchor()).AlignItems(AlignItems.FlexStart).Padding(16),
            Options(appearance) with
            {
                Width = 320,
                Height = 160,
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(66, 32);
        return app;
    }

    private static Element Anchor() => Box().Width(100).Height(32);

    // Rests the mouse where it is for the show delay, and settles.
    private static void Rest(HeadlessApp app)
    {
        app.Pump(16 * Ms);
        app.Pump(400 * Ms);
        _ = app.PumpAndSettle();
    }

    // The box of the open tooltip that casts the ambient shadow, around the board.
    private static NodeHandle Wrap(HeadlessApp app)
    {
        NodeHandle wrap = app.Popups[0].Node;
        while (app.Tree.Nodes.GetRef(wrap).Visual?.Shadow is null)
        {
            wrap = First(app, wrap);
        }

        return wrap;
    }

    // The open tooltip's board: its background, its color of text, and its text.
    private static (Paint? Background, Color? Foreground, string? Text) BoardOf(HeadlessApp app)
    {
        NodeHandle board = First(app, Wrap(app));
        NodeVisual visual = VisualOf(app, board);
        return (visual.Background, visual.Foreground, TextUnder(app, board));
    }

    // The text of the first text node under a node, depth first.
    private static string? TextUnder(HeadlessApp app, NodeHandle node)
    {
        ref UiNode at = ref app.Tree.Nodes.GetRef(node);
        if (at.Text is { } leaf)
        {
            return leaf.Text.ToString();
        }

        for (NodeHandle child = at.FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (TextUnder(app, child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // The red, green, and blue channels of each pixel of the frame.
    private static IEnumerable<int> Channels(HeadlessApp app)
    {
        Color[] pixels = app.Capture(out _, out _);
        foreach (Color pixel in pixels)
        {
            yield return pixel.R;
            yield return pixel.G;
            yield return pixel.B;
        }
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
