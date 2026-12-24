using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The children whose look follows their part's hover and press through a state group (row P02d5, design §2.13, "親の状態に従う子
// の見た目", "使う所"): the box, the mark, the track, the thumb, and the progress of the check box, the radio, the switch, and the
// slider while the pointer is over the label; the selected tab's icon; the high-contrast document tab's close button; the compound
// button's secondary text; and the subtle button's icon. The tests move the pointer and read what the frame drew; the goldens set
// the parts' states. The expected values are those of Fluent v9 at microsoft/fluentui f9720c35 (react-checkbox's
// useCheckboxStyles.styles.ts, react-radio's useRadioStyles.styles.ts, react-switch's useSwitchStyles.styles.ts, react-slider's
// useSliderStyles.styles.ts, react-tabs' useTabStyles.styles.ts, react-button's useButtonStyles.styles.ts and
// useCompoundButtonStyles.styles.ts) and of WinUI's TabView at microsoft-ui-xaml 3f2cbed9 (TabView.xaml), read through the tokens.
public sealed class FluentStateGroupTests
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
    /// The pointer over a check box's label, and its press there, give the box and the mark the hovered and the pressed colors, as
    /// Fluent's root :hover and :active do; the radio's ring does the same.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, light, of a mixed check box of the text "Mixed label" and a chosen radio of "Chosen label".
    ///
    /// Steps:
    /// - For each part: read the box's border and the mark's color; move the pointer over the middle of its label; pump; read them.
    ///   Press; pump; read them. Release.
    ///
    /// Expected:
    /// - The check box: colorCompoundBrandStrokeHover with colorCompoundBrandForeground1Hover, then the Pressed pair, then
    ///   colorCompoundBrandStroke with colorCompoundBrandForeground1.
    /// - The radio's ring: colorCompoundBrandStrokeHover, then Pressed, then colorCompoundBrandStroke.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckboxAndRadio_PointerOverTheLabel_ChangesTheBoxAndTheMark()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element check = default;
        Element radio = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        check = Fluent.Checkbox(Elements.Text("Mixed label"), Signal.Create<bool?>(null)),
                        Primitive.RadioGroup(Signal.Create<string?>("a"), () => radio = Fluent.Radio("a", Elements.Text("Chosen label")))
                    )
                    .AlignItems(AlignItems.FlexStart),
            Warp(Light)
        );
        _ = app.PumpAndSettle();

        (Color Border, Color Mark)[] box = Sequence(app, Label(app, check), () => (BorderAt(app, Box(app, check)), GlyphIn(app, Box(app, check))));
        Color[] ring = Sequence(app, Label(app, radio), () => BorderAt(app, Box(app, radio)));

        Assert.Equal(
            [
                (c.ColorCompoundBrandStrokeHover, c.ColorCompoundBrandForeground1Hover),
                (c.ColorCompoundBrandStrokePressed, c.ColorCompoundBrandForeground1Pressed),
                (c.ColorCompoundBrandStroke, c.ColorCompoundBrandForeground1),
            ],
            box
        );
        Assert.Equal([c.ColorCompoundBrandStrokeHover, c.ColorCompoundBrandStrokePressed, c.ColorCompoundBrandStroke], ring);
    }

    /// <summary>
    /// The pointer over a switch's label, and its press there, give the track's border and the thumb the hovered and the pressed
    /// colors, as Fluent's label that points at the input does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, light, of a switch off, of the text "Switch label".
    ///
    /// Steps:
    /// - Read the track's border and the thumb's color; move the pointer over the middle of the label; pump; read them. Press;
    ///   pump; read them. Release.
    ///
    /// Expected:
    /// - colorNeutralStrokeAccessibleHover for both, then Pressed, then colorNeutralStrokeAccessible.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Switch_PointerOverTheLabel_ChangesTheTrackAndTheThumb()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element toggle = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(toggle = Fluent.Switch(Elements.Text("Switch label"), Signal.Create(false))).AlignItems(AlignItems.FlexStart),
            Warp(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle track = Box(app, toggle);

        (Color Border, Color Thumb)[] seen = Sequence(app, Label(app, toggle), () => (BorderAt(app, track), GlyphIn(app, track)));

        Assert.Equal(
            [
                (c.ColorNeutralStrokeAccessibleHover, c.ColorNeutralStrokeAccessibleHover),
                (c.ColorNeutralStrokeAccessiblePressed, c.ColorNeutralStrokeAccessiblePressed),
                (c.ColorNeutralStrokeAccessible, c.ColorNeutralStrokeAccessible),
            ],
            seen
        );
    }

    /// <summary>
    /// The pointer over a slider's thumb gives the track's progress the hovered and the pressed colors, and the pointer over the
    /// track gives the thumb its hovered color: both follow the whole slider's hover and press, as Fluent's root :hover and
    /// :active write them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP, light, of a slider 220 wide at 50.
    ///
    /// Steps:
    /// - Draw the track; move the pointer over the thumb's middle; pump; draw the track. Press; pump; draw it. Release. Move the
    ///   pointer over the track, 30 px from its left; pump; read the thumb's background.
    ///
    /// Expected:
    /// - The progress colorCompoundBrandBackgroundHover, then Pressed, then colorCompoundBrandBackground; the thumb
    ///   colorCompoundBrandBackgroundHover.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slider_PointerOverTheThumbOrTheTrack_ChangesBoth()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element slider = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(slider = Fluent.Slider(Signal.Create(50d)).Width(220)).AlignItems(AlignItems.FlexStart),
            Warp(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle track = First(app, slider.Node);
        NodeHandle thumb = app.Tree.Nodes.GetRef(track).NextSibling;

        Color[] progress = Sequence(app, thumb, () => ProgressOf(app, track));
        Rect trackBox = app.Frames.WindowBox(track);
        app.Pointer.Move((int)trackBox.X + 30, (int)(trackBox.Y + (trackBox.Height / 2)));
        _ = app.PumpAndSettle();
        Color thumbHovered = FillAt(app, thumb);

        Assert.Equal([c.ColorCompoundBrandBackgroundHover, c.ColorCompoundBrandBackgroundPressed, c.ColorCompoundBrandBackground], progress);
        Assert.Equal(c.ColorCompoundBrandBackgroundHover, thumbHovered);
    }

    /// <summary>
    /// The selected underline tab's icon takes colorCompoundBrandForeground1Hover and Pressed while the pointer is over the tab and
    /// presses it, away from the icon (react-tabs' useTabStyles.styles.ts lines 158 to 167); in light and dark.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP of a transparent medium strip of "Home" and "Files", "Home" selected, whose content is a row of the icon
    ///   Home20Regular and the text; the OS light or dark.
    ///
    /// Steps:
    /// - Read the icon's color; move the pointer over the selected tab's text; pump; read it. Press; pump; read it. Release.
    ///
    /// Expected:
    /// - colorCompoundBrandForeground1Hover, then Pressed, then colorCompoundBrandForeground1.
    /// </remarks>
    /// <param name="variant">The OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    public async Task SelectedTabIcon_FollowsTheTabsHoverAndPress(ThemeVariant variant)
    {
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null).Colors;
        var icons = new Dictionary<string, Element>();
        var texts = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.TabStrip(
                            Signal.Create<IReadOnlyList<string>>(["Home", "Files"]),
                            s => s,
                            Signal.Create("Home"),
                            look =>
                                Row(
                                    First(icons, look.Item.Get(), Primitive.Icon(FluentIcons.Home20Regular)),
                                    First(texts, look.Item.Get(), Elements.Text(() => look.Item.Get()))
                                ),
                            new TabStripOptions<string>()
                        )
                    )
                    .AlignItems(AlignItems.FlexStart),
            Warp(variant == ThemeVariant.Light ? Light : Dark)
        );
        _ = app.PumpAndSettle();
        NodeHandle icon = icons["Home"].Node;

        Color[] seen = Sequence(app, texts["Home"].Node, () => GlyphIn(app, icon));

        Assert.Equal([c.ColorCompoundBrandForeground1Hover, c.ColorCompoundBrandForeground1Pressed, c.ColorCompoundBrandForeground1], seen);
    }

    /// <summary>
    /// In high contrast, the selected tab's icon takes HighlightText while the pointer is over the tab and presses it, so that it
    /// stays seen on the tab's Highlight (tokens' alias/highContrastColor.ts lines 52 and 122; react-tabs' useTabStyles.styles.ts
    /// lines 255 to 268), and keeps Highlight at rest (the owner's decision A on Issue #1540); for the transparent and the subtle
    /// strip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP of a medium strip of the appearance of "Home" and "Files", "Home" selected, whose content is a row
    ///   of the icon Home20Regular and the text; the OS in high contrast.
    ///
    /// Steps:
    /// - Read the icon's color and the tab's fill; move the pointer over the selected tab's text; pump; read them. Press; pump; read
    ///   them. Release.
    ///
    /// Expected:
    /// - HighlightText on Highlight while hovered and while pressed; Highlight on no fill at rest.
    /// </remarks>
    /// <param name="appearance">The strip's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TabListAppearance.Transparent)]
    [InlineData(TabListAppearance.Subtle)]
    public async Task SelectedTabIcon_InHighContrast_TakesHighlightTextWhileHoveredAndPressed(TabListAppearance appearance)
    {
        var icons = new Dictionary<string, Element>();
        var texts = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.TabStrip(
                            Signal.Create<IReadOnlyList<string>>(["Home", "Files"]),
                            s => s,
                            Signal.Create("Home"),
                            look =>
                                Row(
                                    First(icons, look.Item.Get(), Primitive.Icon(FluentIcons.Home20Regular)),
                                    First(texts, look.Item.Get(), Elements.Text(() => look.Item.Get()))
                                ),
                            new TabStripOptions<string>(),
                            appearance
                        )
                    )
                    .AlignItems(AlignItems.FlexStart),
            Warp(HighContrast)
        );
        _ = app.PumpAndSettle();
        NodeHandle icon = icons["Home"].Node;
        NodeHandle tab = MarkAbove(app, icon);

        (Color Icon, Color Fill)[] seen = Sequence(app, texts["Home"].Node, () => (GlyphIn(app, icon), FillAt(app, tab)));

        HighContrastColors os = DarkContrast;
        (Color, Color) followed = (os.HighlightText, os.Highlight);
        Assert.Equal([followed, followed, (os.Highlight, default(Color))], seen);
    }

    /// <summary>
    /// In high contrast, the close button of a document tab that is not selected has no fill under HighlightText while the pointer
    /// is over the tab and presses it (WinUI's TabView.xaml lines 320 to 321 and 330 to 331); in light it keeps its colors at rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP of a document tab strip of "A" and "B", "B" selected, each closable; the OS light or high contrast.
    ///
    /// Steps:
    /// - Read the close button's fill and glyph color; move the pointer over the label of "A"; pump; read them. Press; pump; read
    ///   them. Release.
    ///
    /// Expected:
    /// - High contrast: no fill under HighlightText while hovered and pressed; ButtonFace under ButtonText at rest.
    /// - Light: colorSubtleBackground under colorNeutralForeground1 in each.
    /// </remarks>
    /// <param name="variant">The OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task DocumentTabCloseButton_FollowsTheTabInHighContrast(ThemeVariant variant)
    {
        var labels = new Dictionary<string, Element>();
        var closes = new Dictionary<string, Element?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Signal.Create<IReadOnlyList<string>>(["A", "B"]),
                    s => s,
                    Signal.Create("B"),
                    look =>
                    {
                        closes[look.Item.Get()] = look.CloseButton;
                        return labels[look.Item.Get()] = Elements.Text(() => look.Item.Get());
                    },
                    new TabStripOptions<string> { IsClosable = _ => true, CloseRequested = _ => { } }
                ),
            Warp(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        _ = app.PumpAndSettle();
        NodeHandle close = closes["A"]!.Value.Node;

        (Color Fill, Color Glyph)[] seen = Sequence(app, labels["A"].Node, () => (FillAt(app, close), GlyphIn(app, close)));

        if (variant == ThemeVariant.Light)
        {
            FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
            (Color, Color) rest = (c.ColorSubtleBackground, c.ColorNeutralForeground1);
            Assert.Equal([rest, rest, rest], seen);
            return;
        }

        HighContrastColors os = DarkContrast;
        (Color, Color) followed = (default(Color), os.HighlightText);
        Assert.Equal([followed, followed, (os.ButtonFace, os.ButtonText)], seen);
    }

    /// <summary>
    /// A compound button's secondary text takes its colors from the button's state for each appearance
    /// (useCompoundButtonStyles.styles.ts), and in high contrast Highlight while hovered and pressed, Canvas on the subtle button,
    /// and HighlightText at rest on the primary button (Issue #1360's comment 7909034754).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP of a compound button of the appearance, of "Save" and the secondary text "To the cloud"; the OS light or
    ///   high contrast.
    ///
    /// Steps:
    /// - Read the secondary text's color; move the pointer over the content "Save"; pump; read it. Press; pump; read it. Release.
    ///
    /// Expected:
    /// - The hovered, the pressed, and the rest color of the appearance and the variant.
    /// </remarks>
    /// <param name="variant">The OS's appearance.</param>
    /// <param name="appearance">The button's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, ButtonAppearance.Standard)]
    [InlineData(ThemeVariant.Light, ButtonAppearance.Primary)]
    [InlineData(ThemeVariant.Light, ButtonAppearance.Outline)]
    [InlineData(ThemeVariant.Light, ButtonAppearance.Subtle)]
    [InlineData(ThemeVariant.Light, ButtonAppearance.Transparent)]
    [InlineData(ThemeVariant.HighContrast, ButtonAppearance.Standard)]
    [InlineData(ThemeVariant.HighContrast, ButtonAppearance.Primary)]
    [InlineData(ThemeVariant.HighContrast, ButtonAppearance.Subtle)]
    public async Task CompoundSecondaryText_FollowsTheButton(ThemeVariant variant, ButtonAppearance appearance)
    {
        Element content = default;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(button = Fluent.CompoundButton(content = Elements.Text("Save"), "To the cloud", () => { }, appearance)),
            Warp(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        _ = app.PumpAndSettle();
        NodeHandle column = First(app, First(app, button.Node));
        NodeHandle secondary = app.Tree.Nodes.GetRef(First(app, column)).NextSibling;

        Color[] seen = Sequence(app, content.Node, () => GlyphIn(app, secondary));

        Assert.Equal(Expected(variant, appearance), seen);

        static Color[] Expected(ThemeVariant variant, ButtonAppearance appearance)
        {
            if (variant == ThemeVariant.HighContrast)
            {
                HighContrastColors os = DarkContrast;
                FluentColors h = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast).Colors;
                return appearance switch
                {
                    ButtonAppearance.Primary => [os.Highlight, os.Highlight, os.HighlightText],
                    ButtonAppearance.Subtle => [os.Window, os.Window, h.ColorNeutralForeground2],
                    _ => [os.Highlight, os.Highlight, h.ColorNeutralForeground2],
                };
            }

            FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
            return appearance switch
            {
                ButtonAppearance.Primary => [c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand],
                ButtonAppearance.Transparent =>
                [
                    c.ColorNeutralForeground2BrandHover,
                    c.ColorNeutralForeground2BrandPressed,
                    c.ColorNeutralForeground2,
                ],
                _ => [c.ColorNeutralForeground2Hover, c.ColorNeutralForeground2Pressed, c.ColorNeutralForeground2],
            };
        }
    }

    /// <summary>
    /// A subtle button's icon takes colorNeutralForeground2BrandHover and Pressed while the pointer is over the button and presses
    /// it (useButtonStyles.styles.ts lines 205 to 206 and 220 to 221), and Highlight in high contrast (lines 229 to 237); a standard
    /// button's icon takes the button's text color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP of a subtle and a standard button of "Save" with the icon Home20Regular; the OS light or high contrast.
    ///
    /// Steps:
    /// - For each button: read the icon's color; move the pointer over its text; pump; read it. Press; pump; read it. Release.
    ///
    /// Expected:
    /// - The subtle button's icon: the brand hover, the brand pressed, then colorNeutralForeground2 (Highlight, Highlight, then
    ///   the token's value in high contrast). The standard button's icon: the button's hovered, pressed, and rest text colors.
    /// </remarks>
    /// <param name="variant">The OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task SubtleButtonIcon_FollowsTheButton(ThemeVariant variant)
    {
        var texts = new Element[2];
        var buttons = new Element[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        buttons[0] = Fluent.Button(
                            texts[0] = Elements.Text("Save"),
                            () => { },
                            ButtonAppearance.Subtle,
                            icon: FluentIcons.Home20Regular
                        ),
                        buttons[1] = Fluent.Button(texts[1] = Elements.Text("Save"), () => { }, icon: FluentIcons.Home20Regular)
                    )
                    .Gap(40),
            Warp(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? DarkContrast : null).Colors;

        Color[] subtle = Sequence(app, texts[0].Node, () => GlyphIn(app, First(app, First(app, buttons[0].Node))));
        Color[] standard = Sequence(app, texts[1].Node, () => GlyphIn(app, First(app, First(app, buttons[1].Node))));

        Color[] brand =
            variant == ThemeVariant.Light
                ? [c.ColorNeutralForeground2BrandHover, c.ColorNeutralForeground2BrandPressed, c.ColorNeutralForeground2]
                : [DarkContrast.Highlight, DarkContrast.Highlight, c.ColorNeutralForeground2];
        Color[] text =
            variant == ThemeVariant.Light
                ? [c.ColorNeutralForeground1Hover, c.ColorNeutralForeground1Pressed, c.ColorNeutralForeground1]
                : [DarkContrast.Highlight, DarkContrast.Highlight, c.ColorNeutralForeground1];
        Assert.Equal(brand, subtle);
        Assert.Equal(text, standard);
    }

    /// <summary>
    /// The icon of a breadcrumb bar's item follows the item's hover and press as the subtle button's does, and the current item's
    /// keeps its color (react-breadcrumb's useBreadcrumbButton.ts lines 28 to 33).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app with WARP of a bar of "Home" and "Music", each a row of the icon Home20Regular and the text; the OS in the
    ///   appearance of the case.
    ///
    /// Steps:
    /// - Read the color of Home's icon; move the pointer over Home's text; pump; read it. Press; pump; read it. Release. The same
    ///   with Music.
    ///
    /// Expected:
    /// - Home's icon: colorNeutralForeground2BrandHover and BrandPressed, Highlight for both in high contrast, and
    ///   colorNeutralForeground2 at rest. Music's: colorNeutralForeground2 each time.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task BreadcrumbIcon_FollowsTheItem(ThemeVariant variant)
    {
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? DarkContrast : null).Colors;
        var icons = new Dictionary<string, Element>();
        var texts = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.BreadcrumbBar(
                    Signal.Create<IReadOnlyList<string>>(["Home", "Music"]),
                    look =>
                        Row(
                            First(icons, look.Item.Get(), Primitive.Icon(FluentIcons.Home20Regular)),
                            First(texts, look.Item.Get(), Elements.Text(() => look.Item.Get()))
                        ),
                    static (_, _) => { }
                ),
            Warp(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        _ = app.PumpAndSettle();
        (NodeHandle home, NodeHandle music) = (icons["Home"].Node, icons["Music"].Node);

        Color[] seen = Sequence(app, texts["Home"].Node, () => GlyphIn(app, home));
        Color[] current = Sequence(app, texts["Music"].Node, () => GlyphIn(app, music));

        Color[] brand =
            variant == ThemeVariant.Light
                ? [c.ColorNeutralForeground2BrandHover, c.ColorNeutralForeground2BrandPressed, c.ColorNeutralForeground2]
                : [DarkContrast.Highlight, DarkContrast.Highlight, c.ColorNeutralForeground2];
        Assert.Equal(brand, seen);
        Assert.Equal([c.ColorNeutralForeground2, c.ColorNeutralForeground2, c.ColorNeutralForeground2], current);
    }

    /// <summary>
    /// The parts whose children follow their state match their goldens while hovered and while pressed, in light, dark, and high
    /// contrast (WARP): the check box, the radio, the switch, and the slider; the selected tab's icon; the document tab's close
    /// button; the compound buttons of the five appearances; and the subtle button's icon.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 x 300 with WARP: a row of an unchecked and a mixed check box, a chosen radio, a switch off, and a
    ///   slider at 50; a tab strip of "Home" (selected, with the icon Home20Regular) and "Files"; a document tab strip of "A" and
    ///   "B" ("B" selected), closable; a compound button of each appearance; a subtle button with the icon Home20Regular. The OS
    ///   light, dark, or Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Pump; set the parts' roots, the tab "Home", and the document tab "A" hovered (and pressed); pump; compare the frame with
    ///   the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-state-groups-{variant}-{hover|press}.png.
    /// </remarks>
    /// <param name="variant">The OS's appearance.</param>
    /// <param name="pressed">Whether the parts are pressed too.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-state-groups-light-hover.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-state-groups-light-press.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-state-groups-dark-hover.png")]
    [InlineData(ThemeVariant.Dark, true, "fluent-state-groups-dark-press.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-state-groups-high-contrast-hover.png")]
    [InlineData(ThemeVariant.HighContrast, true, "fluent-state-groups-high-contrast-press.png")]
    public async Task Parts_HoveredAndPressed_MatchTheirGoldens(ThemeVariant variant, bool pressed, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        var marks = new List<Element>();
        var tabs = new Dictionary<string, Element>();
        var docs = new Dictionary<string, Element>();
        Element Marked(Element part)
        {
            marks.Add(part);
            return part;
        }

        Element Compound(ButtonAppearance appearance) => Marked(Fluent.CompoundButton(Elements.Text("Save"), "Cloud", () => { }, appearance));

        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Row(
                                Marked(Fluent.Checkbox(Elements.Text("Off"), Signal.Create(false))),
                                Marked(Fluent.Checkbox(Elements.Text("Mixed"), Signal.Create<bool?>(null))),
                                Primitive.RadioGroup(Signal.Create<string?>("a"), () => Marked(Fluent.Radio("a", Elements.Text("Radio")))),
                                Marked(Fluent.Switch(Elements.Text("Switch"), Signal.Create(false))),
                                Marked(Fluent.Slider(Signal.Create(50d), showValueTip: false).Width(140))
                            )
                            .AlignItems(AlignItems.Center),
                        Row(
                                Fluent.TabStrip(
                                    Signal.Create<IReadOnlyList<string>>(["Home", "Files"]),
                                    s => s,
                                    Signal.Create("Home"),
                                    look =>
                                        tabs[look.Item.Get()] =
                                            look.Item.Get() == "Home"
                                                ? Row(Primitive.Icon(FluentIcons.Home20Regular), Elements.Text("Home"))
                                                : Elements.Text("Files"),
                                    new TabStripOptions<string>()
                                ),
                                Fluent.DocumentTabStrip(
                                    Signal.Create<IReadOnlyList<string>>(["A", "B"]),
                                    s => s,
                                    Signal.Create("B"),
                                    look => docs[look.Item.Get()] = Elements.Text(() => look.Item.Get()),
                                    new TabStripOptions<string> { IsClosable = _ => true, CloseRequested = _ => { } }
                                )
                            )
                            .Gap(16)
                            .AlignItems(AlignItems.FlexStart),
                        Row(
                                Compound(ButtonAppearance.Standard),
                                Compound(ButtonAppearance.Primary),
                                Compound(ButtonAppearance.Outline),
                                Compound(ButtonAppearance.Subtle),
                                Compound(ButtonAppearance.Transparent),
                                Marked(Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Subtle, icon: FluentIcons.Home20Regular))
                            )
                            .Gap(8)
                    )
                    .Padding(16)
                    .Gap(16)
                    .AlignItems(AlignItems.FlexStart),
            Options(os) with
            {
                Width = 760,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        var nodes = new List<NodeHandle>(marks.Select(m => m.Node)) { MarkAbove(app, tabs["Home"].Node), MarkAbove(app, docs["A"].Node) };
        foreach (NodeHandle node in nodes)
        {
            app.Tree.SetPseudoState(node, PseudoState.Hovered, on: true);
            if (pressed)
            {
                app.Tree.SetPseudoState(node, PseudoState.Pressed, on: true);
            }
        }

        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // The colors a read gives while the pointer is over a node's middle, while it presses there, and before the pointer came; then
    // the pointer is released. The rest is read first, since the release clicks the part and may change its value.
    private static T[] Sequence<T>(HeadlessApp app, NodeHandle over, Func<T> read)
    {
        T rest = read();
        Rect box = app.Frames.WindowBox(over);
        app.Pointer.Move((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
        _ = app.PumpAndSettle();
        T hovered = read();
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        T pressed = read();
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        return [hovered, pressed, rest];
    }

    // A wrapped app's options with WARP, which draws the text: a headless app with no renderer lays text out but draws no glyph.
    private static HeadlessOptions Warp(SystemAppearance os) => Options(os) with { Renderer = () => new WarpRenderer() };

    // Keeps the first content made for a key: a tab's content is made twice, the one shown and the one laid out under it in the
    // strong text.
    private static Element First(Dictionary<string, Element> made, string key, Element element)
    {
        _ = made.TryAdd(key, element);
        return element;
    }

    // The label of a check box, a radio, or a switch: the second child of the row the primitive holds.
    private static NodeHandle Label(HeadlessApp app, Element part) => app.Tree.Nodes.GetRef(First(app, First(app, part.Node))).NextSibling;

    // The box of a check box or a radio, or the track of a switch: the child of the place, the row's first child.
    private static NodeHandle Box(HeadlessApp app, Element part) => First(app, First(app, First(app, part.Node)));

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    // The nearest ancestor of a node that is a state group's mark: the tab's box.
    private static NodeHandle MarkAbove(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (app.Tree.Nodes.GetRef(at).Input?.Group is not null)
            {
                return at;
            }
        }

        throw new InvalidOperationException("No ancestor is a state group's mark.");
    }

    // The color the slider's progress is filled with: the track's draw function called on a display list, the second rectangle.
    private static Color ProgressOf(HeadlessApp app, NodeHandle track)
    {
        Rect box = app.Tree.GetRect(track);
        var list = new DisplayList();
        list.Reset(1);
        app.Tree.Nodes.GetRef(track).Visual!.Draw!(new DrawingContext(list, track), new Rect(0, 0, box.Width, box.Height));
        var colors = new List<Color>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            colors.Add(Read(ref reader, tag).Fill);
        }

        return colors[1];
    }

    // The border color of the last shape the frame drew at a node's box.
    private static Color BorderAt(HeadlessApp app, NodeHandle node) => ShapeAt(app, node).Border;

    // The fill of the last shape the frame drew at a node's box; none (transparent) when it drew none there.
    private static Color FillAt(HeadlessApp app, NodeHandle node) => ShapeAt(app, node).Fill;

    private static (Color Fill, Color Border) ShapeAt(HeadlessApp app, NodeHandle node) => ShapesAt(app, node).LastOrDefault();

    // The fills and border colors of the shapes the frame drew at a node's box, in the order drawn.
    internal static List<(Color Fill, Color Border)> ShapesAt(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Frames.WindowBox(node);
        var found = new List<(Color, Color)>();
        DisplayListReader reader = app.Frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            Drawn drawn = Read(ref reader, tag);
            if (tag == CommandTag.Shape && Near(drawn.Box, box))
            {
                found.Add((drawn.Fill, drawn.Border));
            }
        }

        return found;
    }

    // The color of the first run of glyphs the frame drew whose first glyph starts inside a node's box: a tab's content shown,
    // before the content laid out under it in the strong text.
    internal static Color GlyphIn(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Frames.WindowBox(node);
        Color? found = null;
        DisplayListReader reader = app.Frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            Drawn drawn = Read(ref reader, tag);
            if (
                tag == CommandTag.GlyphRun
                && drawn.Box.X >= box.X - 1
                && drawn.Box.X <= box.X + box.Width
                && drawn.Box.Y >= box.Y - 4
                && drawn.Box.Y <= box.Y + box.Height
            )
            {
                found ??= drawn.Fill;
            }
        }

        return found ?? throw new InvalidOperationException("The frame drew no glyph in the node's box.");
    }

    // Each edge drawn is on the nearest pixel (design §6.1.1, "Pixel snapping"), so up to half of one from the layout's.
    private static bool Near(Rect a, Rect b)
    {
        return Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.X + a.Width, b.X + b.Width) && Close(a.Y + a.Height, b.Y + b.Height);

        static bool Close(float x, float y) => Math.Abs(x - y) < 0.51f;
    }

    // Reads one command: a shape's box, fill, and border; a rectangle's box and color; a run's first glyph and its color.
    private static Drawn Read(ref DisplayListReader reader, CommandTag tag)
    {
        switch (tag)
        {
            case CommandTag.FillRect:
                FillRectCommand rect = reader.ReadFillRect();
                return new Drawn(new Rect(rect.X, rect.Y, rect.Width, rect.Height), rect.Color, default);
            case CommandTag.Shape:
                ShapeCommand shape = reader.ReadShape();
                return new Drawn(new Rect(shape.X, shape.Y, shape.Width, shape.Height), shape.Fill, shape.BorderColor);
            case CommandTag.GlyphRun:
                GlyphRunCommand run = reader.ReadGlyphRun();
                GlyphInstance glyph = run.Glyphs.Length > 0 ? run.Glyphs[0] : default;
                return new Drawn(new Rect(glyph.X, glyph.Y, glyph.Width, glyph.Height), run.Color, default);
            case CommandTag.Shadow:
                _ = reader.ReadShadow();
                return default;
            case CommandTag.Line or CommandTag.FillEllipse or CommandTag.StrokeEllipse or CommandTag.Arc or CommandTag.Sector:
                _ = reader.ReadCurve();
                return default;
            case CommandTag.PushOpacity:
                _ = reader.ReadGroup();
                return default;
            case CommandTag.PushState:
                _ = reader.ReadState(out _);
                return default;
            case CommandTag.Pop:
                reader.ReadPop();
                return default;
            case CommandTag.Image:
                _ = reader.ReadImage();
                return default;
            default:
                throw new InvalidOperationException($"The test reads no {tag}.");
        }
    }

    private readonly record struct Drawn(Rect Box, Color Fill, Color Border);
}
