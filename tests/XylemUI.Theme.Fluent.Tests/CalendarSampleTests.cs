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
    /// - Read the name of the first grid (the calendar of one day) and of today's cell, 2000-01-01, in it.
    ///
    /// Expected:
    /// - en-US: "January 2000" and "1, Saturday, January 1, 2000, Today".
    /// - ja-JP: "2000年1月" and today's name in Japanese, which holds "2000年1月1日土曜日" and the Japanese word for today, "今日".
    /// </remarks>
    /// <param name="tag">The OS's language.</param>
    /// <param name="heading">The grid's name.</param>
    /// <param name="date">The whole date in today's name.</param>
    /// <param name="today">The word for today in its name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en-US", "January 2000", "Saturday, January 1, 2000", "Today")]
    [InlineData("ja-JP", "2000年1月", "2000年1月1日土曜日", "今日")]
    public async Task Sample_NamesTheMonthAndTheDays_InTheWindowsLanguage(string tag, string heading, string date, string today)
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
        string? name = app.FindByRole(SemanticsRole.GridCell)
            .Select(cell => app.AccessibilityOf(cell))
            .First(cell => cell.IsFocusable && cell.Name!.Contains(date, StringComparison.Ordinal))
            .Name;

        Assert.Equal(heading, app.AccessibilityOf(grid).Name);
        Assert.Contains(today, name, StringComparison.Ordinal);
        if (tag == "en-US")
        {
            Assert.Equal("1, Saturday, January 1, 2000, Today", name);
        }
    }
}
