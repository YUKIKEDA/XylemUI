using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The annotated scroll bar of row B10 in the Fluent theme (design §13.1, "Theme.Fluent's look of the annotated scroll bar"). Unless a
// test says otherwise, a wrapped app of 300 × 200 with WARP at scale 1 holds a scroll view of 200 × 200 over a box 800 high and, at
// its right, the Fluent annotated bar, 200 high: its labels' column is 44 wide, so the track is at x 244 to 255, between arrows of
// 16 (y 0 to 15 and 184 to 199). The track is 168 long, a fifth of the content's 800 plus a little, and the thumb 42, at y 16 while
// the position is 0. The expected values are WinUI's at microsoft-ui-xaml 3f2cbed9 (controls/dev/AnnotatedScrollBar/), zed v1.25.3's
// for the marks, and Fluent v9's tokens, as the theme copies them.
public sealed class FluentAnnotatedScrollBarTests
{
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

    private static readonly FluentTheme LightTheme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);

    /// <summary>
    /// The thumb is the plain Fluent bar's expanded thumb, 6 in the track's middle, in the accent color
    /// (<c>colorCompoundBrandBackground</c>); it starts 3 past the arrow, which is 16 long.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light.
    ///
    /// Steps:
    /// - Read the row at y 30 across the track (x 244 to 255), and the column at x 249 from y 14, below the arrow's caret.
    ///
    /// Expected:
    /// - The pixels that differ from the track's at x 244 are x 247 to 252, all <c>colorCompoundBrandBackground</c>; the first row of
    ///   the column at x 249 that differs from the track's at x 244 is y 19.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Thumb_IsSixInTheAccent_PastAnArrowOfSixteen()
    {
        await using HeadlessApp app = await StartAsync(Light);
        Color[] pixels = app.Capture(out int width, out _);
        Color accent = LightTheme.Colors.ColorCompoundBrandBackground;
        var columns = new List<int>();
        for (int x = 245; x < 256; x++)
        {
            if (pixels[(30 * width) + x] != pixels[(30 * width) + 244])
            {
                columns.Add(x);
                Assert.Equal(accent, pixels[(30 * width) + x]);
            }
        }

        int top = 14;
        while (top < 200 && pixels[(top * width) + 249] == pixels[(top * width) + 244])
        {
            top++;
        }

        Assert.Equal([247, 248, 249, 250, 251, 252], columns);
        Assert.Equal(19, top);
    }

    /// <summary>
    /// The thumb takes Highlight in high contrast and the app's color when its style sets one; disabled, it takes the plain bar's
    /// <c>ControlStrongFillColorDisabled</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene three times: in Windows' black high-contrast theme; light with a style whose thumb is red; light and disabled.
    ///
    /// Steps:
    /// - Read the pixel at (249, 30).
    ///
    /// Expected:
    /// - #8EE3F0 (Highlight); red; #AAAAAA within 1 (#51000000 over the track's #F9F9F9).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Thumb_TakesHighlight_TheAppsColor_AndTheDisabledColor()
    {
        Color red = Color.FromRgb(0xFF0000);
        Color contrast;
        await using (HeadlessApp app = await StartAsync(new SystemAppearance(ColorScheme.Dark, true, null, Black)))
        {
            contrast = Pixel(app, 249, 30);
        }

        Color styled;
        await using (HeadlessApp app = await StartAsync(Light, Fluent.AnnotatedScrollBarOptions(style: new ScrollBarStyle { Thumb = red })))
        {
            styled = Pixel(app, 249, 30);
        }

        Color disabled;
        await using (HeadlessApp app = await StartAsync(Light, disabled: true))
        {
            disabled = Pixel(app, 249, 30);
        }

        Assert.Equal((Black.Highlight, red), (contrast, styled));
        Assert.InRange(disabled.R, 0xA9, 0xAB);
        Assert.Equal((disabled.R, disabled.R), (disabled.G, disabled.B));
    }

    /// <summary>
    /// The arrows draw their carets in WinUI's text colors: <c>TextFillColorPrimary</c> (#E4000000), <c>TextFillColorSecondary</c>
    /// (#9E000000) under the pointer, and <c>TextFillColorTertiary</c> (#72000000) pressed, over the track.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light, at the position 0.
    ///
    /// Steps:
    /// - Read the darkest channel in the upper arrow (x 244 to 255, y 0 to 15). Move the mouse onto it (249, 8); pump 100 ms; read
    ///   it again. Press; pump a frame; read it again; release.
    ///
    /// Expected:
    /// - At rest at most 0x30 (0xE4 of black over #F9F9F9 leaves 0x1C); hovered between 0x50 and 0x70 (0x5F); pressed between 0x80
    ///   and 0xA0 (0x8E); the position stays 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_TakeWinUIsTextColors()
    {
        var state = new ScrollState();
        await using HeadlessApp app = await StartAsync(Light, state: state);
        int rest = Darkest(app);
        app.Pointer.Move(249, 8);
        Frames(app, 100);
        int hovered = Darkest(app);
        app.Pointer.Down();
        app.Pump(16 * Ms);
        int pressed = Darkest(app);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.InRange(rest, 0, 0x30);
        Assert.InRange(hovered, 0x50, 0x70);
        Assert.InRange(pressed, 0x80, 0xA0);
        Assert.Equal(0f, state.Offset.Get().Y);
    }

    /// <summary>
    /// An arrow's part is the plain Fluent bar's: as wide as the track (12) across the bar, with the track's color behind its caret
    /// and the track's rounded end at the bar's end, and its caret drawn smaller (0.875 of 8) while it is pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light, at the position 0.
    ///
    /// Steps:
    /// - Read the upper arrow's cell (the bar's first child), the pixels at (244, 0), (249, 1), and (249, 100), and the
    ///   caret's area in the upper arrow inside its rounded end (x 245 to 254, y 4 to 15). Press the arrow at (249, 8); pump a frame;
    ///   read the area again; release.
    ///
    /// Expected:
    /// - The cell 12 × 16; (249, 1) the track's color, as at (249, 100), and (244, 0), outside the rounded end, not; the pressed
    ///   caret's area (each pixel's darkening of the track over a full pixel's, #72000000 pressed and #E4000000 at rest) between 0.65
    ///   and 0.87 of the area at rest, as 0.875 squared is 0.77.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrow_IsTwelveAcross_RoundedAtTheEnd_AndSmallerPressed()
    {
        Element bar = default;
        var state = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        ScrollView(Box().Height(800), state).Width(200).Height(200),
                        bar = Primitive.AnnotatedScrollBar(state, SemanticsOrientation.Vertical, Fluent.AnnotatedScrollBarOptions())
                    )
                    .Height(200),
            Options(Light) with
            {
                Width = 300,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Rect cell = app.Tree.GetRect(app.Tree.Nodes.GetRef(bar.Node).FirstChild);
        Color[] pixels = app.Capture(out int width, out _);
        Color track = pixels[(100 * width) + 249];
        (Color corner, Color behind) = (pixels[244], pixels[width + 249]);
        double rest = Caret(pixels, width, track, 0xE4);
        app.Pointer.Move(249, 8);
        app.Pump(16 * Ms);
        app.Pointer.Down();
        app.Pump(16 * Ms);
        double pressed = Caret(app.Capture(out _, out _), width, track, 0x72);
        app.Pointer.Up();
        app.Pointer.Move(100, 100);
        _ = app.PumpAndSettle();

        Assert.Equal((12f, 16f), (cell.Width, cell.Height));
        Assert.Equal(track, behind);
        Assert.NotEqual(track, corner);
        Assert.InRange(pressed / rest, 0.65, 0.87);
    }

    /// <summary>
    /// The arrows draw their carets dark in WinUI's dark text colors (<c>TextFillColorPrimary</c> #FFFFFF, <c>Secondary</c>
    /// #C5FFFFFF under the pointer, <c>Tertiary</c> #87FFFFFF pressed) and in high contrast in ButtonText, then Highlight under the
    /// pointer and pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, dark, and in Windows' black high-contrast theme, at the position 0.
    ///
    /// Steps:
    /// - Dark: read the brightest channel in the upper arrow (x 244 to 255, y 0 to 15); move the mouse onto it (249, 8); pump 100 ms;
    ///   read it again; press; pump a frame; read it again; release. High contrast: the same, reading whether a pixel in the arrow is
    ///   ButtonText (#FFFFFF) and whether one is Highlight (#8EE3F0).
    ///
    /// Expected:
    /// - Dark: at rest at least 0xF0 (#FFFFFF); hovered between 0xC0 and 0xDF (#C5FFFFFF over #2C2C2C is 0xCF); pressed between 0x90
    ///   and 0xAA (#87FFFFFF over #2C2C2C is 0x9C). High contrast: ButtonText at rest and no Highlight; Highlight under the pointer and
    ///   pressed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_TakeWinUIsDarkTextColors_AndTheHighContrastColors()
    {
        int rest;
        int hovered;
        int pressed;
        await using (HeadlessApp app = await StartAsync(Dark))
        {
            rest = Brightest(app);
            app.Pointer.Move(249, 8);
            Frames(app, 100);
            hovered = Brightest(app);
            app.Pointer.Down();
            app.Pump(16 * Ms);
            pressed = Brightest(app);
            app.Pointer.Up();
            _ = app.PumpAndSettle();
        }

        bool[] contrast = new bool[6];
        await using (HeadlessApp app = await StartAsync(new SystemAppearance(ColorScheme.Dark, true, null, Black)))
        {
            (contrast[0], contrast[1]) = (InArrow(app, Black.ButtonText), InArrow(app, Black.Highlight));
            app.Pointer.Move(249, 8);
            Frames(app, 100);
            (contrast[2], contrast[3]) = (InArrow(app, Black.ButtonText), InArrow(app, Black.Highlight));
            app.Pointer.Down();
            app.Pump(16 * Ms);
            (contrast[4], contrast[5]) = (InArrow(app, Black.ButtonText), InArrow(app, Black.Highlight));
            app.Pointer.Up();
            _ = app.PumpAndSettle();
        }

        Assert.InRange(rest, 0xF0, 0xFF);
        Assert.InRange(hovered, 0xC0, 0xDF);
        Assert.InRange(pressed, 0x90, 0xAA);
        Assert.Equal([true, false, false, true, false, true], contrast);
    }

    /// <summary>
    /// The marks are drawn as zed draws its markers: the kinds in columns share the track less a border of 1 at the content's side,
    /// rounded down, and the kind with no column spans the rest of the track and is 2 long; the named colors are Fluent v9's ghost
    /// badge's text colors, an app's own color wins, a kind with no look is not drawn, and in high contrast every mark is CanvasText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light, with the looks Danger in column 0, Success in column 1, Brand across the track, and a custom blue in
    ///   column 0; and marks of kind 0 at 600 to 700, kind 1 at 300 to 400, kind 2 at 200, kind 3 at 500 to 550, and kind 4, which
    ///   has no look, at 230 to 260. And the same in Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Read the row at y 150 (kind 0), the row at y 90 (kind 1), the rows 57 to 61 at x 250 (kind 2), the row at y 125 (kind 3),
    ///   and the row at y 67 (kind 4), across the track.
    ///
    /// Expected:
    /// - Light: kind 0 is <c>colorPaletteRedForeground3</c> at x 245 to 249 alone; kind 1 <c>colorPaletteGreenForeground3</c> at
    ///   x 250 to 254 alone; kind 2 <c>colorBrandForeground1</c> in 2 rows, 58 and 59, from x 245 to 255; kind 3 blue at x 245 to 249;
    ///   no mark at y 67. High contrast: kinds 0 and 3 white (CanvasText) at x 245 to 249.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Marks_TakeZedsColumns_AndTheNamedColors()
    {
        Color blue = Color.FromRgb(0x0000FF);
        FluentScrollMark[] looks =
        [
            new(ScrollMarkColor.Danger, 0),
            new(ScrollMarkColor.Success, 1),
            new(ScrollMarkColor.Brand),
            new(ScrollMarkColor.Neutral, 0, blue),
        ];
        AnnotatedScrollBarOptions options = Fluent.AnnotatedScrollBarOptions(marks: looks) with
        {
            Marks = Signal.Create<IReadOnlyList<ScrollMark>>([
                new(200, 200, 2),
                new(230, 260, 4),
                new(300, 400, 1),
                new(500, 550, 3),
                new(600, 700, 0),
            ]),
        };
        FluentColors c = LightTheme.Colors;
        await using (HeadlessApp app = await StartAsync(Light, options))
        {
            Color[] pixels = app.Capture(out int width, out _);
            Color track = pixels[(150 * width) + 244];
            Color At(int x, int y) => pixels[(y * width) + x];
            int[] Marked(int y, Color color) => [.. Enumerable.Range(244, 12).Where(x => At(x, y) == color)];
            int[] Rows(int x, Color color) => [.. Enumerable.Range(57, 5).Where(y => At(x, y) == color)];

            Assert.Equal([245, 246, 247, 248, 249], Marked(150, c.ColorPaletteRedForeground3));
            Assert.Equal([244, 250, 251, 252, 253, 254, 255], Marked(150, track));
            Assert.Equal([250, 251, 252, 253, 254], Marked(90, c.ColorPaletteGreenForeground3));
            Assert.Equal([58, 59], Rows(250, c.ColorBrandForeground1));
            Assert.Equal(Enumerable.Range(245, 11), Marked(58, c.ColorBrandForeground1));
            Assert.Equal([245, 246, 247, 248, 249], Marked(125, blue));
            Assert.Equal(Enumerable.Range(244, 12), Marked(67, track));
        }

        await using (HeadlessApp app = await StartAsync(new SystemAppearance(ColorScheme.Dark, true, null, Black), options))
        {
            Color[] pixels = app.Capture(out int width, out _);
            int[] Marked(int y) => [.. Enumerable.Range(244, 12).Where(x => pixels[(y * width) + x] == Black.WindowText)];

            Assert.Equal([245, 246, 247, 248, 249], Marked(150));
            Assert.Equal([245, 246, 247, 248, 249], Marked(125));
        }
    }

    /// <summary>
    /// The named colors not in the test above are Fluent v9's ghost badge's text colors too: Warning
    /// <c>colorPaletteYellowForeground2</c>, Informative <c>colorNeutralForeground3</c>, and Neutral <c>colorNeutralForeground1</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light, with the looks Warning in column 0, Informative in column 1, and Neutral across the track; and marks of
    ///   kind 0 at 600 to 700, kind 1 at 300 to 400, and kind 2 at 500.
    ///
    /// Steps:
    /// - Read the row at y 150 (kind 0), the row at y 90 (kind 1), and the rows 118 to 125 at x 250 (kind 2), across the track.
    ///
    /// Expected:
    /// - Kind 0 <c>colorPaletteYellowForeground2</c> at x 245 to 249; kind 1 <c>colorNeutralForeground3</c> at x 250 to 254; kind 2
    ///   <c>colorNeutralForeground1</c> in 2 rows, 121 and 122, from x 245 to 255.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Marks_TakeTheBadgesWarningInformativeAndNeutralColors()
    {
        FluentScrollMark[] looks = [new(ScrollMarkColor.Warning, 0), new(ScrollMarkColor.Informative, 1), new(ScrollMarkColor.Neutral)];
        AnnotatedScrollBarOptions options = Fluent.AnnotatedScrollBarOptions(marks: looks) with
        {
            Marks = Signal.Create<IReadOnlyList<ScrollMark>>([new(300, 400, 1), new(500, 500, 2), new(600, 700, 0)]),
        };
        FluentColors c = LightTheme.Colors;
        await using HeadlessApp app = await StartAsync(Light, options);
        Color[] pixels = app.Capture(out int width, out _);
        Color At(int x, int y) => pixels[(y * width) + x];
        int[] Marked(int y, Color color) => [.. Enumerable.Range(244, 12).Where(x => At(x, y) == color)];

        Assert.Equal([245, 246, 247, 248, 249], Marked(150, c.ColorPaletteYellowForeground2));
        Assert.Equal([250, 251, 252, 253, 254], Marked(90, c.ColorNeutralForeground3));
        Assert.Equal([121, 122], Enumerable.Range(118, 8).Where(y => At(250, y) == c.ColorNeutralForeground1));
        Assert.Equal(Enumerable.Range(245, 11), Marked(121, c.ColorNeutralForeground1));
    }

    /// <summary>
    /// A label is <c>body1</c> in <c>colorNeutralForeground1</c>, with 4 between it and a vertical track (at its right, at its
    /// left where the text runs right to left) and 4 below it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light, with one label "A" at 0, in "en-US" and in "ar".
    ///
    /// Steps:
    /// - Read the label's box (the cell's child) and its text's box and style.
    ///
    /// Expected:
    /// - The text at x 0 in en-US and 4 in ar, y 0, as high as body1's line, 20; the box 4 wider and 4 higher than the text; the size
    ///   14, the weight regular, the color <c>colorNeutralForeground1</c>.
    /// </remarks>
    /// <param name="locale">The locale the bar is made in.</param>
    /// <param name="textX">The text's x in the label's box.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en-US", 0f)]
    [InlineData("ar", 4f)]
    public async Task Label_IsBody1_FourFromTheTrack(string locale, float textX)
    {
        Element bar = default;
        AnnotatedScrollBarOptions options = Fluent.AnnotatedScrollBarOptions() with
        {
            Labels = Signal.Create<IReadOnlyList<ScrollLabel>>([new(0, "A")]),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Localization.Locale.Provide(Signal.Create(Locale.Parse(locale)), () =>
                    bar = Primitive.AnnotatedScrollBar(new ScrollState(), SemanticsOrientation.Vertical, options).Height(200)
                ),
            Options(Light) with
            {
                Width = 300,
                Height = 200,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle label = FirstLabel(app, bar.Node);
        NodeHandle text = app.Tree.Nodes.GetRef(label).FirstChild;
        Rect box = app.Tree.GetRect(label);
        Rect inner = app.Tree.GetRect(text);
        TextStyle style = app.Tree.TextStyleOf(text);
        FluentTextStyle body = LightTheme.Typography.Body1;

        Assert.Equal((textX, 0f, body.LineHeight), (inner.X, inner.Y, inner.Height));
        Assert.Equal((inner.Width + 4, inner.Height + 4), (box.Width, box.Height));
        Assert.Equal((body.FontSize, body.Weight), (style.Size, style.Font.Weight));
        Assert.Equal((Color?)LightTheme.Colors.ColorNeutralForeground1, app.Tree.Nodes.GetRef(label).Visual!.Foreground);
    }

    /// <summary>
    /// The ghost of the thumb is the thumb's shape, 6 in the track's middle, in <c>AccentFillColorDisabled</c>: #37000000 light and
    /// #28FFFFFF dark, over the track.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light and dark.
    ///
    /// Steps:
    /// - Move the mouse onto the track at (250, 120); pump a frame; read the row at y 130 across the track.
    ///
    /// Expected:
    /// - The pixels that differ from the track's at x 244 are x 247 to 252; light #C3C3C3 within 1 (#37000000 over #F9F9F9), dark
    ///   #4D4D4D within 1 (#28FFFFFF over #2C2C2C).
    /// </remarks>
    /// <param name="dark">Whether the theme is dark.</param>
    /// <param name="gray">The ghost's gray expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, 0xC3)]
    [InlineData(true, 0x4D)]
    public async Task Ghost_IsTheThumbsShape_InAccentFillColorDisabled(bool dark, int gray)
    {
        await using HeadlessApp app = await StartAsync(dark ? Dark : Light);
        app.Pointer.Move(250, 120);
        app.Pump(16 * Ms);
        Color[] pixels = app.Capture(out int width, out _);
        Color track = pixels[(130 * width) + 244];
        int[] columns = [.. Enumerable.Range(245, 11).Where(x => pixels[(130 * width) + x] != track)];
        Color ghost = pixels[(130 * width) + 249];
        app.Pointer.Move(100, 100);
        _ = app.PumpAndSettle();

        Assert.Equal([247, 248, 249, 250, 251, 252], columns);
        Assert.InRange(ghost.R, gray - 1, gray + 1);
        Assert.Equal((ghost.R, ghost.R), (ghost.G, ghost.B));
    }

    /// <summary>
    /// In high contrast the theme draws no ghost of the thumb: WinUI's is Window (<c>Common_themeresources_any.xaml</c> line 468),
    /// which shows nothing but would cover the marks under it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene in Windows' black high-contrast theme, with the look Danger in column 0 and a mark of it at 500 to 550 (y 121 to
    ///   131).
    ///
    /// Steps:
    /// - Move the mouse onto the track at (250, 126); pump a frame; read the rows at y 126 and y 140 across the track.
    ///
    /// Expected:
    /// - At y 126, the mark, in the only column (x 245 to 255), is CanvasText (#FFFFFF) and the border at x 244 Window (#000000); at
    ///   y 140, the whole track is Window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ghost_IsNotDrawn_InHighContrast()
    {
        AnnotatedScrollBarOptions options = Fluent.AnnotatedScrollBarOptions(marks: [new(ScrollMarkColor.Danger, 0)]) with
        {
            Marks = Signal.Create<IReadOnlyList<ScrollMark>>([new(500, 550, 0)]),
        };
        await using HeadlessApp app = await StartAsync(new SystemAppearance(ColorScheme.Dark, true, null, Black), options);
        app.Pointer.Move(250, 126);
        app.Pump(16 * Ms);
        Color[] pixels = app.Capture(out int width, out _);
        int[] Marked(int y, Color color) => [.. Enumerable.Range(244, 12).Where(x => pixels[(y * width) + x] == color)];
        app.Pointer.Move(100, 100);
        _ = app.PumpAndSettle();

        Assert.Equal(Enumerable.Range(245, 11), Marked(126, Black.WindowText));
        Assert.Equal([244], Marked(126, Black.Window));
        Assert.Equal(Enumerable.Range(244, 12), Marked(140, Black.Window));
    }

    /// <summary>
    /// The detail label is Fluent's tooltip around the app's content, at most 360 wide and at least 40 high with the content in the
    /// middle, in <c>body1Strong</c> on <c>colorNeutralBackground1</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene, light, in a window 480 wide, whose detail makes a box of 500 × 10 around a text.
    ///
    /// Steps:
    /// - Move the mouse onto the track at (250, 120); settle; read the frame around the content (its parent), its background, and
    ///   the text's style.
    ///
    /// Expected:
    /// - The frame 360 × 40; the content at y 14, the middle of the frame's room inside the border and the padding (y 5 to 33);
    ///   the size 14 and the weight semibold; the background <c>colorNeutralBackground1</c>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Detail_IsFluentsTooltip_360AtMost_40AtLeast()
    {
        Element content = default;
        Element text = default;
        AnnotatedScrollBarOptions options = Fluent.AnnotatedScrollBarOptions(detail: _ =>
            content = Box(text = Elements.Text("Heading")).Width(500).Height(10)
        );
        await using HeadlessApp app = await StartAsync(Light, options, width: 480);
        app.Pointer.Move(250, 120);
        app.Pump(16 * Ms);
        _ = app.PumpAndSettle();
        NodeHandle frame = app.Tree.Nodes.GetRef(content.Node).Parent;
        Rect box = app.Tree.GetRect(frame);
        Rect inner = app.Tree.GetRect(content.Node);
        TextStyle style = app.Tree.TextStyleOf(text.Node);
        Paint? background = app.Tree.Nodes.GetRef(frame).Visual!.Background;
        FluentTextStyle strong = LightTheme.Typography.Body1Strong;
        app.Pointer.Move(100, 100);
        _ = app.PumpAndSettle();

        Assert.Equal((360f, 40f), (box.Width, box.Height));
        Assert.Equal(14f, inner.Y);
        Assert.Equal((strong.FontSize, strong.Weight), (style.Size, style.Font.Weight));
        Assert.Equal((Paint?)LightTheme.Colors.ColorNeutralBackground1, background);
    }

    /// <summary>
    /// A look of a mark rejects a negative column and a color outside its enum.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a look with the column −1, and one with the color 6, by the constructor and by <c>with</c>.
    ///
    /// Expected:
    /// - Each throws ArgumentOutOfRangeException.
    /// </remarks>
    [Fact]
    public void FluentScrollMark_RejectsANegativeColumn_AndAnUnknownColor()
    {
        var look = new FluentScrollMark(ScrollMarkColor.Brand);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new FluentScrollMark(ScrollMarkColor.Brand, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new FluentScrollMark((ScrollMarkColor)6));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => look with { Column = -1 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => look with { Color = (ScrollMarkColor)6 });
    }

    /// <summary>
    /// The Fluent annotated bars match their goldens in each variant: vertical, under the pointer with the ghost and the detail
    /// label, right to left, horizontal, and disabled (design §13.1, "Theme.Fluent's look of the annotated scroll bar", 8).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 × 300 with WARP: a row of four scroll views of 100 × 200 over a box 800 high, each with an annotated
    ///   bar at its side, the third made in "ar" (the bar at the view's left, its labels at the track's right), the fourth disabled;
    ///   and below them a scroll view of 400 × 40 over a box 1,600 wide with a horizontal bar. Each bar has the labels "A" at 0,
    ///   "B" at 300, and "C" at 600 (500 and 1,000 for the horizontal one), the marks Danger in column 0 at 100 to 200, Success in
    ///   column 1 at 400 to 450, and Brand across at 700, and a detail that writes the position. The OS's appearance is light, dark,
    ///   or Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Move the mouse onto the second bar's track at y 150; pump 100 ms; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-annotated-scrollbar-light.png, fluent-annotated-scrollbar-dark.png, or
    ///   fluent-annotated-scrollbar-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-annotated-scrollbar-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-annotated-scrollbar-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-annotated-scrollbar-high-contrast.png")]
    public async Task AnnotatedScrollBar_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        FluentScrollMark[] looks = [new(ScrollMarkColor.Danger, 0), new(ScrollMarkColor.Success, 1), new(ScrollMarkColor.Brand)];
        AnnotatedScrollBarOptions Made(double scale) =>
            Fluent.AnnotatedScrollBarOptions(marks: looks, detail: at => Elements.Text(() => $"Position {at.Get():0}")) with
            {
                Labels = Signal.Create<IReadOnlyList<ScrollLabel>>([new(0, "A"), new(300 * scale, "B"), new(600 * scale, "C")]),
                Marks = Signal.Create<IReadOnlyList<ScrollMark>>([
                    new(100 * scale, 200 * scale, 0),
                    new(400 * scale, 450 * scale, 1),
                    new(700 * scale, 700 * scale, 2),
                ]),
            };

        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element Vertical(bool disabled)
                {
                    var state = new ScrollState();
                    return Row(
                            ScrollView(Box().Height(800), state).Width(100).Height(200).Border(1, Color.FromRgb(0x808080)),
                            Primitive.AnnotatedScrollBar(state, SemanticsOrientation.Vertical, Made(1))
                        )
                        .Height(200)
                        .Disabled(disabled);
                }

                Element rtl = Localization.Locale.Provide(Signal.Create(Locale.Parse("ar")), () =>
                {
                    var state = new ScrollState();
                    return Row(
                            Primitive.AnnotatedScrollBar(state, SemanticsOrientation.Vertical, Made(1)),
                            ScrollView(Box().Height(800), state).Width(100).Height(200).Border(1, Color.FromRgb(0x808080))
                        )
                        .Height(200);
                });
                var across = new ScrollState();
                Element horizontal = Column(
                        ScrollView(Box().Width(1_600).Height(40), across)
                            .Overflow(Overflow.Scroll, Overflow.Visible)
                            .Width(400)
                            .Height(40)
                            .Border(1, Color.FromRgb(0x808080)),
                        Primitive.AnnotatedScrollBar(across, SemanticsOrientation.Horizontal, Made(2))
                    )
                    .Width(400);
                return Column(Row(Vertical(false), Vertical(false), rtl, Vertical(true)).Gap(4), horizontal).Padding(4).Gap(4);
            },
            Options(os) with
            {
                Width = 640,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(4 + 156 + 4 + 149, 150);
        Frames(app, 100);

        await app.MatchesGoldenAsync(golden);
        app.Pointer.Move(1, 1);
        _ = app.PumpAndSettle();
    }

    // A wrapped app with WARP, 300 wide unless it says: a scroll view 200 × 200 over a box 800 high and, at its right, a Fluent
    // annotated bar.
    private static async Task<HeadlessApp> StartAsync(
        SystemAppearance os,
        AnnotatedScrollBarOptions? options = null,
        bool disabled = false,
        ScrollState? state = null,
        int width = 300
    )
    {
        state ??= new ScrollState();
        AnnotatedScrollBarOptions made = options ?? Fluent.AnnotatedScrollBarOptions();
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        ScrollView(Box().Height(800), state).Width(200).Height(200),
                        Primitive.AnnotatedScrollBar(state, SemanticsOrientation.Vertical, made)
                    )
                    .Height(200)
                    .Disabled(disabled),
            Options(os) with
            {
                Width = width,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        return app;
    }

    // Pumps frames of 16 ms over a time, as a window's frames run.
    private static void Frames(HeadlessApp app, int milliseconds)
    {
        for (int ms = 0; ms < milliseconds; ms += 16)
        {
            app.Pump(Math.Min(16, milliseconds - ms) * Ms);
        }
    }

    private static Color Pixel(HeadlessApp app, int x, int y)
    {
        Color[] pixels = app.Capture(out int width, out _);
        return pixels[(y * width) + x];
    }

    // The darkest channel in the upper arrow (x 244 to 255, y 0 to 15).
    private static int Darkest(HeadlessApp app)
    {
        Color[] pixels = app.Capture(out int width, out _);
        int darkest = 0xFF;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 244; x < 256; x++)
            {
                Color pixel = pixels[(y * width) + x];
                darkest = Math.Min(darkest, Math.Min(pixel.R, Math.Min(pixel.G, pixel.B)));
            }
        }

        return darkest;
    }

    // The brightest channel in the upper arrow (x 244 to 255, y 0 to 15).
    private static int Brightest(HeadlessApp app)
    {
        Color[] pixels = app.Capture(out int width, out _);
        int brightest = 0;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 244; x < 256; x++)
            {
                Color pixel = pixels[(y * width) + x];
                brightest = Math.Max(brightest, Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)));
            }
        }

        return brightest;
    }

    // Whether a pixel in the upper arrow (x 244 to 255, y 0 to 15) is the color.
    private static bool InArrow(HeadlessApp app, Color color)
    {
        Color[] pixels = app.Capture(out int width, out _);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 244; x < 256; x++)
            {
                if (pixels[(y * width) + x] == color)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The caret's area in pixels in the upper arrow, inside its rounded end (x 245 to 254, y 4 to 15): each pixel's darkening of the
    // track's red, over the darkening a full pixel of the caret's black of that alpha makes.
    private static double Caret(Color[] pixels, int width, Color track, int alpha)
    {
        double full = track.R * alpha / 255.0;
        double area = 0;
        for (int y = 4; y < 16; y++)
        {
            for (int x = 245; x < 255; x++)
            {
                area += (track.R - pixels[(y * width) + x].R) / full;
            }
        }

        return area;
    }

    // The first label's box: in the bar's middle (its second child, after the upper arrow's cell), the labels' column comes first,
    // and holds a cell for each label, whose child is the theme's label.
    private static NodeHandle FirstLabel(HeadlessApp app, NodeHandle bar)
    {
        NodeHandle middle = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(bar).FirstChild).NextSibling;
        NodeHandle column = app.Tree.Nodes.GetRef(middle).FirstChild;
        NodeHandle cell = app.Tree.Nodes.GetRef(column).FirstChild;
        return app.Tree.Nodes.GetRef(cell).FirstChild;
    }
}
