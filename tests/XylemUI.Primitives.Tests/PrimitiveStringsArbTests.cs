using System.Text.Json;

namespace XylemUI.Primitives.Tests;

// The template ARB of the primitives' strings (design §4.11, "部品の文言"; §7, "名前"), which the import tool of the second
// implementation PR of row LC4 reads: its keys, the keys marked as Flutter's, and a description for each.
public sealed class PrimitiveStringsArbTests
{
    // The keys that take Flutter's material messages, part by part as the design names them (§4.11, "部品の文言"; §13.1): the keys'
    // names, the dialogs' words, the title bar's close button, the date and time parts', the split button's, the page stack's back
    // button, the navigation view's, the command bar's, the search field's clear button, the property grid's search field, and the
    // flip view's and the pagers' buttons.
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
        "clearButtonTooltip",
        "searchFieldLabel",
        "firstPageTooltip",
        "previousPageTooltip",
        "nextPageTooltip",
        "lastPageTooltip",
        "remainingTextFieldCharacterCount",
    ];

    // The keys that take Flutter's widgets messages (§13.1): the property grid's text while nothing matches.
    private static readonly string[] WidgetsKeys = ["noResultsFound"];

    // The keys of the primitives' own, part by part as the design names them (§13.1): the keys' names, the rating's, the kinds of a
    // switch and a split button, the title bar's buttons, the containers', the date parts', the form's, the progress's, the scroll
    // bar's, the presence badge's and the avatar's, the pagers', the tree select's, the cascader's, the color picker's, the
    // transfer's, and the schedule's.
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
        "openTimePickerLabel",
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
        "showPasswordLabel",
        "numberBoxIncreaseLabel",
        "numberBoxDecreaseLabel",
        "numberUnreadableError",
        "numberOutOfRangeError",
        "numberBelowMinError",
        "numberAboveMaxError",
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
        "resizeColumnLabel",
        "fitColumnLabel",
        "openButtonLabel",
        "selectedItemsLabel",
        "tableCellSeparator",
        "resetToDefaultLabel",
        "pagerLabel",
        "pagerPipLabel",
        "pagerPageOf",
        "pagerPage",
        "pagerPageLabel",
        "maskIncompleteError",
        "infoButtonLabel",
        "emojiPickerSearchHint",
        "emojiPickerRecentLabel",
        "tabOverviewSearchLabel",
        "tabOverviewEmptyLabel",
        "tabOverviewNotFoundLabel",
        "tabOverviewNotFoundHint",
        "newTabButtonLabel",
        "commandPaletteHint",
        "autoCompleteLoading",
        "shortcutInputHint",
        "shortcutInputRecording",
        "shortcutInputStopLabel",
        "shortcutInputClearLabel",
        "treeSelectMoreTagsLabel",
        "cascaderNotFoundLabel",
        "colorNameRed",
        "colorNameLightRed",
        "colorNameDarkRed",
        "colorNameOrange",
        "colorNameLightOrange",
        "colorNameDarkOrange",
        "colorNameYellow",
        "colorNameLightYellow",
        "colorNameDarkYellow",
        "colorNameGreen",
        "colorNameLightGreen",
        "colorNameDarkGreen",
        "colorNameCyan",
        "colorNameLightCyan",
        "colorNameDarkCyan",
        "colorNameBlue",
        "colorNameLightBlue",
        "colorNameDarkBlue",
        "colorNamePurple",
        "colorNameLightPurple",
        "colorNameDarkPurple",
        "colorNamePink",
        "colorNameLightPink",
        "colorNameDarkPink",
        "colorNameBlack",
        "colorNameDarkGray",
        "colorNameGray",
        "colorNameLightGray",
        "colorNameWhite",
        "colorAreaLabel",
        "colorModelLabel",
        "colorAreaValueLabel",
        "colorChannelHueLabel",
        "colorChannelSaturationLabel",
        "colorChannelValueLabel",
        "colorChannelAlphaLabel",
        "colorChannelRedLabel",
        "colorChannelGreenLabel",
        "colorChannelBlueLabel",
        "colorHexLabel",
        "transferMoveRightLabel",
        "transferMoveLeftLabel",
        "transferRemoveLabel",
        "transferSelectAllLabel",
        "transferCountLabel",
        "transferCheckedCountLabel",
        "transferEmptyLabel",
        "codeFieldLeaveHint",
        "codeFieldTabLeaves",
        "codeFieldTabIndents",
        "scheduleAllDayLabel",
        "scheduleNoTitleLabel",
        "scheduleRepeatsLabel",
        "scheduleRangeLabel",
        "scheduleCountLabel",
        "scheduleMoreLabel",
        "scheduleTodayLabel",
        "schedulePreviousLabel",
        "scheduleNextLabel",
        "scheduleWeekLabel",
        "scheduleWorkWeekLabel",
        "scheduleMonthLabel",
        "scheduleDaysLabel",
        "scheduleUnassignedLabel",
        "scheduleTimelineDayLabel",
        "scheduleTimelineWeekLabel",
        "scheduleTimelineWorkWeekLabel",
        "scheduleTimelineMonthLabel",
        "scheduleRowsLabel",
        "scheduleResourceDaysLabel",
        "scheduleResourceWeekLabel",
        "scheduleResourceWorkWeekLabel",
        "scheduleResourceCountLabel",
        "scheduleNewLabel",
        "scheduleEditLabel",
        "scheduleTitleLabel",
        "scheduleStartLabel",
        "scheduleEndLabel",
        "scheduleCategoryLabel",
        "scheduleNoCategoryLabel",
        "scheduleSaveLabel",
        "scheduleDeleteLabel",
        "scheduleScopeChangeTitle",
        "scheduleScopeDeleteTitle",
        "scheduleScopeThisLabel",
        "scheduleScopeFollowingLabel",
        "scheduleScopeAllLabel",
        "scheduleScopeFixedDaysMessage",
        "recurrenceWeekdayText",
        "recurrenceWeekText",
        "recurrenceDaysPairText",
        "recurrenceDaysListText",
        "recurrenceDailyText",
        "recurrenceWeekdaysText",
        "recurrenceWeeklyText",
        "recurrenceMonthlyDayText",
        "recurrenceMonthlyLastDayText",
        "recurrenceMonthlyWeekText",
        "recurrenceYearlyDayText",
        "recurrenceYearlyLastDayText",
        "recurrenceYearlyWeekText",
        "recurrenceCountText",
        "recurrenceUntilText",
        "recurrenceOtherText",
        "recurrenceLabel",
        "recurrenceNoneLabel",
        "recurrenceDailyLabel",
        "recurrenceWeekdaysLabel",
        "recurrenceWeeklyLabel",
        "recurrenceMonthlyLabel",
        "recurrenceYearlyLabel",
        "recurrenceCustomLabel",
        "recurrenceIntervalLabel",
        "recurrenceUnitDaysLabel",
        "recurrenceUnitWeeksLabel",
        "recurrenceUnitMonthsLabel",
        "recurrenceUnitYearsLabel",
        "recurrenceDaysLabel",
        "recurrenceDayLabel",
        "recurrenceMonthLabel",
        "recurrenceDateLabel",
        "recurrenceWeekLabel",
        "recurrenceWeekdayLabel",
        "recurrenceWeekLabelOf",
        "recurrenceLastDayLabel",
        "recurrenceEndLabel",
        "recurrenceEndNeverLabel",
        "recurrenceEndDateLabel",
        "recurrenceEndCountLabel",
        "recurrenceStartMovedAnnouncement",
        "recurrenceTimesLabel",
        "recurrenceEmptyMessage",
        "recurrenceOutOfRangeMessage",
        "recurrenceNoDaysMessage",
        "recurrenceNoDateMessage",
        "recurrenceEndBeforeStartMessage",
        "recurrenceEveryWeeksText",
        "recurrenceEveryMonthsText",
        "recurrenceEveryYearsText",
        "infoBarClosedMessage",
        "navigationPaneOpenedMessage",
        "navigationPaneClosedMessage",
        "textLimitReachedMessage",
        "columnWidthMessage",
        "readOnlyCellMessage",
        "documentQuoteLabel",
        "dockDocumentsLabel",
        "dockLeftLabel",
        "dockTopLabel",
        "dockRightLabel",
        "dockBottomLabel",
        "dockCloseOthersLabel",
        "dockCloseRightLabel",
        "dockAutoHideLabel",
        "dockMaximizeLabel",
        "dockMoveLabel",
        "dockLeftGroupLabel",
        "dockRightGroupLabel",
        "dockGroupAboveLabel",
        "dockGroupBelowLabel",
        "dockLeftEdgeLabel",
        "dockTopEdgeLabel",
        "dockRightEdgeLabel",
        "dockBottomEdgeLabel",
        "dockMovedMessage",
        "dockClosedMessage",
        "dockAutoHidMessage",
    ];

    /// <summary>
    /// The template has the keys of the design, the three lists above: those that take Flutter's material messages, marked with
    /// <c>"x-xylem-flutter": "material"</c>, those that take its widgets messages, marked with <c>"widgets"</c>, and those of its own,
    /// unmarked; each key has an <c>@key</c> with a description, and no
    /// <c>@key</c> is without its key. The lists are compared, not counted, so that two pull requests that add keys meet only where
    /// each adds its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>src/XylemUI.Primitives/l10n/primitives_en.arb</c>, copied next to the tests.
    ///
    /// Steps:
    /// - Read the file as JSON; collect the keys, the keys whose <c>@key</c> has <c>x-xylem-flutter</c> with its value, and the
    ///   descriptions.
    ///
    /// Expected:
    /// - The keys are those of the three lists; the keys marked "material" are those of the first, and those marked "widgets" those of
    ///   the second; every
    ///   <c>@key</c> belongs to a key and has a description that is not empty.
    /// </remarks>
    [Fact]
    public void Template_HasTheDesignsKeys_MarksAndDescriptions()
    {
        using JsonDocument arb = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "l10n", "primitives_en.arb")));
        var keys = new List<string>();
        var marked = new List<string>();
        var widgets = new List<string>();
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
                string? group = flutter.GetString();
                Assert.True(group is "material" or "widgets", key);
                (group == "material" ? marked : widgets).Add(key);
            }
        }

        Assert.Equal([.. FlutterKeys.Concat(WidgetsKeys).Concat(OwnKeys).Order(StringComparer.Ordinal)], keys.Order(StringComparer.Ordinal));
        Assert.Equal(FlutterKeys.Order(StringComparer.Ordinal), marked.Order(StringComparer.Ordinal));
        Assert.Equal(WidgetsKeys.Order(StringComparer.Ordinal), widgets.Order(StringComparer.Ordinal));
        Assert.Equal(keys.Order(StringComparer.Ordinal), attributes.Order(StringComparer.Ordinal));
    }
}
