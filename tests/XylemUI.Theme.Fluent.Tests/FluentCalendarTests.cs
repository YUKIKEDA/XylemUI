using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The calendar of row B12 in the Fluent theme (design §13.1, "The date and time group", "テーマ"): WinUI's sizes
// (CalendarView_themeresources.xaml at microsoft/microsoft-ui-xaml 3f2cbed) and the colors of Fluent v9's calendar
// (react-calendar-compat's useCalendarDayGridStyles.styles.ts and useCalendarPickerStyles.styles.ts at microsoft/fluentui 1f59fc2),
// read through the theme's tokens. The headless clock starts on Saturday 2000-01-01, which is today.
public sealed class FluentCalendarTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// A day's cell is WinUI's 40 with 1 around it, and its content takes Fluent's colors of its state: a day chosen, today, a day
    /// outside the month, a disabled day, and the hover of a day that can be pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with 2000-01-12 chosen and 2000-01-20 disabled.
    ///
    /// Steps:
    /// - Pump; read the rectangle of 01-12's cell, and the look of the content of 01-12, 01-01, 1999-12-26, 01-20, and 01-13.
    ///
    /// Expected:
    /// - A cell of 42 by 42 (40 and 1 on each side) with a focus ring of strokeWidthThick.
    /// - 01-12: colorBrandBackgroundInvertedSelected, a stroke of colorBrandStroke1, colorNeutralForeground1Static.
    /// - 01-01: colorBrandBackground in a circle (a radius of 20), colorNeutralForegroundOnBrand.
    /// - 12-26: colorNeutralForeground4; 01-20: colorNeutralForegroundDisabled; neither has a hover.
    /// - 01-13: transparent, hovered colorBrandBackgroundInvertedHover with colorNeutralForeground1Static, the medium radius.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Days_TakeWinUISizes_AndFluentColorsOfTheirState()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = theme.Colors;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        var options = new CalendarOptions { DayDisabled = d => d == new DateOnly(2000, 1, 20) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value, options), English(Light));
        _ = app.PumpAndSettle();

        Rect cell = app.Tree.GetRect(Day(app, new DateOnly(2000, 1, 12)));
        NodeVisual chosen = Content(app, new DateOnly(2000, 1, 12));
        NodeVisual today = Content(app, new DateOnly(2000, 1, 1));
        NodeVisual outside = Content(app, new DateOnly(1999, 12, 26));
        NodeVisual disabled = Content(app, new DateOnly(2000, 1, 20));
        NodeVisual plain = Content(app, new DateOnly(2000, 1, 13));

        Assert.Equal((42f, 42f), (cell.Width, cell.Height));
        Assert.Equal(
            theme.Sizes.StrokeWidths.StrokeWidthThick,
            app.Tree.Nodes.GetRef(Day(app, new DateOnly(2000, 1, 12))).Visual!.States!.Focus!.FocusVisible!.Value.InnerRing!.Value.Width
        );
        Assert.Equal(
            ((Paint?)c.ColorBrandBackgroundInvertedSelected, (Paint?)c.ColorBrandStroke1, (Color?)c.ColorNeutralForeground1Static),
            (chosen.Background, chosen.BorderPaint, chosen.Foreground)
        );
        Assert.Equal(
            ((Paint?)c.ColorBrandBackground, (Color?)c.ColorNeutralForegroundOnBrand, new CornerRadii(20)),
            (today.Background, today.Foreground, today.Radii)
        );
        Assert.Equal((Color?)c.ColorNeutralForeground4, outside.Foreground);
        Assert.Equal((Color?)c.ColorNeutralForegroundDisabled, disabled.Foreground);
        Assert.Equal(default(PaintStyle), outside.States!.Hovered);
        Assert.Equal(default(PaintStyle), disabled.States!.Hovered);
        Assert.Equal((Paint?)c.ColorTransparentBackground, plain.Background);
        Assert.Equal(
            new PaintStyle { Background = c.ColorBrandBackgroundInvertedHover, Foreground = c.ColorNeutralForeground1Static },
            plain.States!.Hovered
        );
        Assert.Equal(new CornerRadii(theme.Radii.BorderRadiusMedium), plain.Radii);
    }

    /// <summary>
    /// A range's ends are chosen days, the days between lie in the light background without the stroke, and the app's looks of
    /// CalendarStyle win over the theme's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of a range from 2000-01-10 to 2000-01-12, whose style sets RangeMiddle's
    ///   background to red and the weekend's text to red.
    ///
    /// Steps:
    /// - Pump; read the content of 01-10, 01-11, and Sunday 01-16.
    ///
    /// Expected:
    /// - 01-10: colorBrandBackgroundInvertedSelected with colorBrandStroke1; 01-11: red with a transparent stroke; 01-16's text red.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_AndTheAppsStyle()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<DateRange?> value = Signal.Create<DateRange?>(new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)));
        var style = new CalendarStyle
        {
            RangeMiddle = new PaintStyle { Background = Red },
            WeekendForeground = Red,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value, style: style), English(Light));
        _ = app.PumpAndSettle();

        NodeVisual start = Content(app, new DateOnly(2000, 1, 10));
        NodeVisual middle = Content(app, new DateOnly(2000, 1, 11));
        NodeVisual sunday = Content(app, new DateOnly(2000, 1, 16));

        Assert.Equal(((Paint?)c.ColorBrandBackgroundInvertedSelected, (Paint?)c.ColorBrandStroke1), (start.Background, start.BorderPaint));
        Assert.Equal(((Paint?)new Paint(Red), (Paint?)default(Color)), (middle.Background, middle.BorderPaint));
        Assert.Equal((Color?)Red, sunday.Foreground);
    }

    /// <summary>
    /// The calendar follows the theme: when the OS turns dark, the root and the days take the dark tokens, with no cell made again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with 2000-01-12 chosen.
    ///
    /// Steps:
    /// - Pump; turn the OS dark; pump; read the root's background and 01-12's content.
    ///
    /// Expected:
    /// - The dark colorNeutralBackground1 and colorBrandBackgroundInvertedSelected; 01-12's content is the same node as before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Theme_TurnsDark_OnTheSameCells()
    {
        FluentColors dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null).Colors;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        Element calendar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => calendar = Fluent.Calendar(value), English(Light));
        _ = app.PumpAndSettle();
        Handle<UiNode> before = app.Tree.Nodes.GetRef(Day(app, new DateOnly(2000, 1, 12))).FirstChild;

        app.SetSystemAppearance(Dark);
        _ = app.PumpAndSettle();

        Assert.Equal((Paint?)dark.ColorNeutralBackground1, Visual(app, calendar).Background);
        Assert.Equal((Paint?)dark.ColorBrandBackgroundInvertedSelected, Content(app, new DateOnly(2000, 1, 12)).Background);
        Assert.Equal(before, app.Tree.Nodes.GetRef(Day(app, new DateOnly(2000, 1, 12))).FirstChild);
    }

    /// <summary>
    /// The arrows inside the month allocate nothing in the Fluent calendar either: the theme makes no content for them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with 2000-01-12 chosen and focused; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press Right, Down, Left, or Up in turn and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Arrows_AllocateNothing()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value), English(Light));
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, Day(app, new DateOnly(2000, 1, 12))));
        _ = app.AccessibilityTree();
        Key[] keys = [Key.Right, Key.Down, Key.Left, Key.Up];

        void Arrow(int i)
        {
            _ = app.Keyboard.Press(keys[i & 3]);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 200; i++)
        {
            Arrow(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
    }

    /// <summary>
    /// A day's content that the app makes (CalendarOptions.Day) takes the place of the theme's, and the cell keeps the theme's size
    /// and focus ring (design §13.1, "テーマ", PR #1150's decision 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with 2000-01-12 chosen, whose Day makes a box of 10 by 10 with a red
    ///   background for each day.
    ///
    /// Steps:
    /// - Pump; read 01-12's cell's rectangle and focus ring, and its content's size and background.
    ///
    /// Expected:
    /// - A cell of 42 by 42 with a focus ring of strokeWidthThick; the content 10 by 10 and red, not the theme's 40 by 40 in
    ///   colorBrandBackgroundInvertedSelected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsDay_ChangesTheContent_AndKeepsTheCell()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        var options = new CalendarOptions { Day = static (_, _) => Box().Width(10).Height(10).Background(Red) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value, options), English(Light));
        _ = app.PumpAndSettle();

        Handle<UiNode> cell = Day(app, new DateOnly(2000, 1, 12));
        Rect rect = app.Tree.GetRect(cell);
        Rect content = app.Tree.GetRect(app.Tree.Nodes.GetRef(cell).FirstChild);
        PaintStyle? focused = app.Tree.Nodes.GetRef(cell).Visual!.States!.Focus!.FocusVisible;

        Assert.Equal((42f, 42f), (rect.Width, rect.Height));
        Assert.Equal(theme.Sizes.StrokeWidths.StrokeWidthThick, focused!.Value.InnerRing!.Value.Width);
        Assert.Equal((10f, 10f), (content.Width, content.Height));
        Assert.Equal((Paint?)new Paint(Red), Content(app, new DateOnly(2000, 1, 12)).Background);
    }

    /// <summary>
    /// The head puts the title on the left over the width the two buttons leave, and the buttons for the period before and after,
    /// each Fluent's medium icon button, on its right (design §13.1, "テーマ", PR #1150's decision 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day, none chosen: one month of 7 columns of 42.
    ///
    /// Steps:
    /// - Pump; read the rectangles of the title, the previous button, and the next button.
    ///
    /// Expected:
    /// - The title 294 - 2 × IconButtonMedium wide; each button IconButtonMedium square; the previous button at the title's right
    ///   edge and the next at the previous button's; all three on one line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Head_TitleLeft_TwoButtonsRight()
    {
        float button = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Sizes.IconButtonMedium;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value), English(Light));
        _ = app.PumpAndSettle();

        Rect title = app.Tree.GetRect(app.FindByRole(SemanticsRole.Button, "Select year")[0].Node);
        Rect previous = app.Tree.GetRect(app.FindByRole(SemanticsRole.Button, "Previous month")[0].Node);
        Rect next = app.Tree.GetRect(app.FindByRole(SemanticsRole.Button, "Next month")[0].Node);

        Assert.Equal(((7 * 42f) - (2 * button), button), (title.Width, title.Height));
        Assert.Equal((button, button, button, button), (previous.Width, previous.Height, next.Width, next.Height));
        Assert.Equal((title.X + title.Width, previous.X + previous.Width), (previous.X, next.X));
        Assert.Equal((title.Y, title.Y), (previous.Y, next.Y));
    }

    /// <summary>
    /// The year view lies over the month view under the head: the calendar keeps the month's height in both views, and what follows
    /// it starts at its bottom.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a column of a calendar of one day, none chosen, and a box of 10 after it.
    ///
    /// Steps:
    /// - Pump; read the calendar's and the box's rectangles; click the title ("Select year"); pump; read them again.
    ///
    /// Expected:
    /// - In both views, the calendar 1 + 2 + IconButtonMedium + 7 × 42 + 2 + 1 high (the head and the month's 7 rows of 42 inside the
    ///   inset of 2 and the border of 1), and the box at the calendar's bottom.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task YearView_LiesOverTheMonth_AndKeepsItsHeight()
    {
        float button = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Sizes.IconButtonMedium;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Element calendar = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                calendar = Fluent.Calendar(value);
                after = Box().Width(10).Height(10);
                return Column(calendar, after);
            },
            English(Light)
        );
        _ = app.PumpAndSettle();
        (float, float) month = Heights(app, calendar, after);
        app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "Select year")[0]);
        _ = app.PumpAndSettle();

        float high = 1 + 2 + button + (7 * 42f) + 2 + 1;
        Assert.Equal((high, high), month);
        Assert.Equal((high, high), Heights(app, calendar, after));
    }

    /// <summary>
    /// The app's values of CalendarStyle win over the theme's also after the theme changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with 2000-01-12 chosen, whose style sets Selected's background to red
    ///   and the radius to 2.
    ///
    /// Steps:
    /// - Pump; turn the OS dark; pump; read the content of 01-12 and of 01-13.
    ///
    /// Expected:
    /// - 01-12: red, with the dark colorBrandStroke1 that the style leaves to the theme, and a radius of 2; 01-13: a radius of 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsStyle_WinsAfterTheThemeTurnsDark()
    {
        FluentColors dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null).Colors;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        var style = new CalendarStyle
        {
            Selected = new PaintStyle { Background = Red },
            Radius = 2,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value, style: style), English(Light));
        _ = app.PumpAndSettle();

        app.SetSystemAppearance(Dark);
        _ = app.PumpAndSettle();
        NodeVisual chosen = Content(app, new DateOnly(2000, 1, 12));
        NodeVisual plain = Content(app, new DateOnly(2000, 1, 13));

        Assert.Equal(
            ((Paint?)new Paint(Red), (Paint?)dark.ColorBrandStroke1, new CornerRadii(2)),
            (chosen.Background, chosen.BorderPaint, chosen.Radii)
        );
        Assert.Equal(new CornerRadii(2), plain.Radii);
    }

    /// <summary>
    /// In high contrast a day that is not chosen has no border, where colorTransparentStroke would draw a box around every day (Issue
    /// #1598), and today is the window's text color with the window's color on it, as Fluent v9's marker in forced colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, in high contrast with eight different colors, in "en", of a calendar of one day with 2000-01-12 chosen.
    ///
    /// Steps:
    /// - Pump; read the look of the content of 01-13, 01-12, and 01-01.
    ///
    /// Expected:
    /// - 01-13: a transparent border; 01-12: colorBrandBackgroundInvertedSelected with a border of colorBrandStroke1; 01-01: WindowText
    ///   with the text in Window and a transparent border.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_BordersOnlyTheChosenDay()
    {
        HighContrastColors os = DarkContrast;
        FluentColors c = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, os).Colors;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value), English(HighContrast));
        _ = app.PumpAndSettle();

        NodeVisual plain = Content(app, new DateOnly(2000, 1, 13));
        NodeVisual chosen = Content(app, new DateOnly(2000, 1, 12));
        NodeVisual today = Content(app, new DateOnly(2000, 1, 1));

        Assert.Equal((Paint?)default(Color), plain.BorderPaint);
        Assert.Equal(((Paint?)c.ColorBrandBackgroundInvertedSelected, (Paint?)c.ColorBrandStroke1), (chosen.Background, chosen.BorderPaint));
        Assert.Equal(((Paint?)os.WindowText, (Color?)os.Window, (Paint?)default(Color)), (today.Background, today.Foreground, today.BorderPaint));
    }

    /// <summary>
    /// With the theme's own looks, a range's two ends are chosen days with the stroke and the days between lie in the same
    /// background without it; each day of several chosen is a chosen day with the stroke.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of a range from 2000-01-10 to 2000-01-12 and one of several days with 2000-01-05
    ///   and 2000-01-07 chosen, side by side.
    ///
    /// Steps:
    /// - Pump; read the content of 01-10, 01-11, and 01-12 in the first, and of 01-05, 01-06, and 01-07 in the second.
    ///
    /// Expected:
    /// - 01-10 and 01-12: colorBrandBackgroundInvertedSelected, colorBrandStroke1, colorNeutralForeground1Static; 01-11: the same
    ///   background and text with a transparent stroke.
    /// - 01-05 and 01-07: as 01-10; 01-06: transparent.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RangeAndSeveralDays_TakeTheThemesLooks()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<DateRange?> range = Signal.Create<DateRange?>(new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)));
        Signal<IReadOnlySet<DateOnly>> several = Signal.Create<IReadOnlySet<DateOnly>>(new HashSet<DateOnly> { new(2000, 1, 5), new(2000, 1, 7) });
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(first = Fluent.Calendar(range), second = Fluent.Calendar(several)),
            English(Light) with
            {
                Width = 900,
            }
        );
        _ = app.PumpAndSettle();

        (Paint?, Paint?, Color?) Look(Element calendar, int day)
        {
            NodeVisual visual = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(DayIn(app, calendar, new DateOnly(2000, 1, day))).FirstChild).Visual!;
            return (visual.Background, visual.BorderPaint, visual.Foreground);
        }

        (Paint?, Paint?, Color?) chosen = (c.ColorBrandBackgroundInvertedSelected, c.ColorBrandStroke1, c.ColorNeutralForeground1Static);
        Assert.Equal(chosen, Look(first, 10));
        Assert.Equal(
            ((Paint?)c.ColorBrandBackgroundInvertedSelected, (Paint?)default(Color), (Color?)c.ColorNeutralForeground1Static),
            Look(first, 11)
        );
        Assert.Equal(chosen, Look(first, 12));
        Assert.Equal(chosen, Look(second, 5));
        Assert.Equal((Paint?)c.ColorTransparentBackground, Look(second, 6).Item1);
        Assert.Equal(chosen, Look(second, 7));
    }

    /// <summary>
    /// The heads of the weekdays take Caption1Strong in a cell of a day's size, and the week numbers Fluent v9's look: Caption1 in
    /// colorNeutralForeground4 with a stroke of colorNeutralStroke2 on the right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with the week numbers shown, none chosen.
    ///
    /// Steps:
    /// - Pump; read Sunday's column head's rectangle and text style; read the first row head's rectangle, look, and text style.
    ///
    /// Expected:
    /// - 42 by 42 with Caption1Strong's size and weight; 42 by 42, colorNeutralForeground4, a border paint of colorNeutralStroke2,
    ///   Caption1's size.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WeekdaysAndWeekNumbers_TakeTheirTokens()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.Calendar(value, new CalendarOptions { ShowWeekNumbers = true }),
            English(Light)
        );
        _ = app.PumpAndSettle();

        // The first column head is the head of the weeks' numbers; Sunday's is the first weekday's.
        Handle<UiNode> weekday = app.FindByRole(SemanticsRole.ColumnHeader, "Sunday")[0].Node;
        Handle<UiNode> week = app.FindByRole(SemanticsRole.RowHeader)[0].Node;
        Rect weekdayRect = app.Tree.GetRect(weekday);
        Rect weekRect = app.Tree.GetRect(week);
        TextStyle weekdayText = app.Tree.TextStyleOf(Leaf(app, weekday));
        TextStyle weekText = app.Tree.TextStyleOf(Leaf(app, week));
        NodeVisual weekLook = app.Tree.Nodes.GetRef(week).Visual!;

        Assert.Equal((42f, 42f), (weekdayRect.Width, weekdayRect.Height));
        Assert.Equal((theme.Typography.Caption1Strong.FontSize, theme.Typography.Caption1Strong.Weight), (weekdayText.Size, weekdayText.Font.Weight));
        Assert.Equal((42f, 42f), (weekRect.Width, weekRect.Height));
        Assert.Equal(
            ((Color?)theme.Colors.ColorNeutralForeground4, (Paint?)theme.Colors.ColorNeutralStroke2),
            (weekLook.Foreground, weekLook.BorderPaint)
        );
        Assert.Equal(theme.Typography.Caption1.FontSize, weekText.Size);
    }

    /// <summary>
    /// The head's button of the month before is disabled in the least date's month, and the one after in the greatest's, each
    /// taking the theme's disabled look.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day from 2000-01-10 to 2000-02-20, none chosen.
    ///
    /// Steps:
    /// - Pump; read whether the two buttons are disabled and the look of their disabled state; click the button after, pump, and
    ///   read whether they are disabled.
    ///
    /// Expected:
    /// - The button before disabled and the one after not; both have a disabled look of a transparent background and
    ///   colorNeutralForegroundDisabled; after the click, the reverse.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MinAndMax_DisableTheHeadButtons()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        var options = new CalendarOptions { Min = new DateOnly(2000, 1, 10), Max = new DateOnly(2000, 2, 20) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value, options), English(Light));
        _ = app.PumpAndSettle();
        Element previous = app.FindByRole(SemanticsRole.Button, "Previous month")[0];
        Element next = app.FindByRole(SemanticsRole.Button, "Next month")[0];

        (bool, bool) january = (app.AccessibilityOf(previous).IsDisabled, app.AccessibilityOf(next).IsDisabled);
        PaintStyle? disabled = app.Tree.Nodes.GetRef(previous.Node).Visual!.States!.Disabled;
        PaintStyle? nextDisabled = app.Tree.Nodes.GetRef(next.Node).Visual!.States!.Disabled;
        app.Pointer.Click(next);
        _ = app.PumpAndSettle();

        var look = new PaintStyle { Background = c.ColorTransparentBackground, Foreground = c.ColorNeutralForegroundDisabled };
        Assert.Equal((true, false), january);
        Assert.Equal((look, look), (disabled, nextDisabled));
        Assert.Equal((false, true), (app.AccessibilityOf(previous).IsDisabled, app.AccessibilityOf(next).IsDisabled));
    }

    /// <summary>
    /// The pointer over a cell and its press set the hovered and the pressed states, which take the app's looks of CalendarStyle: the
    /// hover and the press on a plain day only, neither on a day chosen nor on today (CalendarStyle's remarks).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with 2000-01-12 chosen, whose style sets Hovered's background to red
    ///   and Pressed's to blue.
    ///
    /// Steps:
    /// - For 01-12 (chosen), then 01-01 (today), then 01-13 (plain): move the pointer to the cell's center, pump, read the content's
    ///   hovered state and its hover look; press the button down, pump, read the pressed state and the press look; release it.
    ///
    /// Expected:
    /// - Each content hovered and then pressed.
    /// - 01-12 and 01-01: neither look; 01-13: the red hover and the blue press.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pointer_HoversAndPresses_WithTheAppsLooks()
    {
        Color blue = Color.FromRgb(0x0000FF);
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        var style = new CalendarStyle
        {
            Hovered = new PaintStyle { Background = Red },
            Pressed = new PaintStyle { Background = blue },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value, style: style), English(Light));
        _ = app.PumpAndSettle();
        List<(bool Hovered, PaintStyle? HoverLook, bool Pressed, PaintStyle? PressLook)> seen = [];

        foreach (int day in (int[])[12, 1, 13])
        {
            Handle<UiNode> content = app.Tree.Nodes.GetRef(Day(app, new DateOnly(2000, 1, day))).FirstChild;
            (int x, int y) = app.CenterOf(new Element(app.Tree, content));
            app.Pointer.Move(x, y);
            _ = app.PumpAndSettle();
            bool hovered = (app.Tree.Nodes.GetRef(content).Pseudo & PseudoState.Hovered) != 0;
            PaintStyle? hoverLook = app.Tree.Nodes.GetRef(content).Visual!.States!.Hovered;
            app.Pointer.Down();
            _ = app.PumpAndSettle();
            bool pressed = (app.Tree.Nodes.GetRef(content).Pseudo & PseudoState.Pressed) != 0;
            PaintStyle? pressLook = app.Tree.Nodes.GetRef(content).Visual!.States!.Pressed;
            app.Pointer.Up();
            _ = app.PumpAndSettle();
            seen.Add((hovered, hoverLook, pressed, pressLook));
        }

        PaintStyle red = new() { Background = Red };
        PaintStyle press = new() { Background = blue };
        Assert.Equal((true, default(PaintStyle), true, default(PaintStyle)), seen[0]);
        Assert.Equal((true, default(PaintStyle), true, default(PaintStyle)), seen[1]);
        Assert.Equal((true, red, true, press), seen[2]);
    }

    /// <summary>
    /// A press on a day chosen leaves it in colorBrandBackgroundInvertedSelected, as Fluent v9's, while a press on a plain day lays
    /// colorBrandBackgroundInvertedPressed over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of one day with 2000-01-12 chosen, with the theme's looks.
    ///
    /// Steps:
    /// - For 01-12 (chosen), then 01-13 (plain): move the pointer to the cell's center, press the button down, pump, read the
    ///   content's pressed state, its press look, its background, and its text color; release it.
    ///
    /// Expected:
    /// - 01-12 pressed, no press look, colorBrandBackgroundInvertedSelected with colorNeutralForeground1Static.
    /// - 01-13 pressed, the press look colorBrandBackgroundInvertedPressed with colorNeutralForeground1Static.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_LeavesADayChosenInItsColor()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Calendar(value), English(Light));
        _ = app.PumpAndSettle();
        List<(bool Pressed, PaintStyle? PressLook, Paint? Background, Color? Foreground)> seen = [];

        foreach (int day in (int[])[12, 13])
        {
            Handle<UiNode> content = app.Tree.Nodes.GetRef(Day(app, new DateOnly(2000, 1, day))).FirstChild;
            (int x, int y) = app.CenterOf(new Element(app.Tree, content));
            app.Pointer.Move(x, y);
            app.Pointer.Down();
            _ = app.PumpAndSettle();
            ref UiNode node = ref app.Tree.Nodes.GetRef(content);
            seen.Add(((node.Pseudo & PseudoState.Pressed) != 0, node.Visual!.States!.Pressed, node.Visual!.Background, node.Visual!.Foreground));
            app.Pointer.Up();
            _ = app.PumpAndSettle();
        }

        Assert.Equal((true, default(PaintStyle), (Paint?)c.ColorBrandBackgroundInvertedSelected, (Color?)c.ColorNeutralForeground1Static), seen[0]);
        Assert.Equal(
            (true, new PaintStyle { Background = c.ColorBrandBackgroundInvertedPressed, Foreground = c.ColorNeutralForeground1Static }),
            (seen[1].Pressed, seen[1].PressLook)
        );
    }

    /// <summary>
    /// A press on a day between a range's ends and on one of several days chosen leaves the day in
    /// colorBrandBackgroundInvertedSelected, as Fluent v9's chosen cell; a press on a day of several not chosen lays
    /// colorBrandBackgroundInvertedPressed over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in "en", of a calendar of a range from 2000-01-10 to 2000-01-12 and one of several days with 2000-01-05
    ///   chosen, side by side, with the theme's looks.
    ///
    /// Steps:
    /// - For 01-11 in the first, then 01-05 and 01-06 in the second: move the pointer to the content's center, press the button down,
    ///   pump, read the content's pressed state, its press look, and its background; release it.
    ///
    /// Expected:
    /// - 01-11 and 01-05 pressed, no press look, colorBrandBackgroundInvertedSelected.
    /// - 01-06 pressed, the press look colorBrandBackgroundInvertedPressed with colorNeutralForeground1Static.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_LeavesARangesMiddleAndSeveralDaysInTheirColor()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<DateRange?> range = Signal.Create<DateRange?>(new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)));
        Signal<IReadOnlySet<DateOnly>> several = Signal.Create<IReadOnlySet<DateOnly>>(new HashSet<DateOnly> { new(2000, 1, 5) });
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Row(first = Fluent.Calendar(range), second = Fluent.Calendar(several)),
            English(Light) with
            {
                Width = 900,
            }
        );
        _ = app.PumpAndSettle();
        List<(bool Pressed, PaintStyle? PressLook, Paint? Background)> seen = [];

        foreach ((Element calendar, int day) in (ReadOnlySpan<(Element, int)>)[(first, 11), (second, 5), (second, 6)])
        {
            Handle<UiNode> content = app.Tree.Nodes.GetRef(DayIn(app, calendar, new DateOnly(2000, 1, day))).FirstChild;
            (int x, int y) = app.CenterOf(new Element(app.Tree, content));
            app.Pointer.Move(x, y);
            app.Pointer.Down();
            _ = app.PumpAndSettle();
            ref UiNode node = ref app.Tree.Nodes.GetRef(content);
            seen.Add(((node.Pseudo & PseudoState.Pressed) != 0, node.Visual!.States!.Pressed, node.Visual!.Background));
            app.Pointer.Up();
            _ = app.PumpAndSettle();
        }

        (bool, PaintStyle?, Paint?) still = (true, default(PaintStyle), c.ColorBrandBackgroundInvertedSelected);
        Assert.Equal(still, seen[0]);
        Assert.Equal(still, seen[1]);
        Assert.Equal(
            (true, new PaintStyle { Background = c.ColorBrandBackgroundInvertedPressed, Foreground = c.ColorNeutralForeground1Static }),
            (seen[2].Pressed, seen[2].PressLook)
        );
    }

    /// <summary>
    /// A calendar of a range in the light, dark, and high-contrast themes matches its goldens: the range from its start to its end, the
    /// days that cannot be chosen (inside and outside the month), the days outside the month, and today.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 360 by 420 drawn by WARP, in "en" and the variant's appearance (Windows' black high contrast for that
    ///   one), of a calendar of the range 2000-01-11 to 2000-01-20 whose Sundays and the days from 2000-01-26 on cannot be chosen.
    ///   Today is Saturday 2000-01-01.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-calendar-range-light.png, fluent-calendar-range-dark.png, or fluent-calendar-range-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-calendar-range-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-calendar-range-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-calendar-range-high-contrast.png")]
    public async Task RangeAndDisabledDays_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance appearance = variant switch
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
        var range = new DateRange(new DateOnly(2000, 1, 11), new DateOnly(2000, 1, 20));
        var options = new CalendarOptions { DayDisabled = static d => d.DayOfWeek == DayOfWeek.Sunday || d >= new DateOnly(2000, 1, 26) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.Calendar(Signal.Create<DateRange?>(range), options)).Padding(16).AlignItems(AlignItems.Start),
            English(appearance) with
            {
                Width = 360,
                Height = 420,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // The calendar's height, and the distance from its top to the top of the element after it.
    private static (float Calendar, float After) Heights(HeadlessApp app, Element calendar, Element after)
    {
        Rect rect = app.Tree.GetRect(calendar.Node);
        return (rect.Height, app.Tree.GetRect(after.Node).Y - rect.Y);
    }

    private static HeadlessOptions English(SystemAppearance appearance) => Options(appearance) with { SupportedLocales = [CldrLocales.En] };

    // The cell of a day: the focusable cell whose name holds its whole date, else the first that does.
    private static Handle<UiNode> Day(HeadlessApp app, DateOnly date)
    {
        string whole = date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
        return app.FindByRole(SemanticsRole.GridCell)
            .Where(c => app.AccessibilityOf(c).Name!.Contains(whole, StringComparison.Ordinal))
            .OrderBy(c => app.AccessibilityOf(c).IsFocusable ? 0 : 1)
            .First()
            .Node;
    }

    // The cell of a day in one of several calendars: the focusable cell under the calendar whose name holds its whole date.
    private static Handle<UiNode> DayIn(HeadlessApp app, Element calendar, DateOnly date)
    {
        string whole = date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
        return app.FindByRole(SemanticsRole.GridCell)
            .Where(c => app.AccessibilityOf(c).Name!.Contains(whole, StringComparison.Ordinal) && app.AccessibilityOf(c).IsFocusable)
            .First(c => Within(app, c.Node, calendar.Node))
            .Node;
    }

    private static bool Within(HeadlessApp app, Handle<UiNode> node, Handle<UiNode> ancestor)
    {
        for (Handle<UiNode> at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (at == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    // The text leaf under a node: the first child's, down to a node with no child.
    private static Handle<UiNode> Leaf(HeadlessApp app, Handle<UiNode> node)
    {
        while (!app.Tree.Nodes.GetRef(node).FirstChild.IsNone)
        {
            node = app.Tree.Nodes.GetRef(node).FirstChild;
        }

        return node;
    }

    // The look of a day's content: the one child of its cell.
    private static NodeVisual Content(HeadlessApp app, DateOnly date) =>
        app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(Day(app, date)).FirstChild).Visual!;
}
