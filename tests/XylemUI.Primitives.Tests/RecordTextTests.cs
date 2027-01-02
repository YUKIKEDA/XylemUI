namespace XylemUI.Primitives.Tests;

/// <summary>
/// The records of XylemUI.Primitives have the ToString of design §0.1 ("record の文字").
/// </summary>
[Collection(RecordTextGroup.Name)]
public sealed class RecordTextTests
{
    /// <summary>
    /// Every record of the assembly writes the compiler's text of its values while the switch is on, and its type's name when it
    /// is off; the assembly's switch has the attribute NativeAOT reads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The assembly XylemUI.Primitives, and closed types of its open generic records over int: SelectOptions, SegmentedButtonOptions,
    ///   SwatchPickerOptions, DialogButton, DialogRequest, CandidateListOptions,
    ///   AutoCompleteOptions, MentionFieldOptions, TokenFieldOptions, ListRowLook, ListBoxOptions, MoveTarget, TabStripOptions, TabLook, TreeRowLook, TreeOptions,
    ///   TreeSelectOptions, ColumnViewOptions, TableColumn, TableOptions, TableRowLook, ColumnChoice, FlipViewOptions, TabOverviewOptions,
    ///   TabCardLook, CascaderOptions, CascaderResultLook, TransferOptions, DataGridCellKey, DataGridEditorLook, DataGridOptions,
    ///   DataGridSort, Appointment, AppointmentChange, AppointmentLook, AppointmentSeriesChange, AppointmentRequest, ScheduleOptions,
    ///   ScheduleSegment, ScheduleTimelineItem, and ScheduleTimelineMore.
    ///
    /// Steps:
    /// - Run <see cref="RecordTextChecks.Check"/> on it.
    ///
    /// Expected:
    /// - No record has the compiler's ToString, each value text starts with the type's name and an opening brace, each text with
    ///   the switch off is the type's name, and RecordText.IsEnabled has its FeatureSwitchDefinition.
    /// </remarks>
    [Fact]
    public void EveryRecord_WritesItsValuesOrItsName() =>
        RecordTextChecks.Check(
            typeof(MenuOptions).Assembly,
            [
                typeof(SelectOptions<int>),
                typeof(SegmentedButtonOptions<int>),
                typeof(SwatchPickerOptions<int>),
                typeof(DialogButton<int>),
                typeof(DialogRequest<int>),
                typeof(CandidateListOptions<int>),
                typeof(AutoCompleteOptions<int>),
                typeof(MentionFieldOptions<int>),
                typeof(TokenFieldOptions<int>),
                typeof(ListRowLook<int>),
                typeof(ListBoxOptions<int, int>),
                typeof(MoveTarget<int>),
                typeof(TabStripOptions<int>),
                typeof(TabLook<int>),
                typeof(TreeRowLook<int>),
                typeof(TreeOptions<int, int>),
                typeof(TreeSelectOptions<int, int>),
                typeof(NavigationItemLook<int>),
                typeof(NavigationViewOptions<int, int>),
                typeof(BreadcrumbItemLook<int>),
                typeof(BreadcrumbBarDress<int>),
                typeof(ColumnViewOptions<int>),
                typeof(StepperOptions<int>),
                typeof(StepLook<int>),
                typeof(TableColumn<int, int>),
                typeof(TableOptions<int, int, int>),
                typeof(TableRowLook<int>),
                typeof(ColumnChoice<int>),
                typeof(FlipViewOptions<int>),
                typeof(TabOverviewOptions<int>),
                typeof(TabCardLook<int>),
                typeof(CascaderOptions<int>),
                typeof(CascaderResultLook<int>),
                typeof(TransferOptions<int>),
                typeof(DataGridCellKey<int, int>),
                typeof(DataGridGroupState<int>),
                typeof(DataGridGroups<int, int>),
                typeof(DataGridGroupLook<int>),
                typeof(DataGridSort<int>),
                typeof(DataGridEditorLook<int>),
                typeof(DataGridOptions<int, int, int>),
                typeof(Appointment<int>),
                typeof(AppointmentChange<int>),
                typeof(AppointmentSeriesChange<int>),
                typeof(AppointmentLook<int>),
                typeof(AppointmentRequest<int>),
                typeof(ScheduleOptions<int>),
                typeof(ScheduleSegment<int>),
                typeof(ScheduleTimelineItem<int>),
                typeof(ScheduleTimelineMore<int>),
            ]
        );
}
