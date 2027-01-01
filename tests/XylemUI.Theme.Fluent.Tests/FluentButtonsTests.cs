using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The buttons of row B1 in the Fluent theme (design §13.1, "ボタンの組"): the appearances, sizes, and shapes, the dimensions that
// stay in Compact, the fields of ButtonStyle, the high-contrast overrides, the button group, the compound button, the switch, the
// hyperlink button, the split and segmented buttons, and the goldens. The expected values are those of Fluent v9 at
// microsoft/fluentui 1f59fc2 (react-button's useButtonStyles.styles.ts, useToggleButtonStyles.styles.ts,
// useMenuButtonStyles.styles.ts, useSplitButtonStyles.styles.ts, and useCompoundButtonStyles.styles.ts; react-switch's
// useSwitchStyles.styles.ts), read through the theme's tokens.
public sealed class FluentButtonsTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Green = Color.FromRgb(0x00FF00);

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
    /// Each size takes the padding, smallest width, and text of Fluent's table, and its height follows from them: 24, 32, and 40,
    /// with an icon as without one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row of two buttons of the size: one of the text "A", one of the text "A" with an icon before
    ///   it.
    ///
    /// Steps:
    /// - Pump; read each button's rectangle and padding, the text's style, and the icon's size and the gap after it.
    ///
    /// Expected:
    /// - Small: padding 8 across and 3 down (1 with the icon), at least 64 wide, Caption1 (400, 12, a line of 16), height 24 for
    ///   both, an icon of 20, a gap of 4 (spacingHorizontalXS).
    /// - Medium: padding 12 and 5 (5 with the icon), at least 96 wide, Body1Strong (600, 14, 20), height 32, an icon of 20, a gap
    ///   of 6 (spacingHorizontalSNudge).
    /// - Large: padding 16 and 8 (7 with the icon), at least 96 wide, Subtitle2 (600, 16, 22), height 40, an icon of 24, a gap of
    ///   6.
    /// </remarks>
    /// <param name="size">The size.</param>
    /// <param name="paddingX">The padding across.</param>
    /// <param name="paddingY">The padding down without an icon.</param>
    /// <param name="paddingYWithIcon">The padding down with an icon.</param>
    /// <param name="weight">The text's weight.</param>
    /// <param name="fontSize">The text's size.</param>
    /// <param name="lineHeight">The text's line in pixels.</param>
    /// <param name="height">The button's height.</param>
    /// <param name="icon">The icon's size.</param>
    /// <param name="gap">The gap between the icon and the text.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ButtonSize.Small, 8f, 3f, 1f, 400, 12f, 16f, 24f, 20f, 4f)]
    [InlineData(ButtonSize.Medium, 12f, 5f, 5f, 600, 14f, 20f, 32f, 20f, 6f)]
    [InlineData(ButtonSize.Large, 16f, 8f, 7f, 600, 16f, 22f, 40f, 24f, 6f)]
    public async Task Button_EachSize_TakesFluentsTable(
        ButtonSize size,
        float paddingX,
        float paddingY,
        float paddingYWithIcon,
        int weight,
        float fontSize,
        float lineHeight,
        float height,
        float icon,
        float gap
    )
    {
        Element plain = default;
        Element text = default;
        Element withIcon = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    plain = Fluent.Button(text = Elements.Text("A"), () => { }, size: size),
                    withIcon = Fluent.Button(Elements.Text("A"), () => { }, size: size, icon: FluentIcons.Add20Regular)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Rect plainRect = app.Tree.GetRect(plain.Node);
        Rect iconRect = app.Tree.GetRect(withIcon.Node);
        Handle<UiNode> row = app.Tree.Nodes.GetRef(withIcon.Node).FirstChild;
        Handle<UiNode> image = app.Tree.Nodes.GetRef(row).FirstChild;
        Rect imageRect = app.Tree.GetRect(image);
        Rect after = app.Tree.GetRect(app.Tree.Nodes.GetRef(image).NextSibling);

        float minWidth = size == ButtonSize.Small ? 64 : 96;
        Assert.Equal((paddingX, paddingY, paddingX, paddingY), Pad(app, plain.Node));
        Assert.Equal((paddingX, paddingYWithIcon, paddingX, paddingYWithIcon), Pad(app, withIcon.Node));
        Assert.Equal((minWidth, height), (plainRect.Width, plainRect.Height));
        Assert.Equal(height, iconRect.Height);
        Assert.Equal((weight, fontSize, lineHeight / fontSize), Typography(app, text));
        Assert.Equal((icon, icon), (imageRect.Width, imageRect.Height));
        Assert.Equal(gap, after.X - (imageRect.X + imageRect.Width));
    }

    /// <summary>
    /// A button keeps its padding and its size in Compact, as WinUI's do (design §13.1, "Compact の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app that asks for a theme from a signal, standard at the start: a row of a small, a medium, and a large button
    ///   of the text "A", and a medium icon button, aligned to the row's top.
    ///
    /// Steps:
    /// - Pump; read the four rectangles. Ask for the same variant in Compact; pump; read again.
    ///
    /// Expected:
    /// - The rectangles are the same: 64 x 24, 96 x 32, 96 x 40, and 32 x 32.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_Compact_KeepsThePaddingAndTheSize()
    {
        Signal<FluentTheme> window = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
        var buttons = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Row(
                        buttons[0] = Fluent.Button(Elements.Text("A"), () => { }, size: ButtonSize.Small),
                        buttons[1] = Fluent.Button(Elements.Text("A"), () => { }),
                        buttons[2] = Fluent.Button(Elements.Text("A"), () => { }, size: ButtonSize.Large),
                        buttons[3] = Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { })
                    )
                    .AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (float, float)[] standard = Sizes(app, buttons);

        window.Set(FluentTheme.Create(ThemeVariant.Light, Density.Compact, null));
        _ = app.PumpAndSettle();
        (float, float)[] compact = Sizes(app, buttons);

        Assert.Equal([(64f, 24f), (96f, 32f), (96f, 40f), (32f, 32f)], standard);
        Assert.Equal(standard, compact);
    }

    /// <summary>
    /// An icon button is a square of the size's side with the icon in the middle, named by its label.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row, aligned to its top, of a small, a medium, and a large icon button labeled "Add".
    ///
    /// Steps:
    /// - Pump; read each button's rectangle and padding, and its role and name.
    ///
    /// Expected:
    /// - 24 x 24 with a padding of 1, 32 x 32 with 5, 40 x 40 with 7 (the icon-only sizes of FluentSizes); each a button named
    ///   "Add".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IconButton_EachSize_IsASquareNamedByItsLabel()
    {
        var buttons = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        buttons[0] = Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { }, size: ButtonSize.Small),
                        buttons[1] = Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { }),
                        buttons[2] = Fluent.IconButton(FluentIcons.Add24Regular, "Add", () => { }, size: ButtonSize.Large)
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([(24f, 24f), (32f, 32f), (40f, 40f)], Sizes(app, buttons));
        Assert.Equal([(1f, 1f, 1f, 1f), (5f, 5f, 5f, 5f), (7f, 7f, 7f, 7f)], Array.ConvertAll(buttons, b => Pad(app, b.Node)));
        Assert.All(buttons, b => Assert.Equal((SemanticsRole.Button, "Add"), (app.AccessibilityOf(b).Role, app.AccessibilityOf(b).Name)));
    }

    /// <summary>
    /// A toggle button of an icon alone is the square of an icon button in each size, named by its label, and a press turns it on
    /// and off: its state, its checked look, and its icon follow (Fluent v9's toggle button of an icon alone, useButton.ts line 48).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of three toggle buttons of an icon alone, small, medium, and large, named "Pin"; the medium one has a
    ///   filled icon for when it is on.
    ///
    /// Steps:
    /// - Pump; read each button's size, padding, role, name, and states, and the icons drawn. Click the medium one, pump, read
    ///   its states, its checked pseudo-state, the icons drawn, and what the click ran. Click it again and read the same.
    ///
    /// Expected:
    /// - 24 x 24 with a padding of 1, 32 x 32 with 5, 40 x 40 with 7; each a button named "Pin", checkable and not checked; the
    ///   small and the medium one draw Pin20Regular, and none Pin20Filled.
    /// - After the first click: checked, the checked pseudo-state, the medium one draws Pin20Filled in place of Pin20Regular, and the
    ///   click ran once with the value on. After the second: not checked, Pin20Regular again, and the click ran twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleIconButton_EachSize_IsASquareNamedByItsLabel_AndAPressTurnsIt()
    {
        var buttons = new Element[3];
        var on = Signal.Create(false);
        var seen = new List<bool>();
        void Seen() => seen.Add(on.Peek());
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        buttons[0] = Fluent.ToggleIconButton(FluentIcons.Pin20Regular, "Pin", Signal.Create(false), size: ButtonSize.Small),
                        buttons[1] = Fluent.ToggleIconButton(FluentIcons.Pin20Regular, "Pin", on, Seen, checkedIcon: FluentIcons.Pin20Filled),
                        buttons[2] = Fluent.ToggleIconButton(FluentIcons.Pin24Regular, "Pin", Signal.Create(false), size: ButtonSize.Large)
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        string regular = char.ConvertFromUtf32(FluentIcons.Pin20Regular.CodePoint);
        string filled = char.ConvertFromUtf32(FluentIcons.Pin20Filled.CodePoint);

        // The medium button's states and checked pseudo-state, and how many of the three draw Pin20Regular and Pin20Filled.
        (SemanticsStates, bool, int, int) Read()
        {
            bool pseudo = (app.Tree.Nodes.GetRef(buttons[1].Node).Pseudo & PseudoState.Checked) != 0;
            return (app.AccessibilityOf(buttons[1]).States, pseudo, app.FindAll(regular).Count, app.FindAll(filled).Count);
        }

        Assert.Equal([(24f, 24f), (32f, 32f), (40f, 40f)], Sizes(app, buttons));
        Assert.Equal([(1f, 1f, 1f, 1f), (5f, 5f, 5f, 5f), (7f, 7f, 7f, 7f)], Array.ConvertAll(buttons, b => Pad(app, b.Node)));
        Assert.All(buttons, b =>
            Assert.Equal(
                (SemanticsRole.Button, "Pin", SemanticsStates.Checkable),
                (app.AccessibilityOf(b).Role, app.AccessibilityOf(b).Name, app.AccessibilityOf(b).States)
            )
        );
        Assert.Equal((SemanticsStates.Checkable, false, 2, 0), Read());

        app.Pointer.Click(buttons[1]);
        _ = app.PumpAndSettle();
        Assert.Equal((SemanticsStates.Checkable | SemanticsStates.Checked, true, 1, 1), Read());
        Assert.Equal([true], seen);

        app.Pointer.Click(buttons[1]);
        _ = app.PumpAndSettle();
        Assert.Equal((SemanticsStates.Checkable, false, 2, 0), Read());
        Assert.Equal([true, false], seen);
    }

    /// <summary>
    /// A toggle button of an icon alone shows its label as its tooltip, as an icon button does, and takes the checked look of the
    /// toggle button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a toggle button of an icon alone named "Pin", on.
    ///
    /// Steps:
    /// - Pump; read the button's checked look; move the pointer over it; pump a second, past the tooltip's delay; read the tooltip.
    ///
    /// Expected:
    /// - The checked look of a toggle button of the same appearance; one tooltip, named "Pin".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleIconButton_ShowsItsLabelAsTooltip_AndTheCheckedLook()
    {
        Element button = default;
        Element toggle = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    button = Fluent.ToggleIconButton(FluentIcons.Pin20Regular, "Pin", Signal.Create(true)),
                    toggle = Fluent.ToggleButton(Elements.Text("Pin"), Signal.Create(true))
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Assert.Equal(Visual(app, toggle).States!.Rare!.Checked, Visual(app, button).States!.Rare!.Checked);

        Rect box = app.Tree.GetRect(button.Node);
        app.Pointer.Move((int)box.X + 4, (int)box.Y + 4);
        app.Pointer.Move((int)box.X + 10, (int)box.Y + 10);
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.Equal("Pin", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.ToolTip))).Name);
    }

    /// <summary>
    /// The toggle buttons of an icon alone match their goldens in light, dark, and high contrast: off and on in the standard,
    /// subtle, and transparent appearances and in the three sizes, one with a filled icon while it is on (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, 360 x 160, WARP.
    ///
    /// Steps:
    /// - Pump; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-toggle-icon-buttons-light.png, fluent-toggle-icon-buttons-dark.png, or
    ///   fluent-toggle-icon-buttons-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-toggle-icon-buttons-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-toggle-icon-buttons-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-toggle-icon-buttons-high-contrast.png")]
    public async Task ToggleIconButtons_EachVariant_MatchTheirGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        static Element Pair(ButtonAppearance appearance, ButtonSize size, XylemUI.Primitives.IconGlyph icon) =>
            Row(
                    Fluent.ToggleIconButton(icon, "Off", Signal.Create(false), appearance: appearance, size: size),
                    Fluent.ToggleIconButton(icon, "On", Signal.Create(true), appearance: appearance, size: size)
                )
                .Gap(8);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Row(
                                Pair(ButtonAppearance.Standard, ButtonSize.Medium, FluentIcons.Pin20Regular),
                                Pair(ButtonAppearance.Subtle, ButtonSize.Medium, FluentIcons.Pin20Regular),
                                Pair(ButtonAppearance.Transparent, ButtonSize.Medium, FluentIcons.Pin20Regular)
                            )
                            .Gap(16),
                        Row(
                                Pair(ButtonAppearance.Subtle, ButtonSize.Small, FluentIcons.ThumbLike16Regular),
                                Pair(ButtonAppearance.Subtle, ButtonSize.Large, FluentIcons.Pin24Regular),
                                Fluent.ToggleIconButton(
                                    FluentIcons.ThumbLike20Regular,
                                    "Good response",
                                    Signal.Create(true),
                                    appearance: ButtonAppearance.Subtle,
                                    checkedIcon: FluentIcons.ThumbLike20Filled
                                )
                            )
                            .Gap(16)
                            .AlignItems(AlignItems.Center)
                    )
                    .Padding(16)
                    .Gap(16),
            Options(os) with
            {
                Width = 360,
                Height = 160,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// Each shape takes its radius: rounded the medium radius, circular the circular one, and square none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a rounded, a circular, and a square button.
    ///
    /// Steps:
    /// - Pump; read each button's corner radii.
    ///
    /// Expected:
    /// - 4 (borderRadiusMedium), 10,000 (borderRadiusCircular), and 0 (borderRadiusNone) on every corner.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_EachShape_TakesItsRadius()
    {
        var buttons = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    buttons[0] = Fluent.Button(Box(), () => { }),
                    buttons[1] = Fluent.Button(Box(), () => { }, shape: ButtonShape.Circular),
                    buttons[2] = Fluent.Button(Box(), () => { }, shape: ButtonShape.Square)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([new CornerRadii(4), new CornerRadii(10_000), new CornerRadii(0)], Array.ConvertAll(buttons, b => Visual(app, b).Radii));
    }

    /// <summary>
    /// The outline, subtle, and transparent appearances take their tokens (design §13.1, "見た目の種類"): the background, border,
    /// and text at rest, hovered, pressed, and checked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row of an outline, a subtle, and a transparent toggle button.
    ///
    /// Steps:
    /// - Pump; read each button's look at rest and its hovered, pressed, and checked looks.
    ///
    /// Expected:
    /// - Outline: colorTransparentBackground, colorNeutralStroke1, colorNeutralForeground1; hovered colorTransparentBackgroundHover
    ///   with the base's colorNeutralStroke1Hover and colorNeutralForeground1Hover; pressed the same of Pressed; checked
    ///   colorTransparentBackgroundSelected with colorNeutralStroke1.
    /// - Subtle: colorSubtleBackground, colorTransparentStroke, colorNeutralForeground2; hovered colorSubtleBackgroundHover and
    ///   colorNeutralForeground2Hover; pressed the same of Pressed; checked colorSubtleBackgroundSelected and
    ///   colorNeutralForeground2Selected.
    /// - Transparent: colorTransparentBackground, colorTransparentStroke, colorNeutralForeground2; hovered
    ///   colorTransparentBackgroundHover and colorNeutralForeground2BrandHover; pressed the same of Pressed; checked
    ///   colorTransparentBackgroundSelected and colorNeutralForeground2BrandSelected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_OutlineSubtleAndTransparent_TakeTheirTokens()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var buttons = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    buttons[0] = Fluent.ToggleButton(Box(), Signal.Create(false), appearance: ButtonAppearance.Outline),
                    buttons[1] = Fluent.ToggleButton(Box(), Signal.Create(false), appearance: ButtonAppearance.Subtle),
                    buttons[2] = Fluent.ToggleButton(Box(), Signal.Create(false), appearance: ButtonAppearance.Transparent)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Color stroke = c.ColorTransparentStroke;

        Assert.Equal(
            new Color?[]
            {
                c.ColorTransparentBackground,
                c.ColorNeutralStroke1,
                c.ColorNeutralForeground1,
                c.ColorTransparentBackgroundHover,
                c.ColorNeutralStroke1Hover,
                c.ColorNeutralForeground1Hover,
                c.ColorTransparentBackgroundPressed,
                c.ColorNeutralStroke1Pressed,
                c.ColorNeutralForeground1Pressed,
                c.ColorTransparentBackgroundSelected,
                c.ColorNeutralStroke1,
                null,
            },
            Looks(app, buttons[0])
        );
        Assert.Equal(
            new Color?[]
            {
                c.ColorSubtleBackground,
                stroke,
                c.ColorNeutralForeground2,
                c.ColorSubtleBackgroundHover,
                stroke,
                c.ColorNeutralForeground2Hover,
                c.ColorSubtleBackgroundPressed,
                stroke,
                c.ColorNeutralForeground2Pressed,
                c.ColorSubtleBackgroundSelected,
                stroke,
                c.ColorNeutralForeground2Selected,
            },
            Looks(app, buttons[1])
        );
        Assert.Equal(
            new Color?[]
            {
                c.ColorTransparentBackground,
                stroke,
                c.ColorNeutralForeground2,
                c.ColorTransparentBackgroundHover,
                stroke,
                c.ColorNeutralForeground2BrandHover,
                c.ColorTransparentBackgroundPressed,
                stroke,
                c.ColorNeutralForeground2BrandPressed,
                c.ColorTransparentBackgroundSelected,
                stroke,
                c.ColorNeutralForeground2BrandSelected,
            },
            Looks(app, buttons[2])
        );
    }

    /// <summary>
    /// In high contrast the outline, subtle, and transparent buttons take Fluent's forced colors, and a checked button the
    /// highlight (design §13.1, "ハイコントラストの上書き").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast (eight OS colors that differ from each other) of a row of an outline, a subtle, and a
    ///   transparent toggle button.
    ///
    /// Steps:
    /// - Pump; read each button's hovered, pressed, checked, open, and disabled looks.
    ///
    /// Expected:
    /// - Each: hovered and pressed HighlightText under a border and text of Highlight, the base's forced colors, which the
    ///   appearances' own backgrounds do not win over (useButtonStyles.styles.ts lines 83 to 101; WinUI's high-contrast
    ///   SubtleButton the same); before PR #1072's review they kept the background of Highlight under the text of Highlight.
    /// - Each: checked and open a background and border of Highlight with text of HighlightText; disabled ButtonFace under a
    ///   border and text of GrayText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_HighContrast_TakesTheForcedColors()
    {
        HighContrastColors hc = DarkContrast;
        var buttons = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    buttons[0] = Fluent.ToggleButton(Box(), Signal.Create(false), appearance: ButtonAppearance.Outline),
                    buttons[1] = Fluent.ToggleButton(Box(), Signal.Create(false), appearance: ButtonAppearance.Subtle),
                    buttons[2] = Fluent.ToggleButton(Box(), Signal.Create(false), appearance: ButtonAppearance.Transparent)
                ),
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();
        var checkedLook = new PaintStyle
        {
            Background = hc.Highlight,
            BorderPaint = hc.Highlight,
            Foreground = hc.HighlightText,
        };
        var disabledLook = new PaintStyle
        {
            Background = hc.ButtonFace,
            BorderPaint = hc.GrayText,
            Foreground = hc.GrayText,
        };

        var hoveredLook = new PaintStyle
        {
            Background = hc.HighlightText,
            BorderPaint = hc.Highlight,
            Foreground = hc.Highlight,
        };

        Assert.All(buttons, b => Assert.Equal((hoveredLook, hoveredLook), (Visual(app, b).States!.Hovered, Visual(app, b).States!.Pressed)));
        Assert.All(buttons, b => Assert.Equal(checkedLook, Visual(app, b).States!.Rare!.Checked));
        FluentTheme theme = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, hc);
        Assert.All([ButtonAppearance.Outline, ButtonAppearance.Subtle, ButtonAppearance.Transparent], a =>
            Assert.Equal(checkedLook, ButtonLooks.Of(theme, a).Open)
        );
        Assert.All(buttons, b => Assert.Equal(disabledLook, Visual(app, b).States!.Disabled));
    }

    /// <summary>
    /// Every look a button's node holds is the one <see cref="ButtonLooks"/> gives for its appearance in the theme: its own colors and
    /// those of each state, so that the contrast tests, which read <see cref="ButtonLooks"/>, read what the buttons draw (PR #1072's
    /// review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, dark, or in high contrast (eight OS colors that differ from each other), of a button, a toggle
    ///   button, a drop-down button, and a toggle split button of each of the five appearances, and a hyperlink button.
    ///
    /// Steps:
    /// - Pump; read each button's node, and the split button's two parts: the background, the border, the text, and the hovered,
    ///   pressed, focus-visible, disabled, checked, and open looks.
    ///
    /// Expected:
    /// - Each equals the values of ButtonLooks.Of for the node's appearance, or the hyperlink button's, in a theme made from the
    ///   same OS colors; the toggle button and the split button's parts hold the checked look, the drop-down button the open look,
    ///   and the others neither.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Button_EachAppearanceAndState_WritesTheLooksOfButtonLooks(ThemeVariant variant)
    {
        ButtonAppearance[] appearances =
        [
            ButtonAppearance.Standard,
            ButtonAppearance.Primary,
            ButtonAppearance.Outline,
            ButtonAppearance.Subtle,
            ButtonAppearance.Transparent,
        ];
        var made = new List<(string Name, ButtonAppearance? Appearance, bool Checks, bool Opens, Element Node)>();
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => HighContrast,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var children = new List<Element>();
                foreach (ButtonAppearance a in appearances)
                {
                    Element button = Fluent.Button(Elements.Text("A"), () => { }, a);
                    Element toggle = Fluent.ToggleButton(Elements.Text("A"), Signal.Create(false), appearance: a);
                    Element dropDown = Fluent.DropDownButton(Elements.Text("A"), Signal.Create(false), () => Box(), appearance: a);
                    Element split = Fluent.ToggleSplitButton(
                        Elements.Text("A"),
                        Signal.Create(false),
                        Signal.Create(false),
                        () => Box(),
                        appearance: a
                    );
                    made.Add(($"{a} button", a, false, false, button));
                    made.Add(($"{a} toggle", a, true, false, toggle));
                    made.Add(($"{a} drop-down", a, false, true, dropDown));
                    made.Add(($"{a} split", a, true, false, split));
                    children.Add(Row(button, toggle, dropDown, split));
                }

                Element link = Fluent.HyperlinkButton(Elements.Text("A"), () => { });
                made.Add(("Hyperlink", null, false, false, link));
                children.Add(link);
                return Column([.. children]);
            },
            Options(os)
        );
        _ = app.PumpAndSettle();
        FluentTheme theme =
            variant == ThemeVariant.HighContrast
                ? FluentTheme.Create(variant, Density.Standard, null, DarkContrast)
                : FluentTheme.Create(variant, Density.Standard, null);

        var expected = new List<(string, Written)>();
        var written = new List<(string, Written)>();
        foreach ((string name, ButtonAppearance? appearance, bool checks, bool opens, Element node) in made)
        {
            ButtonLooks looks = ButtonLooks.Of(theme, appearance);
            var look = new Written(
                looks.Background,
                looks.Border,
                looks.Foreground,
                looks.Hovered,
                looks.Pressed,
                looks.FocusVisible,
                looks.Disabled,
                checks ? looks.Checked : null,
                opens ? looks.Open : null
            );

            // The split button's row holds its two parts, the primary first.
            Handle<UiNode>[] nodes = name.EndsWith(" split", StringComparison.Ordinal)
                ? [app.Tree.Nodes.GetRef(node.Node).FirstChild, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(node.Node).FirstChild).NextSibling]
                : [node.Node];
            foreach (Handle<UiNode> part in nodes)
            {
                expected.Add((name, look));
                written.Add((name, WrittenOf(app, part)));
            }
        }

        Assert.Equal(expected, written);
    }

    /// <summary>
    /// Every field of <see cref="ButtonStyle"/> wins over the theme's: the colors, the radius, the looks of the states, the
    /// checked look, and the icon's color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A style that sets every field: red background, green border, red text, a radius of 9, the hovered, pressed, disabled, and
    ///   checked looks, and a green icon.
    /// - A wrapped app, light, of a checked toggle button of the text "A" with that style.
    ///
    /// Steps:
    /// - Pump; read the button's background, border, text, radius, and its four looks. Close the app; in a second app, make an icon
    ///   button with the same style, pump, and read the icon's color.
    ///
    /// Expected:
    /// - The style's values, each in its place.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_EveryStyleField_WinsOverTheTheme()
    {
        var hovered = new PaintStyle { Background = Green };
        var pressed = new PaintStyle { Background = Red };
        var disabled = new PaintStyle { Opacity = 0.5f };
        var checkedLook = new PaintStyle { Foreground = Green };
        var style = new ButtonStyle
        {
            Background = Red,
            Border = Green,
            Foreground = Red,
            Radius = 9,
            Hovered = hovered,
            Pressed = pressed,
            Disabled = disabled,
            Checked = checkedLook,
            IconColor = Green,
        };

        // The first app closes before the second opens: the second's icon may be the process's first, whose font registration asks
        // every open window for a frame (design §4.5, "App fonts"), so a first app still open would end with that frame due.
        Element button = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Row(button = Fluent.ToggleButton(Elements.Text("A"), Signal.Create(true), style: style)),
                Options(Light)
            )
        )
        {
            _ = app.PumpAndSettle();
            NodeVisual visual = Visual(app, button);

            Assert.Equal(
                ((Paint?)Red, (Paint?)Green, (Color?)Red, new CornerRadii(9)),
                (visual.Background, visual.BorderPaint, visual.Foreground, visual.Radii)
            );
            Assert.Equal((hovered, pressed, disabled), (visual.States!.Hovered!.Value, visual.States.Pressed!.Value, visual.States.Disabled!.Value));
            Assert.Equal(checkedLook, visual.States.Rare!.Checked);
        }

        Element iconButton = default;
        await using HeadlessApp second = await HeadlessApp.StartAsync(
            () => Row(iconButton = Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { }, style: style)),
            Options(Light)
        );
        _ = second.PumpAndSettle();
        Handle<UiNode> image = second.Tree.Nodes.GetRef(second.Tree.Nodes.GetRef(iconButton.Node).FirstChild).FirstChild;
        Assert.Equal(Green, second.Tree.Nodes.GetRef(image).Text!.Color);
    }

    /// <summary>
    /// A button group joins its buttons: the corners where two meet are square, the border between them is one, and the group
    /// takes only buttons Fluent made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a group of three buttons around boxes of 8 x 8.
    ///
    /// Steps:
    /// - Pump; read each button's corner radii, its border's widths, and the buttons' places. In a second app, make a group of a
    ///   primitive button.
    ///
    /// Expected:
    /// - The first is round on its left corners (4), the middle square, the last round on its right corners; the first has a left
    ///   border of 1 and the others 0, all 1 on the other sides; the buttons touch: 0, 96, and 192 across (each 96 wide).
    /// - The group of a primitive button throws <see cref="ArgumentException"/> naming <c>buttons</c>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ButtonGroup_JoinsItsButtons_AndRefusesOthers()
    {
        var buttons = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    Fluent.ButtonGroup(
                        buttons[0] = Fluent.Button(Box().Width(8).Height(8), () => { }),
                        buttons[1] = Fluent.Button(Box().Width(8).Height(8), () => { }),
                        buttons[2] = Fluent.Button(Box().Width(8).Height(8), () => { })
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([new CornerRadii(4, 0, 0, 4), default, new CornerRadii(0, 4, 4, 0)], Array.ConvertAll(buttons, b => Visual(app, b).Radii));
        Assert.Equal([(1f, 1f, 1f, 1f), (0f, 1f, 1f, 1f), (0f, 1f, 1f, 1f)], Array.ConvertAll(buttons, b => BorderOf(app, b.Node)));
        Assert.Equal([0f, 96f, 192f], Array.ConvertAll(buttons, b => app.Tree.GetRect(b.Node).X));

        string? name = null;
        await using HeadlessApp second = await HeadlessApp.StartAsync(
            () =>
            {
                Element plain = XylemUI.Primitives.Primitive.Button(Box(), () => { });
                name = Assert.Throws<ArgumentException>(() => Fluent.ButtonGroup(plain)).ParamName;
                return Column(plain);
            },
            Options(Light)
        );
        Assert.Equal("buttons", name);
    }

    /// <summary>
    /// A compound button's secondary text is its description and is left out of its name; its padding and texts are Fluent's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium compound button of the text "Save" with the secondary text "To the cloud".
    ///
    /// Steps:
    /// - Pump; read the button's role, name, and description, its padding, and the secondary text's style.
    ///
    /// Expected:
    /// - A button named "Save" and described "To the cloud"; padding 12, 14, 12, and 16 (spacingHorizontalM, 14,
    ///   spacingHorizontalM, spacingHorizontalL); the secondary text of weight 400 and size 12 with a line of 12.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CompoundButton_SecondaryText_IsTheDescription_NotTheName()
    {
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(button = Fluent.CompoundButton(Elements.Text("Save"), "To the cloud", () => { })),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo info = app.AccessibilityOf(button);
        Handle<UiNode> column = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(button.Node).FirstChild).FirstChild;
        Handle<UiNode> secondary = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(column).FirstChild).NextSibling).FirstChild;
        TextStyleKey style = app.Tree.Nodes.GetRef(secondary).Text!.Style;

        Assert.Equal((SemanticsRole.Button, "Save", "To the cloud"), (info.Role, info.Name, info.Description));
        Assert.Equal((12f, 14f, 12f, 16f), Pad(app, button.Node));
        Assert.Equal((400, 12f, 1f), (style.Font.Weight.Value, style.Size, style.LineHeight));
    }

    /// <summary>
    /// A switch is a track with a thumb beside its label: 40 x 20 (32 x 16 small), the thumb on the left while off and on the
    /// right on the brand's background while on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium and a small switch, off.
    ///
    /// Steps:
    /// - Pump; read each track's size, background, border, and the thumb's place and size. Turn both on; pump; read again. Make a
    ///   large switch.
    ///
    /// Expected:
    /// - Off: tracks of 40 x 20 and 32 x 16 with a transparent background and a border of colorNeutralStrokeAccessible; thumbs of
    ///   18 and 14 at the left of the content box (x 0).
    /// - On: colorCompoundBrandBackground under a transparent border, the thumbs at x 20 and 16 (the track less its border less
    ///   the thumb), in colorNeutralForegroundInverted.
    /// - The large switch throws <see cref="ArgumentOutOfRangeException"/> naming <c>size</c>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Switch_IsATrackWithAThumb_ThatMovesWhenOn()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<bool> on = Signal.Create(false);
        var switches = new Element[2];
        string? large = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                large = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.Switch(Box(), on, size: ButtonSize.Large)).ParamName;
                return Column(
                    switches[0] = Fluent.Switch(Elements.Text("Wi-Fi"), on),
                    switches[1] = Fluent.Switch(Elements.Text("Wi-Fi"), on, size: ButtonSize.Small)
                );
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (float, float, float, float, Paint?, Paint?, Color?)[] off = Array.ConvertAll(switches, s => Track(app, s));
        on.Set(true);
        _ = app.PumpAndSettle();
        (float, float, float, float, Paint?, Paint?, Color?)[] onLooks = Array.ConvertAll(switches, s => Track(app, s));

        Paint none = c.ColorTransparentBackground;
        Paint stroke = c.ColorNeutralStrokeAccessible;
        Assert.Equal(
            [(40f, 20f, 0f, 18f, none, stroke, c.ColorNeutralStrokeAccessible), (32f, 16f, 0f, 14f, none, stroke, c.ColorNeutralStrokeAccessible)],
            off
        );
        Paint brand = c.ColorCompoundBrandBackground;
        Paint clear = c.ColorTransparentStroke;
        Assert.Equal(
            [
                (40f, 20f, 20f, 18f, brand, clear, c.ColorNeutralForegroundInverted),
                (32f, 16f, 16f, 14f, brand, clear, c.ColorNeutralForegroundInverted),
            ],
            onLooks
        );
        Assert.Equal("size", large);
    }

    /// <summary>
    /// A switch's effect, run again by a change of the colors, writes the colors and allocates nothing, and lays nothing out; a
    /// theme whose spacing differs lays it out again (PR #1072's review, O1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app that asks for the light theme from a signal, of a switch on, settled; the light and the dark theme made
    ///   before.
    ///
    /// Steps:
    /// - Set the dark theme; read whether a layout is queued; pump; set the light theme; pump; then, under
    ///   <c>PerformanceAssert.DoesNotAllocate</c>, 50 runs: set the dark theme and pump, set the light theme and pump. Set the
    ///   dark theme with spacingHorizontalS 20; read whether a layout is queued; pump; read the switch's width.
    ///
    /// Expected:
    /// - No layout queued at the change of the colors; 0 bytes in every window; a layout queued at the change of the spacing, and
    ///   the switch 36 wider (12 more on each side of the track, and 12 more on the label's right).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Switch_ColorChange_AllocatesNothing_AndLaysNothingOut()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        FluentTheme wider = dark with { Spacing = dark.Spacing with { SpacingHorizontalS = 20 } };
        Signal<FluentTheme> window = Signal.Create(light);
        Element toggle = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Row(toggle = Fluent.Switch(Elements.Text("Wi-Fi"), Signal.Create(true)));
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        float before = app.Tree.GetRect(toggle.Node).Width;

        window.Set(dark);
        bool colorLayout = app.Tree.MainWindow.LayoutRoots.Count > 0;
        _ = app.PumpAndSettle();
        window.Set(light);
        _ = app.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(50, _ =>
        {
            window.Set(dark);
            _ = app.PumpAndSettle();
            window.Set(light);
            _ = app.PumpAndSettle();
        });
        window.Set(wider);
        bool spacingLayout = app.Tree.MainWindow.LayoutRoots.Count > 0;
        _ = app.PumpAndSettle();
        float after = app.Tree.GetRect(toggle.Node).Width;

        Assert.False(colorLayout);
        Assert.True(spacingLayout);
        Assert.Equal(before + 36, after);
    }

    /// <summary>
    /// A hyperlink button has the button's padding, a transparent background that the subtle hover fills, and the link's colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a hyperlink button of the text "Help".
    ///
    /// Steps:
    /// - Pump; read its role, padding, background, text, and hovered and pressed looks.
    ///
    /// Expected:
    /// - A hyperlink; padding 12 and 5; colorTransparentBackground; colorBrandForegroundLink; hovered colorSubtleBackgroundHover
    ///   with colorBrandForegroundLinkHover; pressed colorSubtleBackgroundPressed with colorBrandForegroundLinkPressed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HyperlinkButton_TakesTheLinksColors_OnTheButtonsPadding()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element link = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(link = Fluent.HyperlinkButton(Elements.Text("Help"), () => { })),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeVisual visual = Visual(app, link);

        Assert.Equal(SemanticsRole.Hyperlink, app.AccessibilityOf(link).Role);
        Assert.Equal((12f, 5f, 12f, 5f), Pad(app, link.Node));
        Assert.Equal(((Paint?)c.ColorTransparentBackground, (Color?)c.ColorBrandForegroundLink), (visual.Background, visual.Foreground));
        Assert.Equal(
            new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorBrandForegroundLinkHover },
            visual.States!.Hovered
        );
        Assert.Equal(
            new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorBrandForegroundLinkPressed },
            visual.States.Pressed
        );
    }

    /// <summary>
    /// A hyperlink button that opens a URI has the look of one that runs a handler, and a click runs its handler and then opens the
    /// URI through the window's launcher (design §13.1, "HyperlinkButton の URI").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a hyperlink button of the text "Docs" to "https://example.com/docs" whose handler records the
    ///   launched URIs it sees, and a hyperlink button of the text "Help" that runs a handler.
    ///
    /// Steps:
    /// - Pump; read both buttons' padding, background, text, and hovered and pressed looks, and the first one's role; click the
    ///   first one.
    ///
    /// Expected:
    /// - The two looks are the same; the first one is a hyperlink.
    /// - The handler ran once, before the launcher had a URI; the launcher has "https://example.com/docs".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HyperlinkButton_ToAUri_HasTheLinksLook_AndOpensAfterItsHandler()
    {
        var docs = new Uri("https://example.com/docs");
        Element link = default;
        Element help = default;
        var seen = new List<int>();
        HeadlessApp? started = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    link = Fluent.HyperlinkButton(Elements.Text("Docs"), docs, () => seen.Add(started!.Launcher.Launched.Count)),
                    help = Fluent.HyperlinkButton(Elements.Text("Help"), () => { })
                ),
            Options(Light)
        );
        started = app;
        _ = app.PumpAndSettle();
        NodeVisual linkVisual = Visual(app, link);
        NodeVisual helpVisual = Visual(app, help);
        AccessibilityNodeInfo node = app.AccessibilityOf(link);

        app.Pointer.Click(link);
        _ = app.PumpAndSettle();

        Assert.Equal(Pad(app, help.Node), Pad(app, link.Node));
        Assert.Equal(
            (helpVisual.Background, helpVisual.Foreground, helpVisual.States!.Hovered, helpVisual.States.Pressed),
            (linkVisual.Background, linkVisual.Foreground, linkVisual.States!.Hovered, linkVisual.States.Pressed)
        );
        Assert.Equal(SemanticsRole.Hyperlink, node.Role);
        Assert.Equal([0], seen);
        Assert.Equal([docs], app.Launcher.Launched);
    }

    /// <summary>
    /// A split button's parts are joined, a primary one's divided by a line of colorNeutralStrokeOnBrand, and its focus ring goes
    /// around both; a drop-down button takes the open look and a chevron after its content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a standard split button, a primary split button, and a drop-down button, each of a box of 8 x 8.
    ///
    /// Steps:
    /// - Pump; read the split button's parts' radii and borders and its own radius and focus-visible look; whether the primary
    ///   one's primary part has a draw function and the standard one's none; the drop-down button's open look and the chevron's
    ///   size and the gap before it.
    ///
    /// Expected:
    /// - The primary part round on the left (4), the part that opens on the right with no left border and at least 24 wide; the
    ///   split button's radius 4 and its focus-visible look a ring of 2 in colorStrokeFocus2.
    /// - The primary split button's primary part draws (the divider); the standard one's does not.
    /// - The drop-down button's open look is colorNeutralBackground1Selected, colorNeutralStroke1Selected, and
    ///   colorNeutralForeground1Selected; its chevron is 12 x 12, 4 (spacingHorizontalXS) after the content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SplitAndDropDownButtons_JoinTheirParts_AndTakeTheOpenLook()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element split = default;
        Element primarySplit = default;
        Element dropDown = default;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    split = Fluent.SplitButton(Box().Width(8).Height(8), () => { }, Signal.Create(false), () => Box()),
                    primarySplit = Fluent.SplitButton(Box(), () => { }, Signal.Create(false), () => Box(), appearance: ButtonAppearance.Primary),
                    dropDown = Fluent.DropDownButton(content = Box().Width(8).Height(8), Signal.Create(false), () => Box())
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Handle<UiNode> primary = app.Tree.Nodes.GetRef(split.Node).FirstChild;
        Handle<UiNode> opener = app.Tree.Nodes.GetRef(primary).NextSibling;
        Handle<UiNode> otherPrimary = app.Tree.Nodes.GetRef(primarySplit.Node).FirstChild;
        Handle<UiNode> chevron = app.Tree.Nodes.GetRef(content.Node).NextSibling;
        Rect chevronRect = app.Tree.GetRect(chevron);

        Assert.Equal(
            (new CornerRadii(4, 0, 0, 4), new CornerRadii(0, 4, 4, 0)),
            (app.Tree.Nodes.GetRef(primary).Visual!.Radii, app.Tree.Nodes.GetRef(opener).Visual!.Radii)
        );
        Assert.Equal((0f, 24f), (BorderOf(app, opener).Left, app.Tree.Nodes.GetRef(opener).Layout.Style.MinWidth.Resolve(0)));
        Assert.Equal(new CornerRadii(4), Visual(app, split).Radii);
        Assert.Equal(new PaintStyle { InnerRing = new InnerRing(c.ColorStrokeFocus2, 2) }, Visual(app, split).States!.Focus!.FocusVisible);
        Assert.Equal(
            (true, false),
            (app.Tree.Nodes.GetRef(otherPrimary).Visual!.Draw is not null, app.Tree.Nodes.GetRef(primary).Visual!.Draw is not null)
        );
        Assert.Equal(
            new PaintStyle
            {
                Background = c.ColorNeutralBackground1Selected,
                BorderPaint = c.ColorNeutralStroke1Selected,
                Foreground = c.ColorNeutralForeground1Selected,
            },
            Visual(app, dropDown).States!.Rare!.Open
        );
        Assert.Equal((12f, 12f, 4f), (chevronRect.Width, chevronRect.Height, chevronRect.X - Right(app.Tree.GetRect(content.Node))));
    }

    /// <summary>
    /// A segmented button joins its segments as a button group does, and the chosen one takes the toggle button's checked look.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a segmented button of "A", "B", and "C" with "B" chosen.
    ///
    /// Steps:
    /// - Pump; read each segment's radii, its left border, its checked look, and whether it is checked.
    ///
    /// Expected:
    /// - Round on the left of the first and the right of the last (4), square in the middle; left borders 1, 0, 0; each segment's
    ///   checked look colorNeutralBackground1Selected, colorNeutralStroke1, colorNeutralForeground1Selected; only "B" is checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SegmentedButton_JoinsItsSegments_AndChecksTheChosen()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element segmented = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    segmented = Fluent.SegmentedButton(Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "B" }), ["A", "B", "C"], value =>
                        Elements.Text(value)
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        var segments = new List<Handle<UiNode>>();
        for (Handle<UiNode> n = app.Tree.Nodes.GetRef(segmented.Node).FirstChild; !n.IsNone; n = app.Tree.Nodes.GetRef(n).NextSibling)
        {
            segments.Add(n);
        }

        var checkedLook = new PaintStyle
        {
            Background = c.ColorNeutralBackground1Selected,
            BorderPaint = c.ColorNeutralStroke1,
            Foreground = c.ColorNeutralForeground1Selected,
        };
        Assert.Equal(
            [new CornerRadii(4, 0, 0, 4), default, new CornerRadii(0, 4, 4, 0)],
            segments.ConvertAll(n => app.Tree.Nodes.GetRef(n).Visual!.Radii)
        );
        Assert.Equal([1f, 0f, 0f], segments.ConvertAll(n => BorderOf(app, n).Left));
        Assert.All(segments, n => Assert.Equal(checkedLook, app.Tree.Nodes.GetRef(n).Visual!.States!.Rare!.Checked));
        Assert.Equal([false, true, false], segments.ConvertAll(n => (app.Tree.Nodes.GetRef(n).Pseudo & PseudoState.Checked) != 0));
    }

    /// <summary>
    /// The frames of a held Fluent hold button, which draw its bar, allocate nothing (design §13.1, "測ること" 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a hold button of a box of 8 x 8 with a delay of 1 hour, pressed with the pointer and pumped.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 200 runs: pump 16 ms. Read the progress.
    ///
    /// Expected:
    /// - 0 bytes in every window; each run presented a frame; the progress is above 0 and below 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoldButton_HeldFrames_AllocateNothing()
    {
        Signal<double> progress = Signal.Create(0d);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    button = Fluent.HoldButton(
                        Box().Width(8).Height(8),
                        () => { },
                        progress,
                        new XylemUI.Primitives.HoldButtonOptions { Delay = TimeSpan.FromHours(1) }
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(button);
        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pump(TimeSpan.FromMilliseconds(16));
        int presents = app.PresentCount;

        int runs = PerformanceAssert.DoesNotAllocate(200, _ => app.Pump(TimeSpan.FromMilliseconds(16)));
        int presented = app.PresentCount - presents;
        double reached = progress.Get();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(runs, presented);
        Assert.InRange(reached, double.Epsilon, 0.99);
    }

    /// <summary>
    /// A hold button's progress is Fluent's progress bar, 2 high along the bottom inside the border, under no part of the content in
    /// each size, an icon's too, in a color seen on the button's face: the brand's (Highlight in high contrast), and on the primary
    /// button's face of that color, the color of its text (PR #1072's review, B2; question 7 of row B1's fifth PR).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light or Windows' black high-contrast theme, of a column of hold buttons, their progress at 0.5: of the text
    ///   "Save", small,
    ///   medium, and large; a small one of an icon of 20 (Add20Regular); a primary one of the text "Save".
    ///
    /// Steps:
    /// - Pump; for each, run the draw function of its last box, the one of the bar, on that box in the button into a display list
    ///   and read what it drew; read the bottom of the content's row in the button, and the button's background over the window's.
    ///
    /// Expected:
    /// - The bar's box fills the button inside its border.
    /// - One rectangle each, 2 high, its bottom 1 above the button's (inside the border), its top at or below the content's
    ///   bottom, its left 1 + the inner radius 3 from the button's, half the width between the two insets.
    /// - Its color: colorBrandBackground (light) or Highlight (high contrast), and on the primary button
    ///   colorNeutralForegroundOnBrand or HighlightText; at least 3:1 against the face (WCAG 2.2, 1.4.11).
    /// </remarks>
    /// <param name="variant">The variant.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task HoldButton_Progress_IsABarUnderTheContent(ThemeVariant variant)
    {
        bool light = variant == ThemeVariant.Light;
        FluentColors c = light
            ? FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors
            : FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, Black).Colors;
        Color brand = light ? c.ColorBrandBackground : Black.Highlight;
        Color onBrand = light ? c.ColorNeutralForegroundOnBrand : Black.HighlightText;
        var buttons = new Element[5];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                buttons[0] = Fluent.HoldButton(Elements.Text("Save"), () => { }, Signal.Create(0.5), size: ButtonSize.Small);
                buttons[1] = Fluent.HoldButton(Elements.Text("Save"), () => { }, Signal.Create(0.5));
                buttons[2] = Fluent.HoldButton(Elements.Text("Save"), () => { }, Signal.Create(0.5), size: ButtonSize.Large);
                buttons[3] = Fluent.HoldButton(
                    XylemUI.Primitives.Primitive.Icon(FluentIcons.Add20Regular, 20),
                    () => { },
                    Signal.Create(0.5),
                    size: ButtonSize.Small
                );
                buttons[4] = Fluent.HoldButton(Elements.Text("Save"), () => { }, Signal.Create(0.5), appearance: ButtonAppearance.Primary);
                return Column(buttons);
            },
            Options(light ? Light : new SystemAppearance(ColorScheme.Dark, true, null, Black))
        );
        _ = app.PumpAndSettle();
        Color window = c.ColorNeutralBackground1;

        for (int i = 0; i < buttons.Length; i++)
        {
            Element button = buttons[i];
            Rect box = app.Tree.GetRect(button.Node);
            Rect row = app.Tree.GetRect(app.Tree.Nodes.GetRef(button.Node).FirstChild);
            var list = new DisplayList();
            list.Reset(1);
            Handle<UiNode> ground = app.Tree.Nodes.GetRef(button.Node).LastChild;
            Rect inner = app.Tree.GetRect(ground);
            Assert.Equal((1f, 1f, box.Width - 2, box.Height - 2), (inner.X, inner.Y, inner.Width, inner.Height));
            app.Tree.Nodes.GetRef(ground).Visual!.Draw!(new DrawingContext(list, ground), inner);
            List<(float X, float Y, float Width, float Height, Color Color)> drawn = Drawn(list);
            Color face = Over(Visual(app, button).Background?.Color ?? default, window);

            var bar = Assert.Single(drawn);
            Assert.Equal((2f, box.Height - 1), (bar.Height, bar.Y + bar.Height));
            Assert.InRange(bar.Y, row.Y + row.Height, float.MaxValue);
            Assert.Equal(4f, bar.X);
            Assert.Equal((box.Width - 8) / 2, bar.Width, 0.01f);
            Assert.Equal(i == 4 ? onBrand : brand, bar.Color);
            Assert.InRange(FluentButtonContrastTests.Contrast(bar.Color, face), 3, double.MaxValue);
        }
    }

    // A color laid over another by its alpha.
    private static Color Over(Color top, Color under)
    {
        double a = top.A / 255.0;
        return new Color(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));

        byte Mix(byte t, byte u) => (byte)Math.Round((t * a) + (u * (1 - a)));
    }

    // The rectangles a draw function drew, as filled rectangles or shapes.
    private static List<(float X, float Y, float Width, float Height, Color Color)> Drawn(DisplayList list)
    {
        var drawn = new List<(float, float, float, float, Color)>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand rect = reader.ReadFillRect();
                    drawn.Add((rect.X, rect.Y, rect.Width, rect.Height, rect.Color));
                    break;
                case CommandTag.Shape:
                    ShapeCommand shape = reader.ReadShape();
                    drawn.Add((shape.X, shape.Y, shape.Width, shape.Height, shape.Fill));
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return drawn;
    }

    /// <summary>
    /// The five appearances in the three sizes, and the checked toggle button, the split button, the segmented button, and the
    /// other parts of the group, match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 720 x 280 with WARP: three rows, small, medium, and large, of the five appearances, each a button of the
    ///   text "Save"; a row of a checked toggle button, a split button, and a segmented button of "Day", "Week", and "Month" with
    ///   "Week" chosen; a row of a switch on and one off, a hold button at half its progress, a hyperlink button, a compound button,
    ///   and an icon button. The OS's appearance is light, dark, or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-buttons-light.png, fluent-buttons-dark.png, or fluent-buttons-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-buttons-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-buttons-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-buttons-high-contrast.png")]
    public async Task Buttons_EachVariant_MatchTheirGolden(ThemeVariant variant, string golden)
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
                        Sized(ButtonSize.Small),
                        Sized(ButtonSize.Medium),
                        Sized(ButtonSize.Large),
                        Row(
                                Fluent.ToggleButton(Elements.Text("Bold"), Signal.Create(true)),
                                Fluent.SplitButton(Elements.Text("Reply"), () => { }, Signal.Create(false), () => Box()),
                                Fluent.SplitButton(
                                    Elements.Text("Send"),
                                    () => { },
                                    Signal.Create(false),
                                    () => Box(),
                                    appearance: ButtonAppearance.Primary
                                ),
                                Fluent.SegmentedButton(
                                    Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Week" }),
                                    ["Day", "Week", "Month"],
                                    value => Elements.Text(value)
                                )
                            )
                            .Gap(8),
                        Row(
                                Fluent.Switch(Elements.Text("On"), Signal.Create(true)),
                                Fluent.Switch(Elements.Text("Off"), Signal.Create(false)),
                                Fluent.HoldButton(Elements.Text("Hold"), () => { }, Signal.Create(0.5)),
                                Fluent.HyperlinkButton(Elements.Text("Help"), () => { }),
                                Fluent.CompoundButton(Elements.Text("Save"), "To the cloud", () => { }),
                                Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { })
                            )
                            .Gap(8)
                            .AlignItems(AlignItems.Center)
                    )
                    .Padding(16)
                    .Gap(8),
            Options(os) with
            {
                Width = 720,
                Height = 280,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The five appearances and the hyperlink button hovered, pressed, with the focus visible, and disabled, the five drop-down
    /// buttons open, and the parts the goldens of the rest leave out (a checked toggle split button, the circular and the square
    /// shapes, and a button of an icon and a text) match their goldens in light, dark, and high contrast (WARP; PR #1072's review,
    /// O4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 680 x 280 with WARP: four rows of a button of each appearance and a hyperlink button, each of the text
    ///   "Save" ("Help" for the hyperlink); a row of a drop-down button of each appearance; a row of a checked toggle split button,
    ///   a circular button, a square button, and a button of the icon Add before the text "Add". The OS's appearance is light,
    ///   dark, or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; set the pseudo-states on the nodes, as the pointer, the keyboard's focus, the app, and the popup do: hovered on the
    ///   first row; hovered and pressed on the second; focused and focus visible on the third; disabled on the fourth; open on the
    ///   drop-down buttons. Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-buttons-states-light.png, fluent-buttons-states-dark.png, or
    ///   fluent-buttons-states-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-buttons-states-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-buttons-states-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-buttons-states-high-contrast.png")]
    public async Task ButtonStates_EachVariant_MatchTheirGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        var rows = new Element[5][];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Row(rows[0] = Appearances()).Gap(8),
                        Row(rows[1] = Appearances()).Gap(8),
                        Row(rows[2] = Appearances()).Gap(8),
                        Row(rows[3] = Appearances()).Gap(8),
                        Row(
                                rows[4] = [
                                    Fluent.DropDownButton(Elements.Text("Save"), Signal.Create(false), () => Box()),
                                    Fluent.DropDownButton(
                                        Elements.Text("Save"),
                                        Signal.Create(false),
                                        () => Box(),
                                        appearance: ButtonAppearance.Primary
                                    ),
                                    Fluent.DropDownButton(
                                        Elements.Text("Save"),
                                        Signal.Create(false),
                                        () => Box(),
                                        appearance: ButtonAppearance.Outline
                                    ),
                                    Fluent.DropDownButton(
                                        Elements.Text("Save"),
                                        Signal.Create(false),
                                        () => Box(),
                                        appearance: ButtonAppearance.Subtle
                                    ),
                                    Fluent.DropDownButton(
                                        Elements.Text("Save"),
                                        Signal.Create(false),
                                        () => Box(),
                                        appearance: ButtonAppearance.Transparent
                                    ),
                                ]
                            )
                            .Gap(8),
                        Row(
                                Fluent.ToggleSplitButton(Elements.Text("Bold"), Signal.Create(true), Signal.Create(false), () => Box()),
                                Fluent.Button(Elements.Text("Save"), () => { }, shape: ButtonShape.Circular),
                                Fluent.Button(Elements.Text("Save"), () => { }, shape: ButtonShape.Square),
                                Fluent.Button(Elements.Text("Add"), () => { }, icon: FluentIcons.Add20Regular)
                            )
                            .Gap(8)
                    )
                    .Padding(16)
                    .Gap(8),
            Options(os) with
            {
                Width = 680,
                Height = 280,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        Set(app, rows[0], PseudoState.Hovered);
        Set(app, rows[1], PseudoState.Hovered, PseudoState.Pressed);
        Set(app, rows[2], PseudoState.Focused, PseudoState.FocusVisible);
        Set(app, rows[3], PseudoState.Disabled);
        Set(app, rows[4], PseudoState.Open);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // A button of each appearance and a hyperlink button.
    private static Element[] Appearances() =>
        [
            Fluent.Button(Elements.Text("Save"), () => { }),
            Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Primary),
            Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Outline),
            Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Subtle),
            Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Transparent),
            Fluent.HyperlinkButton(Elements.Text("Help"), () => { }),
        ];

    // Sets pseudo-states on nodes, one state at a time, as the tree takes them.
    private static void Set(HeadlessApp app, Element[] nodes, params ReadOnlySpan<PseudoState> states)
    {
        foreach (Element node in nodes)
        {
            foreach (PseudoState state in states)
            {
                app.Tree.SetPseudoState(node.Node, state, on: true);
            }
        }
    }

    // The looks a button's node holds: its own colors, then those of its states.
    private static Written WrittenOf(HeadlessApp app, Handle<UiNode> node)
    {
        NodeVisual v = app.Tree.Nodes.GetRef(node).Visual!;
        PseudoStyles s = v.States!;
        return new Written(
            v.Background,
            v.BorderPaint,
            v.Foreground,
            s.Hovered,
            s.Pressed,
            s.Focus?.FocusVisible,
            s.Disabled,
            s.Rare?.Checked,
            s.Rare?.Open
        );
    }

    private static Element Sized(ButtonSize size) =>
        Row(
                Fluent.Button(Elements.Text("Save"), () => { }, size: size),
                Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Primary, size: size),
                Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Outline, size: size),
                Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Subtle, size: size),
                Fluent.Button(Elements.Text("Save"), () => { }, ButtonAppearance.Transparent, size: size)
            )
            .Gap(8)
            .AlignItems(AlignItems.Center);

    private static (float Width, float Height)[] Sizes(HeadlessApp app, Element[] buttons) => Array.ConvertAll(buttons, b =>
        {
            Rect rect = app.Tree.GetRect(b.Node);
            return (rect.Width, rect.Height);
        });

    // A button's background, border, and text at rest, then the same of its hovered, pressed, and checked looks.
    private static Color?[] Looks(HeadlessApp app, Element button)
    {
        NodeVisual visual = Visual(app, button);
        PaintStyle hovered = visual.States!.Hovered!.Value;
        PaintStyle pressed = visual.States.Pressed!.Value;
        PaintStyle checkedLook = visual.States.Rare!.Checked!.Value;
        return
        [
            visual.Background?.Color,
            visual.BorderPaint?.Color,
            visual.Foreground,
            hovered.Background?.Color,
            hovered.BorderPaint?.Color,
            hovered.Foreground,
            pressed.Background?.Color,
            pressed.BorderPaint?.Color,
            pressed.Foreground,
            checkedLook.Background?.Color,
            checkedLook.BorderPaint?.Color,
            checkedLook.Foreground,
        ];
    }

    // A switch's track: its size, the thumb's place in the content box and its size, the background, the border, and the thumb's
    // color. The switch holds a row of the track's place and the label; the place holds the track, and the track the thumb.
    private static (float Width, float Height, float ThumbX, float Thumb, Paint? Background, Paint? Border, Color? ThumbColor) Track(
        HeadlessApp app,
        Element switchNode
    )
    {
        Handle<UiNode> row = app.Tree.Nodes.GetRef(switchNode.Node).FirstChild;
        Handle<UiNode> place = app.Tree.Nodes.GetRef(row).FirstChild;
        Handle<UiNode> track = app.Tree.Nodes.GetRef(place).FirstChild;
        Handle<UiNode> thumb = app.Tree.Nodes.GetRef(track).FirstChild;
        Rect trackRect = app.Tree.GetRect(track);
        Rect thumbRect = app.Tree.GetRect(thumb);
        NodeVisual visual = app.Tree.Nodes.GetRef(track).Visual!;
        return (trackRect.Width, trackRect.Height, thumbRect.X - 1, thumbRect.Width, visual.Background, visual.BorderPaint, visual.Foreground);
    }

    // A node's padding and border as four numbers each: left, top, right, bottom.
    private static (float Left, float Top, float Right, float Bottom) Pad(HeadlessApp app, Handle<UiNode> node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Padding);

    private static (float Left, float Top, float Right, float Bottom) BorderOf(HeadlessApp app, Handle<UiNode> node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Border);

    private static (float Left, float Top, float Right, float Bottom) Four(EdgeInsets<LengthPercentage> edges) =>
        (edges.Left.ResolveOrZero(0), edges.Top.ResolveOrZero(0), edges.Right.ResolveOrZero(0), edges.Bottom.ResolveOrZero(0));

    private static float Right(Rect rect) => rect.X + rect.Width;

    // The weight, size, and line height (a multiple of the size) of a text's style.
    private static (int Weight, float Size, float LineHeight) Typography(HeadlessApp app, Element text)
    {
        TextStyleKey style = app.Tree.Nodes.GetRef(text.Node).Text!.Style;
        return (style.Font.Weight.Value, style.Size, style.LineHeight);
    }

    // A button's colors and the looks of its states, as a node holds them or as ButtonLooks gives them.
    private readonly record struct Written(
        Paint? Background,
        Paint? Border,
        Color? Foreground,
        PaintStyle? Hovered,
        PaintStyle? Pressed,
        PaintStyle? FocusVisible,
        PaintStyle? Disabled,
        PaintStyle? Checked,
        PaintStyle? Open
    );
}
