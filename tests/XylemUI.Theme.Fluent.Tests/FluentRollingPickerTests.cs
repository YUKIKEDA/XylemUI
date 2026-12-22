using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The date picker and the time picker of row B12 in the Fluent theme, whose popups hold rolling columns (design §13.1,
// "テーマの PR で決めた細部（DatePicker と TimePicker）"): WinUI's shape and sizes (DatePicker_themeresources.xaml, TimePicker_themeresources.xaml,
// and generic.xaml at microsoft/microsoft-ui-xaml 3f2cbed9) in Fluent v9's tokens. The headless clock starts on Saturday 2000-01-01.
public sealed class FluentRollingPickerTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Green = Color.FromRgb(0x00FF00);

    /// <summary>
    /// A date picker's field is the Fluent text field's medium outline box, 296 wide at least, whose day, month, and year share its
    /// room as 78, 132, and 78 with a line of colorNeutralStroke2 before the second and the third.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a row of a date picker with 2000-01-10 chosen.
    ///
    /// Steps:
    /// - Pump; read the field's rectangle, corners, border, and background, and the three texts' cells.
    ///
    /// Expected:
    /// - 296 by 32, corners 4, a border of 1 in colorNeutralStroke1 on colorNeutralBackground1.
    /// - In "en"'s order of the month, the day, and the year, the cells share the room inside the box less the two lines as 132 to 78
    ///   to 78, as WinUI's star columns beside its spacers of 1; a left border of 1 in colorNeutralStroke2 on the second and the
    ///   third and none on the first; the month's text 9 from its cell's start, inside its share.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DateField_IsTheInputsBox_SharedAsWinUIs()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)))),
            English(Light)
        );
        _ = app.PumpAndSettle();

        Rect box = app.Tree.GetRect(picker.Node);
        NodeVisual look = VisualOf(app, picker.Node);
        NodeHandle[] cells = Children(app, First(app, First(app, picker.Node)));
        float[] widths = [.. cells.Select(n => app.Tree.GetRect(n).Width)];
        float room = widths.Sum() - 2;

        Assert.Equal((296f, 32f), (box.Width, box.Height));
        Assert.Equal((new CornerRadii(4), (1f, 1f, 1f, 1f)), (look.Radii, BorderOf(app, picker.Node)));
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorNeutralStroke1), (look.Background, look.BorderPaint));
        Assert.Equal(3, cells.Length);
        Assert.Equal(room * 132 / 288, widths[0], 0.01f);
        Assert.Equal((room * 78 / 288) + 1, widths[1], 0.01f);
        Assert.Equal((room * 78 / 288) + 1, widths[2], 0.01f);
        Assert.Equal((0f, 1f, 1f), (BorderOf(app, cells[0]).Left, BorderOf(app, cells[1]).Left, BorderOf(app, cells[2]).Left));
        Assert.Equal(
            ((Paint?)c.ColorNeutralStroke2, (Paint?)c.ColorNeutralStroke2),
            (VisualOf(app, cells[1]).BorderPaint, VisualOf(app, cells[2]).BorderPaint)
        );
        Assert.Equal(9f, Pad(app, First(app, cells[0])).Left);
    }

    /// <summary>
    /// A date picker's popup is Fluent's popup surface, 296 wide, around three columns of nine rows of 40 that share it as 78, 132,
    /// and 78; one band of colorBrandBackground, 40 high and 4 in from the sides, lies behind the middle row, whose text is
    /// colorNeutralForegroundOnBrand while the other rows' is colorNeutralForeground1 with a subtle hover; and the confirm and the
    /// cancel button each take half of a row of 41 under a line of colorNeutralStroke2, named by their words.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a row of a date picker with 2000-01-10 chosen.
    ///
    /// Steps:
    /// - Pump; focus the field and press Alt+Down; read the surface, the band, the columns, the chosen and a plain row of the
    ///   month, and the buttons named "OK" and "Cancel".
    ///
    /// Expected:
    /// - The surface colorNeutralBackground1 with corners 4, 296 by 403 (the field's width; nine rows of 40, the buttons' 41, and
    ///   its border of 1 on each side); its content 294 wide.
    /// - The band 286 by 40, 4 from the content's left, centered on the columns' middle (the rectangles are each in their parent's
    ///   space), colorBrandBackground with corners 4.
    /// - The columns, and the lines on their left, drawn after the band, as WinUI's spacers are above its band.
    /// - Three columns 360 high, in "en"'s order sharing the content less the two lines as 132 to 78 to 78; the month's chosen row
    ///   40 high in colorNeutralForegroundOnBrand with no hover, and its plain row colorNeutralForeground1 hovered
    ///   colorSubtleBackgroundHover; both looks as wide as the column.
    /// - Each button 147 by 41 with a top border of 1 in colorNeutralStroke2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DatePopup_NineRowsUnderOneBand_AndGlyphButtons()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)))),
            English(Light) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);

        NodeHandle surface = Surface(app);
        NodeHandle content = First(app, surface);
        NodeHandle band = First(app, content);
        Rect inner = app.Tree.GetRect(content);
        Rect stripe = app.Tree.GetRect(band);
        IReadOnlyList<Element> columns = app.FindByRole(SemanticsRole.ListBox);
        Rect month = app.Tree.GetRect(columns[0].Node);
        Rect row = app.Tree.GetRect(app.Tree.Nodes.GetRef(columns[0].Node).Parent);
        (NodeHandle plain, NodeHandle chosen) = Looks(app, Chosen(app, columns[0]));
        Rect ok = app.Tree.GetRect(app.FindByRole(SemanticsRole.Button, "OK")[0].Node);
        NodeHandle cancel = app.FindByRole(SemanticsRole.Button, "Cancel")[0].Node;

        Assert.Equal(((Paint?)c.ColorNeutralBackground1, new CornerRadii(4)), (VisualOf(app, surface).Background, VisualOf(app, surface).Radii));
        Assert.Equal((296f, 403f), (app.Tree.GetRect(surface).Width, app.Tree.GetRect(surface).Height));
        Assert.Equal(294f, inner.Width);
        Assert.Equal((286f, 40f, 4f), (stripe.Width, stripe.Height, stripe.X));
        Assert.Equal(row.Y + month.Y + (month.Height / 2), stripe.Y + (stripe.Height / 2), 0.01f);
        Assert.Equal(((Paint?)c.ColorBrandBackground, new CornerRadii(4)), (VisualOf(app, band).Background, VisualOf(app, band).Radii));
        Assert.Equal(3, columns.Count);
        Assert.All(columns, column => Assert.Equal(360f, app.Tree.GetRect(column.Node).Height));
        Assert.True(After(app, content, band, columns[1].Node));
        Assert.Equal(292f * 132 / 288, month.Width, 0.01f);
        Assert.Equal((292f * 78 / 288) + 1, app.Tree.GetRect(columns[1].Node).Width, 0.01f);
        Assert.Equal(40f, app.Tree.GetRect(chosen).Height);
        Assert.Equal(
            ((Color?)c.ColorNeutralForegroundOnBrand, (PaintStyle?)null),
            (VisualOf(app, chosen).Foreground, VisualOf(app, chosen).States?.Hovered)
        );
        Assert.Equal((Color?)c.ColorNeutralForeground1, VisualOf(app, plain).Foreground);
        Assert.Equal((month.Width, month.Width), (app.Tree.GetRect(plain).Width, app.Tree.GetRect(chosen).Width));
        Assert.Equal((Paint?)c.ColorSubtleBackgroundHover, VisualOf(app, plain).States!.Hovered!.Value.Background);
        Assert.Equal((147f, 41f), (ok.Width, ok.Height));
        Assert.Equal(((0f, 1f, 0f, 0f), (Paint?)c.ColorNeutralStroke2), (BorderOf(app, cancel), VisualOf(app, cancel).BorderPaint));
    }

    /// <summary>
    /// The popup is as wide as its field, its border included, as WinUI's flyout is the picker's, and the lines between its columns
    /// fall where the field's lines between its texts do: both split their whole width inside the border as 132 to 78 to 78 (78 to
    /// 132 to 78 by the order of the parts), in any order of the parts and in either direction of writing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row of a date picker with 2000-01-10 chosen, in the locale, the picker 360 wide where the case
    ///   gives that width.
    ///
    /// Steps:
    /// - Pump; read the field's outer width and the window's x of its lines; open the popup; read the surface's outer width and the
    ///   window's x of the lines between its columns.
    ///
    /// Expected:
    /// - The surface as wide as the field, and the field 296 wide where the case gives no width.
    /// - Two lines in each, at the same x in the field and the popup, and the month's text at the same x in both.
    /// </remarks>
    /// <param name="locale">The locale's name.</param>
    /// <param name="width">The picker's width, or 0 for none.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en", 0)]
    [InlineData("en", 360)]
    [InlineData("ja", 0)]
    [InlineData("he", 0)]
    public async Task Popup_IsTheFieldsWidth_AndItsLinesAreTheFields(string locale, float width)
    {
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Localization.Locale.Provide(Signal.Create(Locale.Parse(locale)), () => Row(picker = Picker(width))),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja, CldrLocales.He],
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        float field = app.Tree.GetRect(picker.Node).Width;
        NodeHandle[] cells = Children(app, First(app, First(app, picker.Node)));
        float[] fieldLines = Lines(app, cells);
        float fieldMonth = MonthTextX(app, cells, first: true);
        Open(app, picker);
        IReadOnlyList<Element> columns = app.FindByRole(SemanticsRole.ListBox);
        NodeHandle[] boxes = [.. columns.Select(column => column.Node)];

        Assert.Equal(width > 0 ? width : 296f, field);
        Assert.Equal(field, app.Tree.GetRect(Surface(app)).Width);
        Assert.Equal(2, fieldLines.Length);
        Assert.Equal(fieldLines, Lines(app, boxes));
        Assert.Equal(fieldMonth, MonthTextX(app, boxes, first: false), 0.01f);
    }

    /// <summary>
    /// A time picker's field is the segmented field's Fluent box, and its popup is the date picker's, 242 wide, its columns sharing it
    /// evenly.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a row of a time picker of 10:30.
    ///
    /// Steps:
    /// - Pump; read the field's box. Focus the hour and press Alt+Down; read the popup's content and its columns.
    ///
    /// Expected:
    /// - The box 242 by 32, the time picker's least width as WinUI's, with a border of 1 in colorNeutralStroke1 and corners 4; the hour at
    ///   the box's start, within its room inside the border, as the segmented field places it.
    /// - The surface 242 wide, as the box, and its content 240; three columns (the hour, the minute, and the day period) of 360 high, each a third of it within the
    ///   pixel its rounding moves, with a line of 1 in colorNeutralStroke2 before the second and the third.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TimePicker_SegmentsBox_AndAnEvenPopup()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(Fluent.TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(10, 30)))),
            English(Light) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Element hour = app.FindByRole(SemanticsRole.SpinButton)[0];
        NodeHandle box = Box(app, hour.Node);
        float start = WindowX(app, hour.Node) - WindowX(app, box);
        _ = app.Focus(hour);
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Rect inner = app.Tree.GetRect(First(app, Surface(app)));
        IReadOnlyList<Element> columns = app.FindByRole(SemanticsRole.ListBox);

        Assert.Equal((242f, 32f), (app.Tree.GetRect(box).Width, app.Tree.GetRect(box).Height));
        Assert.InRange(start, 1f, 16f);
        Assert.Equal(((Paint?)c.ColorNeutralStroke1, new CornerRadii(4)), (VisualOf(app, box).BorderPaint, VisualOf(app, box).Radii));
        Assert.Equal((242f, 240f), (app.Tree.GetRect(Surface(app)).Width, inner.Width));
        Assert.Equal(3, columns.Count);
        Assert.Equal((0f, 1f, 1f), (BorderOf(app, columns[0].Node).Left, BorderOf(app, columns[1].Node).Left, BorderOf(app, columns[2].Node).Left));
        Assert.Equal((Paint?)c.ColorNeutralStroke2, VisualOf(app, columns[2].Node).BorderPaint);
        Assert.All(columns, column =>
        {
            Assert.Equal(240f / 3, app.Tree.GetRect(column.Node).Width, 1f);
            Assert.Equal(360f, app.Tree.GetRect(column.Node).Height);
        });
    }

    /// <summary>
    /// The app's PickerStyle wins over the theme's in the popup: SelectedItem's background is the band's and its foreground the
    /// chosen row's text, and PanelBackground the surface's; its Foreground, the field's box's, leaves the popup's rows as they are.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a row of a date picker with 2000-01-10 chosen, whose style sets SelectedItem to a red
    ///   background and a green foreground, PanelBackground to green, and Foreground to red.
    ///
    /// Steps:
    /// - Pump; open the popup; read the band, the month's chosen and plain looks, and the surface.
    ///
    /// Expected:
    /// - The band red, the chosen row's text green, and the surface green; the plain row's text colorNeutralForeground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsStyle_WinsInThePopup()
    {
        var style = new PickerStyle
        {
            SelectedItem = new PaintStyle { Background = Red, Foreground = Green },
            PanelBackground = Green,
            Foreground = Red,
        };
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)), null, style)),
            English(Light) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);

        NodeHandle surface = Surface(app);
        NodeHandle band = First(app, First(app, surface));
        (NodeHandle plain, NodeHandle chosen) = Looks(app, Chosen(app, app.FindByRole(SemanticsRole.ListBox)[0]));
        Color text = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorNeutralForeground1;

        Assert.Equal(
            ((Paint?)Red, (Color?)Green, (Paint?)Green),
            (VisualOf(app, band).Background, VisualOf(app, chosen).Foreground, VisualOf(app, surface).Background)
        );
        Assert.Equal((Color?)text, VisualOf(app, plain).Foreground);
    }

    /// <summary>
    /// In high contrast the band is the OS's Highlight, as WinUI's, and the chosen row's text the OS's HighlightText, which WinUI
    /// leaves as it is and XylemUI sets so that the text reads on the band (design §13.1, "テーマの PR で決めた細部（DatePicker と
    /// TimePicker）").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in Windows' black high contrast, in "en", of a row of a date picker with 2000-01-10 chosen.
    ///
    /// Steps:
    /// - Pump; open the popup; read the band and the month's chosen row.
    ///
    /// Expected:
    /// - The band 0x8EE3F0 (Highlight) and the text 0x263B50 (HighlightText).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_BandIsHighlight_TextHighlightText()
    {
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)))),
            English(Appearance(ThemeVariant.HighContrast)) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);

        NodeHandle band = First(app, First(app, Surface(app)));
        (_, NodeHandle chosen) = Looks(app, Chosen(app, app.FindByRole(SemanticsRole.ListBox)[0]));

        Assert.Equal(
            ((Paint?)Color.FromRgb(0x8EE3F0), (Color?)Color.FromRgb(0x263B50)),
            (VisualOf(app, band).Background, VisualOf(app, chosen).Foreground)
        );
    }

    /// <summary>
    /// A date picker's field that takes the focus draws the Fluent Input's brand line along its box's bottom, growing from the middle
    /// over durationNormal; the line goes when the popup takes the focus and when the focus leaves; an app's look around the field,
    /// which then holds the focus, leaves the line on the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a column of a date picker with 2000-01-10 chosen, wrapped by the app's Field in a box where
    ///   the case says so, and a button.
    ///
    /// Steps:
    /// - Focus the picker; pump once, then 100 ms, and draw the field's box; settle and draw again.
    /// - Press Alt+Down; settle and draw again. Press Escape; settle and draw again. Focus the button; settle and draw again.
    ///
    /// Expected:
    /// - At 100 ms: the edge of colorNeutralStrokeAccessiblePressed, then the line of colorCompoundBrandStroke at the box's bottom
    ///   under a scale of x between 0 and 1. Settled: the same at a scale of 1.
    /// - With the popup open: the edge of colorNeutralStrokeAccessible alone; once it closes the focus is back on the field and the
    ///   line with it; with the focus on the button, the edge alone again.
    /// </remarks>
    /// <param name="wrapped">Whether the app's Field wraps the field.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DateField_Focus_GrowsTheBrandLine(bool wrapped)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element picker = default;
        Element other = default;
        var options = new DatePickerOptions { Field = wrapped ? field => Elements.Box(field) : null };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)), options),
                    other = Primitive.Button(Elements.Text("B"), () => { })
                ),
            English(Light) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle box = wrapped ? First(app, picker.Node) : picker.Node;
        Rect rect = app.Tree.GetRect(box);

        _ = app.Focus(picker);
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(100));
        List<Drawn> growing = DrawBox(app, box);
        _ = app.PumpAndSettle();
        List<Drawn> grown = DrawBox(app, box);
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        List<Drawn> open = DrawBox(app, box);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        List<Drawn> closed = DrawBox(app, box);
        _ = app.Focus(other);
        _ = app.PumpAndSettle();
        List<Drawn> left = DrawBox(app, box);

        Drawn edge = new(0, rect.Height - 4, rect.Width, 4, c.ColorNeutralStrokeAccessiblePressed, 1);
        Drawn line = new(0, rect.Height - 4, rect.Width, 4, c.ColorCompoundBrandStroke, 1);
        Assert.Equal(edge, growing[0]);
        Assert.InRange(growing[1].Scale, 0.01f, 0.99f);
        Assert.Equal(line with { Scale = growing[1].Scale }, growing[1]);
        Assert.Equal([edge, line], grown);
        Assert.Equal([edge with { Color = c.ColorNeutralStrokeAccessible }], open);
        Assert.Equal([edge, line], closed);
        Assert.Equal([edge with { Color = c.ColorNeutralStrokeAccessible }], left);
    }

    /// <summary>
    /// Moving the focus onto a date picker's field, wrapped by the app's Field, and off it again, with the line of the focus growing
    /// and shrinking each time, allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a column of a date picker wrapped by the app's Field in a box, and a button; 20 moves of
    ///   warm-up.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs that focus the picker on an even index and the button on an odd
    ///   one, each settled.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DateField_FocusChange_AllocatesNothing()
    {
        Element picker = default;
        Element other = default;
        var options = new DatePickerOptions { Field = field => Elements.Box(field) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)), options),
                    other = Primitive.Button(Elements.Text("B"), () => { })
                ),
            English(Light)
        );
        _ = app.PumpAndSettle();

        void Move(int index)
        {
            _ = app.Focus((index & 1) == 0 ? picker : other);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Move(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(100, Move);
    }

    /// <summary>
    /// A switch between the light and the dark theme with a date picker's popup open, and a time picker and an empty date picker
    /// beside it, allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app that asks for a theme from a signal, in "en", of a date picker with 2000-01-10 chosen, an empty date picker,
    ///   and a time picker of 10:30; the first picker's popup open; the light and the dark theme made before; 50 switches of
    ///   warm-up.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs that set the dark theme on an even index and the light one on an
    ///   odd index, each settled.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ThemeSwitch_WithThePopupOpen_AllocatesNothing()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> window = Signal.Create(light);
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Row(
                    picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10))),
                    Fluent.DatePicker(Signal.Create<DateOnly?>(null)),
                    Fluent.TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(10, 30)))
                );
            },
            English(Light) with
            {
                Width = 1000,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);

        void Switch(int index)
        {
            window.Set((index & 1) == 0 ? dark : light);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 50; i++)
        {
            Switch(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(100, Switch);
    }

    /// <summary>
    /// An open date picker matches its golden in each variant: the popup's columns of the day, the month, and the year under the
    /// band, the glyph buttons, and an empty picker beside it showing the columns' names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP app in "en" of the variant (Windows' black high contrast for that one), 640 by 480, of a date picker with 2000-01-10
    ///   chosen and an empty one.
    ///
    /// Steps:
    /// - Pump; focus the first picker and press Alt+Down; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-date-picker-light.png, fluent-date-picker-dark.png, or fluent-date-picker-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-date-picker-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-date-picker-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-date-picker-high-contrast.png")]
    public async Task DatePicker_Open_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10))),
                        Fluent.DatePicker(Signal.Create<DateOnly?>(null))
                    )
                    .Padding(16)
                    .Gap(16),
            English(Appearance(variant)) with
            {
                Width = 640,
                Height = 480,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// An open time picker matches its golden in each variant: the segmented field, and the popup's columns of the hour, the minute,
    /// and the day period under the band, with the glyph buttons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP app in "en" of the variant (Windows' black high contrast for that one), 400 by 480, of a time picker of 10:30.
    ///
    /// Steps:
    /// - Pump; focus the hour and press Alt+Down; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-time-picker-light.png, fluent-time-picker-dark.png, or fluent-time-picker-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-time-picker-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-time-picker-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-time-picker-high-contrast.png")]
    public async Task TimePicker_Open_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(Fluent.TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(10, 30)))).Padding(16),
            English(Appearance(variant)) with
            {
                Width = 400,
                Height = 480,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.SpinButton)[0]);
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static HeadlessOptions English(SystemAppearance appearance) => Options(appearance) with { SupportedLocales = [CldrLocales.En] };

    // The OS's appearance of a variant: Windows' black high contrast for that one, as the other date and time goldens.
    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(
                ColorScheme.Dark,
                true,
                null,
                new HighContrastColors(
                    Window: Color.FromRgb(0x000000),
                    WindowText: Color.FromRgb(0xFFFFFF),
                    Hotlight: Color.FromRgb(0x75E9FC),
                    GrayText: Color.FromRgb(0xA6A6A6),
                    Highlight: Color.FromRgb(0x8EE3F0),
                    HighlightText: Color.FromRgb(0x263B50),
                    ButtonFace: Color.FromRgb(0x000000),
                    ButtonText: Color.FromRgb(0xFFFFFF)
                )
            ),
        };

    // Focuses a date picker's field and opens its popup with Alt+Down.
    private static void Open(HeadlessApp app, Element picker)
    {
        _ = app.Focus(picker);
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
    }

    // The popup's surface: the first node down from the popup's root with a border, the transparent stroke of Fluent's surface.
    private static NodeHandle Surface(HeadlessApp app)
    {
        NodeHandle node = app.Popups[0].Node;
        while (BorderOf(app, node).Left == 0)
        {
            node = First(app, node);
        }

        return node;
    }

    // The segmented field's box: the first ancestor of a segment with a border.
    private static NodeHandle Box(HeadlessApp app, NodeHandle segment)
    {
        NodeHandle node = segment;
        while (BorderOf(app, node).Left == 0)
        {
            node = app.Tree.Nodes.GetRef(node).Parent;
        }

        return node;
    }

    // The row of a column that is selected.
    private static NodeHandle Chosen(HeadlessApp app, Element column) => Chosen(app, column.Node);

    private static NodeHandle Chosen(HeadlessApp app, NodeHandle column)
    {
        foreach (NodeHandle row in Children(app, column))
        {
            if (app.Tree.PartAccessibilityOf(row) is { } info && (info.States & SemanticsStates.Selected) != 0)
            {
                return row;
            }
        }

        throw new InvalidOperationException("The column has no selected row.");
    }

    // Whether a node is drawn after a child of a parent: the parent's child that holds the node comes after that child.
    private static bool After(HeadlessApp app, NodeHandle parent, NodeHandle child, NodeHandle node)
    {
        NodeHandle holder = node;
        while (app.Tree.Nodes.GetRef(holder).Parent != parent)
        {
            holder = app.Tree.Nodes.GetRef(holder).Parent;
        }

        for (NodeHandle at = app.Tree.Nodes.GetRef(child).NextSibling; !at.IsNone; at = app.Tree.Nodes.GetRef(at).NextSibling)
        {
            if (at == holder)
            {
                return true;
            }
        }

        return false;
    }

    // What a field's box draws over its border, as the Input tests read it: each rectangle in the box's own space, its color, and the
    // horizontal scale of the transform it is under.
    private static List<Drawn> DrawBox(HeadlessApp app, NodeHandle box)
    {
        Rect rect = app.Tree.GetRect(box);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, box).Draw!(new DrawingContext(list, box), new Rect(0, 0, rect.Width, rect.Height));
        var drawn = new List<Drawn>();
        var scales = new Stack<float>();
        scales.Push(1);
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand fill = reader.ReadFillRect();
                    drawn.Add(new Drawn(fill.X, fill.Y, fill.Width, fill.Height, fill.Color, scales.Peek()));
                    break;
                case CommandTag.Shape:
                    ShapeCommand shape = reader.ReadShape();
                    Color color = shape.BorderWidths.Bottom > 0 && shape.Fill.A == 0 ? shape.BorderColor : shape.Fill;
                    drawn.Add(new Drawn(shape.X, shape.Y, shape.Width, shape.Height, color, scales.Peek()));
                    break;
                case CommandTag.PushState:
                    scales.Push(reader.ReadState(out _).Transform.M11);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    _ = scales.Pop();
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return drawn;
    }

    // A row's two looks: the plain one, then the chosen one.
    private static (NodeHandle Plain, NodeHandle Chosen) Looks(HeadlessApp app, NodeHandle row)
    {
        NodeHandle plain = First(app, row);
        return (plain, app.Tree.Nodes.GetRef(plain).NextSibling);
    }

    // A date picker with 2000-01-10 chosen, of the width, or of its own where the width is 0.
    private static Element Picker(float width)
    {
        Element picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)));
        return width > 0 ? picker.Width(width) : picker;
    }

    // The window's x of the lines between columns or cells: the left border of each that has one.
    private static float[] Lines(HeadlessApp app, NodeHandle[] cells) =>
        [.. cells.Where(cell => BorderOf(app, cell).Left > 0).Select(cell => WindowX(app, cell)).Order()];

    // The window's x of the month's text: in the field's cells or in the popup's columns, the month's being the widest (132 shares),
    // in the field inside its indent's box and in the popup inside the chosen row's chosen look.
    private static float MonthTextX(HeadlessApp app, NodeHandle[] cells, bool first)
    {
        NodeHandle month = cells.MaxBy(cell => app.Tree.GetRect(cell).Width);
        NodeHandle text = first ? First(app, First(app, month)) : First(app, Looks(app, Chosen(app, month)).Chosen);
        return WindowX(app, text);
    }

    // A node's x in its window: its rectangle's x and its ancestors'.
    private static float WindowX(HeadlessApp app, NodeHandle node)
    {
        float x = 0;
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            x += app.Tree.GetRect(at).X;
        }

        return x;
    }

    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle at = First(app, node); !at.IsNone; at = app.Tree.Nodes.GetRef(at).NextSibling)
        {
            children.Add(at);
        }

        return [.. children];
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static (float Left, float Top, float Right, float Bottom) Pad(HeadlessApp app, NodeHandle node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Padding);

    private static (float Left, float Top, float Right, float Bottom) BorderOf(HeadlessApp app, NodeHandle node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Border);

    private static (float Left, float Top, float Right, float Bottom) Four(EdgeInsets<LengthPercentage> edges) =>
        (edges.Left.ResolveOrZero(0), edges.Top.ResolveOrZero(0), edges.Right.ResolveOrZero(0), edges.Bottom.ResolveOrZero(0));

    // A rectangle a draw function filled, with its color and the horizontal scale it is under.
    private readonly record struct Drawn(float X, float Y, float Width, float Height, Color Color, float Scale);
}
