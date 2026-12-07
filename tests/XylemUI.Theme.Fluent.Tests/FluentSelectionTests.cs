using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The selection group of row B2a in the Fluent theme (design §13.1, "選ぶ組", "テーマ"): the sizes and the shapes, the values that
// stay in Compact, the high-contrast overrides, the tick marks, the dial's size, the app's parts that the theme keeps, and the
// goldens. The expected values are those of Fluent v9 at microsoft/fluentui 1f59fc2 (react-checkbox's useCheckboxStyles.styles.ts,
// react-radio's useRadioStyles.styles.ts, react-slider's useSliderStyles.styles.ts, react-rating's useRatingItemStyles.styles.ts,
// and react-swatch-picker's useColorSwatchStyles.styles.ts), read through the theme's tokens.
public sealed class FluentSelectionTests
{
    // A color no theme uses, for the app's paints.
    private static readonly Color Red = Color.FromRgb(0xFF0000);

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
    /// A check box's box takes Fluent's size, corners, border, and colors for each value, and its height is the box with its
    /// margin; Compact changes none of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium square check box unchecked, a large one checked, and a circular one mixed, each of the
    ///   text "A"; once in Standard and once in Compact.
    ///
    /// Steps:
    /// - Pump; read each box's rectangle, corners, background, and border, and each check box's height.
    ///
    /// Expected:
    /// - Box 16, 20, and 16; corners 2 (borderRadiusSmall), 2, and 10,000 (borderRadiusCircular); borders
    ///   colorNeutralStrokeAccessible, colorCompoundBrandBackground, and colorCompoundBrandStroke; backgrounds transparent,
    ///   colorCompoundBrandBackground, and transparent; heights 32, 36, and 32; the same in Compact.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task Checkbox_EachSizeShapeAndValue_TakesFluentsBox(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        var boxes = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                return Column(
                    boxes[0] = Fluent.Checkbox(Elements.Text("A"), Signal.Create(false)),
                    boxes[1] = Fluent.Checkbox(Elements.Text("A"), Signal.Create(true), CheckboxSize.Large),
                    boxes[2] = Fluent.Checkbox(Elements.Text("A"), Signal.Create<bool?>(null), shape: CheckboxShape.Circular)
                );
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] marks = Array.ConvertAll(boxes, b => MarkBox(app, b));
        Assert.Equal([16f, 20f, 16f], Array.ConvertAll(marks, m => app.Tree.GetRect(m).Width));
        Assert.Equal([16f, 20f, 16f], Array.ConvertAll(marks, m => app.Tree.GetRect(m).Height));
        Assert.Equal([new CornerRadii(2), new CornerRadii(2), new CornerRadii(10_000)], Array.ConvertAll(marks, m => VisualOf(app, m).Radii));
        Assert.Equal(
            [(Paint?)c.ColorNeutralStrokeAccessible, c.ColorCompoundBrandBackground, c.ColorCompoundBrandStroke],
            Array.ConvertAll(marks, m => VisualOf(app, m).BorderPaint)
        );
        Assert.Equal(
            [(Paint?)c.ColorTransparentBackground, c.ColorCompoundBrandBackground, c.ColorTransparentBackground],
            Array.ConvertAll(marks, m => VisualOf(app, m).Background)
        );
        Assert.Equal([32f, 36f, 32f], Array.ConvertAll(boxes, b => app.Tree.GetRect(b.Node).Height));
    }

    /// <summary>
    /// The background and the border an app sets in <see cref="CheckStyle"/> win over the theme's hovered and pressed looks, which
    /// keep the rest (PR #1143's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of two check boxes: one on whose style sets the checked background red; one off whose style sets
    ///   the border red.
    ///
    /// Steps:
    /// - Pump; read each box's background, border, and hovered and pressed looks.
    ///
    /// Expected:
    /// - The first box red, its hovered and pressed looks without a background and with the theme's hovered and pressed borders;
    ///   the second box's border red, and its hovered look without a border.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckStyle_AppsPaints_WinOverTheThemesHover()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element on = default;
        Element off = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    on = Fluent.Checkbox(
                        Elements.Text("On"),
                        Signal.Create(true),
                        style: new CheckStyle { Checked = new PaintStyle { Background = Red } }
                    ),
                    off = Fluent.Checkbox(Elements.Text("Off"), Signal.Create(false), style: new CheckStyle { Border = Red })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeVisual first = VisualOf(app, MarkBox(app, on));
        NodeVisual second = VisualOf(app, MarkBox(app, off));

        Assert.Equal((Paint?)Red, first.Background);
        Assert.Null(first.States!.Hovered!.Value.Background);
        Assert.Null(first.States.Pressed!.Value.Background);
        Assert.Equal((Paint?)c.ColorCompoundBrandBackgroundHover, first.States.Hovered.Value.BorderPaint);
        Assert.Equal((Paint?)c.ColorCompoundBrandBackgroundPressed, first.States.Pressed.Value.BorderPaint);
        Assert.Equal((Paint?)Red, second.BorderPaint);
        Assert.Null(second.States!.Hovered!.Value.BorderPaint);
    }

    /// <summary>
    /// A radio's ring is a circle of 16 whose border follows the group's choice, and the disabled look of the box and of the ring
    /// takes the forced colors' GrayText in high contrast.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast of a radio group of "a" and "b" with "a" chosen, and a disabled check box.
    ///
    /// Steps:
    /// - Pump; read the rings' sizes and borders; choose "b"; pump; read them again; read the check box's disabled look.
    ///
    /// Expected:
    /// - Rings of 16 with corners of 10,000; borders Highlight and CanvasText, then CanvasText and Highlight; the disabled box's
    ///   border GrayText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Radio_FollowsTheChoice_AndHighContrastTakesTheForcedColors()
    {
        Signal<string?> chosen = Signal.Create<string?>("a");
        var radios = new Element[2];
        Element check = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Primitive.RadioGroup(chosen, () =>
                        Row(radios[0] = Fluent.Radio("a", Elements.Text("A")), radios[1] = Fluent.Radio("b", Elements.Text("B")))
                    ),
                    check = Fluent.Checkbox(Elements.Text("C"), Signal.Create(true)).Disabled(true)
                ),
            Options(new SystemAppearance(ColorScheme.Dark, true, null, Black))
        );
        _ = app.PumpAndSettle();
        NodeHandle[] rings = Array.ConvertAll(radios, r => MarkBox(app, r));
        Paint?[] before = Array.ConvertAll(rings, r => VisualOf(app, r).BorderPaint);
        chosen.Set("b");
        _ = app.PumpAndSettle();
        Paint?[] after = Array.ConvertAll(rings, r => VisualOf(app, r).BorderPaint);

        Assert.All(rings, r => Assert.Equal((16f, 16f), (app.Tree.GetRect(r).Width, app.Tree.GetRect(r).Height)));
        Assert.All(rings, r => Assert.Equal(new CornerRadii(10_000), VisualOf(app, r).Radii));
        Paint highlight = Black.Highlight;
        Paint text = Black.WindowText;
        Assert.Equal([(Paint?)highlight, text], before);
        Assert.Equal([(Paint?)text, highlight], after);
        Assert.Equal((Paint?)Black.GrayText, VisualOf(app, MarkBox(app, check)).States!.Disabled!.Value.BorderPaint);
    }

    /// <summary>
    /// A slider's track is 32 high (24 small) and at least 120 long, its thumb 20 (16); tick marks outside the rail make the track
    /// taller; a vertical slider is at least 120 high.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium slider, a small one, one with tick marks outside, and a vertical one.
    ///
    /// Steps:
    /// - Pump; read each track's and thumb's rectangles.
    ///
    /// Expected:
    /// - Tracks 120 by 32, 120 by 24, 120 by 36, and 32 by 120; thumbs 20, 16, 20, and 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Slider_EachSize_TakesFluentsTrackAndThumb()
    {
        var sliders = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        sliders[0] = Fluent.Slider(Signal.Create(50d)),
                        sliders[1] = Fluent.Slider(Signal.Create(50d), size: SliderSize.Small),
                        sliders[2] = Fluent.Slider(Signal.Create(50d), tickFrequency: 10, tickPlacement: TickPlacement.Outside),
                        sliders[3] = Fluent.Slider(Signal.Create(50d), new SliderOptions { Orientation = SemanticsOrientation.Vertical })
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Rect[] tracks = Array.ConvertAll(sliders, s => app.Tree.GetRect(First(app, s.Node)));
        Rect[] thumbs = Array.ConvertAll(sliders, s => app.Tree.GetRect(app.Tree.Nodes.GetRef(First(app, s.Node)).NextSibling));
        Assert.Equal([(120f, 32f), (120f, 24f), (120f, 36f), (32f, 120f)], Array.ConvertAll(tracks, t => (t.Width, t.Height)));
        Assert.Equal([20f, 16f, 20f, 20f], Array.ConvertAll(thumbs, t => t.Width));
    }

    /// <summary>
    /// The track draws the rail and the progress up to the value, and tick marks every tick frequency: none at 0, every k-th when
    /// closer than 20 (question 5 of PR #1047).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of three sliders 220 long at 50 of 0 to 100: no tick marks; inline ones every 10 (20 apart on a rail
    ///   of 200); inline ones every 5 (10 apart).
    ///
    /// Steps:
    /// - Pump; call each track's draw function on a display list; read the rectangles it fills.
    ///
    /// Expected:
    /// - The rail 200 by 4 at 10 in colorNeutralStrokeAccessible, the progress 100 long in colorCompoundBrandBackground; then no
    ///   tick, 9 ticks, and 9 ticks (every second of 19), each 1 wide in colorNeutralBackground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SliderTrack_DrawsTheValue_AndThinsCloseTicks()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var sliders = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        sliders[0] = Fluent.Slider(Signal.Create(50d)).Width(220),
                        sliders[1] = Fluent.Slider(Signal.Create(50d), tickFrequency: 10).Width(220),
                        sliders[2] = Fluent.Slider(Signal.Create(50d), tickFrequency: 5).Width(220)
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        int[] ticks = new int[3];
        for (int i = 0; i < sliders.Length; i++)
        {
            NodeHandle track = First(app, sliders[i].Node);
            Rect box = app.Tree.GetRect(track);
            var list = new DisplayList();
            list.Reset(1);
            VisualOf(app, track).Draw!(new DrawingContext(list, track), new Rect(0, 0, box.Width, box.Height));
            List<(float X, float Y, float Width, float Height, Color Color)> drawn = Filled(list);
            Assert.Equal((10f, 14f, 200f, 4f, c.ColorNeutralStrokeAccessible), drawn[0]);
            Assert.Equal((10f, 14f, 100f, 4f, c.ColorCompoundBrandBackground), drawn[1]);
            Assert.All(drawn.Skip(2), t => Assert.Equal((1f, c.ColorNeutralBackground1), (t.Width, t.Color)));
            ticks[i] = drawn.Count - 2;
        }

        Assert.Equal([0, 9, 9], ticks);
    }

    /// <summary>
    /// A drag of a slider, with a step or without (the default), its value tip shown, allocates nothing: the tip writes the number
    /// into its text node's buffer (design §13.1, "測ること" 1; PR #1143's review, required finding 1). The tip shows the value in
    /// the window's language.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in English, of a slider 220 long at 50 of 0 to 100 with the given step and the theme's value tip.
    ///
    /// Steps:
    /// - Press the thumb; move the pointer one pixel at a time to the rail's left end, to its right end, and back to the middle;
    ///   pump after each move. Then, under <c>PerformanceAssert.DoesNotAllocate</c>, 20 runs: move 5 pixels at a time from the
    ///   middle to the left end and back, pumping after each move. Read the value and the open popups; move to 75 pixels from
    ///   the rail's left end, pump, and read the tip's text; release; pump 600 ms.
    ///
    /// Expected:
    /// - 0 bytes in every window; the value 50 and one tip; the text at 37.5, which a step of 1 rounds to 38.
    /// </remarks>
    /// <param name="step">The slider's step: 0 for any value.</param>
    /// <param name="shown">The tip's text at 75 pixels.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0d, "37.5")]
    [InlineData(1d, "38")]
    public async Task SliderDrag_AllocatesNothing_AndTheTipShowsTheValue(double step, string shown)
    {
        var value = Signal.Create(50d);
        Element slider = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(slider = Fluent.Slider(value, new SliderOptions { Step = step }).Width(220)).AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Rect track = app.Frames.WindowBox(First(app, slider.Node));
        int left = (int)track.X + 10;
        int middle = left + 100;
        int y = (int)(track.Y + (track.Height / 2));

        app.Pointer.Move(middle, y);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        for (int x = middle; x >= left; x--)
        {
            app.Pointer.Move(x, y);
            _ = app.PumpAndSettle();
        }

        for (int x = left; x <= left + 200; x++)
        {
            app.Pointer.Move(x, y);
            _ = app.PumpAndSettle();
        }

        for (int x = left + 200; x >= middle; x--)
        {
            app.Pointer.Move(x, y);
            _ = app.PumpAndSettle();
        }

        _ = PerformanceAssert.DoesNotAllocate(20, _ =>
        {
            for (int x = middle; x >= left; x -= 5)
            {
                app.Pointer.Move(x, y);
                _ = app.PumpAndSettle();
            }

            for (int x = left; x <= middle; x += 5)
            {
                app.Pointer.Move(x, y);
                _ = app.PumpAndSettle();
            }
        });
        double end = value.Get();
        int tips = app.Popups.Count;
        app.Pointer.Move(left + 75, y);
        _ = app.PumpAndSettle();
        string? text = TextUnder(app, app.Popups[0].Node);
        app.Pointer.Up();
        app.Pump(TimeSpan.FromMilliseconds(600));
        _ = app.PumpAndSettle();

        Assert.Equal((50d, 1), (end, tips));
        Assert.Equal(shown, text);
    }

    /// <summary>
    /// The track, the thumb, and the value tip the app gives stay; the dial's face too; the theme's dial is 64 (48 small).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a slider whose options give a track of 300 by 10 and a thumb of 6, a medium dial, a small dial,
    ///   and a dial whose options give a face of 90.
    ///
    /// Steps:
    /// - Pump; read the slider's track and thumb, and the dials' sizes.
    ///
    /// Expected:
    /// - The track 300 by 10 and the thumb 6 wide; dials of 64, 48, and 90.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsParts_Stay_AndTheDialTakesItsSize()
    {
        Element slider = default;
        var dials = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        slider = Fluent.Slider(
                            Signal.Create(50d),
                            new SliderOptions { Track = () => Box().Width(300).Height(10), Thumb = _ => Box().Width(6).Height(6) }
                        ),
                        dials[0] = Fluent.Dial(Signal.Create(50d)),
                        dials[1] = Fluent.Dial(Signal.Create(50d), size: SliderSize.Small),
                        dials[2] = Fluent.Dial(Signal.Create(50d), new DialOptions { Face = () => Box().Width(90).Height(90) })
                    )
                    .AlignItems(AlignItems.FlexStart),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle track = First(app, slider.Node);
        Assert.Equal((300f, 10f), (app.Tree.GetRect(track).Width, app.Tree.GetRect(track).Height));
        Assert.Equal(6f, app.Tree.GetRect(app.Tree.Nodes.GetRef(track).NextSibling).Width);
        Assert.Equal([64f, 48f, 90f], Array.ConvertAll(dials, d => app.Tree.GetRect(d.Node).Width));
    }

    /// <summary>
    /// The swatches take Fluent's sizes and corners, their spacing its gap, the chosen one its two rings, and a color's name its
    /// hexadecimal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a color picker of red and a half-transparent green, small, circular, of small spacing, with red
    ///   chosen.
    ///
    /// Steps:
    /// - Pump; read the swatches' rectangles, corners, background, and checked look, and their names.
    ///
    /// Expected:
    /// - Swatches of 24 at 2 apart with corners of 10,000, filled with their colors; the checked look two rings of 1.5 in
    ///   colorBrandStroke1 and colorStrokeFocus1 (half of 3: Fluent's small swatch has the brand's ring of 2 over a ring that ends at 3); names "#FF0000" and "#00FF0080".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColorSwatchPicker_TakesFluentsSwatches()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Color red = Color.FromRgb(0xFF0000);
        var green = new Color(0, 255, 0, 128);
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    picker = Fluent.ColorSwatchPicker(
                        Signal.Create<Color?>(red),
                        [red, green],
                        size: SwatchSize.Small,
                        shape: SwatchShape.Circular,
                        spacing: SwatchSpacing.Small
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle first = First(app, picker.Node);
        NodeHandle second = app.Tree.Nodes.GetRef(first).NextSibling;
        Rect a = app.Tree.GetRect(first);
        Rect b = app.Tree.GetRect(second);
        Assert.Equal((24f, 24f, 2f), (a.Width, a.Height, b.X - a.X - a.Width));
        Assert.Equal(new CornerRadii(10_000), VisualOf(app, first).Radii);
        Assert.Equal([(Paint?)red, green], [VisualOf(app, first).Background, VisualOf(app, second).Background]);
        Assert.Equal(new InnerRing(c.ColorBrandStroke1, 1.5f, c.ColorStrokeFocus1), VisualOf(app, first).States!.Rare!.Checked!.Value.InnerRing);
        Assert.Equal(
            ["#FF0000", "#00FF0080"],
            [app.AccessibilityOf(new Element(app.Tree, first)).Name, app.AccessibilityOf(new Element(app.Tree, second)).Name]
        );
    }

    /// <summary>
    /// The value tip casts Fluent's two shadows of shadow8: a box of the tip's size casts the ambient one, and the tip the key one
    /// (PR #1143's question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 240 x 120, light, with WARP, of a slider 200 long at 50, 60 down the window.
    ///
    /// Steps:
    /// - Press the thumb; pump. Read the tip's box and its child's shadows, corners, and rectangles; compare the frame with the golden.
    ///
    /// Expected:
    /// - The box casts shadow8's ambient shadow and the child its key one, both with the corners borderRadiusMedium and the same
    ///   rectangle; the frame matches fluent-slider-tip-light.png.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueTip_CastsFluentsTwoShadows()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Element slider = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Box().Height(60), slider = Fluent.Slider(Signal.Create(50d)).Width(200)).Padding(20, 0),
            Options(Light) with
            {
                Width = 240,
                Height = 120,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Rect track = app.Frames.WindowBox(First(app, slider.Node));
        app.Pointer.Move((int)(track.X + (track.Width / 2)), (int)(track.Y + (track.Height / 2)));
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        NodeHandle wrap = app.Popups[0].Node;
        while (app.Tree.Nodes.GetRef(wrap).Visual?.Shadow is null)
        {
            wrap = First(app, wrap);
        }

        NodeHandle tip = First(app, wrap);
        NodeVisual outer = VisualOf(app, wrap);
        NodeVisual inner = VisualOf(app, tip);
        (Rect Outer, Rect Inner) rects = (app.Frames.WindowBox(wrap), app.Frames.WindowBox(tip));

        Assert.Equal((light.Shadows.Shadow8.Ambient, light.Shadows.Shadow8.Key), (outer.Shadow, inner.Shadow));
        Assert.Equal(new CornerRadii(light.Radii.BorderRadiusMedium), outer.Radii);
        Assert.Equal(outer.Radii, inner.Radii);
        Assert.Equal(rects.Outer, rects.Inner);
        await app.MatchesGoldenAsync("fluent-slider-tip-light.png");
        app.Pointer.Up();
        app.Pump(TimeSpan.FromMilliseconds(600));
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The seven parts match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 x 300 with WARP: check boxes unchecked, checked, mixed, circular, and disabled checked; a radio group
    ///   of three with the second chosen and the third disabled; a slider at 30 with inline tick marks every 10, a range slider of
    ///   20 to 70 with tick marks outside, and a small disabled slider; a rating of 3.5 of half steps, a brand rating of 2, and a
    ///   marigold one with no value; a color picker of five colors with the second chosen; two dials, one with tick marks. The OS's
    ///   appearance is light, dark, or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-selection-light.png, fluent-selection-dark.png, or fluent-selection-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-selection-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-selection-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-selection-high-contrast.png")]
    public async Task Selection_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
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
                        Row(
                            Fluent.Checkbox(Elements.Text("Off"), Signal.Create(false)),
                            Fluent.Checkbox(Elements.Text("On"), Signal.Create(true)),
                            Fluent.Checkbox(Elements.Text("Mixed"), Signal.Create<bool?>(null)),
                            Fluent.Checkbox(Elements.Text("Round"), Signal.Create(true), shape: CheckboxShape.Circular),
                            Fluent.Checkbox(Elements.Text("Disabled"), Signal.Create(true)).Disabled(true)
                        ),
                        Primitive.RadioGroup(Signal.Create<string?>("b"), () =>
                            Row(
                                Fluent.Radio("a", Elements.Text("Apple")),
                                Fluent.Radio("b", Elements.Text("Banana")),
                                Fluent.Radio("c", Elements.Text("Cherry"), enabled: false)
                            )
                        ),
                        Row(
                                Fluent.Slider(Signal.Create(30d), tickFrequency: 10).Width(180),
                                Fluent
                                    .Slider(Signal.Create(new SliderRange(20, 70)), tickFrequency: 10, tickPlacement: TickPlacement.Outside)
                                    .Width(180),
                                Fluent.Slider(Signal.Create(60d), size: SliderSize.Small).Width(160).Disabled(true)
                            )
                            .Gap(16)
                            .AlignItems(AlignItems.Center),
                        Row(
                                Fluent.Rating(Signal.Create<double?>(3.5), new RatingOptions { Step = 0.5 }),
                                Fluent.Rating(Signal.Create<double?>(2), size: RatingSize.Large, color: RatingColor.Brand),
                                Fluent.Rating(Signal.Create<double?>(null), size: RatingSize.Medium, color: RatingColor.Marigold),
                                Fluent.ColorSwatchPicker(
                                    Signal.Create<Color?>(Color.FromRgb(0x00A36C)),
                                    [
                                        Color.FromRgb(0xD13438),
                                        Color.FromRgb(0x00A36C),
                                        Color.FromRgb(0x0078D4),
                                        Color.FromRgb(0xFFB900),
                                        Color.FromRgb(0x8764B8),
                                    ]
                                ),
                                Fluent.Dial(Signal.Create(40d)),
                                Fluent.Dial(Signal.Create(75d), tickFrequency: 25, size: SliderSize.Small)
                            )
                            .Gap(16)
                            .AlignItems(AlignItems.Center)
                    )
                    .Padding(16)
                    .Gap(8),
            Options(os) with
            {
                Width = 760,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // A check box's or radio's box: the root's row, its place, then the box.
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

    private static NodeHandle MarkBox(HeadlessApp app, Element part) => First(app, First(app, First(app, part.Node)));

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    // The rectangles a draw function filled.
    private static List<(float X, float Y, float Width, float Height, Color Color)> Filled(DisplayList list)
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
}
