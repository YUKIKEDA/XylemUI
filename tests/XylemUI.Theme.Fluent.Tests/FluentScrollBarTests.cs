using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The scroll bar of row B10 in the Fluent theme (design §13.1, "The scroll group"): the thumb's widths in pixels, its motion, the
// high-contrast colors, the app's colors, and the goldens of the three states. The expected values are WinUI's at
// microsoft-ui-xaml 3f2cbed9 (controls/dev/CommonStyles/ScrollBar_themeresources.xaml), as the theme copies them.
public sealed class FluentScrollBarTests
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

    /// <summary>
    /// Thin, the thumb is a line of 2 pixels 3 from the bar's outer edge; expanded, it is 6 in the bar's middle (WinUI's thumb box
    /// of 8 moved 2 outward, grown to 12, each less its stroke of 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 200 x 200 with WARP, light, at scale 1: a scroll view 200 x 200 over a box 800 high, with the Fluent bars
    ///   that hide.
    ///
    /// Steps:
    /// - Move the mouse over the content; pump 100 ms; read the row at y 50 across the bar (x 188 to 199), and the pixels that
    ///   differ from the bar's first column. Move the mouse onto the bar; pump 1 s; read the row again.
    ///
    /// Expected:
    /// - Thin: x 195 and 196. Expanded: x 191 to 196.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Thumb_IsTwoPixelsThin_AndSixExpanded()
    {
        await using HeadlessApp app = await StartBarAsync(Light);
        app.Pointer.Move(100, 50);
        Frames(app, 100);
        int[] thin = ThumbColumns(app, 50);

        app.Pointer.Move(194, 50);
        Frames(app, 1_000);
        int[] expanded = ThumbColumns(app, 50);
        _ = app.PumpAndSettle();

        Assert.Equal([195, 196], thin);
        Assert.Equal([191, 192, 193, 194, 195, 196], expanded);
    }

    /// <summary>
    /// The thumb grows along WinUI's curve over 167 ms; when the OS asks for less motion, it is 6 in the first frame after the bar
    /// expands (decision A2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of <see cref="Thumb_IsTwoPixelsThin_AndSixExpanded"/>, once with motion and once with ReduceMotion.
    ///
    /// Steps:
    /// - Move the mouse over the content, then onto the bar; pump 400 ms, the expand delay, then one frame of 16 ms; count the
    ///   thumb's columns at y 50. Pump 200 ms more; count again.
    ///
    /// Expected:
    /// - With motion: more than 2 and fewer than 6, then 6. With less motion: 6, then 6.
    /// </remarks>
    /// <param name="reduceMotion">Whether the OS asks for less motion.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expand_Animates_UnlessTheOsAsksForLessMotion(bool reduceMotion)
    {
        await using HeadlessApp app = await StartBarAsync(Light, reduceMotion);
        app.Pointer.Move(100, 50);
        Frames(app, 100);
        app.Pointer.Move(194, 50);
        Frames(app, 400);
        Frames(app, 32);
        int early = ThumbColumns(app, 50).Length;
        Frames(app, 200);
        int late = ThumbColumns(app, 50).Length;
        _ = app.PumpAndSettle();

        if (reduceMotion)
        {
            Assert.Equal((6, 6), (early, late));
        }
        else
        {
            Assert.InRange(early, 3, 5);
            Assert.Equal(6, late);
        }
    }

    /// <summary>
    /// The frames that show, expand, contract, and hide the Fluent bar, with their animations, allocate nothing (design §13.1, "The
    /// scroll group", "Measures" 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of <see cref="Thumb_IsTwoPixelsThin_AndSixExpanded"/>, after one round of the steps.
    ///
    /// Steps:
    /// - Ten times: move the mouse over the content and pump frames for 100 ms (thin); onto the bar for 1 s (expanded); back over
    ///   the content for 2.7 s (thin after 0.5 s, hidden after 2 s more).
    ///
    /// Expected:
    /// - 0 bytes allocated.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StateFrames_AllocateNothing()
    {
        await using HeadlessApp app = await StartBarAsync(Light);
        void Round()
        {
            app.Pointer.Move(100, 50);
            Frames(app, 100);
            app.Pointer.Move(194, 50);
            Frames(app, 1_000);
            app.Pointer.Move(100, 60);
            Frames(app, 2_700);
        }

        Round();
        _ = PerformanceAssert.DoesNotAllocate(10, _ => Round());
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// In high contrast the thumb is ButtonText, Highlight under the pointer, and the expanded track is Window; a color the app sets
    /// wins over the theme's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app of <see cref="Thumb_IsTwoPixelsThin_AndSixExpanded"/> in Windows' black high-contrast theme; and one, light, whose
    ///   style sets the thumb red and the track blue.
    ///
    /// Steps:
    /// - Expand each bar with the mouse over the track below the thumb (194, 150); read the pixels at (194, 50) and (189, 50), the
    ///   track beside the thumb's fill. Move the mouse onto the thumb; pump a frame; read (194, 50).
    ///
    /// Expected:
    /// - High contrast: the thumb white (ButtonText), the track black (Window), the hovered thumb #8EE3F0 (Highlight). Styled: the
    ///   thumb red, the track blue, the hovered thumb red.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Colors_TakeHighContrast_AndTheAppsStyle()
    {
        Color red = Color.FromRgb(0xFF0000);
        Color blue = Color.FromRgb(0x0000FF);
        (Color Thumb, Color Track, Color Hovered) contrast;
        await using (HeadlessApp app = await StartBarAsync(new SystemAppearance(ColorScheme.Dark, true, null, Black)))
        {
            contrast = ExpandAndRead(app);
        }

        (Color Thumb, Color Track, Color Hovered) styled;
        await using (HeadlessApp app = await StartBarAsync(Light, style: new ScrollBarStyle { Thumb = red, Track = blue }))
        {
            styled = ExpandAndRead(app);
        }

        Assert.Equal((Black.ButtonText, Black.Window, Black.Highlight), contrast);
        Assert.Equal((red, blue, red), styled);
    }

    /// <summary>
    /// Disabled, the thumb, the track, and the arrows take the disabled colors of the app's style, or the theme's for those it does
    /// not set; the style's enabled colors have no effect, as WinUI's Disabled visual state puts the brushes of its own keys over the
    /// app's: GrayText and Window in high contrast; light, the thumb ControlStrongFillColorDisabled (#51000000) over the track
    /// #F9F9F9.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A disabled scroll view 200 x 200 over a box 800 high with the Fluent bars that always show (expanded, with the track and
    ///   the arrows). Three apps: whose style sets only the enabled colors (the thumb and the arrows red, the track blue), in
    ///   Windows' black high-contrast theme and light; and, in high contrast, whose style also sets the disabled colors (the thumb
    ///   and the arrows green, the track cyan), and whose style sets only one disabled color of them: the thumb's (green), the
    ///   track's (cyan), or the arrows' (green).
    ///
    /// Steps:
    /// - Pump 100 ms; read the thumb (194, 30), the track below it (194, 150), and the pixels of the lower arrow's room (x 188 to
    ///   199, y 188 to 195) that are not the track's.
    ///
    /// Expected:
    /// - Enabled colors only, high contrast: the thumb GrayText, the track Window, and the arrow's pixels gray (GrayText over
    ///   Window), GrayText among them. Light: the thumb #AAAAAA within 1 (#51000000 over #F9F9F9), the track #F9F9F9.
    /// - Disabled colors set: the thumb green, the track cyan, and the arrow's pixels with no red (green over cyan, and the
    ///   track's rounded end over the window), green among them.
    /// - The thumb's alone set: the thumb green; the track Window and the arrow's pixels gray with GrayText among them, the theme's
    ///   for the fields left null.
    /// - The track's alone set: the thumb GrayText, the track cyan, and the arrow's pixels with no red and no green above blue
    ///   (GrayText over cyan, and the track's rounded end over the window), GrayText among them.
    /// - The arrows' alone set: the thumb GrayText, the track Window, and the arrow's pixels with no red and no blue (green over
    ///   Window), green among them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disabled_TakesTheStylesDisabledColors_OrTheThemes()
    {
        Color green = Color.FromRgb(0x00FF00);
        Color cyan = Color.FromRgb(0x00FFFF);
        var style = new ScrollBarStyle
        {
            Thumb = Color.FromRgb(0xFF0000),
            Track = Color.FromRgb(0x0000FF),
            Arrow = Color.FromRgb(0xFF0000),
        };
        var contrastOs = new SystemAppearance(ColorScheme.Dark, true, null, Black);
        (Color Thumb, Color Track, Color[] Arrow) contrast;
        await using (HeadlessApp app = await StartBarAsync(contrastOs, style: style, visibility: ScrollBarVisibility.Always, disabled: true))
        {
            contrast = ReadDisabled(app);
        }

        (Color Thumb, Color Track, Color[] Arrow) light;
        await using (HeadlessApp app = await StartBarAsync(Light, style: style, visibility: ScrollBarVisibility.Always, disabled: true))
        {
            light = ReadDisabled(app);
        }

        (Color Thumb, Color Track, Color[] Arrow) own;
        ScrollBarStyle disabledStyle = style with { ThumbDisabled = green, TrackDisabled = cyan, ArrowDisabled = green };
        await using (HeadlessApp app = await StartBarAsync(contrastOs, style: disabledStyle, visibility: ScrollBarVisibility.Always, disabled: true))
        {
            own = ReadDisabled(app);
        }

        (Color Thumb, Color Track, Color[] Arrow) thumbOnly;
        await using (
            HeadlessApp app = await StartBarAsync(
                contrastOs,
                style: style with
                {
                    ThumbDisabled = green,
                },
                visibility: ScrollBarVisibility.Always,
                disabled: true
            )
        )
        {
            thumbOnly = ReadDisabled(app);
        }

        (Color Thumb, Color Track, Color[] Arrow) trackOnly;
        await using (
            HeadlessApp app = await StartBarAsync(
                contrastOs,
                style: style with
                {
                    TrackDisabled = cyan,
                },
                visibility: ScrollBarVisibility.Always,
                disabled: true
            )
        )
        {
            trackOnly = ReadDisabled(app);
        }

        (Color Thumb, Color Track, Color[] Arrow) arrowOnly;
        await using (
            HeadlessApp app = await StartBarAsync(
                contrastOs,
                style: style with
                {
                    ArrowDisabled = green,
                },
                visibility: ScrollBarVisibility.Always,
                disabled: true
            )
        )
        {
            arrowOnly = ReadDisabled(app);
        }

        Assert.Equal((Black.GrayText, Black.Window), (contrast.Thumb, contrast.Track));
        Assert.Contains(Black.GrayText, contrast.Arrow);
        Assert.All(contrast.Arrow, static pixel => Assert.Equal((pixel.R, pixel.R), (pixel.G, pixel.B)));
        Assert.InRange(light.Thumb.R, 0xA9, 0xAB);
        Assert.Equal((light.Thumb.R, light.Thumb.R), (light.Thumb.G, light.Thumb.B));
        Assert.Equal(Color.FromRgb(0xF9F9F9), light.Track);
        Assert.Equal((green, cyan), (own.Thumb, own.Track));
        Assert.Contains(green, own.Arrow);
        Assert.All(own.Arrow, static pixel => Assert.Equal(0, pixel.R));
        Assert.Equal((green, Black.Window), (thumbOnly.Thumb, thumbOnly.Track));
        Assert.Contains(Black.GrayText, thumbOnly.Arrow);
        Assert.All(thumbOnly.Arrow, static pixel => Assert.Equal((pixel.R, pixel.R), (pixel.G, pixel.B)));
        Assert.Equal((Black.GrayText, cyan), (trackOnly.Thumb, trackOnly.Track));
        Assert.Contains(Black.GrayText, trackOnly.Arrow);
        Assert.All(trackOnly.Arrow, static pixel => Assert.True(pixel.G == pixel.B && pixel.R <= pixel.G, pixel.ToString()));
        Assert.Equal((Black.GrayText, Black.Window), (arrowOnly.Thumb, arrowOnly.Track));
        Assert.Contains(green, arrowOnly.Arrow);
        Assert.All(arrowOnly.Arrow, static pixel => Assert.Equal(0, pixel.R + pixel.B));
    }

    /// <summary>
    /// A pressed arrow draws its caret at 0.875 of its size (ScrollBarButtonArrowScalePressed): its ink is 0.875² of the caret's
    /// under the pointer, which has the same color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view 200 x 200 over a box 800 high with the Fluent bars that always show, light.
    ///
    /// Steps:
    /// - Move the mouse onto the lower arrow (194, 192); pump 100 ms; sum the darkness of the arrow's room (x 188 to 199, y 188 to
    ///   199) against the track #F9F9F9. Press; pump a frame; sum again; release.
    ///
    /// Expected:
    /// - The pressed sum is between 0.70 and 0.83 of the hovered one (0.875² is 0.766).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrow_Pressed_DrawsItsCaretAtSevenEighths()
    {
        await using HeadlessApp app = await StartBarAsync(Light, visibility: ScrollBarVisibility.Always);
        app.Pointer.Move(194, 192);
        Frames(app, 100);
        int hovered = ArrowInk(app);
        app.Pointer.Down();
        app.Pump(16 * Ms);
        int pressed = ArrowInk(app);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.InRange((double)pressed / hovered, 0.70, 0.83);
    }

    /// <summary>
    /// A horizontal bar draws its thumb across the other axis as the vertical one does: thin, 2 pixels 3 from the bar's outer
    /// edge; expanded, 6 in its middle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view 200 x 200 over a box 800 wide that scrolls across, with the Fluent bars that hide, light.
    ///
    /// Steps:
    /// - Move the mouse over the content; pump 100 ms; read the column at x 50 across the bar (y 188 to 199), the rows that differ
    ///   from the bar's first row. Move the mouse onto the bar (50, 194); pump 1 s; read again.
    ///
    /// Expected:
    /// - Thin: y 195 and 196. Expanded: y 191 to 196.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Thumb_Horizontal_IsTwoPixelsThin_AndSixExpanded()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                ScrollView(Box().Width(800).Height(200), new ScrollState())
                    .Overflow(Overflow.Scroll, Overflow.Visible)
                    .Width(200)
                    .Height(200)
                    .ScrollBars(Fluent.ScrollBarOptions(ScrollBarVisibility.AutoHide)),
            Options(Light) with
            {
                Width = 200,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        app.Pointer.Move(100, 50);
        Frames(app, 100);
        int[] thin = ThumbRows(app, 50);

        app.Pointer.Move(50, 194);
        Frames(app, 1_000);
        int[] expanded = ThumbRows(app, 50);
        _ = app.PumpAndSettle();

        Assert.Equal([195, 196], thin);
        Assert.Equal([191, 192, 193, 194, 195, 196], expanded);
    }

    /// <summary>
    /// The three states of the Fluent bars match their goldens in each variant.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 440 x 160 with WARP: three scroll views of 120 x 120 with a gray border of 1, over a box of 400 x 400,
    ///   that scroll on both axes;
    ///   the first and the second with bars that hide, the third with bars that always show. The OS's appearance is light, dark, or
    ///   Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Move the mouse over the second view's content; pump 500 ms; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The first view's bars hidden, the second's thin, the third's expanded with the track and the arrows; the frame matches
    ///   fluent-scrollbar-light.png, fluent-scrollbar-dark.png, or fluent-scrollbar-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-scrollbar-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-scrollbar-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-scrollbar-high-contrast.png")]
    public async Task ScrollBar_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element View(ScrollBarVisibility visibility) =>
                    ScrollView(Box().Width(400).Height(400), new ScrollState())
                        .Overflow(Overflow.Scroll, Overflow.Scroll)
                        .Width(120)
                        .Height(120)
                        .Border(1, Color.FromRgb(0x808080))
                        .ScrollBars(Fluent.ScrollBarOptions(visibility));

                return Row(View(ScrollBarVisibility.AutoHide), View(ScrollBarVisibility.AutoHide), View(ScrollBarVisibility.Always))
                    .Padding(20)
                    .Gap(20);
            },
            Options(os) with
            {
                Width = 440,
                Height = 160,
                Renderer = () => new WarpRenderer(),
            }
        );
        app.Pump(16 * Ms);
        app.Pointer.Move(200, 60);
        Frames(app, 500);

        await app.MatchesGoldenAsync(golden);
        _ = app.PumpAndSettle();
    }

    // A wrapped app with WARP of a scroll view 200 x 200 over a box 800 high, with the Fluent bars that hide unless it says.
    private static Task<HeadlessApp> StartBarAsync(
        SystemAppearance os,
        bool reduceMotion = false,
        ScrollBarStyle? style = null,
        ScrollBarVisibility visibility = ScrollBarVisibility.AutoHide,
        bool disabled = false
    ) =>
        HeadlessApp.StartAsync(
            () =>
                ScrollView(Box().Height(800), new ScrollState())
                    .Width(200)
                    .Height(200)
                    .Disabled(disabled)
                    .ScrollBars(Fluent.ScrollBarOptions(visibility, style)),
            Options(os) with
            {
                Width = 200,
                Height = 200,
                ReduceMotion = reduceMotion,
                Renderer = () => new WarpRenderer(),
            }
        );

    // Pumps frames of 16 ms over a time, as a window's frames run, so that an animation moves on the way.
    private static void Frames(HeadlessApp app, int milliseconds)
    {
        for (int ms = 0; ms < milliseconds; ms += 16)
        {
            app.Pump(Math.Min(16, milliseconds - ms) * Ms);
        }
    }

    // The columns of the bar (x 188 to 199) whose pixel in the row differs from the bar's first column: the thumb's fill.
    private static int[] ThumbColumns(HeadlessApp app, int y)
    {
        Color[] pixels = app.Capture(out int width, out _);
        Color first = pixels[(y * width) + 188];
        var columns = new List<int>();
        for (int x = 189; x < 200; x++)
        {
            if (pixels[(y * width) + x] != first)
            {
                columns.Add(x);
            }
        }

        return [.. columns];
    }

    // The rows of the horizontal bar (y 188 to 199) whose pixel in the column differs from the bar's first row: the thumb's fill.
    private static int[] ThumbRows(HeadlessApp app, int x)
    {
        Color[] pixels = app.Capture(out int width, out _);
        Color first = pixels[(188 * width) + x];
        var rows = new List<int>();
        for (int y = 189; y < 200; y++)
        {
            if (pixels[(y * width) + x] != first)
            {
                rows.Add(y);
            }
        }

        return [.. rows];
    }

    // The darkness of the lower arrow's room (x 188 to 199, y 188 to 199) against the light track, summed over its channels.
    private static int ArrowInk(HeadlessApp app)
    {
        Color[] pixels = app.Capture(out int width, out _);
        int ink = 0;
        for (int y = 188; y < 200; y++)
        {
            for (int x = 188; x < 200; x++)
            {
                Color pixel = pixels[(y * width) + x];
                ink += (3 * 0xF9) - pixel.R - pixel.G - pixel.B;
            }
        }

        return ink;
    }

    // Reads a disabled bar that always shows: its thumb, its track below the thumb, and the pixels of the lower arrow's room before
    // the end's margin that are not the track's.
    private static (Color Thumb, Color Track, Color[] Arrow) ReadDisabled(HeadlessApp app)
    {
        Frames(app, 100);
        Color[] pixels = app.Capture(out int width, out _);
        Color track = pixels[(150 * width) + 194];
        var arrow = new List<Color>();
        for (int y = 188; y < 196; y++)
        {
            for (int x = 188; x < 200; x++)
            {
                Color pixel = pixels[(y * width) + x];
                if (pixel != track)
                {
                    arrow.Add(pixel);
                }
            }
        }

        _ = app.PumpAndSettle();
        return (pixels[(30 * width) + 194], track, [.. arrow]);
    }

    // Expands the bar with the mouse over its track below the thumb; reads the thumb and the track beside it, then the thumb under
    // the mouse.
    private static (Color Thumb, Color Track, Color Hovered) ExpandAndRead(HeadlessApp app)
    {
        app.Pointer.Move(100, 50);
        Frames(app, 100);
        app.Pointer.Move(194, 150);
        Frames(app, 1_000);
        Color[] pixels = app.Capture(out int width, out _);
        (Color thumb, Color track) = (pixels[(50 * width) + 194], pixels[(50 * width) + 189]);
        app.Pointer.Move(194, 50);
        app.Pump(16 * Ms);
        pixels = app.Capture(out width, out _);
        Color hovered = pixels[(50 * width) + 194];
        _ = app.PumpAndSettle();
        return (thumb, track, hovered);
    }
}
