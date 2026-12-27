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
    /// The sample's segmented field is the last stop of Tab, and its tree is the one the NVDA test walks (Issue #1538): Shift+Tab
    /// from no focus enters it at the minutes, three objects back is the pattern's text between the date and the time, with a
    /// no-break space, and the object before the field's group is the same text with an ordinary space.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root function under the Fluent theme, with the supported locales of <c>CalendarApp.Options</c>, and the OS's
    ///   languages given as each case's tag: "en-US" and "ja-JP".
    ///
    /// Steps:
    /// - Press Shift+Tab; read the focused node, its group's children, and the node before the group among its parent's children.
    ///
    /// Expected:
    /// - The minutes' segment (Minute, 分) has the focus; the group's last four children are a text, the hour's segment, the text
    ///   ":", and the minutes' segment, and the first text is the locale's text between the date and the time (", " in en, " " in
    ///   ja) with U+00A0 for U+0020; the node before the group is a text of that text with U+0020.
    /// </remarks>
    /// <param name="tag">The OS's language.</param>
    /// <param name="minute">The minutes' segment's name.</param>
    /// <param name="between">The text between the date and the time, with U+0020.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en-US", "Minute", ", ")]
    [InlineData("ja-JP", "分", " ")]
    public async Task Sample_TheFieldsTextBetweenTheDateAndTheTime_FollowsTheSameTextWithAnOrdinarySpace(string tag, string minute, string between)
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
        AccessibilityNode[] last = [.. group.Children.TakeLast(4)];
        List<AccessibilityNode> siblings = group.Parent!.Children;
        AccessibilityNode before = siblings[siblings.IndexOf(group) - 1];

        Assert.Equal((SemanticsRole.SpinButton, minute), (focused.Role, focused.Name));
        Assert.Equal(SemanticsRole.Group, group.Role);
        Assert.Equal([SemanticsRole.Text, SemanticsRole.SpinButton, SemanticsRole.Text, SemanticsRole.SpinButton], last.Select(node => node.Role));
        Assert.Same(focused, last[3]);
        Assert.Equal([between.Replace(' ', '\u00A0'), ":"], new[] { last[0].Name, last[2].Name });
        Assert.Equal((SemanticsRole.Text, between), (before.Role, before.Name));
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
