using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The status and notification parts of row B6's sixth implementation PR in the Fluent theme (design §13.1, "状態と知らせの組",
// "テーマ"): the progress bar, the progress ring, the meter, the info bar, the toast, the teaching tip, the progress dialog's bar, the
// info badge, and the skeleton, with their goldens. The expected values are those of Fluent v9 at microsoft/fluentui 1f59fc2
// (react-progress, react-spinner, react-message-bar, react-toast, react-teaching-popover, react-badge, react-skeleton), read
// through the theme's tokens, with WinUI's paused and error forms (microsoft-ui-xaml 3f2cbed9).
public sealed class FluentStatusTests
{
    private const float Radians = MathF.PI / 180;

    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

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

    private static readonly FluentColors LightColors = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;

    /// <summary>
    /// A progress bar with a value is a track of colorNeutralBackground6 as wide as its parent and 2 high (4 when large), with a bar
    /// of colorCompoundBrandBackground over the value's share, both with the corners of half its height (borderRadiusMedium at
    /// most).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 200 wide of a progress bar at 0.5 and a large one at 0.25.
    ///
    /// Steps:
    /// - Pump; read each bar's box; draw each bar's look on a display list.
    ///
    /// Expected:
    /// - The bars are 200 × 2 and 200 × 4; each draws the track (0, 0, 200, h) in colorNeutralBackground6, then the bar (0, 0, 100,
    ///   2) and (0, 0, 50, 4) in colorCompoundBrandBackground, with corners of 1 and 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressBar_Value_FillsItsShareOfTheTrack()
    {
        Element medium = default;
        Element large = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        medium = Fluent.ProgressBar(Signal.Create<double?>(0.5)),
                        large = Fluent.ProgressBar(Signal.Create<double?>(0.25), thickness: ProgressBarThickness.Large)
                    )
                    .Width(200),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal((200f, 2f), Size(app, Look(app, medium.Node)));
        Assert.Equal((200f, 4f), Size(app, Look(app, large.Node)));
        Assert.Equal(
            [Shape(0, 0, 200, 2, LightColors.ColorNeutralBackground6, 1), Shape(0, 0, 100, 2, LightColors.ColorCompoundBrandBackground, 1)],
            Draw(app, Look(app, medium.Node))
        );
        Assert.Equal(
            [Shape(0, 0, 200, 4, LightColors.ColorNeutralBackground6, 2), Shape(0, 0, 50, 4, LightColors.ColorCompoundBrandBackground, 2)],
            Draw(app, Look(app, large.Node))
        );
    }

    /// <summary>
    /// The bar's width moves to a new value over 300 ms along CSS's ease, and is set at once when the new value is at or below
    /// 0.01, as Fluent v9's ZERO_THRESHOLD has it (useProgressBarStyles.styles.ts lines 13 to 15 and 61 to 65).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 200 wide of a progress bar at 0.5, settled.
    ///
    /// Steps:
    /// - Set 1; pump a frame, then 150 ms, and read the bar's width; settle and read it. Set 0.005, pump a frame, and read it.
    ///
    /// Expected:
    /// - Between 100 and 200 after 150 ms, with more than half the way gone (ease is past its middle at half the time); 200 when
    ///   settled; 1 one frame after 0.005.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressBar_NewValue_MovesOver300Ms_ButNotToZero()
    {
        Signal<double?> value = Signal.Create<double?>(0.5);
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(bar = Fluent.ProgressBar(value)).Width(200), Options(Light));
        _ = app.PumpAndSettle();

        value.Set(1);
        app.Pump(16 * Ms);
        app.Pump(150 * Ms);
        float midway = Draw(app, Look(app, bar.Node))[1].Width;
        _ = app.PumpAndSettle();
        float settled = Draw(app, Look(app, bar.Node))[1].Width;
        value.Set(0.005);
        app.Pump(16 * Ms);
        float reset = Draw(app, Look(app, bar.Node))[1].Width;

        Assert.InRange(midway, 150f, 199f);
        Assert.Equal(200f, settled);
        Assert.Equal(1f, reset, 0.01f);
    }

    /// <summary>
    /// A paused progress bar takes colorPaletteDarkOrangeBackground3 and one in error colorPaletteRedBackground3; an indeterminate one
    /// in either state stops and fills the whole track in that color, as WinUI's IndeterminatePaused and IndeterminateError states
    /// do (ProgressBar.xaml lines 113 to 149; the owner's decision of question 4, 2026-12-21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 200 wide: a paused bar at 0.5, a bar in error at 0.5, and an indeterminate paused one.
    ///
    /// Steps:
    /// - Settle; draw each bar's look; read the animations that run.
    ///
    /// Expected:
    /// - The bars at 0.5 draw the track and (0, 0, 100, 2) in dark orange and in red; the indeterminate one the track and (0, 0,
    ///   200, 2) in dark orange; no animation runs, since a paused indeterminate progress does not move.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressBar_PausedAndError_TakeTheirColors_AndStopWhileIndeterminate()
    {
        var bars = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        bars[0] = StateBar(0.5, ProgressState.Paused),
                        bars[1] = StateBar(0.5, ProgressState.Error),
                        bars[2] = StateBar(null, ProgressState.Paused)
                    )
                    .Width(200),
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = app.PumpAndSettle();

        Color track = LightColors.ColorNeutralBackground6;
        Assert.Equal(
            [Shape(0, 0, 200, 2, track, 1), Shape(0, 0, 100, 2, LightColors.ColorPaletteDarkOrangeBackground3, 1)],
            Draw(app, Look(app, bars[0].Node))
        );
        Assert.Equal(
            [Shape(0, 0, 200, 2, track, 1), Shape(0, 0, 100, 2, LightColors.ColorPaletteRedBackground3, 1)],
            Draw(app, Look(app, bars[1].Node))
        );
        Assert.Equal(
            [Shape(0, 0, 200, 2, track, 1), Shape(0, 0, 200, 2, LightColors.ColorPaletteDarkOrangeBackground3, 1)],
            Draw(app, Look(app, bars[2].Node))
        );
        Assert.Equal(0, app.Tree.MainWindow.Animations.Count);
    }

    /// <summary>
    /// An indeterminate progress bar slides a third of the track, in the brand's color under the fade of colorNeutralBackground6,
    /// from one third off its left to its right end in 3 seconds, clipped to the track (progressBarMotions.ts lines 9 to 16).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 300 wide of an indeterminate progress bar, one frame of 16 ms run.
    ///
    /// Steps:
    /// - Draw the look; pump 750 ms and draw it again.
    ///
    /// Expected:
    /// - Each draw is the track, a clip, the slide of 99 wide in colorCompoundBrandBackground, the same rectangle in a gradient,
    ///   and the clip's end. The slide moves 750 / 3,000 of 4 slide widths, 99, between the draws.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressBar_Indeterminate_SlidesAThirdOfTheTrack()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(bar = Fluent.ProgressBar(value)).Width(300), Options(Light));
        app.Pump(16 * Ms);

        List<Drawn> before = Draw(app, Look(app, bar.Node));
        app.Pump(750 * Ms);
        List<Drawn> after = Draw(app, Look(app, bar.Node));
        value.Set(0);
        _ = app.PumpAndSettle();

        Assert.Equal([CommandTag.Shape, CommandTag.PushState, CommandTag.Shape, CommandTag.Shape, CommandTag.Pop], before.ConvertAll(d => d.Tag));
        Assert.Equal((99f, LightColors.ColorCompoundBrandBackground, -1), (before[2].Width, before[2].Color, before[2].Brush));
        Assert.True(before[3].Brush >= 0);
        Assert.Equal(before[2].X + 99, after[2].X, 0.5f);
    }

    /// <summary>
    /// While the OS asks for less motion, an indeterminate progress bar shows the bar over the whole track at the opacity of Fluent
    /// v9's reduced-motion pulse at the stopped phase, 0.2 at phase 0 (useProgressBarStyles.styles.ts lines 75 to 78; the owner's
    /// decision of question 10, 2026-12-21), and asks for no frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, that asks for less motion, of a column 200 wide of an indeterminate progress bar.
    ///
    /// Steps:
    /// - Settle; draw the look; read the animations.
    ///
    /// Expected:
    /// - The track, a clip, an opacity group of 0.2, the bar (0, 0, 200, 2) in colorCompoundBrandBackground and its fade, and the
    ///   ends of the group and the clip; no animation runs.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressBar_ReducedMotion_PulsesStill()
    {
        Element bar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(bar = Fluent.ProgressBar(Signal.Create<double?>(null))).Width(200),
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = app.PumpAndSettle();

        List<Drawn> drawn = Draw(app, Look(app, bar.Node));

        Assert.Equal(
            [CommandTag.Shape, CommandTag.PushState, CommandTag.PushOpacity, CommandTag.Shape, CommandTag.Shape, CommandTag.Pop, CommandTag.Pop],
            drawn.ConvertAll(d => d.Tag)
        );
        Assert.Equal(0.2f, drawn[2].Alpha, 0.001f);
        Assert.Equal(Shape(0, 0, 200, 2, LightColors.ColorCompoundBrandBackground, 1), drawn[3]);
        Assert.Equal(0, app.Tree.MainWindow.Animations.Count);
    }

    /// <summary>
    /// A progress ring is a square of the size's width, 16 + 4 for each size from extra tiny (32 at medium), whose track is a circle
    /// of colorBrandStroke2Contrast and whose arc runs clockwise from the top for the value's share in colorBrandStroke1, the stroke
    /// 3 at medium and 2 at small (useSpinnerStyles.styles.ts lines 50 to 56 and 124 to 200).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium ring at 0.25 and a small ring at 0.5.
    ///
    /// Steps:
    /// - Settle; read each ring's size; draw each look.
    ///
    /// Expected:
    /// - 32 × 32 and 28 × 28; each draws two arcs: the track of 360° in colorBrandStroke2Contrast, then 90° and 180° in
    ///   colorBrandStroke1, strokes 3 and 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressRing_Value_DrawsItsShareOfTheCircle()
    {
        Element medium = default;
        Element small = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    medium = Fluent.ProgressRing(Signal.Create<double?>(0.25)),
                    small = Fluent.ProgressRing(Signal.Create<double?>(0.5), size: ProgressRingSize.Small)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal((32f, 32f), Size(app, Look(app, medium.Node)));
        Assert.Equal((28f, 28f), Size(app, Look(app, small.Node)));
        List<Drawn> one = Draw(app, Look(app, medium.Node));
        List<Drawn> two = Draw(app, Look(app, small.Node));
        Assert.Equal(
            [(LightColors.ColorBrandStroke2Contrast, 360f, 3f), (LightColors.ColorBrandStroke1, 90f, 3f)],
            one.ConvertAll(d => (d.Color, MathF.Round(d.Sweep / Radians), d.Width))
        );
        Assert.Equal(
            [(LightColors.ColorBrandStroke2Contrast, 360f, 2f), (LightColors.ColorBrandStroke1, 180f, 2f)],
            two.ConvertAll(d => (d.Color, MathF.Round(d.Sweep / Radians), d.Width))
        );
    }

    /// <summary>
    /// Every size of the progress ring has the width and the stroke of Fluent v9's Spinner (useSpinnerStyles.styles.ts): 16 to 44 in
    /// steps of 4, and a stroke of 2 up to small, 4 at huge, and 3 between.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a ring of the case's size at 0.5.
    ///
    /// Steps:
    /// - Settle; read the ring's size; draw its look.
    ///
    /// Expected:
    /// - The ring is as wide and as high as the case says, and both of its arcs have the case's stroke.
    /// </remarks>
    /// <param name="size">The ring's size.</param>
    /// <param name="width">Its width and height.</param>
    /// <param name="stroke">Its stroke's width.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ProgressRingSize.ExtraTiny, 16, 2)]
    [InlineData(ProgressRingSize.Tiny, 20, 2)]
    [InlineData(ProgressRingSize.ExtraSmall, 24, 2)]
    [InlineData(ProgressRingSize.Small, 28, 2)]
    [InlineData(ProgressRingSize.Medium, 32, 3)]
    [InlineData(ProgressRingSize.Large, 36, 3)]
    [InlineData(ProgressRingSize.ExtraLarge, 40, 3)]
    [InlineData(ProgressRingSize.Huge, 44, 4)]
    public async Task ProgressRing_EachSize_HasItsWidthAndStroke(ProgressRingSize size, float width, float stroke)
    {
        Element ring = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(ring = Fluent.ProgressRing(Signal.Create<double?>(0.5), size: size)),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle look = Look(app, ring.Node);
        Assert.Equal((width, width), Size(app, look));
        Assert.Equal([stroke, stroke], Draw(app, look).ConvertAll(d => d.Width));
    }

    /// <summary>
    /// An indeterminate progress ring draws Fluent v9's spinner: an arc of 30° at the start of a turn that opens to 255° at its
    /// middle along curveEasyEase; while the OS asks for less motion, the still tail is a whole circle in a conic gradient.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an indeterminate medium ring, one frame run; another that asks for less motion.
    ///
    /// Steps:
    /// - In the first, draw the look; pump 750 ms (half of a turn of 1.5 seconds) and draw it again. In the second, settle and draw it.
    ///
    /// Expected:
    /// - The first draw's arc is about 30° and the second's 255°, both colorBrandStroke1; the still one draws the track and a
    ///   circle of 360° in a gradient, turned by 0° at phase 0 (a turn of 0 writes no transform).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressRing_Indeterminate_OpensAndCloses_AndStandsStillUnderReducedMotion()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        Element ring = default;
        float start;
        float middle;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Row(ring = Fluent.ProgressRing(value)), Options(Light)))
        {
            app.Pump(16 * Ms);
            start = Draw(app, Look(app, ring.Node))[1].Sweep / Radians;
            app.Pump(750 * Ms);
            List<Drawn> drawn = Draw(app, Look(app, ring.Node));
            middle = drawn[1].Sweep / Radians;
            Assert.Equal(LightColors.ColorBrandStroke1, drawn[1].Color);
            value.Set(0);
            _ = app.PumpAndSettle();
        }

        await using HeadlessApp still = await HeadlessApp.StartAsync(
            () => Row(ring = Fluent.ProgressRing(Signal.Create<double?>(null))),
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = still.PumpAndSettle();
        List<Drawn> tail = Draw(still, Look(still, ring.Node));

        Assert.InRange(start, 30f, 35f);
        Assert.InRange(middle, 250f, 255.5f);
        Assert.Equal([CommandTag.Arc, CommandTag.Arc], tail.ConvertAll(d => d.Tag));
        Assert.True(tail[1].Brush >= 0);
        Assert.Equal(360f, MathF.Round(tail[1].Sweep / Radians));
    }

    /// <summary>
    /// A meter is a progress bar with no motion whose bar takes the region's color: the brand's in the optimum region,
    /// colorPaletteDarkOrangeBackground3 in the suboptimal one, and colorPaletteRedBackground3 in the poor one (the owner's decision
    /// of question 6, 2026-12-21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 200 wide of three meters from 0 to 100 with low 60, high 85, and optimum 0, at 40, 70,
    ///   and 90.
    ///
    /// Steps:
    /// - Settle; draw each meter's look.
    ///
    /// Expected:
    /// - The track, then bars 80, 140, and 180 wide in colorCompoundBrandBackground, dark orange, and red.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Meter_Region_TakesItsColor()
    {
        var meters = new Element[3];
        double[] values = [40, 70, 90];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < 3; i++)
                {
                    meters[i] = Fluent.Meter(
                        Signal.Create(values[i]),
                        new MeterOptions
                        {
                            Maximum = 100,
                            Low = 60,
                            High = 85,
                            Optimum = 0,
                        }
                    );
                }

                return Column(meters[0], meters[1], meters[2]).Width(200);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            [
                (80f, LightColors.ColorCompoundBrandBackground),
                (140f, LightColors.ColorPaletteDarkOrangeBackground3),
                (180f, LightColors.ColorPaletteRedBackground3),
            ],
            Array.ConvertAll(meters, m => (Draw(app, Look(app, m.Node))[1].Width, Draw(app, Look(app, m.Node))[1].Color))
        );
    }

    /// <summary>
    /// In high contrast the bar's track is CanvasText and its bar Highlight in every state, and the ring's track HighlightText and
    /// its arc Highlight (useProgressBarStyles.styles.ts and useSpinnerStyles.styles.ts, forced colors).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in a high-contrast theme of eight distinct colors: a column 200 wide of a bar at 0.5, a bar in error at 0.5,
    ///   and a ring at 0.5.
    ///
    /// Steps:
    /// - Settle; draw each look.
    ///
    /// Expected:
    /// - Both bars draw WindowText, then Highlight; the ring HighlightText, then Highlight.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_BarAndRing_TakeTheSystemColors()
    {
        var parts = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        parts[0] = Fluent.ProgressBar(Signal.Create<double?>(0.5)),
                        parts[1] = StateBar(0.5, ProgressState.Error),
                        parts[2] = Fluent.ProgressRing(Signal.Create<double?>(0.5))
                    )
                    .Width(200),
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();

        (Color, Color)[] colors = Array.ConvertAll(parts, p => Draw(app, Look(app, p.Node)) is var d ? (d[0].Color, d[1].Color) : default);
        Assert.Equal(
            [
                (DarkContrast.WindowText, DarkContrast.Highlight),
                (DarkContrast.WindowText, DarkContrast.Highlight),
                (DarkContrast.HighlightText, DarkContrast.Highlight),
            ],
            colors
        );
    }

    /// <summary>
    /// The info bar is Fluent v9's MessageBar: at least 36 high, 12 of padding at its start, the severity's background and border
    /// (colorNeutralBackground3 and colorNeutralStroke1 when informational; the status colors' Background1 and Border1 otherwise),
    /// the corners borderRadiusMedium, and the severity's icon at 20 in its color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column of four open info bars titled "T" with the message "M", one of each severity.
    ///
    /// Steps:
    /// - Settle; read each bar's panel row: its box, background, border, and corners; and its icon's box and color.
    ///
    /// Expected:
    /// - Each row at least 36 high, its first child (the icon's box) at x 13 (the border of 1 and the padding of 12) and 28 wide (20
    ///   and 8 after it); the backgrounds and
    ///   borders of informational, success, warning, and error in turn, the corners 4; the icons colorNeutralForeground3 and the
    ///   status foregrounds.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InfoBar_EachSeverity_TakesItsColors()
    {
        FluentColors c = LightColors;
        InfoSeverity[] severities = [InfoSeverity.Informational, InfoSeverity.Success, InfoSeverity.Warning, InfoSeverity.Error];
        var bars = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < 4; i++)
                {
                    bars[i] = Fluent.InfoBar(Signal.Create(true), new InfoBarContent("T") { Message = "M", Severity = severities[i] });
                }

                return Column(bars[0], bars[1], bars[2], bars[3]).Width(400).Gap(8);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        (Color Back, Color Border, Color Icon)[] expected =
        [
            (c.ColorNeutralBackground3, c.ColorNeutralStroke1, c.ColorNeutralForeground3),
            (c.ColorStatusSuccessBackground1, c.ColorStatusSuccessBorder1, c.ColorStatusSuccessForeground1),
            (c.ColorStatusWarningBackground1, c.ColorStatusWarningBorder1, c.ColorStatusWarningForeground3),
            (c.ColorStatusDangerBackground1, c.ColorStatusDangerBorder1, c.ColorStatusDangerForeground1),
        ];
        for (int i = 0; i < 4; i++)
        {
            NodeHandle row = Find(app, bars[i].Node, v => v.Background is not null);
            NodeVisual visual = VisualOf(app, row)!;
            NodeHandle icon = app.Tree.Nodes.GetRef(row).FirstChild;
            Rect iconBox = app.Tree.GetRect(icon);
            Assert.True(app.Tree.GetRect(row).Height >= 36);
            Assert.Equal((13f, 28f), (iconBox.X, iconBox.Width));
            Assert.Equal(
                ((Paint?)expected[i].Back, (Paint?)expected[i].Border, new CornerRadii(4), (Color?)expected[i].Icon),
                (visual.Background, visual.BorderPaint, visual.Radii, VisualOf(app, icon)!.Foreground)
            );
        }
    }

    /// <summary>
    /// An info bar that is too narrow for one line puts its message below its title and its action below the message (design §13.1,
    /// "InfoBar"), as Fluent v9's MessageBar goes from one line to more (useMessageBar.ts lines 22 to 26).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the case's width with an open info bar titled "Offline", with the message "Check the cable." and
    ///   an action, a box of 80 × 24.
    ///
    /// Steps:
    /// - Settle; read the boxes of the title, the message, the action, and the bar in the window.
    ///
    /// Expected:
    /// - 500 wide: the title and the message on one line, and the action beside them, across their middle.
    /// - 180 wide: the message starts at the title's start, below it; the action is below the message.
    /// - Every part is inside the bar in both.
    /// </remarks>
    /// <param name="width">The bar's width.</param>
    /// <param name="wraps">Whether the parts go below each other.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(500, false)]
    [InlineData(180, true)]
    public async Task InfoBar_TooNarrow_PutsTheMessageAndTheActionBelow(float width, bool wraps)
    {
        Element bar = default;
        Element action = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        bar = Fluent.InfoBar(
                            Signal.Create(true),
                            new InfoBarContent("Offline") { Message = "Check the cable.", Action = () => action = Box().Width(80).Height(24) }
                        )
                    )
                    .Width(width),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Rect panel = InWindow(app, Find(app, bar.Node, v => v.Background is not null));
        Rect title = InWindow(app, TextLeaf(app, bar.Node, "Offline"));
        Rect message = InWindow(app, TextLeaf(app, bar.Node, "Check the cable."));
        Rect button = InWindow(app, action.Node);
        Rect[] parts = [title, message, button];
        Assert.Equal(width, panel.Width);
        Assert.All(parts, part => Assert.True(part.X >= panel.X && part.X + part.Width <= panel.X + panel.Width));
        Assert.All(parts, part => Assert.True(part.Y >= panel.Y && part.Y + part.Height <= panel.Y + panel.Height));
        if (wraps)
        {
            Assert.Equal((title.X, title.Y + title.Height), (message.X, message.Y));
            Assert.True(button.Y >= message.Y + message.Height);
        }
        else
        {
            Assert.Equal(title.Y, message.Y);
            Assert.True(message.X >= title.X + title.Width);
            Assert.True(button.X >= message.X + message.Width);
            Assert.Equal(title.Y + (title.Height / 2), button.Y + (button.Height / 2));
        }
    }

    /// <summary>
    /// The toast of <see cref="Fluent.ToastHostOptions"/> is Fluent v9's Toast: 292 wide with a padding of 12 and a border of 1, on
    /// colorNeutralBackground1 with the corners borderRadiusMedium, 20 from the window's side and 16 from its bottom at the bottom
    /// end; it fades in and out. The close button is at the end of the title's row, before the action in the tree, so that the
    /// keyboard reaches it first, as Fluent v9's ToastTitle draws its action before the ToastFooter (the owner's decision of B1 of PR
    /// #1509, 2026-12-21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, whose root takes the options at the bottom end and the top start and makes the toast panel of each
    ///   for a title "T", a message "M", and an empty close button; the bottom end one has an action, a box of 40 × 20.
    ///
    /// Steps:
    /// - Settle; read each panel's box, the toast's box, background, and corners; read the options' motion and placement; read
    ///   the order of the action and the close button in the toast's tree, and their boxes.
    ///
    /// Expected:
    /// - The toasts are 292 wide, on colorNeutralBackground1 with corners 4; the bottom end one at (20, 16) with a margin of 16 below
    ///   it; the top start one at x 20 and 32 below that (16 of offset and 16 of margin above it); the motion is set, and the
    ///   placements are the ones asked for. The close button comes before the action in the tree; its box is the last child of the
    ///   title's row, the first child of the toast's text column, right of the title and above the action.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Toast_Panel_IsFluentV9sToast()
    {
        ToastHostOptions? bottom = null;
        ToastHostOptions? top = null;
        Element[] wraps = new Element[2];
        Element action = default;
        Element close = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                bottom = Fluent.ToastHostOptions();
                top = Fluent.ToastHostOptions(ToastPlacement.TopStart);
                wraps[0] = bottom.Panel!(
                    new ToastParts(
                        Elements.Text("T"),
                        Elements.Text("M"),
                        action = Box().Width(40).Height(20),
                        close = Box(Box()),
                        InfoSeverity.Success
                    )
                );
                wraps[1] = top.Panel!(new ToastParts(Elements.Text("T"), null, null, Box(Box()), InfoSeverity.Informational));
                return Column(wraps[0], wraps[1]).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle toast = app.Tree.Nodes.GetRef(wraps[0].Node).FirstChild;
        NodeHandle upper = app.Tree.Nodes.GetRef(wraps[1].Node).FirstChild;
        Rect wrap = app.Tree.GetRect(wraps[0].Node);
        Rect above = app.Tree.GetRect(wraps[1].Node);
        Assert.Equal((292f, 292f), (app.Tree.GetRect(toast).Width, app.Tree.GetRect(upper).Width));
        Assert.Equal((20f, 16f, 292f), (wrap.X, wrap.Y, wrap.Width));
        Assert.Equal((20f, wrap.Y + wrap.Height + 16 + 32), (above.X, above.Y));
        Assert.Equal(
            ((Paint?)LightColors.ColorNeutralBackground1, new CornerRadii(4)),
            (VisualOf(app, toast)!.Background, VisualOf(app, toast)!.Radii)
        );
        NodeHandle text = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(toast).FirstChild).NextSibling;
        NodeHandle head = app.Tree.Nodes.GetRef(text).FirstChild;
        NodeHandle closeBox = app.Tree.Nodes.GetRef(close.Node).Parent;
        Assert.Equal((head, closeBox), (app.Tree.Nodes.GetRef(closeBox).Parent, app.Tree.Nodes.GetRef(head).LastChild));
        Assert.True(Order(app, toast, close.Node) < Order(app, toast, action.Node));
        Assert.True(app.Tree.GetRect(closeBox).X > app.Tree.GetRect(app.Tree.Nodes.GetRef(head).FirstChild).X);
        Assert.NotNull(bottom!.Motion);
        Assert.Equal((ToastPlacement.BottomEnd, ToastPlacement.TopStart), (bottom.Placement, top!.Placement));
    }

    /// <summary>
    /// The Fluent teaching tip opens with the motion the app gave, and with the popover's motion when it gave none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of two closed teaching tips: one with a linear fade of 1 s, one with no motion given.
    ///
    /// Steps:
    /// - Open both; pump 30 frames of 1/60 s; read how much of each shows.
    ///
    /// Expected:
    /// - Half of the first shows (0.4 to 0.6); all of the second does, as the popover's motion is over.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TeachingTip_MotionOfTheApp_ReplacesThePopovers()
    {
        Signal<bool> open = Signal.Create(false);
        Element own = default;
        Element popover = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    Fluent.TeachingTip(
                        Box().Width(20).Height(20),
                        open,
                        () => own = Box().Width(40).Height(20),
                        new TeachingTipOptions { Motion = ShowMotion.Fade(TimeSpan.FromSeconds(1), Curve.Linear) }
                    ),
                    Fluent.TeachingTip(Box().Width(20).Height(20), open, () => popover = Box().Width(40).Height(20))
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        open.Set(true);
        for (int i = 0; i < 30; i++)
        {
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        (float Own, float Popover) shown = (Shown(own.Node), Shown(popover.Node));
        _ = app.PumpAndSettle();

        Assert.InRange(shown.Own, 0.4f, 0.6f);
        Assert.Equal(1f, shown.Popover);

        // How much of a node shows: the least presence from it up to the root.
        float Shown(NodeHandle node)
        {
            float least = 1;
            for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
            {
                least = Math.Min(least, VisualOf(app, at)?.Presence ?? 1);
            }

            return least;
        }
    }

    /// <summary>
    /// The Fluent teaching tip's surface is the teaching popover's: colorNeutralBackground1 with the corners borderRadiusXLarge and a
    /// padding of 16, at least 320 wide, with the close button 8 after the content (the owner's decision of question 2, 2026-12-21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 640 × 400 with a button that has a Fluent teaching tip of the text "Tip", open.
    ///
    /// Steps:
    /// - Settle; from the content's node, go up to the node with a background; read its box, corners, and background; read the
    ///   content's box in it.
    ///
    /// Expected:
    /// - The surface is at least 320 wide, on colorNeutralBackground1 with corners 8; the content starts 16 inside it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TeachingTip_Surface_IsTheTeachingPopover()
    {
        Signal<bool> open = Signal.Create(true);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(Fluent.TeachingTip(Fluent.Button(Elements.Text("Target"), static () => { }), open, () => content = Elements.Text("Tip")))
                    .Padding(40),
            Options(Light) with
            {
                Width = 640,
                Height = 400,
            }
        );
        _ = app.PumpAndSettle();

        NodeHandle surface = content.Node;
        float x = 0;
        float y = 0;
        while (VisualOf(app, surface)?.Background is null)
        {
            x += app.Tree.GetRect(surface).X;
            y += app.Tree.GetRect(surface).Y;
            surface = app.Tree.Nodes.GetRef(surface).Parent;
        }

        Assert.True(app.Tree.GetRect(surface).Width >= 320);
        Assert.Equal(
            ((Paint?)LightColors.ColorNeutralBackground1, new CornerRadii(8)),
            (VisualOf(app, surface)!.Background, VisualOf(app, surface)!.Radii)
        );
        Assert.Equal((17f, 17f), (x, y));
        open.Set(false);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The Fluent dialog presenter gives the progress dialog a Fluent progress bar: the track and the bar of
    /// <see cref="Fluent.ProgressBar"/>, indeterminate until the work reports.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, that asks for less motion and takes a dialog host; a progress dialog whose work waits for a task.
    ///
    /// Steps:
    /// - Settle; find the progress bar, draw its look. Report 0.4, settle, and draw it again. End the work and settle.
    ///
    /// Expected:
    /// - Indeterminate, the look draws the still pulse (a clip and an opacity group); after the report, the track in
    ///   colorNeutralBackground6 and a bar of 0.4 of its width in colorCompoundBrandBackground.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressDialog_Bar_IsTheFluentProgressBar()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        var finish = new TaskCompletionSource();
        IProgress<double?>? progress = null;
        Task task = host!.ProgressAsync("Copying", (reporter, _) =>
        {
            progress = reporter;
            return finish.Task;
        });
        _ = app.PumpAndSettle();
        Element bar = Assert.Single(app.FindByRole(SemanticsRole.ProgressBar));
        List<CommandTag> indeterminate = Draw(app, Look(app, bar.Node)).ConvertAll(d => d.Tag);
        progress!.Report(0.4);
        _ = app.PumpAndSettle();
        NodeHandle look = Look(app, bar.Node);
        List<Drawn> drawn = Draw(app, look);
        float width = app.Tree.GetRect(look).Width;
        finish.SetResult();
        _ = app.PumpAndSettle();
        await task;

        Assert.Contains(CommandTag.PushOpacity, indeterminate);
        Assert.Equal((LightColors.ColorNeutralBackground6, width), (drawn[0].Color, drawn[0].Width));
        Assert.Equal((LightColors.ColorCompoundBrandBackground, width * 0.4f), (drawn[1].Color, drawn[1].Width));
    }

    /// <summary>
    /// The info badge is Fluent v9's CounterBadge (the owner's decision of question 11, 2026-12-21): a count above the overflow
    /// count shows as that count and "+", 0 hides it unless asked, and its size is the height and the least width, with a padding
    /// across of 6 at medium (4 at small); a dot is 6 with no text; the brand's fill is colorBrandBackground and the corners are
    /// round.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row of badges: 120, 5, 0, 0 with ShowZero, 5 small, and a dot.
    ///
    /// Steps:
    /// - Settle; read each badge's box, its text, and the first one's fill and corners.
    ///
    /// Expected:
    /// - The texts "99+", "5", "0" (shown); the badge of 0 takes no room; the badges 20 high, the one of 5 20 wide, the one of
    ///   "99+" wider; the small one 16 × 16; the dot 6 × 6 with no child; the fill colorBrandBackground and corners of 10000.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InfoBadge_Count_ShowsAsCounterBadge()
    {
        var badges = new Element[6];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        badges[0] = Fluent.InfoBadge(Signal.Create(120)),
                        badges[1] = Fluent.InfoBadge(Signal.Create(5)),
                        badges[2] = Fluent.InfoBadge(Signal.Create(0)),
                        badges[3] = Fluent.InfoBadge(Signal.Create(0), new InfoBadgeOptions { ShowZero = true }),
                        badges[4] = Fluent.InfoBadge(Signal.Create(5), new InfoBadgeOptions { Size = InfoBadgeSize.Small }),
                        badges[5] = Fluent.InfoBadge(Signal.Create(5), new InfoBadgeOptions { Dot = true })
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(["99+", "5", "0"], new[] { badges[0], badges[1], badges[3] }.Select(b => TextOf(app, b.Node)).ToArray());
        Assert.Equal((0f, 0f), Size(app, badges[2].Node));
        Assert.Equal((20f, 20f), Size(app, badges[1].Node));
        Assert.True(app.Tree.GetRect(badges[0].Node).Width > 20);
        Assert.Equal((16f, 16f), Size(app, badges[4].Node));
        Assert.Equal((6f, 6f), Size(app, badges[5].Node));
        Assert.True(app.Tree.Nodes.GetRef(badges[5].Node).FirstChild.IsNone);
        Assert.Equal(
            ((Paint?)LightColors.ColorBrandBackground, new CornerRadii(10000)),
            (VisualOf(app, badges[0].Node)!.Background, VisualOf(app, badges[0].Node)!.Radii)
        );
    }

    /// <summary>
    /// The badge shows a count above <see cref="InfoBadgeOptions.OverflowCount"/> as that count and "+", and one that is not above it
    /// as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of three badges: 10 and 9 with the overflow count 9, and 120 with 999.
    ///
    /// Steps:
    /// - Settle; read the texts.
    ///
    /// Expected:
    /// - "9+", "9", and "120".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InfoBadge_OverflowCount_SaysWhereThePlusBegins()
    {
        var badges = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    badges[0] = Fluent.InfoBadge(Signal.Create(10), new InfoBadgeOptions { OverflowCount = 9 }),
                    badges[1] = Fluent.InfoBadge(Signal.Create(9), new InfoBadgeOptions { OverflowCount = 9 }),
                    badges[2] = Fluent.InfoBadge(Signal.Create(120), new InfoBadgeOptions { OverflowCount = 999 })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(["9+", "9", "120"], Array.ConvertAll(badges, b => TextOf(app, b.Node)));
    }

    /// <summary>
    /// A skeleton is a busy progress bar with no value to assistive technology, and its items are out of the tree (the owner's
    /// decision of question 12, 2026-12-21); a rectangle item is as wide as its parent and the size high with corners of 4, a circle
    /// the size across with round corners; the items share one clock, so that they move together, and it stops when they go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 200 wide that shows, while a signal is true, a skeleton of a circle of 32 and a rectangle
    ///   of 12; one frame run.
    ///
    /// Steps:
    /// - Read the skeleton's role, states, and range, and each item's box; read the animations that run; pump 1,500 ms and draw
    ///   both items. Set the signal false, settle, and read the animations.
    ///
    /// Expected:
    /// - ProgressBar, Busy, no range; the circle 32 × 32, the rectangle 200 × 12; one animation runs for both; each draw is the fill
    ///   in colorNeutralStencil1, a clip, the shimmer in a gradient near its middle (x 0 at half the time along ease-in-out, here
    ///   one frame past it) at the same share of each item's width (to the pixel), and the clip's end; no animation runs after the skeleton went.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Skeleton_IsABusyProgressBar_AndItsItemsShimmerTogether()
    {
        Signal<bool> shown = Signal.Create(true);
        Element skeleton = default;
        Element circle = default;
        Element line = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Show(shown, () =>
                            skeleton = Fluent.Skeleton(circle = Fluent.SkeletonItem(SkeletonShape.Circle, 32), line = Fluent.SkeletonItem(size: 12))
                        )
                    )
                    .Width(200),
            Options(Light)
        );
        app.Pump(16 * Ms);

        AccessibilityNodeInfo read = app.AccessibilityOf(skeleton);
        (float, float) circleSize = Size(app, circle.Node);
        (float, float) lineSize = Size(app, line.Node);
        int running = app.Tree.MainWindow.Animations.Count;
        app.Pump(1_500 * Ms);
        List<Drawn> round = Draw(app, circle.Node);
        List<Drawn> flat = Draw(app, line.Node);
        shown.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsRole.ProgressBar, true, null), (read.Role, (read.States & SemanticsStates.Busy) != 0, read.Range));
        Assert.Equal((32f, 32f), circleSize);
        Assert.Equal((200f, 12f), lineSize);
        Assert.Equal(1, running);
        Assert.All([round, flat], d => Assert.Equal((4, CommandTag.PushState, CommandTag.Pop), (d.Count, d[1].Tag, d[3].Tag)));
        Assert.Equal(Shape(0, 0, 32, 32, LightColors.ColorNeutralStencil1, 16), round[0]);
        Assert.Equal(Shape(0, 0, 200, 12, LightColors.ColorNeutralStencil1, 4), flat[0]);
        Assert.Equal(flat[2].X / 200 * 32, round[2].X, 1f);
        Assert.InRange(flat[2].X / 200, 0f, 0.05f);
        Assert.True(round[2].Brush >= 0 && flat[2].Brush >= 0);
        Assert.Equal(0, app.Tree.MainWindow.Animations.Count);
    }

    /// <summary>
    /// A skeleton whose ancestor is hidden asks for no frame, and its shared clock stops; shown again, it moves on (design §13.1,
    /// "Progress"; §5.0.4, "When it stops"; Issue #2506).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 200 wide holding a skeleton of one wave item of 12; one frame run.
    ///
    /// Steps:
    /// - Hide the column; pump 125 frames of 16 ms (2 s), counting those after which a frame is asked for; read the animations.
    /// - Show the column; pump 2 frames of 16 ms; read the animations.
    ///
    /// Expected:
    /// - While hidden: at most 1 frame asked for (the one that finds the item not drawn), and no animation. Shown again: 1 animation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Skeleton_UnderAHiddenAncestor_AsksForNoFrame()
    {
        Element column = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => column = Column(Fluent.Skeleton(Fluent.SkeletonItem(size: 12))).Width(200),
            Options(Light)
        );
        app.Pump(16 * Ms);
        UiTree tree = app.Tree;

        tree.SetStyle(column.Node, tree.Nodes.GetRef(column.Node).Layout.Style with { Hidden = true });
        int asked = 0;
        for (int i = 0; i < 125; i++)
        {
            app.Pump(16 * Ms);
            if (app.FramePending)
            {
                asked++;
            }
        }

        int hidden = tree.MainWindow.Animations.Count;
        tree.SetStyle(column.Node, tree.Nodes.GetRef(column.Node).Layout.Style with { Hidden = false });
        app.Pump(16 * Ms);
        app.Pump(16 * Ms);
        int shown = tree.MainWindow.Animations.Count;
        tree.SetStyle(column.Node, tree.Nodes.GetRef(column.Node).Layout.Style with { Hidden = true });
        app.Pump(16 * Ms);
        app.Pump(16 * Ms);

        Assert.InRange(asked, 0, 1);
        Assert.Equal((0, 1), (hidden, shown));
    }

    /// <summary>
    /// The pulse of a skeleton item fades its fill from 1 to 0.4 at the middle of its round of 1 second; while the OS asks for less
    /// motion, a wave item shows its fill alone and a pulse item its fill at 1, and no frame is asked for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a pulse item of 16, translucent, one frame run; another that asks for less motion, of a wave item
    ///   and a pulse item.
    ///
    /// Steps:
    /// - In the first, pump 500 ms and draw the item. In the second, settle, draw both, and read the animations.
    ///
    /// Expected:
    /// - An opacity group of 0.4 holding the fill in colorNeutralStencil1Alpha; the still wave and the still pulse are their fill
    ///   alone (an opacity of 1 writes no group); no animation runs.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SkeletonItem_PulseAndReducedMotion()
    {
        Signal<bool> shown = Signal.Create(true);
        Element pulse = default;
        List<Drawn> faded;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Column(
                        Show(shown, () =>
                            pulse = Fluent.SkeletonItem(SkeletonShape.Square, 16, SkeletonAnimation.Pulse, SkeletonAppearance.Translucent)
                        )
                    ),
                Options(Light)
            )
        )
        {
            app.Pump(16 * Ms);
            app.Pump(500 * Ms);
            faded = Draw(app, pulse.Node);
            shown.Set(false);
            _ = app.PumpAndSettle();
        }

        Element wave = default;
        await using HeadlessApp still = await HeadlessApp.StartAsync(
            () => Column(wave = Fluent.SkeletonItem(), pulse = Fluent.SkeletonItem(animation: SkeletonAnimation.Pulse)).Width(100),
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = still.PumpAndSettle();
        List<Drawn> stillWave = Draw(still, wave.Node);
        List<Drawn> stillPulse = Draw(still, pulse.Node);

        Assert.Equal([CommandTag.PushOpacity, CommandTag.FillRect, CommandTag.Pop], faded.ConvertAll(d => d.Tag));
        Assert.Equal((0.4f, LightColors.ColorNeutralStencil1Alpha), (MathF.Round(faded[0].Alpha, 2), faded[1].Color));
        Assert.Equal([Shape(0, 0, 100, 16, LightColors.ColorNeutralStencil1, 4)], stillWave);
        Assert.Equal([Shape(0, 0, 100, 16, LightColors.ColorNeutralStencil1, 4)], stillPulse);
        Assert.Equal(0, still.Tree.MainWindow.Animations.Count);
    }

    /// <summary>
    /// The frames of an indeterminate progress bar, an indeterminate progress ring, and a skeleton allocate nothing, and neither does
    /// a switch between the light and the dark theme with every part of this PR on the window (design §11.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app that asks for a theme from a signal, of an indeterminate bar, an indeterminate ring, a meter, two info bars, an
    ///   info badge, a skeleton of two items, and a box with an open teaching tip, whose tail is drawn; the light and the dark theme
    ///   made before; 200 frames of 16 ms of warm-up.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 1,000 runs of a frame of 16 ms. Then 100 runs that set the dark theme on an
    ///   even index and the light one on an odd index, each with a frame of 16 ms.
    ///
    /// Expected:
    /// - No allocation in either.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_FramesAndThemeSwitch_AllocateNothing()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> window = Signal.Create(light);
        Signal<bool> shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Column(
                        Show(shown, () =>
                            Column(
                                Fluent.ProgressBar(Signal.Create<double?>(null)),
                                Fluent.ProgressRing(Signal.Create<double?>(null)),
                                Fluent.Meter(Signal.Create(0.5)),
                                Fluent.InfoBar(Signal.Create(true), new InfoBarContent("T") { Message = "M" }),
                                Fluent.InfoBar(Signal.Create(true), new InfoBarContent("E") { Severity = InfoSeverity.Error }),
                                Fluent.InfoBadge(Signal.Create(7)),
                                Fluent.Skeleton(Fluent.SkeletonItem(SkeletonShape.Circle, 24), Fluent.SkeletonItem()),
                                Fluent.TeachingTip(Box().Width(40).Height(20), shown, static () => Elements.Text("Tip"))
                            )
                        )
                    )
                    .Width(300);
            },
            Options(Light)
        );
        for (int i = 0; i < 200; i++)
        {
            app.Pump(16 * Ms);
        }

        try
        {
            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => app.Pump(16 * Ms));
            _ = PerformanceAssert.DoesNotAllocate(100, index =>
            {
                window.Set((index & 1) == 0 ? dark : light);
                app.Pump(16 * Ms);
            });
        }
        finally
        {
            shown.Set(false);
            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// The status parts in each variant match their goldens: the progress bars at a value, paused, in error, and paused while
    /// indeterminate, large; the rings at values in four sizes and in error; the meters in their three regions; the info bars of the
    /// four severities, one with an action; the toast panels of each severity, one with an action; the info badges of each color
    /// and size, a dot and an overflow; and a skeleton of each shape and appearance.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 800 × 640 with WARP that asks for less motion, so that nothing moves: the parts above. The OS's appearance
    ///   is light, dark, or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Settle; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-status-light.png, fluent-status-dark.png, or fluent-status-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-status-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-status-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-status-high-contrast.png")]
    public async Task Status_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            StatusScene,
            Options(OsOf(variant)) with
            {
                Width = 800,
                Height = 640,
                ReduceMotion = true,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The teaching tip and the progress dialog match their goldens in the light and the high-contrast variant.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 × 400 with WARP that asks for less motion: a button with an open Fluent teaching tip of a title and a
    ///   text; or a progress dialog "Copying files" with the message "10 files", whose work has reported 0.4. The OS's appearance is
    ///   light or Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden; close the tip or end the work, and settle.
    ///
    /// Expected:
    /// - The frame matches the golden of its name.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="dialog">Whether the scene is the progress dialog, not the teaching tip.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-teaching-tip-light.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-teaching-tip-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-progress-dialog-light.png")]
    [InlineData(ThemeVariant.HighContrast, true, "fluent-progress-dialog-high-contrast.png")]
    public async Task TipAndProgressDialog_MatchTheirGoldens(ThemeVariant variant, bool dialog, string golden)
    {
        Signal<bool> open = Signal.Create(true);
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Column(
                        Fluent.TeachingTip(Fluent.Button(Elements.Text("Save"), static () => { }), dialog ? Signal.Create(false) : open, () =>
                            Column(Primitive.DialogTitle(Elements.Text("Try saving")), Elements.Text("Your work stays on the disk."))
                        )
                    )
                    .Padding(40);
            },
            Options(OsOf(variant)) with
            {
                Width = 640,
                Height = 400,
                ReduceMotion = true,
                Renderer = () => new WarpRenderer(),
            }
        );
        var finish = new TaskCompletionSource();
        Task? work = null;
        if (dialog)
        {
            work = host!.ProgressAsync(
                "Copying files",
                (progress, _) =>
                {
                    progress.Report(0.4);
                    return finish.Task;
                },
                new ProgressDialogOptions { Message = "10 files" }
            );
        }

        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
        open.Set(false);
        finish.SetResult();
        _ = app.PumpAndSettle();
        if (work is not null)
        {
            await work;
        }
    }

    // A Fluent progress bar of the value in the state.
    private static Element StateBar(double? value, ProgressState state) =>
        Fluent.ProgressBar(Signal.Create(value), new ProgressOptions { State = Signal.Create(state) });

    private static SystemAppearance OsOf(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    // The scene of the status goldens, in three columns.
    private static Element StatusScene()
    {
        Element Bars() =>
            Column(
                    Fluent.ProgressBar(Signal.Create<double?>(0.6)),
                    StateBar(0.6, ProgressState.Paused),
                    StateBar(0.6, ProgressState.Error),
                    StateBar(null, ProgressState.Paused),
                    Fluent.ProgressBar(Signal.Create<double?>(null)),
                    Fluent.ProgressBar(Signal.Create<double?>(0.3), thickness: ProgressBarThickness.Large),
                    Fluent.Meter(Signal.Create(0.3)),
                    Fluent.Meter(
                        Signal.Create(70.0),
                        new MeterOptions
                        {
                            Maximum = 100,
                            Low = 60,
                            High = 85,
                            Optimum = 0,
                        }
                    ),
                    Fluent.Meter(
                        Signal.Create(90.0),
                        new MeterOptions
                        {
                            Maximum = 100,
                            Low = 60,
                            High = 85,
                            Optimum = 0,
                        }
                    ),
                    Row(
                            Fluent.ProgressRing(Signal.Create<double?>(0.25), size: ProgressRingSize.Tiny),
                            Fluent.ProgressRing(Signal.Create<double?>(0.5), size: ProgressRingSize.Small),
                            Fluent.ProgressRing(Signal.Create<double?>(0.75)),
                            Fluent.ProgressRing(Signal.Create<double?>(0.75), new ProgressOptions { State = Signal.Create(ProgressState.Error) }),
                            Fluent.ProgressRing(Signal.Create<double?>(null), size: ProgressRingSize.Large)
                        )
                        .Gap(12)
                        .AlignItems(AlignItems.Center)
                )
                .Gap(12)
                .Width(240);

        Element InfoBars() =>
            Column(
                    Fluent.InfoBar(
                        Signal.Create(true),
                        new InfoBarContent("Saved")
                        {
                            Message = "All files are on the disk.",
                            Action = () => Fluent.Button(Elements.Text("Open"), static () => { }),
                        }
                    ),
                    Fluent.InfoBar(Signal.Create(true), new InfoBarContent("Done") { Message = "Copied.", Severity = InfoSeverity.Success }),
                    Fluent.InfoBar(Signal.Create(true), new InfoBarContent("Low space") { Message = "1 GB left.", Severity = InfoSeverity.Warning }),
                    Fluent.InfoBar(Signal.Create(true), new InfoBarContent("Offline") { Severity = InfoSeverity.Error })
                )
                .Gap(8)
                .Width(480);

        ToastHostOptions toast = Fluent.ToastHostOptions();
        Element ToastOf(string title, string? message, InfoSeverity severity, Element? action = null) =>
            toast.Panel!(new ToastParts(Elements.Text(title), message is null ? null : Elements.Text(message), action, Box(Box()), severity));

        Element Badges() =>
            Row(
                    Fluent.InfoBadge(Signal.Create(5)),
                    Fluent.InfoBadge(Signal.Create(120), new InfoBadgeOptions { Color = InfoBadgeColor.Danger }),
                    Fluent.InfoBadge(Signal.Create(42), new InfoBadgeOptions { Color = InfoBadgeColor.Important, Size = InfoBadgeSize.Large }),
                    Fluent.InfoBadge(Signal.Create(3), new InfoBadgeOptions { Color = InfoBadgeColor.Informative, Size = InfoBadgeSize.Small }),
                    Fluent.InfoBadge(Signal.Create(8), new InfoBadgeOptions { Size = InfoBadgeSize.ExtraLarge }),
                    Fluent.InfoBadge(Signal.Create(1), new InfoBadgeOptions { Dot = true, Color = InfoBadgeColor.Danger }),
                    Fluent.InfoBadge(Signal.Create(1), new InfoBadgeOptions { Size = InfoBadgeSize.ExtraSmall })
                )
                .Gap(8)
                .AlignItems(AlignItems.Center);

        Element Skeletons() =>
            Fluent.Skeleton(
                Row(
                        Fluent.SkeletonItem(SkeletonShape.Circle, 40),
                        Column(Fluent.SkeletonItem(size: 12), Fluent.SkeletonItem(size: 12, appearance: SkeletonAppearance.Translucent))
                            .Gap(8)
                            .Width(160),
                        Fluent.SkeletonItem(SkeletonShape.Square, 40, SkeletonAnimation.Pulse)
                    )
                    .Gap(12)
                    .AlignItems(AlignItems.Center)
            );

        return Row(
                Column(Bars(), Badges(), Skeletons()).Gap(20),
                Column(
                        InfoBars(),
                        ToastOf("Copied", "The link is on the clipboard.", InfoSeverity.Success),
                        ToastOf(
                            "Deleted",
                            "3 files were deleted.",
                            InfoSeverity.Informational,
                            Fluent.Button(Elements.Text("Undo"), static () => { })
                        )
                    )
                    .AlignItems(AlignItems.FlexStart)
            )
            .Padding(16)
            .Gap(24)
            .AlignItems(AlignItems.FlexStart);
    }

    private static Drawn Shape(float x, float y, float width, float height, Color color, float radius) =>
        new(CommandTag.Shape, x, y, width, height, color, -1, new CornerRadii(radius), 0, 0, 0);

    // The text leaf under a node that holds a text.
    private static NodeHandle TextLeaf(HeadlessApp app, NodeHandle node, string text)
    {
        if (app.Tree.Nodes.GetRef(node).Text is not null && TextOf(app, node) == text)
        {
            return node;
        }

        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            NodeHandle found = TextLeaf(app, child, text);
            if (!found.IsNone)
            {
                return found;
            }
        }

        return default;
    }

    // A node's box in the window.
    private static Rect InWindow(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Tree.GetRect(node);
        for (NodeHandle parent = app.Tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = app.Tree.Nodes.GetRef(parent).Parent)
        {
            Rect outer = app.Tree.GetRect(parent);
            box = new Rect(box.X + outer.X, box.Y + outer.Y, box.Width, box.Height);
        }

        return box;
    }

    // The node under a part that draws its look: the first with a draw function, depth first.
    // The node that draws the part's look: the primitive's root of a progress bar or ring has a draw function too, which only notes
    // that the part was drawn (MotionLoop, Issue #2506).
    private static NodeHandle Look(HeadlessApp app, NodeHandle node) =>
        Find(app, node, v => v.Draw is { } draw && draw.Method.Name != "NoteDrawn");

    private static NodeHandle Find(HeadlessApp app, NodeHandle node, Func<NodeVisual, bool> match)
    {
        if (app.Tree.Nodes.GetRef(node).Visual is { } visual && match(visual))
        {
            return node;
        }

        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            NodeHandle found = Find(app, child, match);
            if (!found.IsNone)
            {
                return found;
            }
        }

        return default;
    }

    // The place of a node in a depth-first walk from a root, or -1.
    private static int Order(HeadlessApp app, NodeHandle root, NodeHandle node)
    {
        int index = 0;
        return Walk(root);

        int Walk(NodeHandle at)
        {
            if (at == node)
            {
                return index;
            }

            index++;
            for (NodeHandle child = app.Tree.Nodes.GetRef(at).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (Walk(child) is var found and >= 0)
                {
                    return found;
                }
            }

            return -1;
        }
    }

    private static (float Width, float Height) Size(HeadlessApp app, NodeHandle node) =>
        (app.Tree.GetRect(node).Width, app.Tree.GetRect(node).Height);

    private static NodeVisual? VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual;

    // The text under a node, depth first.
    private static string TextOf(HeadlessApp app, NodeHandle node)
    {
        if (app.Tree.Nodes.GetRef(node).Text is { } text)
        {
            return text.Text.ToString();
        }

        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (TextOf(app, child) is { Length: > 0 } found)
            {
                return found;
            }
        }

        return string.Empty;
    }

    // What a node's draw function writes, in its own box.
    private static List<Drawn> Draw(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Tree.GetRect(node);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, node)!.Draw!(new DrawingContext(list, node), new Rect(0, 0, box.Width, box.Height));
        var drawn = new List<Drawn>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand rect = reader.ReadFillRect();
                    drawn.Add(new Drawn(tag, rect.X, rect.Y, rect.Width, rect.Height, rect.Color, -1, default, 0, 0, 0));
                    break;
                case CommandTag.Shape:
                    ShapeCommand shape = reader.ReadShape();
                    drawn.Add(new Drawn(tag, shape.X, shape.Y, shape.Width, shape.Height, shape.Fill, shape.FillBrush, shape.Radii, 0, 0, 0));
                    break;
                case CommandTag.Arc:
                    CurveCommand arc = reader.ReadCurve();
                    drawn.Add(new Drawn(tag, 0, 0, arc.Width, 0, arc.Color, arc.Brush, default, 0, arc.StartAngle, arc.SweepAngle));
                    break;
                case CommandTag.PushOpacity:
                    GroupCommand group = reader.ReadGroup();
                    drawn.Add(new Drawn(tag, group.X, group.Y, group.Width, group.Height, default, -1, default, group.Alpha, 0, 0));
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    drawn.Add(new Drawn(tag, 0, 0, 0, 0, default, -1, default, 0, 0, 0));
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    drawn.Add(new Drawn(tag, 0, 0, 0, 0, default, -1, default, 0, 0, 0));
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return drawn;
    }

    // A command a look drew: its box (an arc's stroke width in Width), color or gradient, corners, a group's opacity, and an arc's
    // angles in radians.
    private readonly record struct Drawn(
        CommandTag Tag,
        float X,
        float Y,
        float Width,
        float Height,
        Color Color,
        int Brush,
        CornerRadii Radii,
        float Alpha,
        float Start,
        float Sweep
    );
}
