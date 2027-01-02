using System.Numerics;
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
    private static readonly PseudoState[] LookOrder =
    [
        PseudoState.Hovered,
        PseudoState.Pressed,
        PseudoState.FocusWithin,
        PseudoState.Focused,
        PseudoState.FocusVisible,
        PseudoState.Disabled,
    ];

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
    /// A time picker's box ends with the button of a clock, dressed as the Input's icon after its text; a press on the button opens
    /// the popup, and one on the box between the segments and the button focuses the first segment and opens nothing; a disabled
    /// picker's box does neither (Issue #2091).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a time picker of 10:30 and a disabled one.
    ///
    /// Steps:
    /// - Pump; read the button's place in its box, its color, and its size. Press the box 60 before its end; read the focus and the
    ///   popup. Press the button; read the popup; press Esc. Press the disabled box at the same two places; read the focus and the
    ///   popup.
    ///
    /// Expected:
    /// - The button 20 wide, its end spacingHorizontalMNudge (10) within the border of 1, in colorNeutralForeground3. The hour focused
    ///   and closed; open; the focus still on the hour and closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TimePicker_ButtonAtTheEnd_AndTheBlankPart()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Row(Fluent.TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(10, 30)))),
                    Row(Fluent.TimePicker(Signal.Create<TimeOnly?>(null)).Disabled(true))
                ),
            English(Light) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        IReadOnlyList<Element> buttons = app.FindByRole(SemanticsRole.Button);
        NodeHandle hour = app.FindByRole(SemanticsRole.SpinButton)[0].Node;
        Rect box = app.Tree.WindowBoxOf(Box(app, hour));
        Rect disabled = app.Tree.WindowBoxOf(Box(app, app.FindByRole(SemanticsRole.SpinButton)[3].Node));
        Rect button = app.Tree.WindowBoxOf(buttons[0].Node);
        void Press(Rect at, float fromEnd)
        {
            app.Pointer.Click((int)(at.X + at.Width - fromEnd), (int)(at.Y + (at.Height / 2)));
            _ = app.PumpAndSettle();
        }

        bool Opened() => app.FindByRole(SemanticsRole.ListBox).Count > 0;

        Press(box, 60);
        (NodeHandle focused, bool blank) = (app.Tree.MainWindow.Focus.Focused, Opened());
        Press(box, 20);
        bool pressed = Opened();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Press(disabled, 60);
        Press(disabled, 20);

        Assert.Equal((20f, 11f), (button.Width, box.X + box.Width - button.X - button.Width));
        Assert.Equal((Color?)c.ColorNeutralForeground3, VisualOf(app, buttons[0].Node).Foreground);
        Assert.Equal((hour, false, true), (focused, blank, pressed));
        Assert.Equal((hour, false), (app.Tree.MainWindow.Focus.Focused, Opened()));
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
    /// The three sides of a date picker's box take the focus's color, as Fluent's Input's focus within, over the pointer's and the
    /// press's look, whether the box or an app's look around it holds the focus, and go back when the focus leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app that asks for a theme from a signal, light, in "en", of a column of a date picker with 2000-01-10 chosen,
    ///   wrapped by the app's Field in a box where the case says so, and a button. The picker's style sets a red border on a green
    ///   background under the pointer, and a red border while pressed.
    ///
    /// Steps:
    /// - Pump; read the box's resolved look. Focus the picker; read. Move the pointer over the box; read. Press; read. Move the
    ///   pointer off and release. Set the dark theme; read. Set the light one, focus the button, and read; move over the box; read.
    ///
    /// Expected:
    /// - At rest colorNeutralStroke1; with the focus colorNeutralStroke1Pressed, also under the pointer, where the background is the
    ///   app's green, and while pressed; the dark theme's colorNeutralStroke1Pressed after the switch.
    /// - Without the focus colorNeutralStroke1 again, and the app's red under the pointer.
    /// </remarks>
    /// <param name="wrapped">Whether the app's Field wraps the field.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DateField_Focus_ColorsTheSides(bool wrapped)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> window = Signal.Create(light);
        var options = new DatePickerOptions { Field = wrapped ? field => Elements.Box(field) : null };
        var style = new PickerStyle
        {
            Hovered = new PaintStyle { Background = Green, BorderPaint = Red },
            Pressed = new PaintStyle { BorderPaint = Red },
        };
        Element picker = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Column(
                    picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)), options, style),
                    other = Primitive.Button(Elements.Text("B"), () => { })
                );
            },
            English(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle box = wrapped ? First(app, picker.Node) : picker.Node;
        (int x, int y) = app.CenterOf(picker);

        Resolved rest = Resolve(app, box);
        _ = app.Focus(picker);
        _ = app.PumpAndSettle();
        Resolved focused = Resolve(app, box);
        app.Pointer.Move(x, y);
        _ = app.PumpAndSettle();
        Resolved hovered = Resolve(app, box);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        Resolved pressed = Resolve(app, box);
        app.Pointer.Move(x, 400);
        app.Pointer.Up();
        window.Set(dark);
        _ = app.PumpAndSettle();
        Resolved switched = Resolve(app, box);
        window.Set(light);
        _ = app.Focus(other);
        _ = app.PumpAndSettle();
        Resolved left = Resolve(app, box);
        app.Pointer.Move(x, y);
        _ = app.PumpAndSettle();
        Resolved over = Resolve(app, box);

        Paint within = light.Colors.ColorNeutralStroke1Pressed;
        Assert.Equal((Paint?)light.Colors.ColorNeutralStroke1, rest.Border);
        Assert.Equal((Paint?)within, focused.Border);
        Assert.Equal((PseudoState.Hovered, (Paint?)within, (Paint?)Green), (hovered.State & PseudoState.Hovered, hovered.Border, hovered.Background));
        Assert.Equal((PseudoState.Pressed, (Paint?)within), (pressed.State & PseudoState.Pressed, pressed.Border));
        Assert.Equal((Paint?)dark.Colors.ColorNeutralStroke1Pressed, switched.Border);
        Assert.Equal((Paint?)light.Colors.ColorNeutralStroke1, left.Border);
        Assert.Equal((Paint?)Red, over.Border);
    }

    /// <summary>
    /// The app's Foreground colors the values of the other fields that take a <see cref="PickerStyle"/>, and what they show without
    /// one keeps the placeholder's color, as a date picker's field does (design §13.1, "PickerStyle").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of an empty calendar date picker, time picker, and segmented date and time field, each with the
    ///   app's red Foreground.
    ///
    /// Steps:
    /// - Pump; read the text color of the calendar date picker's hint, of the time picker's hour, and of the field's month. Choose a
    ///   value in each; read the text color of the calendar date picker's text and of the two segments.
    ///
    /// Expected:
    /// - colorNeutralForeground4 three times; the app's red three times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsForeground_ColorsTheValues_NotTheHints()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var style = new PickerStyle { Foreground = Red };
        Signal<DateOnly?> date = Signal.Create<DateOnly?>(null);
        Signal<TimeOnly?> time = Signal.Create<TimeOnly?>(null);
        Signal<DateTime?> moment = Signal.Create<DateTime?>(null);
        Element calendar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    calendar = Fluent.CalendarDatePicker(date, style: style),
                    Fluent.TimePicker(time, style: style),
                    Fluent.DateTimeField(moment, style: style)
                ),
            English(Light) with
            {
                Width = 1200,
            }
        );
        _ = app.PumpAndSettle();
        IReadOnlyList<Element> segments = app.FindByRole(SemanticsRole.SpinButton);
        NodeHandle hour = segments[0].Node;
        NodeHandle month = segments[3].Node;
        Color? TextColor(string text)
        {
            NodeHandle at = Leaves(calendar.Node).Single(n => app.Tree.Nodes.GetRef(n).Text is { } leaf && leaf.Text.ToString() == text);
            Color? color = app.Tree.Nodes.GetRef(at).Text!.Color ?? app.Tree.Nodes.GetRef(at).Visual?.Foreground;
            while (color is null)
            {
                at = app.Tree.Nodes.GetRef(at).Parent;
                color = app.Tree.Nodes.GetRef(at).Visual?.Foreground;
            }

            return color;
        }

        IEnumerable<NodeHandle> Leaves(NodeHandle node) => Children(app, node) is { Length: > 0 } under ? under.SelectMany(Leaves) : [node];

        (Color?, Color?, Color?) empty = (TextColor("mm/dd/yyyy"), Resolve(app, hour).Foreground, Resolve(app, month).Foreground);
        date.Set(new DateOnly(2000, 1, 10));
        time.Set(new TimeOnly(10, 30));
        moment.Set(new DateTime(2000, 1, 5, 13, 5, 0));
        _ = app.PumpAndSettle();
        (Color?, Color?, Color?) chosen = (TextColor("1/10/2000"), Resolve(app, hour).Foreground, Resolve(app, month).Foreground);

        Color hint = c.ColorNeutralForeground4;
        Assert.Equal(((Color?)hint, (Color?)hint, (Color?)hint), empty);
        Assert.Equal(((Color?)Red, (Color?)Red, (Color?)Red), chosen);
    }

    /// <summary>
    /// The columns' names a date picker's field shows without a value take the Fluent Input's placeholder color, and so do the empty
    /// segments of a time picker's; a value chosen takes the text's color, or the app's. In high contrast both are the OS's text
    /// color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant (Windows' black high contrast for that one), in "en", of a row of an empty date picker, one
    ///   with the app's red Foreground, a disabled one, and an empty time picker.
    ///
    /// Steps:
    /// - Pump; read the text color of each date field and of the time's hour. Choose a date and a time in all; read. Clear them; read.
    ///
    /// Expected:
    /// - Empty: colorNeutralForeground4, with the app's Foreground too; colorNeutralForegroundDisabled while disabled.
    /// - Chosen: colorNeutralForeground1, and the app's red. Cleared: as empty.
    /// - In high contrast the empty and the chosen color are both 0xFFFFFF (WindowText).
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task EmptyField_TakesThePlaceholdersColor(ThemeVariant variant)
    {
        SystemAppearance appearance = Appearance(variant);
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, appearance.Contrast).Colors;
        Signal<DateOnly?> date = Signal.Create<DateOnly?>(null);
        Signal<TimeOnly?> time = Signal.Create<TimeOnly?>(null);
        Element plain = default;
        Element styled = default;
        Element disabled = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    plain = Fluent.DatePicker(date),
                    styled = Fluent.DatePicker(date, null, new PickerStyle { Foreground = Red }),
                    disabled = Fluent.DatePicker(date).Disabled(true),
                    Fluent.TimePicker(time)
                ),
            English(appearance) with
            {
                Width = 1400,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle hour = app.FindByRole(SemanticsRole.SpinButton)[0].Node;

        (Color?, Color?, Color?, Color?) Read() =>
            (
                Resolve(app, First(app, plain.Node)).Foreground,
                Resolve(app, First(app, styled.Node)).Foreground,
                Resolve(app, First(app, disabled.Node)).Foreground,
                Resolve(app, hour).Foreground
            );

        (Color?, Color?, Color?, Color?) empty = Read();
        date.Set(new DateOnly(2000, 1, 10));
        time.Set(new TimeOnly(10, 30));
        _ = app.PumpAndSettle();
        (Color?, Color?, Color?, Color?) chosen = Read();
        date.Set(null);
        time.Set(null);
        _ = app.PumpAndSettle();
        (Color?, Color?, Color?, Color?) cleared = Read();

        Color hint = c.ColorNeutralForeground4;
        Color text = c.ColorNeutralForeground1;
        Assert.Equal((hint, hint, c.ColorNeutralForegroundDisabled, hint), empty);
        Assert.Equal((text, Red, c.ColorNeutralForegroundDisabled, text), chosen);
        Assert.Equal(empty, cleared);
        Assert.Equal(variant == ThemeVariant.HighContrast, hint == text);
    }

    /// <summary>
    /// Assistive technology that walks up the year column of nine rows and asks for each to be brought into view leaves the year in
    /// the middle: Narrator's walk of ten rows turned 2000 to 1990 (design §3.4, "行を使い回す列"; Issue #1934).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Fluent date picker of 2000-01-10 in "en", open.
    ///
    /// Steps:
    /// - Ten times, note the name of the year column's first row and bring the row into view; settle each time. Read the chosen row.
    ///
    /// Expected:
    /// - Ten times 1995, the row before those that show, and 2000 chosen.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task YearRowsBroughtIntoView_KeepTheYear()
    {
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
        Element column = app.FindByRole(SemanticsRole.ListBox)[2];

        var walked = new List<string?>();
        for (int i = 0; i < 10; i++)
        {
            NodeHandle row = First(app, column.Node);
            walked.Add(app.Tree.PartAccessibilityOf(row)?.Name);
            app.Tree.MainWindow.Focus.BringIntoView(row);
            _ = app.PumpAndSettle();
        }

        string? chosen = app.Tree.PartAccessibilityOf(Chosen(app, column))?.Name;
        Assert.Equal((string.Join(' ', Enumerable.Repeat("1995", 10)), "2000"), (string.Join(' ', walked), chosen));
    }

    /// <summary>
    /// A row of the popup's columns off the band takes the subtle press while the pointer is down on it, and its rest look again after
    /// the press; the row on the band keeps its look while pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a row of a date picker with 2000-01-10 chosen, its popup open.
    ///
    /// Steps:
    /// - Move the pointer over the row below the band in the month's column and press; read the row's plain look. Move off and
    ///   release; read. Press the row on the band; read its chosen look.
    ///
    /// Expected:
    /// - Pressed: colorSubtleBackgroundPressed under colorNeutralForeground1Pressed. After: no background and
    ///   colorNeutralForeground1.
    /// - The row on the band is pressed, and its look has no background and colorNeutralForegroundOnBrand.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PopupRow_Pressed_TakesTheSubtlePress()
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
        Element month = app.FindByRole(SemanticsRole.ListBox)[0];
        (int x, int y) = app.CenterOf(month);
        NodeHandle middle = Chosen(app, month);
        NodeHandle below = Looks(app, Named(app, month, "February")).Plain;

        app.Pointer.Move(x, y + 40);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        Resolved pressed = Resolve(app, below);
        app.Pointer.Move(600, y + 40);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        Resolved after = Resolve(app, below);
        app.Pointer.Move(x, y);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        Resolved onBand = Resolve(app, Looks(app, middle).Chosen);
        PseudoState middleState = app.Tree.Nodes.GetRef(middle).Pseudo & PseudoState.Pressed;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(
            (PseudoState.Pressed, (Paint?)c.ColorSubtleBackgroundPressed, (Color?)c.ColorNeutralForeground1Pressed),
            (pressed.State & PseudoState.Pressed, pressed.Background, pressed.Foreground)
        );
        Assert.Equal(((Paint?)null, (Color?)c.ColorNeutralForeground1), (after.Background, after.Foreground));
        Assert.Equal(
            (PseudoState.Pressed, (Paint?)null, (Color?)c.ColorNeutralForegroundOnBrand),
            (middleState, onBand.Background, onBand.Foreground)
        );
    }

    /// <summary>
    /// The popup's confirm and cancel buttons take the subtle button's hover and press, and the confirm button the disabled text's
    /// color, with no hover, while the columns make no date.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a row of a date picker with 2000-01-30 chosen, its popup open with the focus on the
    ///   month.
    ///
    /// Steps:
    /// - For the button named "OK" and the one named "Cancel": read it; move the pointer over it; read; press; read; move off and
    ///   release.
    /// - Focus the month and press Down, which makes February 30th; move the pointer over both; read both.
    ///
    /// Expected:
    /// - At rest no background and colorNeutralForeground1; hovered colorSubtleBackgroundHover and colorNeutralForeground1Hover;
    ///   pressed colorSubtleBackgroundPressed and colorNeutralForeground1Pressed.
    /// - With no date: OK with no background in colorNeutralForegroundDisabled, Cancel hovered as before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PopupButtons_HoverPressAndDisabled()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 30)))),
            English(Light) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);
        Element[] buttons = [app.FindByRole(SemanticsRole.Button, "OK")[0], app.FindByRole(SemanticsRole.Button, "Cancel")[0]];

        Resolved Over(Element button)
        {
            (int x, int y) = app.CenterOf(button);
            app.Pointer.Move(x, y);
            _ = app.PumpAndSettle();
            return Resolve(app, button.Node);
        }

        (Paint?, Color?) hover = (c.ColorSubtleBackgroundHover, c.ColorNeutralForeground1Hover);
        foreach (Element button in buttons)
        {
            Resolved rest = Resolve(app, button.Node);
            Resolved hovered = Over(button);
            app.Pointer.Down();
            _ = app.PumpAndSettle();
            Resolved pressed = Resolve(app, button.Node);
            app.Pointer.Move(1, 599);
            app.Pointer.Up();
            _ = app.PumpAndSettle();

            Assert.Equal(((Paint?)null, (Color?)c.ColorNeutralForeground1), (rest.Background, rest.Foreground));
            Assert.Equal(hover, (hovered.Background, hovered.Foreground));
            Assert.Equal(
                ((Paint?)c.ColorSubtleBackgroundPressed, (Color?)c.ColorNeutralForeground1Pressed),
                (pressed.Background, pressed.Foreground)
            );
        }

        // The press moved the focus to the button.
        _ = app.Focus(app.FindByRole(SemanticsRole.ListBox)[0]);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        Resolved disabled = Over(buttons[0]);
        Resolved cancel = Over(buttons[1]);

        Assert.Equal(
            (PseudoState.Disabled, (Paint?)null, (Color?)c.ColorNeutralForegroundDisabled),
            (disabled.State & PseudoState.Disabled, disabled.Background, disabled.Foreground)
        );
        Assert.Equal(hover, (cancel.Background, cancel.Foreground));
    }

    /// <summary>
    /// The columns and the two buttons of the popup show Fluent's focus ring of strokeWidthThick inside them while the keyboard moves
    /// the focus onto them, and no ring without the focus or once the pointer was the last input.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant (Windows' black high contrast for that one), in "en", of a row of a date picker with
    ///   2000-01-10 chosen, its popup open by the keyboard, which focuses the first column.
    ///
    /// Steps:
    /// - Read the rings of the three columns, OK, and Cancel; press Tab and read again, four times. Press Shift+Tab four times, then
    ///   press the pointer on the second column's chosen row and read.
    ///
    /// Expected:
    /// - Each read shows one ring, on the stop the focus is on, in the order of the columns, OK, and Cancel: colorStrokeFocus2, 2
    ///   wide; in high contrast the theme's ring of the OS's colors, white (the window's text) outside black (the window)
    ///   (Issue #1814).
    /// - None after the pointer's press.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task PopupStops_ShowTheFocusRing(ThemeVariant variant)
    {
        SystemAppearance appearance = Appearance(variant);
        FluentTheme theme = FluentTheme.Create(variant, Density.Standard, null, appearance.Contrast);
        InnerRing ring =
            variant == ThemeVariant.HighContrast
                ? new InnerRing(Color.FromRgb(0xFFFFFF), 1, Color.FromRgb(0x000000))
                : new InnerRing(theme.Colors.ColorStrokeFocus2, 2);
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)))),
            English(appearance) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);
        IReadOnlyList<Element> columns = app.FindByRole(SemanticsRole.ListBox);
        NodeHandle[] stops =
        [
            .. columns.Select(column => column.Node),
            app.FindByRole(SemanticsRole.Button, "OK")[0].Node,
            app.FindByRole(SemanticsRole.Button, "Cancel")[0].Node,
        ];

        InnerRing?[] Rings() => [.. stops.Select(stop => Resolve(app, stop).Ring)];

        for (int at = 0; at < stops.Length; at++)
        {
            var expected = new InnerRing?[stops.Length];
            expected[at] = ring;
            Assert.Equal(expected, Rings());
            _ = at < stops.Length - 1 && app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 4; i++)
        {
            _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        }

        (int x, int y) = app.CenterOf(columns[1]);
        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.All(Rings(), one => Assert.Null(one));
    }

    /// <summary>
    /// A frame in which a column of the themed popup turns by a row, the chosen look and the confirm button's state following it,
    /// allocates nothing, by the keyboard and by the wheel with the row under the pointer changing its hover.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a row of a date picker with 2000-01-30 chosen, its popup open with the focus on the month;
    ///   the pointer over the month's column in the wheel's case; 40 turns of warm-up.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 1,000 runs that turn the month down on an even index and up on an odd one,
    ///   by a key or a notch of the wheel, and settle.
    ///
    /// Expected:
    /// - The month is February after a turn down, whose 30th disables the confirm button; 0 bytes in every window.
    /// </remarks>
    /// <param name="wheel">Whether the wheel turns the column, else the keys.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThemedColumn_Turning_AllocatesNothing(bool wheel)
    {
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(picker = Fluent.DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 30)))),
            English(Light) with
            {
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        Open(app, picker);
        Element month = app.FindByRole(SemanticsRole.ListBox)[0];
        NodeHandle ok = app.FindByRole(SemanticsRole.Button, "OK")[0].Node;
        (int x, int y) = app.CenterOf(month);
        if (wheel)
        {
            app.Pointer.Move(x, y + 40);
            _ = app.PumpAndSettle();
        }

        void Turn(int index)
        {
            bool down = (index & 1) == 0;
            if (wheel)
            {
                app.Input.Handle(
                    new PointerInput(
                        PointerInputKind.Wheel,
                        x,
                        y + 40,
                        PointerButton.None,
                        PointerButtons.None,
                        KeyModifiers.None,
                        0,
                        app.Time.Elapsed,
                        PointerType.Mouse,
                        new Vector2(0, down ? 100 : -100)
                    )
                );
            }
            else
            {
                _ = app.Keyboard.Press(down ? Key.Down : Key.Up);
            }

            _ = app.PumpAndSettle();
        }

        Turn(0);
        string? turned = app.Tree.PartAccessibilityOf(Chosen(app, month))?.Name;
        PseudoState confirm = app.Tree.Nodes.GetRef(ok).Pseudo & PseudoState.Disabled;
        Turn(1);
        for (int i = 0; i < 40; i++)
        {
            Turn(i);
        }

        Assert.Equal(("February", PseudoState.Disabled), (turned, confirm));
        _ = PerformanceAssert.DoesNotAllocate(1_000, Turn);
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

    // The row of a column that an item's name names.
    private static NodeHandle Named(HeadlessApp app, Element column, string name) =>
        Children(app, column.Node).First(row => app.Tree.PartAccessibilityOf(row)?.Name == name);

    // A node's look in the states it is in now: its own values with the looks of its states over them, in the order the frame lays
    // them (WindowFrames' LookOrder).
    private static Resolved Resolve(HeadlessApp app, NodeHandle node)
    {
        NodeVisual visual = VisualOf(app, node);
        PseudoState state = app.Tree.Nodes.GetRef(node).Pseudo;
        var look = new Resolved(state, visual.Background, visual.BorderPaint, visual.Foreground, null);
        foreach (PseudoState one in LookOrder)
        {
            if ((state & one) != 0 && visual.States?.Of(one) is { } over)
            {
                look = new Resolved(
                    state,
                    over.Background ?? look.Background,
                    over.BorderPaint ?? look.Border,
                    over.Foreground ?? look.Foreground,
                    over.InnerRing ?? look.Ring
                );
            }
        }

        return look;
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

    // A node's states and its look in them.
    private readonly record struct Resolved(PseudoState State, Paint? Background, Paint? Border, Color? Foreground, InnerRing? Ring);

    // A rectangle a draw function filled, with its color and the horizontal scale it is under.
    private readonly record struct Drawn(float X, float Y, float Width, float Height, Color Color, float Scale);
}
