using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The date pickers and the segmented fields of row B12 in the Fluent theme (design §13.1, "The date and time group", "行 B9 とつなぐ
// PR で決めた細部", question 1): the fields take the Fluent text field's box (react-input's useInputStyles.styles.ts) with the
// month's icon of Fluent v9's DatePicker (react-datepicker-compat's useDatePicker.tsx), and the popup its surface
// (useDatePickerStyles.styles.ts), at microsoft/fluentui f9720c35, read through the theme's tokens. The headless clock starts on
// Saturday 2000-01-01, which is today.
public sealed class FluentDateTimeTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// A picker's field is the Fluent text field's medium outline box, with the month's calendar icon of 20 after the text, the
    /// room of a box with a frame after it, and the hand over the box and its text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a picker of one day with 2000-01-10 chosen.
    ///
    /// Steps:
    /// - Pump; read the box's height, corners, border, and background, the paddings of the box and of the field, the icon's glyph
    ///   and size, and the cursors of the box and the field.
    ///
    /// Expected:
    /// - 32 high, corners 4, a border of 1 in colorNeutralStroke1 on colorNeutralBackground1; the box's padding 0, 0, 10, 0 and the
    ///   field's 12, 0, 2, 0; the icon U+F22A of 20; the hand on both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Picker_Field_IsTheInputsBoxWithTheMonthIcon()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(picker = Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10))).Width(300)),
            English(Light)
        );
        _ = app.PumpAndSettle();

        NodeVisual box = Visual(app, picker);
        NodeHandle field = First(app, picker.Node);
        NodeHandle icon = Leaf(app, app.Tree.Nodes.GetRef(field).NextSibling);
        TextLeaf glyph = app.Tree.Nodes.GetRef(icon).Text!;

        Assert.Equal(32f, app.Tree.GetRect(picker.Node).Height);
        Assert.Equal((new CornerRadii(4), (1f, 1f, 1f, 1f)), (box.Radii, BorderOf(app, picker.Node)));
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorNeutralStroke1), (box.Background, box.BorderPaint));
        Assert.Equal(((0f, 0f, 10f, 0f), (12f, 0f, 2f, 0f)), (Pad(app, picker.Node), Pad(app, field)));
        Assert.Equal((char.ConvertFromUtf32(0xF22A), 20f), (glyph.Text.ToString(), app.Tree.TextStyleOf(icon).Size));
        Assert.Equal(
            ((CursorKind?)CursorKind.Hand, (CursorKind?)CursorKind.Hand),
            (app.Tree.Nodes.GetRef(picker.Node).Input!.Cursor, app.Tree.Nodes.GetRef(field).Input!.Cursor)
        );
    }

    /// <summary>
    /// A picker's box shows the error's border while its text is no date it takes, also outside a field; a range shows it on the
    /// field the reading found wrong.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a picker of one day and a picker of a range, empty.
    ///
    /// Steps:
    /// - Type "x" in the day's field and press Enter; read its border. Type 1/10/2000 over it, press Enter, and read it again.
    /// - Type 1/20/2000 in the range's start and 1/10/2000 in its end, and press Enter; read both borders.
    ///
    /// Expected:
    /// - colorPaletteRedBorder2, then colorNeutralStroke1.
    /// - The start colorNeutralStroke1 and the end colorPaletteRedBorder2 (the end is before the start).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Picker_TextItDoesNotTake_HasARedBorder()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element day = default;
        Element range = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    day = Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(null)).Width(300),
                    range = Fluent.CalendarDatePicker(Signal.Create<DateRange?>(null)).Width(400)
                ),
            English(Light)
        );
        _ = app.PumpAndSettle();

        _ = app.Focus(new Element(app.Tree, First(app, day.Node)));
        Replace(app, "x");
        Paint? wrong = Visual(app, day).BorderPaint;
        Replace(app, "1/10/2000");
        Paint? right = Visual(app, day).BorderPaint;

        NodeHandle start = First(app, range.Node);
        NodeHandle end = app.Tree.Nodes.GetRef(start).NextSibling;
        _ = app.Focus(new Element(app.Tree, First(app, start)));
        _ = app.Keyboard.Type("1/20/2000");
        _ = app.Focus(new Element(app.Tree, First(app, end)));
        Replace(app, "1/10/2000");

        Assert.Equal(((Paint?)c.ColorPaletteRedBorder2, (Paint?)c.ColorNeutralStroke1), (wrong, right));
        Assert.Equal(
            ((Paint?)c.ColorNeutralStroke1, (Paint?)c.ColorPaletteRedBorder2),
            (VisualOf(app, start).BorderPaint, VisualOf(app, end).BorderPaint)
        );
    }

    /// <summary>
    /// A range that can be typed is two boxes spacingHorizontalS apart, the icon in the end's box; one that cannot is one box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a picker of a range, and one with AllowTextInput off.
    ///
    /// Steps:
    /// - Pump; read the first picker's gap and its two boxes' paddings, and the second picker's box.
    ///
    /// Expected:
    /// - A gap of 8; the start's box 0, 0, 0, 0 and the end's 0, 0, 10, 0; the second's box 32 high with the icon after its field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_TwoBoxesApart_OrOneWithoutTyping()
    {
        Element typed = default;
        Element shown = default;
        var untyped = new CalendarDatePickerOptions { AllowTextInput = false };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    typed = Fluent.CalendarDatePicker(Signal.Create<DateRange?>(null)).Width(400),
                    shown = Fluent.CalendarDatePicker(Signal.Create<DateRange?>(null), untyped).Width(400)
                ),
            English(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle start = First(app, typed.Node);
        NodeHandle end = app.Tree.Nodes.GetRef(start).NextSibling;
        NodeHandle field = First(app, shown.Node);

        Assert.Equal(8f, app.Tree.GetRect(end).X - app.Tree.GetRect(start).X - app.Tree.GetRect(start).Width);
        Assert.Equal(((0f, 0f, 0f, 0f), (0f, 0f, 10f, 0f)), (Pad(app, start), Pad(app, end)));
        Assert.Equal((32f, false), (app.Tree.GetRect(shown.Node).Height, app.Tree.Nodes.GetRef(field).NextSibling.IsNone));
    }

    /// <summary>
    /// The open popup is Fluent v9's surface around the calendar's cells, and the calendar draws no surface of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a picker of one day with 2000-01-10 chosen.
    ///
    /// Steps:
    /// - Focus the field and press Alt+Down; read the surface's background, border, and corners, the calendar root's background and
    ///   border and height, and the cell of 01-10 and its content.
    ///
    /// Expected:
    /// - colorNeutralBackground1, a border of 1 in colorTransparentStroke, corners 4; the calendar root with no background and no
    ///   border, 330 high (2, the head of 32, the month of 294, and 2: the year view lies over the month's and adds nothing); the
    ///   cell 42 by 42 and its content colorBrandBackgroundInvertedSelected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popup_IsFluentsSurface_AroundTheCalendarsCells()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(picker = Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10))).Width(300)),
            English(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, First(app, picker.Node)));
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        NodeHandle surface = Surface(app);
        NodeHandle calendar = First(app, surface);
        NodeVisual look = VisualOf(app, surface);
        NodeHandle cell = Day(app, new DateOnly(2000, 1, 10));
        Rect rect = app.Tree.GetRect(cell);

        Assert.Equal(
            ((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorTransparentStroke, new CornerRadii(4)),
            (look.Background, look.BorderPaint, look.Radii)
        );
        Assert.Equal((1f, 1f, 1f, 1f), BorderOf(app, surface));
        Assert.Equal(((Paint?)null, (0f, 0f, 0f, 0f)), (app.Tree.Nodes.GetRef(calendar).Visual?.Background, BorderOf(app, calendar)));
        Assert.Equal(330f, app.Tree.GetRect(calendar).Height);
        Assert.Equal((42f, 42f), (rect.Width, rect.Height));
        Assert.Equal((Paint?)c.ColorBrandBackgroundInvertedSelected, VisualOf(app, First(app, cell)).Background);
    }

    /// <summary>
    /// The app's values of PickerStyle win over the theme's on the box and the popup, and CalendarStyle's on the calendar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a picker of one day with 2000-01-10 chosen, whose PickerStyle sets the background, the
    ///   border, the text's color, the radius, the hover, and the popup's background, and whose CalendarStyle sets the chosen day's
    ///   background, all to red or 8.
    ///
    /// Steps:
    /// - Pump; read the box. Open the popup; read the surface and the chosen day's content.
    ///
    /// Expected:
    /// - The box red with a red border, corners 8, the field's text red, the hover the app's; the surface and the day red.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsStyles_WinOverTheThemes()
    {
        var hover = new PaintStyle { Background = Red };
        var style = new PickerStyle
        {
            Background = Red,
            Border = Red,
            Foreground = Red,
            Radius = 8,
            Hovered = hover,
            PanelBackground = Red,
        };
        var calendar = new CalendarStyle { Selected = new PaintStyle { Background = Red } };
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(picker = Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10)), null, calendar, style).Width(300)),
            English(Light)
        );
        _ = app.PumpAndSettle();
        NodeVisual box = Visual(app, picker);
        NodeHandle field = First(app, picker.Node);
        (Paint?, Paint?, CornerRadii, Color?, PaintStyle?) seen = (
            box.Background,
            box.BorderPaint,
            box.Radii,
            VisualOf(app, field).Foreground,
            box.States!.Hovered
        );

        _ = app.Focus(new Element(app.Tree, field));
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        NodeHandle surface = Surface(app);

        Assert.Equal(((Paint?)Red, (Paint?)Red, new CornerRadii(8), (Color?)Red, (PaintStyle?)hover), seen);
        Assert.Equal((Paint?)Red, VisualOf(app, surface).Background);
        Assert.Equal((Paint?)Red, VisualOf(app, First(app, Day(app, new DateOnly(2000, 1, 10)))).Background);
    }

    /// <summary>
    /// The date pickers in the light, dark, and high-contrast themes match their goldens: an open picker of one day over a picker of
    /// a range, a range that cannot be typed, an empty picker with its hint, a disabled one, and one in a field with an error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 by 480 drawn by WARP, in "en" and the variant's appearance, of those parts; the first picker opened
    ///   with Alt+Down on 2000-01-10.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-date-pickers-light.png, fluent-date-pickers-dark.png, or fluent-date-pickers-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-date-pickers-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-date-pickers-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-date-pickers-high-contrast.png")]
    public async Task DatePickers_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        Element open = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Column(open = Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10))).Width(260)).Width(340),
                        Column(
                                Fluent.CalendarDatePicker(
                                    Signal.Create<DateRange?>(new DateRange(new DateOnly(2000, 1, 3), new DateOnly(2000, 1, 7)))
                                ),
                                Fluent.CalendarDatePicker(
                                    Signal.Create<DateRange?>(new DateRange(new DateOnly(2000, 1, 3), new DateOnly(2000, 1, 7))),
                                    new CalendarDatePickerOptions { AllowTextInput = false }
                                ),
                                Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(null)),
                                Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10))).Disabled(true),
                                Fluent.Field(
                                    Elements.Text("Due"),
                                    () => Fluent.CalendarDatePicker(Signal.Create<DateOnly?>(null)),
                                    new FieldOptions
                                    {
                                        Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "This is wrong.")),
                                    }
                                )
                            )
                            .Gap(12)
                            .Width(360)
                    )
                    .Padding(16)
                    .Gap(24),
            English(Appearance(variant)) with
            {
                Width = 760,
                Height = 480,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, First(app, open.Node)));
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// A press on the room of a range's box beside its segments focuses the first segment of that box's field, and one between the
    /// two boxes leaves the focus (Issue #2091).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a range of dates and times of no value.
    ///
    /// Steps:
    /// - Press inside the end of the first box; inside the start of the second; in the middle of the gap between them. Read the
    ///   focus after each.
    ///
    /// Expected:
    /// - The start's month; the end's month twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RangeField_APressBesideTheSegments_FocusesThatSide()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(Fluent.DateTimeRangeField(Signal.Create<DateTime?>(null), Signal.Create<DateTime?>(null))),
            English(Light)
        );
        _ = app.PumpAndSettle();
        IReadOnlyList<Element> segments = app.FindByRole(SemanticsRole.SpinButton);
        (NodeHandle start, NodeHandle end) = (segments[0].Node, segments[6].Node);
        Rect BoxOf(NodeHandle segment) => app.Tree.WindowBoxOf(app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(segment).Parent).Parent);
        (Rect first, Rect second) = (BoxOf(start), BoxOf(end));
        NodeHandle Press(float x)
        {
            app.Pointer.Click((int)x, (int)(first.Y + (first.Height / 2)));
            _ = app.PumpAndSettle();
            return app.Tree.MainWindow.Focus.Focused;
        }

        NodeHandle one = Press(first.X + first.Width - 5);
        NodeHandle two = Press(second.X + 5);
        NodeHandle gap = Press((first.X + first.Width + second.X) / 2);

        Assert.True(second.X > first.X + first.Width);
        Assert.Equal((start, end, end), (one, two, gap));
    }

    /// <summary>
    /// A segmented field is the Fluent text field's medium outline box around its segments; an empty segment shows its hint in the
    /// placeholder's color and a filled one the text's, and the focus lays the OS's colors of a selection over the segment with
    /// corners of borderRadiusSmall.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of an empty date and time field.
    ///
    /// Steps:
    /// - Pump; read the box and the first segment (the month). Focus the month and type 1; read the month again.
    ///
    /// Expected:
    /// - The box 32 high, corners 4, a border of 1 in colorNeutralStroke1 on colorNeutralBackground1, padded 10 after; the
    ///   segments' row padded 12 before and 2 after, then the calendar's button with the month's icon (U+F22A) of 20, as the
    ///   calendar date picker's (design §13.1, "カレンダーのボタン（行 B12a）"); the month colorNeutralForeground4 with the focus's look of the tree's selection colors and corners 2; after
    ///   the 1, colorNeutralForeground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_IsTheInputsBox_AndItsSegmentsTakeTheirColors()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = Fluent.DateTimeField(Signal.Create<DateTime?>(null)).Width(300)),
            English(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle box = First(app, field.Node);
        NodeVisual look = VisualOf(app, box);
        NodeHandle month = app.FindByRole(SemanticsRole.SpinButton)[0].Node;
        Color? hinted = VisualOf(app, month).Foreground;
        _ = app.Focus(new Element(app.Tree, month));
        _ = app.Keyboard.Type("1");
        _ = app.PumpAndSettle();
        NodeVisual segment = VisualOf(app, month);

        Assert.Equal(32f, app.Tree.GetRect(box).Height);
        Assert.Equal((new CornerRadii(4), (1f, 1f, 1f, 1f)), (look.Radii, BorderOf(app, box)));
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorNeutralStroke1), (look.Background, look.BorderPaint));
        NodeHandle row = First(app, box);
        NodeHandle icon = Leaf(app, app.Tree.Nodes.GetRef(row).NextSibling);
        Assert.Equal(((0f, 0f, 10f, 0f), (12f, 0f, 2f, 0f)), (Pad(app, box), Pad(app, row)));
        Assert.Equal((char.ConvertFromUtf32(0xF22A), 20f), (app.Tree.Nodes.GetRef(icon).Text!.Text.ToString(), app.Tree.TextStyleOf(icon).Size));
        Assert.Equal(((Color?)c.ColorNeutralForeground4, (Color?)c.ColorNeutralForeground1), (hinted, segment.Foreground));
        Assert.Equal(
            (
                new PaintStyle { Background = app.Tree.TextEditing.SelectionBackground, Foreground = app.Tree.TextEditing.SelectionForeground },
                new CornerRadii(2)
            ),
            (segment.States!.Focus!.Focused!.Value, segment.Radii)
        );
    }

    /// <summary>
    /// A frame that moves the focus between the segments allocates nothing, in the primitive's field and in the Fluent field: the
    /// accessibility tree reads each segment's text again for the two segments' nodes, and gets the string it had (Issue #1537).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a date and time field of 2000-01-10 10:30, the primitive's or the Fluent one, with its
    ///   month focused and the accessibility tree made.
    ///
    /// Steps:
    /// - 1,000 runs in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, after 200 to warm up: press Right or Left in turn
    ///   and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <param name="themed">Whether the field is the Fluent one.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FocusMoves_AllocateNothing(bool themed)
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 10, 30, 0, DateTimeKind.Unspecified));
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(themed ? Fluent.DateTimeField(value) : Primitive.DateTimeField(value)),
            English(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.SpinButton)[0]);
        _ = app.AccessibilityTree();
        Key[] keys = [Key.Right, Key.Left];

        void Move(int i)
        {
            _ = app.Keyboard.Press(keys[i & 1]);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Move);
    }

    /// <summary>
    /// A range of segmented fields is two boxes spacingHorizontalS apart, and the end's shows the error's border when it is before
    /// the start, also outside a field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a range field from 2000-01-20 10:00 to 2000-01-10 10:00 as the app wrote them, and a
    ///   button.
    ///
    /// Steps:
    /// - Pump; read the gap between the two boxes. Focus the end's first segment, press Up, then Down, then move the focus to the
    ///   button; read both borders.
    ///
    /// Expected:
    /// - A gap of 8; the start colorNeutralStroke1 and the end colorPaletteRedBorder2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RangeField_TwoBoxesApart_TheEndRedBeforeTheStart()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element field = default;
        Element other = default;
        Signal<DateTime?> from = Signal.Create<DateTime?>(new DateTime(2000, 1, 20, 10, 0, 0));
        Signal<DateTime?> to = Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 10, 0, 0));
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = Fluent.DateTimeRangeField(from, to).Width(600), other = Primitive.Button(Elements.Text("B"), () => { })),
            English(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle start = First(app, First(app, field.Node));
        NodeHandle end = app.Tree.Nodes.GetRef(start).NextSibling;
        float gap = app.Tree.GetRect(end).X - app.Tree.GetRect(start).X - app.Tree.GetRect(start).Width;
        NodeHandle segment = app.FindByRole(SemanticsRole.SpinButton).First(n => Within(app, n.Node, end)).Node;
        _ = app.Focus(new Element(app.Tree, segment));
        _ = app.Keyboard.Press(Key.Up);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Focus(other);

        _ = app.PumpAndSettle();

        Assert.Equal(8f, gap);
        Assert.Equal(
            ((Paint?)c.ColorNeutralStroke1, (Paint?)c.ColorPaletteRedBorder2),
            (VisualOf(app, start).BorderPaint, VisualOf(app, end).BorderPaint)
        );
    }

    /// <summary>
    /// The segmented fields in the light, dark, and high-contrast themes match their goldens: a field with a value whose month holds
    /// the focus, an empty one with its hints, one with seconds in 24 hours, a disabled one, a range whose end is before its start
    /// after a reading, and a field in a form field with an error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 by 360 drawn by WARP, in "en" and the variant's appearance, of those parts.
    ///
    /// Steps:
    /// - Read the range by focusing its end and then the first field's month; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-date-time-fields-light.png, fluent-date-time-fields-dark.png, or
    ///   fluent-date-time-fields-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-date-time-fields-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-date-time-fields-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-date-time-fields-high-contrast.png")]
    public async Task DateTimeFields_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        Element range = default;
        var seconds = new DateTimeFieldOptions { ShowSeconds = true, Use24HourFormat = true };
        Signal<DateTime?> from = Signal.Create<DateTime?>(new DateTime(2000, 1, 20, 10, 0, 0));
        Signal<DateTime?> to = Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 10, 0, 0));
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.DateTimeField(Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 10, 30, 0))),
                        Fluent.DateTimeField(Signal.Create<DateTime?>(null)),
                        Fluent.DateTimeField(Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 22, 30, 15)), seconds),
                        Fluent.DateTimeField(Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 10, 30, 0))).Disabled(true),
                        range = Fluent.DateTimeRangeField(from, to),
                        Fluent.Field(
                            Elements.Text("When"),
                            () => Fluent.DateTimeField(Signal.Create<DateTime?>(null)),
                            new FieldOptions { Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "This is wrong.")) }
                        )
                    )
                    .Gap(12)
                    .Width(420)
                    .Padding(16),
            English(Appearance(variant)) with
            {
                Width = 760,
                Height = 360,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle end = app.Tree.Nodes.GetRef(First(app, First(app, range.Node))).NextSibling;
        NodeHandle[] segments = [.. app.FindByRole(SemanticsRole.SpinButton).Select(n => n.Node)];
        _ = app.Focus(new Element(app.Tree, segments.First(n => Within(app, n, end))));
        _ = app.Keyboard.Press(Key.Up);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Focus(new Element(app.Tree, segments[0]));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The segmented fields' calendars in the light, dark, and high-contrast themes match their goldens: a field whose calendar is
    /// open, with the month's icon at the end of each box as a calendar date picker's, and a range with a button on each side (design
    /// §13.1, "カレンダーのボタン（行 B12a）", "テーマと見本").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 by 480 drawn by WARP, in "en" and the variant's appearance, of a field of 2000-01-10 10:30 and a range of
    ///   2000-01-10 10:00 to 2000-01-11 09:00.
    ///
    /// Steps:
    /// - Focus the field's month and press Alt+Down; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-date-time-calendar-light.png, fluent-date-time-calendar-dark.png, or
    ///   fluent-date-time-calendar-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-date-time-calendar-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-date-time-calendar-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-date-time-calendar-high-contrast.png")]
    public async Task DateTimeCalendars_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Column(Fluent.DateTimeField(Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 10, 30, 0)))).Width(300),
                        Fluent.DateTimeRangeField(
                            Signal.Create<DateTime?>(new DateTime(2000, 1, 10, 10, 0, 0)),
                            Signal.Create<DateTime?>(new DateTime(2000, 1, 11, 9, 0, 0))
                        )
                    )
                    .Padding(16)
                    .Gap(24),
            English(Appearance(variant)) with
            {
                Width = 760,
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

    private static bool Within(HeadlessApp app, NodeHandle node, NodeHandle ancestor)
    {
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (at == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static HeadlessOptions English(SystemAppearance appearance) => Options(appearance) with { SupportedLocales = [CldrLocales.En] };

    // The OS's appearance of a variant: Windows' black high contrast for the goldens, as the inputs' goldens.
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

    // Selects the focused field's text, types over it, and presses Enter.
    private static void Replace(HeadlessApp app, string text)
    {
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Keyboard.Type(text);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
    }

    // The focusable cell of a day, whose name holds its whole date.
    private static NodeHandle Day(HeadlessApp app, DateOnly date)
    {
        string whole = date.ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return app.FindByRole(SemanticsRole.GridCell)
            .First(c => app.AccessibilityOf(c).Name!.Contains(whole, StringComparison.Ordinal) && app.AccessibilityOf(c).IsFocusable)
            .Node;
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

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeHandle Leaf(HeadlessApp app, NodeHandle node)
    {
        while (!app.Tree.Nodes.GetRef(node).FirstChild.IsNone)
        {
            node = app.Tree.Nodes.GetRef(node).FirstChild;
        }

        return node;
    }

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static (float Left, float Top, float Right, float Bottom) Pad(HeadlessApp app, NodeHandle node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Padding);

    private static (float Left, float Top, float Right, float Bottom) BorderOf(HeadlessApp app, NodeHandle node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Border);

    private static (float Left, float Top, float Right, float Bottom) Four(EdgeInsets<LengthPercentage> edges) =>
        (edges.Left.ResolveOrZero(0), edges.Top.ResolveOrZero(0), edges.Right.ResolveOrZero(0), edges.Bottom.ResolveOrZero(0));
}
