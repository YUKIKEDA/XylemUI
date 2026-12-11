using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The calendar of row B12 in the Fluent theme (design §13.1, "The date and time group", "テーマ"): WinUI's sizes
// (CalendarView_themeresources.xaml at microsoft/microsoft-ui-xaml 3f2cbed) and the colors of Fluent v9's calendar
// (react-calendar-compat's useCalendarDayGridStyles.styles.ts and useCalendarPickerStyles.styles.ts at microsoft/fluentui f9720c3),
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
        Assert.Equal(((Paint?)new Paint(Red), (Paint?)c.ColorTransparentStroke), (middle.Background, middle.BorderPaint));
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

    // The look of a day's content: the one child of its cell.
    private static NodeVisual Content(HeadlessApp app, DateOnly date) =>
        app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(Day(app, date)).FirstChild).Visual!;
}
