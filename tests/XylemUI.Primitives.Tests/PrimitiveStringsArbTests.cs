using System.Text.Json;

namespace XylemUI.Primitives.Tests;

// The template ARB of the primitives' strings (design §4.11, "部品の文言"; §7, "名前"), which the import tool of the second
// implementation PR of row LC4 reads: its keys, the keys marked as Flutter's, and a description for each.
public sealed class PrimitiveStringsArbTests
{
    private static readonly string[] FlutterKeys =
    [
        "keyboardKeyControl",
        "keyboardKeyAlt",
        "keyboardKeyMetaWindows",
        "keyboardKeyShift",
        "keyboardKeyEscape",
        "keyboardKeySpace",
        "keyboardKeyBackspace",
        "keyboardKeyDelete",
        "keyboardKeyInsert",
        "keyboardKeyHome",
        "keyboardKeyEnd",
        "keyboardKeyPageUp",
        "keyboardKeyPageDown",
        "keyboardKeyNumpad0",
        "keyboardKeyNumpad1",
        "keyboardKeyNumpad2",
        "keyboardKeyNumpad3",
        "keyboardKeyNumpad4",
        "keyboardKeyNumpad5",
        "keyboardKeyNumpad6",
        "keyboardKeyNumpad7",
        "keyboardKeyNumpad8",
        "keyboardKeyNumpad9",
        "keyboardKeyNumpadAdd",
        "keyboardKeyNumpadSubtract",
        "keyboardKeyNumpadMultiply",
        "keyboardKeyNumpadDivide",
        "keyboardKeyNumpadDecimal",
        "closeButtonLabel",
        "okButtonLabel",
        "cancelButtonLabel",
        "dialogLabel",
        "alertDialogLabel",
        "aboutListTileTitle",
        "viewLicensesButtonLabel",
        "licensesPageTitle",
        "previousMonthTooltip",
        "nextMonthTooltip",
        "selectYearSemanticsLabel",
        "currentDateLabel",
        "datePickerHelpText",
        "timePickerDialHelpText",
        "dateRangeStartLabel",
        "dateRangeEndLabel",
        "timePickerHourLabel",
        "timePickerMinuteLabel",
        "invalidDateFormatLabel",
        "invalidDateRangeLabel",
        "showMenuTooltip",
        "backButtonTooltip",
        "drawerLabel",
        "moreButtonTooltip",
    ];

    private static readonly string[] OwnKeys =
    [
        "keyboardKeyEnter",
        "keyboardKeyTab",
        "keyboardKeyArrowLeft",
        "keyboardKeyArrowRight",
        "keyboardKeyArrowUp",
        "keyboardKeyArrowDown",
        "keyboardKeyContextMenu",
        "ratingValueLabel",
        "ratingCommunityValueLabel",
        "ratingUnsetLabel",
        "ratingRoleDescription",
        "switchRoleDescription",
        "splitButtonRoleDescription",
        "minimizeButtonLabel",
        "maximizeButtonLabel",
        "restoreButtonLabel",
        "tabScrollBackwardTooltip",
        "tabScrollForwardTooltip",
        "stepCompletedDescription",
        "stepErrorDescription",
        "calendarPreviousYearLabel",
        "calendarNextYearLabel",
        "calendarPreviousDecadeLabel",
        "calendarNextDecadeLabel",
        "calendarDayLabel",
        "calendarWeekNumberLabel",
        "openCalendarLabel",
        "dateFieldYearHint",
        "dateFieldMonthHint",
        "dateFieldDayHint",
        "dateTimeYearLabel",
        "dateTimeMonthLabel",
        "dateTimeDayLabel",
        "dateTimeSecondLabel",
        "dateTimeDayPeriodLabel",
        "dateOutOfRangeError",
        "dateDisabledError",
        "fieldRequiredError",
        "progressIndeterminateLabel",
        "progressPausedLabel",
        "progressErrorLabel",
        "scrollBarVerticalLabel",
        "scrollBarHorizontalLabel",
        "presenceAvailableLabel",
        "presenceAwayLabel",
        "presenceBusyLabel",
        "presenceDoNotDisturbLabel",
        "presenceOfflineLabel",
        "presenceOutOfOfficeLabel",
        "presenceBlockedLabel",
        "presenceUnknownLabel",
        "avatarActiveLabel",
        "avatarInactiveLabel",
        "overflowListLabel",
        "avatarGroupMoreLabel",
        "avatarGroupCountLabel",
        "avatarGroupCountOverLabel",
    ];

    /// <summary>
    /// The template has the 109 keys of the design: the 52 that take Flutter's material messages, marked with
    /// <c>"x-xylem-flutter": "material"</c> (the 28 keys' names, row B7's four dialog words and the about dialog's three, the title
    /// bar's close button, the calendar's 4, the date picker's 3, the time picker's help text, the segmented field's hour and
    /// minute, and the date fields' errors of a format and of a range, design §13.1, "日付と時刻の組", the description of the
    /// part of a split or drop-down button that opens its popup, design §13.1, "組み込みの文言", the name of a navigation view's pane
    /// and its button, design §13.1, "ナビゲーションの組", the name of a command bar's "More" button, design §13.1,
    /// "メニューとツールバーの組", and the back button's name, design §13.1, "ページの積み重ね"), and the 57 of its own, unmarked
    /// (the 7 keys' names, the rating's 4, the kinds of a switch and a split button in WinUI's English, the title bar's minimize,
    /// maximize, and restore buttons, design §13.1, "タイトルバー", the tab strip's 2 scroll buttons and the stepper's 2 states,
    /// design §13.1, "入れ物の組", the calendar's 6, the date picker's 4, the segmented field's 5 other segment names, the date
    /// fields' errors of a date out of the range and of a disabled day, the form frame's required error, row B9, and the
    /// progress's 3 states in WinUI's English, row B6, and the scroll bar's 2 names, design §13.1, "スクロールの組", and
    /// the presence badge's 8 states, the avatar's 2 activities, the overflow list's name, and the avatar group's button's name and
    /// its 2 texts, design §13.1, "そのほかの組"); each key has an
    /// <c>@key</c> with a description, and no <c>@key</c> is without its key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>src/XylemUI.Primitives/l10n/primitives_en.arb</c>, copied next to the tests.
    ///
    /// Steps:
    /// - Read the file as JSON; collect the keys, the keys whose <c>@key</c> has <c>x-xylem-flutter</c>, and the descriptions.
    ///
    /// Expected:
    /// - The keys are the 109 above; the marked keys are the 52, each with the value "material"; every <c>@key</c> belongs to a
    ///   key and has a description that is not empty.
    /// </remarks>
    [Fact]
    public void Template_HasTheDesignsKeys_MarksAndDescriptions()
    {
        using JsonDocument arb = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "l10n", "primitives_en.arb")));
        var keys = new List<string>();
        var marked = new List<string>();
        var attributes = new List<string>();
        foreach (JsonProperty property in arb.RootElement.EnumerateObject())
        {
            if (!property.Name.StartsWith('@'))
            {
                keys.Add(property.Name);
                continue;
            }

            string key = property.Name[1..];
            attributes.Add(key);
            Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString()), key);
            if (property.Value.TryGetProperty("x-xylem-flutter", out JsonElement flutter))
            {
                Assert.Equal("material", flutter.GetString());
                marked.Add(key);
            }
        }

        Assert.Equal([.. FlutterKeys.Concat(OwnKeys).Order(StringComparer.Ordinal)], keys.Order(StringComparer.Ordinal));
        Assert.Equal(FlutterKeys.Order(StringComparer.Ordinal), marked.Order(StringComparer.Ordinal));
        Assert.Equal(keys.Order(StringComparer.Ordinal), attributes.Order(StringComparer.Ordinal));
    }
}
