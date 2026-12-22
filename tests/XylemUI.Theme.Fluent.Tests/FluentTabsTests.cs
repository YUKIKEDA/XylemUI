using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The underline tab strip of row B3 in the Fluent theme (design §13.1, "テーマ", the table of the underline tab strip; row B3's Q1
// and Q2): the values of each size, orientation, and appearance, the values that stay in Compact, the high-contrast overrides, the
// brand's icon, the room kept for the strong text, the indicator's slide, and the goldens. The expected values are those of Fluent
// v9 at microsoft/fluentui f9720c35 (react-tabs' useTabStyles.styles.ts, useTabListStyles.styles.ts, and
// useTabAnimatedIndicator.styles.ts), with the tokens' numbers written out.
public sealed class FluentTabsTests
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

    private static readonly string[] Two = ["Home", "Files"];

    /// <summary>
    /// Each size and orientation takes Fluent's padding, text, and selected indicator, and Compact changes none of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in the given density, of six transparent strips of the tabs "Home" and "Files" with "Home" selected:
    ///   small, medium, and large, horizontal and vertical.
    ///
    /// Steps:
    /// - Pump; read each first tab's padding and its content's padding, the weight, size, and line height of both tabs' text,
    ///   and what the first tab's draw function fills in its box.
    ///
    /// Expected:
    /// - Horizontal padding (left/right, top/bottom): 6/6, 10/12, 10/16; vertical: 6/2, 10/6, 10/8; the content 2/0.
    /// - Text: 600 and 400 at 14 on 20 (small, medium), 600 and 400 at 16 on 22 (large).
    /// - One fill of colorCompoundBrandStroke: horizontal at the bottom, 2 high inset 6 when small, 3 high inset 12 else;
    ///   vertical at the start, 3 wide, inset 4, 8, and 10 from top and bottom.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task TabStrip_EachSizeAndOrientation_TakesFluentsValues(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        var labels = new List<Element>[6];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                var strips = new Element[6];
                for (int i = 0; i < 6; i++)
                {
                    labels[i] = [];
                    strips[i] = Strip(labels[i], (TabSize)(i % 3), vertical: i >= 3);
                }

                return Row(strips).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        (float X, float Y)[] paddings = [(6, 6), (10, 12), (10, 16), (6, 2), (10, 6), (10, 8)];
        (float Thickness, float Inset)[] indicators = [(2, 6), (3, 12), (3, 12), (3, 4), (3, 8), (3, 10)];
        for (int i = 0; i < 6; i++)
        {
            NodeHandle tab = TabOf(app, labels[i][0]);
            Assert.Equal((paddings[i].X, paddings[i].Y, paddings[i].X, paddings[i].Y), Pad(app, tab));
            Assert.Equal((2f, 0f, 2f, 0f), Pad(app, Parent(app, Parent(app, labels[i][0].Node))));
            bool large = i % 3 == 2;
            float size = large ? 16 : 14;
            float line = (large ? 22 : 20) / size;
            Assert.Equal((600, size, line), Typography(app, labels[i][0]));
            Assert.Equal((400, size, line), Typography(app, labels[i][2]));

            Rect box = app.Tree.GetRect(tab);
            (float thickness, float inset) = indicators[i];
            (float X, float Y, float Width, float Height, Color Color) drawn = Assert.Single(DrawTab(app, tab));
            Near(
                i < 3 ? (inset, box.Height - thickness, box.Width - (2 * inset), thickness) : (0, inset, thickness, box.Height - (2 * inset)),
                (drawn.X, drawn.Y, drawn.Width, drawn.Height)
            );
            Assert.Equal(c.ColorCompoundBrandStroke, drawn.Color);
        }
    }

    /// <summary>
    /// The four appearances take Fluent's backgrounds, borders, text colors, corners, and focus rings, selected and not; the
    /// circular ones have a border of 1, a padding less that border, a gap between the tabs, and no indicator.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of four medium horizontal strips of "Home" and "Files" with "Home" selected, one of each appearance.
    ///
    /// Steps:
    /// - Pump; read both tabs' looks and the gap of the list that holds them, and whether the tab has a draw function.
    ///
    /// Expected:
    /// - Transparent: colorTransparentBackground and its hover; text colorNeutralForeground1 selected (hover …1Hover) and
    ///   colorNeutralForeground2 not (hover …2Hover); corners 4; a focus ring of 2 in colorStrokeFocus2; a draw function; no gap.
    /// - Subtle: colorSubtleBackground and its hover; the same text.
    /// - SubtleCircular: selected colorBrandBackground2 with a border of colorCompoundBrandStroke and text colorBrandForeground2;
    ///   not, colorSubtleBackground with colorTransparentStroke and colorNeutralForeground2, hovered with a border of
    ///   colorNeutralStroke1Hover; corners 10,000; border 1; padding 10 and 5; a focus ring of 2 with a ring of 1 in
    ///   colorNeutralStrokeOnBrand inside; no draw function; a gap of 8.
    /// - FilledCircular: selected colorBrandBackground with colorNeutralForegroundOnBrand; not, colorNeutralBackground3 with
    ///   colorNeutralForeground2; disabled, colorNeutralBackgroundDisabled with colorNeutralForegroundDisabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabStrip_EachAppearance_TakesFluentsColors()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var labels = new List<Element>[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var strips = new Element[4];
                for (int i = 0; i < 4; i++)
                {
                    labels[i] = [];
                    strips[i] = Strip(labels[i], TabSize.Medium, vertical: false, (TabListAppearance)i);
                }

                return Column(strips).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] on = Array.ConvertAll(labels, l => TabOf(app, l[0]));
        NodeHandle[] off = Array.ConvertAll(labels, l => TabOf(app, l[2]));
        Assert.Equal(
            [(Paint?)c.ColorTransparentBackground, c.ColorSubtleBackground, c.ColorBrandBackground2, c.ColorBrandBackground],
            Array.ConvertAll(on, t => VisualOf(app, t).Background)
        );
        Assert.Equal(
            [(Paint?)c.ColorTransparentBackground, c.ColorSubtleBackground, c.ColorSubtleBackground, c.ColorNeutralBackground3],
            Array.ConvertAll(off, t => VisualOf(app, t).Background)
        );
        Assert.Equal(
            [(Color?)c.ColorNeutralForeground1, c.ColorNeutralForeground1, c.ColorBrandForeground2, c.ColorNeutralForegroundOnBrand],
            Array.ConvertAll(on, t => VisualOf(app, t).Foreground)
        );
        Assert.Equal(
            [(Color?)c.ColorNeutralForeground2, c.ColorNeutralForeground2, c.ColorNeutralForeground2, c.ColorNeutralForeground2],
            Array.ConvertAll(off, t => VisualOf(app, t).Foreground)
        );
        Assert.Equal(
            [(Paint?)c.ColorTransparentBackgroundHover, c.ColorSubtleBackgroundHover, c.ColorSubtleBackgroundHover, c.ColorNeutralBackground3Hover],
            Array.ConvertAll(off, t => VisualOf(app, t).States!.Hovered!.Value.Background)
        );
        Assert.Equal(c.ColorNeutralForeground1Hover, VisualOf(app, on[0]).States!.Hovered!.Value.Foreground);
        Assert.Equal(c.ColorNeutralForeground2Hover, VisualOf(app, off[0]).States!.Hovered!.Value.Foreground);
        Assert.Equal((Paint?)c.ColorNeutralStroke1Hover, VisualOf(app, off[2]).States!.Hovered!.Value.BorderPaint);
        Assert.Equal((Paint?)c.ColorCompoundBrandStroke, VisualOf(app, on[2]).BorderPaint);
        Assert.Equal((Paint?)c.ColorTransparentStroke, VisualOf(app, off[2]).BorderPaint);
        Assert.Equal(
            [new CornerRadii(4), new CornerRadii(4), new CornerRadii(10_000), new CornerRadii(10_000)],
            Array.ConvertAll(on, t => VisualOf(app, t).Radii)
        );
        Assert.Equal((0f, 0f, 0f, 0f), BorderOf(app, on[0]));
        Assert.Equal((1f, 1f, 1f, 1f), BorderOf(app, on[2]));
        Assert.Equal((10f, 5f, 10f, 5f), Pad(app, on[3]));
        Assert.Equal(new InnerRing(c.ColorStrokeFocus2, 2), FocusRingOf(app, on[0]));
        Assert.Equal(new InnerRing(c.ColorStrokeFocus2, 2, c.ColorNeutralStrokeOnBrand, 1), FocusRingOf(app, on[2]));
        Assert.NotNull(VisualOf(app, on[1]).Draw);
        Assert.Null(VisualOf(app, on[2]).Draw);
        Assert.Equal([0f, 0f, 8f, 8f], Array.ConvertAll(on, t => app.Tree.GetRect(off[Array.IndexOf(on, t)]).X - Right(app.Tree.GetRect(t))));
        PaintStyle disabled = VisualOf(app, off[3]).States!.Disabled!.Value;
        Assert.Equal(
            ((Paint?)c.ColorNeutralBackgroundDisabled, (Color?)c.ColorNeutralForegroundDisabled),
            (disabled.Background, disabled.Foreground)
        );
    }

    /// <summary>
    /// In high contrast, the selected indicator is ButtonText and the gray one Highlight; a filled circular tab is ButtonText with
    /// ButtonFace while selected and Highlight with HighlightText while hovered; a subtle circular tab's border is Canvas, and
    /// Highlight while selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast with eight colors that differ, of three medium strips of "Home" and "Files" with "Home"
    ///   selected: transparent, subtle circular, and filled circular.
    ///
    /// Steps:
    /// - Pump; read the selected tab's indicator; move the pointer over the transparent strip's second tab and read its draw
    ///   function's fills; read the circular tabs' looks.
    ///
    /// Expected:
    /// - The selected indicator is ButtonText; the hovered tab's gray indicator is Highlight.
    /// - The filled circular tab selected: background ButtonText, text ButtonFace, hovered Highlight with HighlightText; not
    ///   selected, hovered Highlight with HighlightText.
    /// - The subtle circular tab's border is Window (Canvas), Highlight while selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabStrip_HighContrast_TakesFluentsForcedColors()
    {
        var labels = new List<Element>[3];
        TabListAppearance[] appearances = [TabListAppearance.Transparent, TabListAppearance.SubtleCircular, TabListAppearance.FilledCircular];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var strips = new Element[3];
                for (int i = 0; i < 3; i++)
                {
                    labels[i] = [];
                    strips[i] = Strip(labels[i], TabSize.Medium, vertical: false, appearances[i]);
                }

                return Column(strips).AlignItems(AlignItems.FlexStart);
            },
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();

        HighContrastColors os = DarkContrast;
        NodeHandle selected = TabOf(app, labels[0][0]);
        Assert.Equal(os.ButtonText, DrawTab(app, selected)[0].Color);
        NodeHandle other = TabOf(app, labels[0][2]);
        (int x, int y) = app.CenterOf(new Element(app.Tree, other));
        app.Pointer.Move(x, y);
        _ = app.PumpAndSettle();
        Assert.Equal(os.Highlight, Assert.Single(DrawTab(app, other)).Color);

        NodeHandle filled = TabOf(app, labels[2][0]);
        Assert.Equal(((Paint?)os.ButtonText, (Color?)os.ButtonFace), (VisualOf(app, filled).Background, VisualOf(app, filled).Foreground));
        PaintStyle hovered = VisualOf(app, filled).States!.Hovered!.Value;
        Assert.Equal(((Paint?)os.Highlight, (Color?)os.HighlightText), (hovered.Background, hovered.Foreground));
        PaintStyle hoveredOff = VisualOf(app, TabOf(app, labels[2][2])).States!.Hovered!.Value;
        Assert.Equal(((Paint?)os.Highlight, (Color?)os.HighlightText), (hoveredOff.Background, hoveredOff.Foreground));
        Assert.Equal((Paint?)os.Highlight, VisualOf(app, TabOf(app, labels[1][0])).BorderPaint);
        Assert.Equal((Paint?)os.Window, VisualOf(app, TabOf(app, labels[1][2])).BorderPaint);
    }

    /// <summary>
    /// The selected tab's icon, made with no color, is colorCompoundBrandForeground1, apart from its text, and goes back to the
    /// text's color when another tab is selected; the icon and the text are apart by the size's gap; the tabs keep their widths.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium transparent strip of "Home" and "Files" with "Home" selected, each tab's content a row
    ///   of the icon Home20Regular and the text.
    ///
    /// Steps:
    /// - Pump; read both icons' colors, the row's gap, and both tabs' widths. Select "Files" and pump; read them again.
    ///
    /// Expected:
    /// - First: "Home"'s icon colorCompoundBrandForeground1, "Files"' none; the icon's right and the text's left 6 apart.
    /// - After: "Home"'s icon none, "Files"' colorCompoundBrandForeground1; each tab as wide as before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabStrip_SelectedIcon_TakesTheBrandsColor_AndTheWidthsStay()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var labels = new List<Element>();
        Signal<string> selected = Signal.Create("Home");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.TabStrip(
                    Signal.Create<IReadOnlyList<string>>(Two),
                    s => s,
                    selected,
                    look =>
                    {
                        Element label = Row(Primitive.Icon(FluentIcons.Home20Regular), Elements.Text(() => look.Item.Get()));
                        labels.Add(label);
                        return label;
                    }
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle homeIcon = First(app, labels[0].Node);
        NodeHandle filesIcon = First(app, labels[2].Node);
        Assert.Equal(
            ((Color?)c.ColorCompoundBrandForeground1, (Color?)null),
            (VisualOf(app, homeIcon).Foreground, VisualOf(app, filesIcon).Foreground)
        );
        Rect icon = app.Tree.GetRect(homeIcon);
        Rect text = app.Tree.GetRect(app.Tree.Nodes.GetRef(homeIcon).NextSibling);
        Assert.Equal(6f, text.X - Right(icon));
        float[] widths = [app.Tree.GetRect(TabOf(app, labels[0])).Width, app.Tree.GetRect(TabOf(app, labels[2])).Width];

        selected.Set("Files");
        _ = app.PumpAndSettle();

        Assert.Equal(
            ((Color?)null, (Color?)c.ColorCompoundBrandForeground1),
            (VisualOf(app, homeIcon).Foreground, VisualOf(app, filesIcon).Foreground)
        );
        float[] after = [app.Tree.GetRect(TabOf(app, labels[0])).Width, app.Tree.GetRect(TabOf(app, labels[2])).Width];
        Assert.Equal(widths, after);
    }

    /// <summary>
    /// The theme sizes the icons in a tab's content 20 in a small or medium strip and 24 in a large one, in the content shown and in
    /// the one that keeps the strong text's width (react-tabs' useTabStyles.styles.ts lines 540 to 554; the owner's D4 on Issue
    /// #1089).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a small, a medium, and a large transparent strip of "Home" and "Files", each tab's content a row of
    ///   the icon Home16Regular made 16 and the text.
    ///
    /// Steps:
    /// - Pump; read the size of every icon of each strip.
    ///
    /// Expected:
    /// - The small strip's 4 icons (2 tabs, each content made twice) 20, the medium's 20, the large's 24.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabStrip_EachSize_SizesItsIcons()
    {
        TabSize[] sizes = [TabSize.Small, TabSize.Medium, TabSize.Large];
        var labels = sizes.Select(_ => new List<Element>()).ToArray();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column([
                    .. sizes.Select(
                        (size, i) =>
                            Fluent.TabStrip(
                                Signal.Create<IReadOnlyList<string>>(Two),
                                s => s,
                                Signal.Create("Home"),
                                look =>
                                {
                                    Element label = Row(Primitive.Icon(FluentIcons.Home16Regular, 16), Elements.Text(() => look.Item.Get()));
                                    labels[i].Add(label);
                                    return label;
                                },
                                size: size
                            )
                    ),
                ]),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        float[][] iconSizes = [.. labels.Select(list => list.Select(l => app.Tree.TextStyleOf(First(app, l.Node)).Size).ToArray())];

        Assert.Equal(
            [
                [20f, 20f, 20f, 20f],
                [20f, 20f, 20f, 20f],
                [24f, 24f, 24f, 24f],
            ],
            iconSizes
        );
    }

    /// <summary>
    /// An icon the content makes after the tab was dressed takes the theme's size, gap, and selected color when it is made, not at the
    /// tab's next change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium transparent strip of "Home" and "Files" with "Home" selected, each tab's content a row of
    ///   an icon Home20Regular shown while a signal is true (false at first) and the text.
    ///
    /// Steps:
    /// - Pump; set the signal and pump; read "Home"'s icon's size and color and the gap between it and the text.
    ///
    /// Expected:
    /// - The icon 20, colorCompoundBrandForeground1, and 6 from the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabStrip_IconMadeLater_IsDressedAtOnce()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var labels = new List<Element>();
        Signal<bool> withIcon = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.TabStrip(
                    Signal.Create<IReadOnlyList<string>>(Two),
                    s => s,
                    Signal.Create("Home"),
                    look =>
                    {
                        Element label = Row(
                            Show(withIcon, static () => Primitive.Icon(FluentIcons.Home20Regular, 12)),
                            Elements.Text(() => look.Item.Get())
                        );
                        labels.Add(label);
                        return label;
                    }
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        withIcon.Set(true);
        _ = app.PumpAndSettle();

        NodeHandle icon = First(app, labels[0].Node);
        Rect box = app.Tree.GetRect(icon);
        Rect text = app.Tree.GetRect(app.Tree.Nodes.GetRef(labels[0].Node).LastChild);
        Assert.Equal(
            (20f, (Color?)c.ColorCompoundBrandForeground1, 6f),
            (app.Tree.TextStyleOf(icon).Size, VisualOf(app, icon).Foreground, text.X - Right(box))
        );
    }

    /// <summary>
    /// The selected indicator slides from the tab selected before to the new one over 300 ms along curveDecelerateMax: its start
    /// moves by the distance between the tabs' starts, and its length by the ratio of their widths, back to rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium transparent strip of "Home", "A long tab", and "Files" with "Home" selected.
    ///
    /// Steps:
    /// - Pump; select "Files" and pump 0 ms; read the new tab's indicator. Pump 150 ms and read it; pump 200 ms and read it.
    ///
    /// Expected:
    /// - At the start: at 12 + (Home's x − Files' x), (Files' width − 24) × Home's width / Files' width long.
    /// - At 150 ms: the offset times 1 − e and the scale s + (1 − s) e, e being curveDecelerateMax at 0.5.
    /// - At 350 ms: at rest, 12 from the tab's start, its width less 24 long; no frame is asked for after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Indicator_Selection_SlidesFromThePreviousTab()
    {
        var labels = new List<Element>();
        Signal<string> selected = Signal.Create("Home");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.TabStrip(Signal.Create<IReadOnlyList<string>>(["Home", "A long tab", "Files"]), s => s, selected, Label(labels)),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Rect home = app.Tree.GetRect(TabOf(app, labels[0]));
        NodeHandle files = TabOf(app, labels[4]);
        Rect box = app.Tree.GetRect(files);
        float offset = home.X - box.X;
        float scale = home.Width / box.Width;
        float length = box.Width - 24;

        selected.Set("Files");
        app.Pump(TimeSpan.Zero);
        (float X, float Width) start = Bar(DrawTab(app, files));
        app.Pump(TimeSpan.FromMilliseconds(150));
        (float X, float Width) middle = Bar(DrawTab(app, files));
        app.Pump(TimeSpan.FromMilliseconds(200));
        (float X, float Width) end = Bar(DrawTab(app, files));

        float e = FluentMotion.CurveDecelerateMax.Transform(0.5f);
        Near((12 + offset, 0, length * scale, 0), (start.X, 0, start.Width, 0));
        Near((12 + (offset * (1 - e)), 0, length * (scale + ((1 - scale) * e)), 0), (middle.X, 0, middle.Width, 0));
        Near((12, 0, length, 0), (end.X, 0, end.Width, 0));
        Assert.Equal(0, app.PumpAndSettle());
    }

    /// <summary>
    /// With less motion asked for, and on a disabled tab, the indicator rests on the new tab at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium transparent strip of "Home", "Files", and "Off" with "Home" selected, "Off" disabled;
    ///   once with the OS asking for less motion and once without.
    ///
    /// Steps:
    /// - Pump. With less motion, select "Files"; else select "Off". Pump 0 ms and read the new tab's indicator.
    ///
    /// Expected:
    /// - The indicator is at rest: 12 from the tab's start, its width less 24 long; no frame is asked for after.
    /// </remarks>
    /// <param name="reduceMotion">Whether the OS asks for less motion.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Indicator_ReducedMotionOrDisabledTab_RestsAtOnce(bool reduceMotion)
    {
        var labels = new List<Element>();
        Signal<string> selected = Signal.Create("Home");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.TabStrip(
                    Signal.Create<IReadOnlyList<string>>(["Home", "Files", "Off"]),
                    s => s,
                    selected,
                    Label(labels),
                    new TabStripOptions<string> { IsEnabled = s => s != "Off" }
                ),
            Options(Light) with
            {
                ReduceMotion = reduceMotion,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle target = TabOf(app, labels[reduceMotion ? 2 : 4]);

        selected.Set(reduceMotion ? "Files" : "Off");
        app.Pump(TimeSpan.Zero);

        Rect box = app.Tree.GetRect(target);
        (float x, float width) = Bar(DrawTab(app, target));
        Near((12, 0, box.Width - 24, 0), (x, 0, width, 0));
        Assert.Equal(0, app.PumpAndSettle());
    }

    /// <summary>
    /// The frames of the indicator's slide allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium transparent strip of "Home" and "Files" with "Home" selected, pumped.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs: before each, unmeasured, select the other tab and pump 16 ms (the
    ///   frame that starts the slide); the run pumps 16 ms, a frame of the slide.
    ///
    /// Expected:
    /// - 0 bytes in every window; each run presented a frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Indicator_SlideFrames_AllocateNothing()
    {
        Signal<string> selected = Signal.Create("Home");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.TabStrip(Signal.Create<IReadOnlyList<string>>(Two), s => s, selected, Label([])),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        int presented = 0;

        int runs = PerformanceAssert.DoesNotAllocate(
            100,
            _ =>
            {
                selected.Set(selected.Get() == "Home" ? "Files" : "Home");
                app.Pump(TimeSpan.FromMilliseconds(16));
                presented = app.PresentCount;
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );

        Assert.True(app.PresentCount > presented);
        Assert.True(runs >= 100);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The underline tab strips match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 x 380 with WARP: four medium strips of "Home", "Files" (selected), and "Off" (disabled), one of each
    ///   appearance; transparent strips small and large; a vertical medium strip with "Files" selected; a set of tabs whose
    ///   content is a text; the first tab of each a row of the icon Home20Regular and the text. The OS's appearance is light,
    ///   dark, or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-tabs-light.png, fluent-tabs-dark.png, or fluent-tabs-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-tabs-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-tabs-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-tabs-high-contrast.png")]
    public async Task Tabs_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        IReadOnlyList<string> three = ["Home", "Files", "Off"];
        var options = new TabStripOptions<string> { IsEnabled = s => s != "Off" };
        Func<TabLook<string>, Element> label = look =>
            look.Item.Get() == "Home" ? Row(Primitive.Icon(FluentIcons.Home20Regular), Elements.Text("Home")) : Elements.Text(() => look.Item.Get());
        Element Make(TabListAppearance appearance, TabSize size, TabStripOptions<string>? settings = null) =>
            Fluent.TabStrip(Signal.Create(three), s => s, Signal.Create("Files"), label, settings ?? options, appearance, size);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Column(
                                Make(TabListAppearance.Transparent, TabSize.Medium),
                                Make(TabListAppearance.Subtle, TabSize.Medium),
                                Make(TabListAppearance.SubtleCircular, TabSize.Medium),
                                Make(TabListAppearance.FilledCircular, TabSize.Medium),
                                Make(TabListAppearance.Transparent, TabSize.Small),
                                Make(TabListAppearance.Transparent, TabSize.Large)
                            )
                            .Gap(8)
                            .AlignItems(AlignItems.FlexStart),
                        Make(TabListAppearance.Transparent, TabSize.Medium, options with { Orientation = SemanticsOrientation.Vertical }),
                        Fluent.Tabs(
                            Signal.Create(three),
                            s => s,
                            Signal.Create("Home"),
                            label,
                            item => Elements.Text(() => "Content of " + item.Get()),
                            options
                        )
                    )
                    .Padding(16)
                    .Gap(24)
                    .AlignItems(AlignItems.FlexStart),
            Options(os) with
            {
                Width = 760,
                Height = 380,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The Fluent tabs, the theme's Pivot (design §13.1, "Pivot と SelectorBar"), hand their StackOptions to the stack, so their
    /// content swipes as the primitive's does (design §13.1, "The content's touch swipe").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of Fluent tabs "Home" and "Files" in a box 300 wide, "Home" selected, the stack swiping; each content
    ///   a box 300 × 200.
    ///
    /// Steps:
    /// - A touch down 250 in and 100 down the content, eight moves of 10 to the left 5 ms apart, released; settle.
    ///
    /// Expected:
    /// - "Files" selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tabs_HandTheStackOptionsOn_AndSwipe()
    {
        Signal<string> selected = Signal.Create("Home");
        var contents = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box(
                        Fluent.Tabs(
                            Signal.Create<IReadOnlyList<string>>(Two),
                            static s => s,
                            selected,
                            static look => Elements.Text(() => look.Item.Get()),
                            item => contents[item.Get()] = Box().Width(300).Height(200),
                            stack: new StackOptions { Swipe = true }
                        )
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Rect box = app.Frames.WindowBox(contents["Home"].Node);
        int x = (int)box.X + 250;
        int y = (int)box.Y + 100;

        app.Time.Advance(TimeSpan.FromSeconds(1));
        Touch(app, PointerInputKind.Down, x, y);
        for (int i = 0; i < 8; i++)
        {
            app.Time.Advance(TimeSpan.FromMilliseconds(5));
            x -= 10;
            Touch(app, PointerInputKind.Move, x, y);
        }

        Touch(app, PointerInputKind.Up, x, y);
        _ = app.PumpAndSettle();

        Assert.Equal("Files", selected.Peek());
    }

    private static void Touch(HeadlessApp app, PointerInputKind kind, int x, int y)
    {
        bool contact = kind is PointerInputKind.Down or PointerInputKind.Move;
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                contact ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                app.Time.Elapsed,
                PointerType.Touch,
                PointerId: 1,
                IsPrimary: true,
                Pressure: contact ? 0.5f : 0
            )
        );
    }

    // A strip of "Home" and "Files" with "Home" selected, each tab's content a text that the list collects: each tab's shown
    // content, then its content laid out in the strong text.
    private static Element Strip(List<Element> labels, TabSize size, bool vertical, TabListAppearance appearance = TabListAppearance.Transparent) =>
        Fluent.TabStrip(
            Signal.Create<IReadOnlyList<string>>(Two),
            s => s,
            Signal.Create("Home"),
            Label(labels),
            new TabStripOptions<string> { Orientation = vertical ? SemanticsOrientation.Vertical : SemanticsOrientation.Horizontal },
            appearance,
            size
        );

    private static Func<TabLook<string>, Element> Label(List<Element> labels) =>
        look =>
        {
            Element text = Elements.Text(() => look.Item.Get());
            labels.Add(text);
            return text;
        };

    // The tab of a shown content: the content is in its box, the box in the column of the two contents, the column in the tab.
    private static NodeHandle TabOf(HeadlessApp app, Element label) => Parent(app, Parent(app, Parent(app, label.Node)));

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static InnerRing? FocusRingOf(HeadlessApp app, NodeHandle node) => VisualOf(app, node).States!.Focus!.FocusVisible!.Value.InnerRing;

    // A rectangle the display list snapped to whole pixels against the one computed: each edge moves to the nearest pixel, so a
    // place is within half a pixel and a length within one.
    private static void Near((float X, float Y, float Width, float Height) expected, (float X, float Y, float Width, float Height) actual)
    {
        Assert.InRange(actual.X, expected.X - 0.5f, expected.X + 0.5f);
        Assert.InRange(actual.Y, expected.Y - 0.5f, expected.Y + 0.5f);
        Assert.InRange(actual.Width, expected.Width - 1, expected.Width + 1);
        Assert.InRange(actual.Height, expected.Height - 1, expected.Height + 1);
    }

    // The x and the length of the one horizontal bar a tab's draw function filled.
    private static (float X, float Width) Bar(List<(float X, float Y, float Width, float Height, Color Color)> drawn)
    {
        (float x, _, float width, _, _) = Assert.Single(drawn);
        return (x, width);
    }

    // What a tab's draw function fills, in the tab's own box.
    private static List<(float X, float Y, float Width, float Height, Color Color)> DrawTab(HeadlessApp app, NodeHandle tab)
    {
        Rect box = app.Tree.GetRect(tab);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, tab).Draw!(new DrawingContext(list, tab), new Rect(0, 0, box.Width, box.Height));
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

    private static (float Left, float Top, float Right, float Bottom) Pad(HeadlessApp app, NodeHandle node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Padding);

    private static (float Left, float Top, float Right, float Bottom) BorderOf(HeadlessApp app, NodeHandle node) =>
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
}
