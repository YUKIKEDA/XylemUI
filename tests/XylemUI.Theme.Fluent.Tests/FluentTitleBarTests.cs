using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent title bar (row TB1, design §13.2, "タイトルバーの見た目", decided in PR #1012's question 19): its size, its glyphs, its
// colors in each variant and while the window is inactive, the fields of TitleBarStyle, the window's hit test of the bar, its
// buttons, and a part on it, the window with the OS's title bar, a hovered frame, and the goldens. The windows draw their own title
// bar (TitleBarKind.Custom) unless a test says otherwise.
public sealed class FluentTitleBarTests
{
    // The content of the narrow window's test, whose pixels show where it is drawn.
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    // Windows' black high-contrast theme, for the golden images (as FluentButtonsTests' goldens).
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
    /// The bar is 32 high across its parent, the three buttons 46 wide and as high as the bar at its right end, the content on the
    /// left in Caption1, and the glyphs the 16 px Subtract, Maximize, and Dismiss of the Fluent icons drawn at 10; the compact
    /// density changes none of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 × 200 whose root is a column of the bar, with a text "Title" as its content, under the theme of the
    ///   standard and then the compact density.
    ///
    /// Steps:
    /// - Pump; read the bar's and each button's rectangle, the content's text style, and each glyph's code point and size. Change
    ///   the density to compact; pump and read the rectangles again.
    ///
    /// Expected:
    /// - The bar (0, 0, 400, 32); the buttons at x 262, 308, and 354, each 46 × 32; the content's text 12 px with a line of 16 (a
    ///   line height of 16 / 12 of the size) and a weight of 400; the glyphs U+EBCF, U+F533, U+F368, each at 10. The same
    ///   rectangles in compact.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bar_IsThirtyTwoHigh_WithButtonsFortySixWide_InEachDensity()
    {
        Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
        Element bar = default;
        Element title = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => FluentTheme.Current.Provide(theme, () => Column(bar = Fluent.TitleBar(title = Elements.Text("Title")))),
            Options(Light) with
            {
                Width = 400,
                Height = 200,
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        Rect[] standard = Rects(app, bar);
        TextStyle style = app.Tree.TextStyleOf(title.Node);
        (int, float)[] glyphs = [.. Buttons(app, bar).Select(button => Glyph(app, button))];
        theme.Set(FluentTheme.Create(ThemeVariant.Light, Density.Compact, null));
        _ = app.PumpAndSettle();

        Rect[] expected = [new(0, 0, 400, 32), new(262, 0, 46, 32), new(308, 0, 46, 32), new(354, 0, 46, 32)];
        Assert.Equal(expected, standard);
        Assert.Equal((12f, 16f / 12f, (ushort)400), (style.Size, style.LineHeight, style.Font.Weight.Value));
        Assert.Equal([(0xEBCF, 10f), (0xF533, 10f), (0xF368, 10f)], glyphs);
        Assert.Equal(expected, Rects(app, bar));
    }

    /// <summary>
    /// The bar's height is the style's (Issue #995): 32 with no style and with <see cref="TitleBarHeight.Compact"/>, 48 with
    /// <see cref="TitleBarHeight.Expanded"/>, where the three buttons stay 46 wide and take the bar's height and the content is in
    /// the bar's middle; the compact density changes none of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 × 200 whose root is a column of the bar, with a text "Title" as its content, with no style, with
    ///   Height Compact, or with Height Expanded, under the theme of the standard and then the compact density.
    ///
    /// Steps:
    /// - Pump; read the bar's and each button's rectangle and the content text's top. Change the density to compact; pump and read
    ///   the rectangles again.
    ///
    /// Expected:
    /// - The bar (0, 0, 400, h) with h 32, 32, and 48; the buttons at x 262, 308, and 354, each 46 × h; the text's line of 16 at
    ///   (h - 16) / 2 from the top. The same rectangles in compact.
    /// </remarks>
    /// <param name="height">The style's height; <see langword="null"/> for no style.</param>
    /// <param name="expected">The bar's height.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(null, 32f)]
    [InlineData(TitleBarHeight.Compact, 32f)]
    [InlineData(TitleBarHeight.Expanded, 48f)]
    public async Task Bar_TakesTheStylesHeight_WithButtonsFortySixWideAndAsHigh(TitleBarHeight? height, float expected)
    {
        Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
        TitleBarStyle? style = height is { } value ? new TitleBarStyle { Height = value } : null;
        Element bar = default;
        Element title = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => FluentTheme.Current.Provide(theme, () => Column(bar = Fluent.TitleBar(title = Elements.Text("Title"), style))),
            Options(Light) with
            {
                Width = 400,
                Height = 200,
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        Rect[] standard = Rects(app, bar);
        float top = app.Tree.GetRect(title.Node).Y; // In the content box, at the bar's top.
        theme.Set(FluentTheme.Create(ThemeVariant.Light, Density.Compact, null));
        _ = app.PumpAndSettle();

        Rect[] rects = [new(0, 0, 400, expected), new(262, 0, 46, expected), new(308, 0, 46, expected), new(354, 0, 46, expected)];
        Assert.Equal(rects, standard);
        Assert.Equal((expected - 16) / 2, top);
        Assert.Equal(rects, Rects(app, bar));
    }

    /// <summary>
    /// The maximize button shows the SquareMultiple glyph (restore) while the window is maximized, and the Maximize glyph again
    /// after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the bar.
    ///
    /// Steps:
    /// - SetMaximized(true), pump, and read the maximize button's glyph; SetMaximized(false), pump, and read it.
    ///
    /// Expected:
    /// - U+EB95 at 10, then U+F533 at 10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MaximizeButton_ShowsTheRestoreGlyph_WhileMaximized()
    {
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(bar = Fluent.TitleBar(Box())),
            Options(Light) with
            {
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        app.SetMaximized(true);
        _ = app.PumpAndSettle();
        (int, float) maximized = Glyph(app, Buttons(app, bar)[1]);
        app.SetMaximized(false);
        _ = app.PumpAndSettle();

        Assert.Equal((0xEB95, 10f), maximized);
        Assert.Equal((0xF533, 10f), Glyph(app, Buttons(app, bar)[1]));
    }

    /// <summary>
    /// The bar's colors follow the theme's tokens in light and dark: no background, the foreground colorNeutralForeground1 while the
    /// window is active and colorNeutralForegroundDisabled while it is inactive, the minimize and maximize buttons' hovered and
    /// pressed looks colorSubtleBackgroundHover and Pressed with colorNeutralForeground1Hover and Pressed, and the close button's
    /// colorStatusDangerBackground3Hover and Pressed with colorNeutralForegroundOnBrand.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the bar, light or dark.
    ///
    /// Steps:
    /// - Pump; read the bar's background and foreground and each button's hovered and pressed looks. SetActive(false), pump, and
    ///   read the foreground; SetActive(true), pump, and read it.
    ///
    /// Expected:
    /// - The tokens of the variant's theme as above; the disabled foreground while inactive, and the active one again after.
    /// </remarks>
    /// <param name="variant">Light or dark.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    public async Task Colors_FollowTheTokens_AndTheWindowsActivation(ThemeVariant variant)
    {
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null).Colors;
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(bar = Fluent.TitleBar(Box())),
            Options(variant == ThemeVariant.Light ? Light : Dark) with
            {
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        NodeVisual visual = Visual(app, bar);
        (Paint?, Color?) active = (visual.Background, visual.Foreground);
        Element[] buttons = Buttons(app, bar);
        (PaintStyle?, PaintStyle?)[] looks = [.. buttons.Select(button => Visual(app, button)).Select(v => (v.States!.Hovered, v.States.Pressed))];
        app.SetActive(false);
        _ = app.PumpAndSettle();
        Color? inactive = Visual(app, bar).Foreground;
        app.SetActive(true);
        _ = app.PumpAndSettle();

        var hovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground1Hover };
        var pressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground1Pressed };
        var closeHovered = new PaintStyle { Background = c.ColorStatusDangerBackground3Hover, Foreground = c.ColorNeutralForegroundOnBrand };
        var closePressed = new PaintStyle { Background = c.ColorStatusDangerBackground3Pressed, Foreground = c.ColorNeutralForegroundOnBrand };
        Assert.Equal(((Paint?)null, (Color?)c.ColorNeutralForeground1), active);
        Assert.Equal([(hovered, pressed), (hovered, pressed), (closeHovered, closePressed)], looks);
        Assert.Equal(c.ColorNeutralForegroundDisabled, inactive);
        Assert.Equal(c.ColorNeutralForeground1, Visual(app, bar).Foreground);
    }

    /// <summary>
    /// In high contrast every button's hovered and pressed background is Highlight; the glyphs of the minimize and maximize buttons
    /// and of the close button over it are HighlightText, the close glyph's token (ButtonText) replaced (design §13.2, "ハイコントラ
    /// スト").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the bar in high contrast with eight colors that differ (FluentHeadless.DarkContrast).
    ///
    /// Steps:
    /// - Pump; read each button's hovered and pressed looks.
    ///
    /// Expected:
    /// - Background Highlight and Foreground HighlightText in each of the six looks.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_ButtonsAreHighlight_AndTheCloseGlyphHighlightText()
    {
        HighContrastColors hc = DarkContrast;
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(bar = Fluent.TitleBar(Box())),
            Options(HighContrast) with
            {
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        var look = new PaintStyle { Background = hc.Highlight, Foreground = hc.HighlightText };
        Assert.All(Buttons(app, bar), button =>
            Assert.Equal((look, look), (Visual(app, button).States!.Hovered, Visual(app, button).States!.Pressed))
        );
    }

    /// <summary>
    /// Each field of <see cref="TitleBarStyle"/> that is set wins over the theme's, and keeps winning after the theme changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the bar with a style whose seven fields are set to colors that no token has.
    ///
    /// Steps:
    /// - Pump; read the bar's background and foreground and the buttons' looks; SetActive(false), pump, and read the foreground;
    ///   change the OS's appearance to dark, pump, and read the foreground and the close button's looks.
    ///
    /// Expected:
    /// - The style's values each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Style_SetFieldsWinOverTheTheme_AlsoAfterItChanges()
    {
        var style = new TitleBarStyle
        {
            Background = Color.FromRgb(0x010203),
            Foreground = Color.FromRgb(0x040506),
            InactiveForeground = Color.FromRgb(0x070809),
            ButtonHovered = new PaintStyle { Background = Color.FromRgb(0x0A0B0C) },
            ButtonPressed = new PaintStyle { Background = Color.FromRgb(0x0D0E0F) },
            CloseHovered = new PaintStyle { Background = Color.FromRgb(0x101112) },
            ClosePressed = new PaintStyle { Background = Color.FromRgb(0x131415) },
        };
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(bar = Fluent.TitleBar(Box(), style)),
            Options(Light) with
            {
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        (Paint?, Color?) active = (Visual(app, bar).Background, Visual(app, bar).Foreground);
        Element[] buttons = Buttons(app, bar);
        (PaintStyle?, PaintStyle?)[] looks =
        [
            .. buttons.Select(button => (Visual(app, button).States!.Hovered, Visual(app, button).States!.Pressed)),
        ];
        app.SetActive(false);
        _ = app.PumpAndSettle();
        Color? inactive = Visual(app, bar).Foreground;
        app.SetSystemAppearance(Dark);
        _ = app.PumpAndSettle();

        Assert.Equal(((Paint?)new Paint(style.Background.Value), style.Foreground), active);
        Assert.Equal(
            [(style.ButtonHovered, style.ButtonPressed), (style.ButtonHovered, style.ButtonPressed), (style.CloseHovered, style.ClosePressed)],
            looks
        );
        Assert.Equal(style.InactiveForeground, inactive);
        Assert.Equal(style.InactiveForeground, Visual(app, bar).Foreground);
        Assert.Equal((style.CloseHovered, style.ClosePressed), (Visual(app, buttons[2]).States!.Hovered, Visual(app, buttons[2]).States!.Pressed));
    }

    /// <summary>
    /// The window's hit test of the Fluent bar answers the bar's mark over the title, each button's mark over the button, and the
    /// client area over a part on the bar that takes the focus (design §6.0.2, "確かめ方" layer 5, "棒の上の検索の欄").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 × 200, light, of the bar whose content is a row of a text "Title" and a focusable box of 100 × 20 at
    ///   x 100 (a search field).
    ///
    /// Steps:
    /// - Ask <see cref="HeadlessApp.WindowControlAt"/> at (10, 16) on the title, (150, 16) on the field, (230, 16) between the
    ///   content and the buttons, (285, 16), (331, 16), (377, 16), and (10, 100) below the bar.
    ///
    /// Expected:
    /// - Drag, the client area, Drag, Minimize, Maximize, Close, the client area.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HitTest_AnswersTheTitleTheButtonsAndASearchField()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.TitleBar(Row(Elements.Text("Title").Width(100), Box().Width(100).Height(20).Focusable()))),
            Options(Light) with
            {
                Width = 400,
                Height = 200,
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        WindowControlArea?[] answers =
        [
            app.WindowControlAt(10, 16),
            app.WindowControlAt(150, 16),
            app.WindowControlAt(230, 16),
            app.WindowControlAt(285, 16),
            app.WindowControlAt(331, 16),
            app.WindowControlAt(377, 16),
            app.WindowControlAt(10, 100),
        ];

        WindowControlArea?[] expected =
        [
            WindowControlArea.Drag,
            null,
            WindowControlArea.Drag,
            WindowControlArea.Minimize,
            WindowControlArea.Maximize,
            WindowControlArea.Close,
            null,
        ];
        Assert.Equal(expected, answers);
    }

    /// <summary>
    /// In a window with the OS's title bar the Fluent bar keeps its height and content, and its buttons take no room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 × 200, light, with the default <see cref="TitleBarKind.System"/>, of the bar.
    ///
    /// Steps:
    /// - Pump; read the rectangles.
    ///
    /// Expected:
    /// - The bar (0, 0, 400, 32); each button's rectangle empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SystemTitleBar_KeepsTheBar_AndItsButtonsTakeNoRoom()
    {
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(bar = Fluent.TitleBar(Elements.Text("Title"))),
            Options(Light) with
            {
                Width = 400,
                Height = 200,
            }
        );
        _ = app.PumpAndSettle();

        Rect[] rects = Rects(app, bar);
        Assert.Equal(new Rect(0, 0, 400, 32), rects[0]);
        Assert.All(rects[1..], rect => Assert.True(rect.Width == 0 && rect.Height == 0));
    }

    /// <summary>
    /// In a window narrower than the bar's content, the content box shrinks to the width the buttons leave and clips the content
    /// sideways but not above or below, and the three buttons stay at the right end (design §13.2, "大きさ", decided on Issue #995
    /// after PR #1082's hardware check).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 200 × 60, light, drawn with WARP, whose root is a column of the bar, with a red box of 300 × 48 as its
    ///   content that does not shrink (minimum width 300; a box with no content would shrink to the content box's width, and so
    ///   would not overflow it).
    ///
    /// Steps:
    /// - Pump; read the bar's and each button's rectangle, and the frame's pixels.
    ///
    /// Expected:
    /// - The bar (0, 0, 200, 32); the buttons (62, 0, 46, 32), (108, 0, 46, 32), and (154, 0, 46, 32). Red pixels left of x 62
    ///   in the bar's rows and below the bar, where the red box, centered on the bar, reaches 8 px down; none at or right of x 62.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NarrowWindow_KeepsTheButtonsAtTheRight_AndClipsTheContentSideways()
    {
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(bar = Fluent.TitleBar(Box().Width(300).MinWidth(300).Height(48).Background(Red))),
            Options(Light) with
            {
                Width = 200,
                Height = 60,
                TitleBar = TitleBarKind.Custom,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        Rect[] rects = Rects(app, bar);
        Color[] pixels = app.Capture(out int width, out int height);
        int redInBar = 0;
        int redBelowBar = 0;
        int redRight = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color pixel = pixels[(y * width) + x];
                if (pixel.R > 200 && pixel.G < 60 && pixel.B < 60)
                {
                    if (x >= 62)
                    {
                        redRight++;
                    }
                    else if (y < 32)
                    {
                        redInBar++;
                    }
                    else
                    {
                        redBelowBar++;
                    }
                }
            }
        }

        Assert.Equal([new Rect(0, 0, 200, 32), new Rect(62, 0, 46, 32), new Rect(108, 0, 46, 32), new Rect(154, 0, 46, 32)], rects);
        Assert.True(redInBar > 0, "no red in the bar");
        Assert.True(redBelowBar > 0, "the content is clipped below the bar");
        Assert.Equal(0, redRight);
    }

    /// <summary>
    /// A hovered frame over the Fluent bar's buttons allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 × 200, light, of the bar; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move the pointer over the button the
    ///   iteration's number picks, or over the title, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_HoverAmongTheButtons_AllocatesNothing()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.TitleBar(Elements.Text("Title"))),
            Options(Light) with
            {
                Width = 400,
                Height = 200,
                TitleBar = TitleBarKind.Custom,
            }
        );
        _ = app.PumpAndSettle();

        void Step(int i)
        {
            int index = ((i % 4) + 4) % 4;
            app.Pointer.Move(index == 3 ? 100 : 285 + (index * 46), 16);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// The bar matches its goldens in light, dark, and high contrast: a button hovered and pressed, the close button hovered and
    /// pressed, the window inactive and maximized, and a window whose size the user cannot change (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 300 × 40 with WARP of the bar, whose content is a text "XylemUI" padded 12 at its left. The OS's
    ///   appearance is light, dark, or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - For the state: move the pointer over the minimize button (hover); press the left button over the maximize button
    ///   (press); move it over the close button (close-hover); press it over the close button (close-press); or SetMaximized(true)
    ///   and SetActive(false) with the pointer off the bar (inactive); or, in a window whose smallest size is its largest, press
    ///   over the maximize button (fixed). Pump; compare the frame with the golden; release a pressed
    ///   button.
    ///
    /// Expected:
    /// - The frame matches fluent-titlebar-{variant}-{state}.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="state">The state of the bar.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "hover")]
    [InlineData(ThemeVariant.Light, "press")]
    [InlineData(ThemeVariant.Light, "close-hover")]
    [InlineData(ThemeVariant.Light, "close-press")]
    [InlineData(ThemeVariant.Light, "inactive")]
    [InlineData(ThemeVariant.Light, "fixed")]
    [InlineData(ThemeVariant.Dark, "hover")]
    [InlineData(ThemeVariant.Dark, "press")]
    [InlineData(ThemeVariant.Dark, "close-hover")]
    [InlineData(ThemeVariant.Dark, "close-press")]
    [InlineData(ThemeVariant.Dark, "inactive")]
    [InlineData(ThemeVariant.Dark, "fixed")]
    [InlineData(ThemeVariant.HighContrast, "hover")]
    [InlineData(ThemeVariant.HighContrast, "press")]
    [InlineData(ThemeVariant.HighContrast, "close-hover")]
    [InlineData(ThemeVariant.HighContrast, "close-press")]
    [InlineData(ThemeVariant.HighContrast, "inactive")]
    [InlineData(ThemeVariant.HighContrast, "fixed")]
    public async Task Bar_EachVariantAndState_MatchesItsGolden(ThemeVariant variant, string state)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.TitleBar(Elements.Text("XylemUI").Padding(12, 0))),
            Options(os) with
            {
                Width = 300,
                Height = 40,

                // A maximized window takes the screen: the size of the other states.
                Screen = new Rect(0, 0, 300, 40),
                SizeLimits = state == "fixed" ? new WindowSizeLimits(300, 40, 300, 40) : default,
                TitleBar = TitleBarKind.Custom,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        // The buttons' middles: minimize at x 185, maximize at 231, close at 277.
        bool down = false;
        switch (state)
        {
            case "hover":
                app.Pointer.Move(185, 16);
                break;
            case "press" or "fixed":
                app.Pointer.Move(231, 16);
                app.Pointer.Down();
                down = true;
                break;
            case "close-hover":
                app.Pointer.Move(277, 16);
                break;
            case "close-press":
                app.Pointer.Move(277, 16);
                app.Pointer.Down();
                down = true;
                break;
            default:
                app.SetMaximized(true);
                app.SetActive(false);
                break;
        }

        _ = app.PumpAndSettle();
        string name = variant switch
        {
            ThemeVariant.Light => "light",
            ThemeVariant.Dark => "dark",
            _ => "high-contrast",
        };
        await app.MatchesGoldenAsync($"fluent-titlebar-{name}-{state}.png");
        if (down)
        {
            // Released off the buttons, so that the press asks the window for nothing before the app is disposed.
            app.Pointer.Move(10, 36);
            app.Pointer.Up();
            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// In a bar too narrow for it, the content's text is cut with an ellipsis at its end and no tooltip shows it whole; a text that
    /// sets its own trimming keeps it, and a search field's text is not trimmed (design §13.2, "題を切ること").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Wrapped apps of 240 × 100, light, each a column of the bar, whose content is a text "A long window title for the bar";
    ///   the same text that sets TextTrimming None; or a row of that text and a search field of 60 holding "Find", the row's
    ///   least width 0.
    ///
    /// Steps:
    /// - Pump; read the texts' trimming and whether they were trimmed, and the field's text. In the first, rest the mouse on the
    ///   title; read the popups.
    ///
    /// Expected:
    /// - The title is trimmed at End, no wider than the 102 the buttons leave, and shows no popup. The text with None is not
    ///   trimmed. In the row, the title is trimmed and the field's text is None and not trimmed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NarrowBar_CutsTheContentsText_UnlessItSetsItsOwn_AndNotASearchField()
    {
        const string Title = "A long window title for the bar";
        Element trimmed = default;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Fluent.TitleBar(trimmed = Elements.Text(Title))), Narrow()))
        {
            _ = app.PumpAndSettle();
            TextLeaf leaf = app.Tree.Nodes.GetRef(trimmed.Node).Text!;
            Assert.Equal((TextTrimming.End, true), (leaf.Trimming, leaf.IsTrimmed));
            Assert.InRange(app.Tree.GetRect(trimmed.Node).Width, 0, 102.01f);
            app.Pointer.Move(40, 16);
            app.Pump(TimeSpan.FromMilliseconds(16));
            app.Pump(TimeSpan.FromMilliseconds(400));
            _ = app.PumpAndSettle();
            Assert.Empty(app.Popups);
        }

        Element own = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(Fluent.TitleBar(own = Elements.Text(Title).TextTrimming(TextTrimming.None))),
                Narrow()
            )
        )
        {
            _ = app.PumpAndSettle();
            TextLeaf leaf = app.Tree.Nodes.GetRef(own.Node).Text!;
            Assert.Equal((TextTrimming.None, false), (leaf.Trimming, leaf.IsTrimmed));
        }

        Element title = default;
        Element field = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Column(
                        Fluent.TitleBar(
                            Row(title = Elements.Text(Title), field = Primitive.TextField(Signal.Create("Find")).Width(60).MinWidth(60)).MinWidth(0)
                        )
                    ),
                Narrow()
            )
        )
        {
            _ = app.PumpAndSettle();
            TextLeaf leaf = app.Tree.Nodes.GetRef(title.Node).Text!;
            TextLeaf fieldText = FieldLeaf(app, field);
            Assert.True(leaf.IsTrimmed);
            Assert.Equal((TextTrimming.None, false), (fieldText.Trimming, fieldText.IsTrimmed));
        }

        static HeadlessOptions Narrow() => Options(Light) with { Width = 240, Height = 100, TitleBar = TitleBarKind.Custom };
    }

    /// <summary>
    /// A narrow bar matches its golden (WARP): the title cut with an ellipsis before the buttons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 220 × 40 with WARP, light, of the bar, whose content is a text "XylemUI window title" padded 12 at its
    ///   left.
    ///
    /// Steps:
    /// - Pump; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-titlebar-light-narrow.png.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NarrowBar_MatchesItsGolden()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.TitleBar(Elements.Text("XylemUI window title").Padding(12, 0))),
            Options(Light) with
            {
                Width = 220,
                Height = 40,
                TitleBar = TitleBarKind.Custom,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync("fluent-titlebar-light-narrow.png");
    }

    /// <summary>
    /// The expanded bar is drawn as the compact one, 48 high (Issue #995): the content in the bar's middle and the buttons as high
    /// as the bar, in light, dark, and high contrast, with the minimize button hovered.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 300 × 56, of the OS's variant, whose root is a column of the bar with Height Expanded and a text "XylemUI"
    ///   with a padding of 12 across; the WARP renderer.
    ///
    /// Steps:
    /// - Move the pointer over the minimize button (x 185, y 24); pump; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-titlebar-{variant}-expanded.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Bar_Expanded_EachVariant_MatchesItsGolden(ThemeVariant variant)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.TitleBar(Elements.Text("XylemUI").Padding(12, 0), new TitleBarStyle { Height = TitleBarHeight.Expanded })),
            Options(os) with
            {
                Width = 300,
                Height = 56,
                TitleBar = TitleBarKind.Custom,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(185, 24);
        _ = app.PumpAndSettle();
        string name = variant switch
        {
            ThemeVariant.Light => "light",
            ThemeVariant.Dark => "dark",
            _ => "high-contrast",
        };
        await app.MatchesGoldenAsync($"fluent-titlebar-{name}-expanded.png");
    }

    // The text leaf a text field shows its value in: the field's box holds the leaf's box, which holds the leaf.
    private static TextLeaf FieldLeaf(HeadlessApp app, Element field) =>
        app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(field.Node).FirstChild).FirstChild).Text!;

    // The bar's node and the three buttons, the last three children of the bar's row.
    private static Element[] Buttons(HeadlessApp app, Element bar)
    {
        Handle<UiNode> row = app.Tree.Nodes.GetRef(bar.Node).FirstChild;
        Handle<UiNode> title = app.Tree.Nodes.GetRef(row).FirstChild;
        Handle<UiNode> minimize = app.Tree.Nodes.GetRef(title).NextSibling;
        Handle<UiNode> maximize = app.Tree.Nodes.GetRef(minimize).NextSibling;
        Handle<UiNode> close = app.Tree.Nodes.GetRef(maximize).NextSibling;
        return [new Element(app.Tree, minimize), new Element(app.Tree, maximize), new Element(app.Tree, close)];
    }

    // The bar's rectangle and the buttons' in the window.
    private static Rect[] Rects(HeadlessApp app, Element bar)
    {
        Rect barRect = app.Tree.Nodes.GetRef(bar.Node).Layout.Rect;
        Rect rowRect = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(bar.Node).FirstChild).Layout.Rect;
        Rect[] rects = [barRect, .. Buttons(app, bar).Select(button => app.Tree.Nodes.GetRef(button.Node).Layout.Rect)];
        for (int i = 1; i < rects.Length; i++)
        {
            rects[i] =
                rects[i].Width == 0
                    ? rects[i]
                    : new Rect(barRect.X + rowRect.X + rects[i].X, barRect.Y + rowRect.Y + rects[i].Y, rects[i].Width, rects[i].Height);
        }

        return rects;
    }

    // The code point and the size of the glyph a button shows: the one text leaf under it.
    private static (int CodePoint, float Size) Glyph(HeadlessApp app, Element button)
    {
        Handle<UiNode> node = button.Node;
        while (!app.Tree.Nodes.GetRef(node).FirstChild.IsNone)
        {
            node = app.Tree.Nodes.GetRef(node).FirstChild;
        }

        string text = app.Tree.Nodes.GetRef(node).Text!.Text.ToString();
        return (char.ConvertToUtf32(text, 0), app.Tree.TextStyleOf(node).Size);
    }
}
