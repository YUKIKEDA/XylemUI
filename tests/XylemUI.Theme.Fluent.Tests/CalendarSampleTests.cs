using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The window of samples/Calendar, run headless with the sample's own options and root function: the months, the weekdays, and the
// parts' words follow the window's language, English or Japanese (issue #1448). The headless clock starts on Saturday 2000-01-01.
public sealed class CalendarSampleTests
{
    /// <summary>
    /// The sample's calendars name the month and the days in the window's language: the locales its options support and the
    /// translations its assembly declares, not CLDR's root tables ("2000 M01") and the English words.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root function under the Fluent theme, with the supported locales of <c>CalendarApp.Options</c>, and the OS's
    ///   languages given as each case's tag: "en-US" and "ja-JP".
    ///
    /// Steps:
    /// - Read the name of the first grid (the calendar of one day) and of its cell that takes the focus, today's.
    ///
    /// Expected:
    /// - en-US: "January 2000" and "1, Saturday, January 1, 2000, Today".
    /// - ja-JP: "2000年1月" and "1日、2000年1月1日土曜日、今日".
    /// </remarks>
    /// <param name="tag">The OS's language.</param>
    /// <param name="heading">The grid's name.</param>
    /// <param name="today">The name of today's cell.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en-US", "January 2000", "1, Saturday, January 1, 2000, Today")]
    [InlineData("ja-JP", "2000年1月", "1日、2000年1月1日土曜日、今日")]
    public async Task Sample_NamesTheMonthAndTheDays_InTheWindowsLanguage(string tag, string heading, string today)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            global::Calendar.CalendarApp.Root,
            Options(Light) with
            {
                SupportedLocales = global::Calendar.CalendarApp.Options.SupportedLocales,
                SystemLocales = [tag],
                Width = 980,
                Height = 760,
            }
        );
        _ = app.PumpAndSettle();

        Element grid = app.FindByRole(SemanticsRole.Grid)[0];
        string? name = app.FindByRole(SemanticsRole.GridCell).Select(cell => app.AccessibilityOf(cell)).First(cell => cell.IsFocusable).Name;

        Assert.Equal(heading, app.AccessibilityOf(grid).Name);
        Assert.Equal(today, name);
    }

    /// <summary>
    /// The sample's segmented field is the last stop of Tab, and its tree is the one the NVDA test walks: Shift+Tab from no focus
    /// enters it at the minutes, and its group holds the segments and the calendar's button alone, without the pattern's text between
    /// them (Issue #2094; the button, design §13.1, "カレンダーのボタン（行 B12a）").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root function under the Fluent theme, with the supported locales of <c>CalendarApp.Options</c>, and the OS's
    ///   languages given as each case's tag: "en-US" and "ja-JP".
    ///
    /// Steps:
    /// - Press Shift+Tab; read the focused node and its group's children.
    ///
    /// Expected:
    /// - The minutes' segment (Minute, 分) has the focus; the group's children are five spin buttons, the last of them the minutes,
    ///   and then the calendar's button, which takes no focus.
    /// </remarks>
    /// <param name="tag">The OS's language.</param>
    /// <param name="minute">The minutes' segment's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en-US", "Minute")]
    [InlineData("ja-JP", "分")]
    public async Task Sample_TheFieldsGroup_HoldsTheSegmentsAlone(string tag, string minute)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            global::Calendar.CalendarApp.Root,
            Options(Light) with
            {
                SupportedLocales = global::Calendar.CalendarApp.Options.SupportedLocales,
                SystemLocales = [tag],
                Width = 980,
                Height = 860,
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        AccessibilityNode focused = app.AccessibilityTree().Find(app.Tree.MainWindow.Focus.Focused)!;
        AccessibilityNode group = focused.Parent!;

        Assert.Equal((SemanticsRole.SpinButton, minute), (focused.Role, focused.Name));
        Assert.Equal(SemanticsRole.Group, group.Role);
        Assert.Equal([.. Enumerable.Repeat(SemanticsRole.SpinButton, 5), SemanticsRole.Button], group.Children.Select(node => node.Role));
        Assert.Same(focused, group.Children[^2]);
    }

    /// <summary>
    /// The sample's pickers are the two stops of Tab before the segmented field, as the NVDA test and the check with Narrator walk them
    /// (spike S4 of row B12): the time picker's group, named Time, at its minutes, and the date picker's button, named Date, whose value
    /// is its date. Both and the field lie inside the sample's window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root function under the Fluent theme in a window of the size and the supported locales of
    ///   <c>CalendarApp.Options</c>, and the OS's languages given as each case's tag: "en-US" and "ja-JP".
    ///
    /// Steps:
    /// - Press Shift+Tab three times; read the focused node after the second, with its group, and after the third, with its bounds.
    ///
    /// Expected:
    /// - A spin button in a group named Time that is collapsed; a collapsed button named Date with the value "January 5 2000", or
    ///   "2000年 1月 5日"; its bounds end above the window's bottom.
    /// </remarks>
    /// <param name="tag">The OS's language.</param>
    /// <param name="value">The date picker's value.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en-US", "January 5 2000")]
    [InlineData("ja-JP", "2000年 1月 5日")]
    public async Task Sample_ThePickers_AreTheStopsBeforeTheField(string tag, string value)
    {
        WindowOptions window = global::Calendar.CalendarApp.Options;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            global::Calendar.CalendarApp.Root,
            Options(Light) with
            {
                SupportedLocales = window.SupportedLocales,
                SystemLocales = [tag],
                Width = (int)window.Width,
                Height = (int)window.Height,
            }
        );
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo Back(int times)
        {
            for (int i = 0; i < times; i++)
            {
                _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
                _ = app.PumpAndSettle();
            }

            return app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));
        }

        AccessibilityNodeInfo minutes = Back(2);
        AccessibilityNode group = app.AccessibilityTree().Find(app.Tree.MainWindow.Focus.Focused)!.Parent!;
        AccessibilityNodeInfo time = app.AccessibilityOf(new Element(app.Tree, group.Node));
        AccessibilityNodeInfo date = Back(1);
        Rect bounds = app.Tree.GetRect(app.Tree.MainWindow.Focus.Focused);

        Assert.Equal(SemanticsRole.SpinButton, minutes.Role);
        Assert.Equal((SemanticsRole.Group, "Time", (bool?)false), (time.Role, time.Name, time.IsExpanded));
        Assert.Equal((SemanticsRole.Button, "Date", value, (bool?)false), (date.Role, date.Name, date.Value, date.IsExpanded));
        Assert.True(bounds.Y + bounds.Height < window.Height, $"The date picker ends at {bounds.Y + bounds.Height}.");
    }
}
