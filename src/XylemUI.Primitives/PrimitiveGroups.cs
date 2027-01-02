using XylemUI.Generated;

[assembly: XylemUI.ActionGroups]

namespace XylemUI.Primitives;

/// <summary>
/// The groups of the parts (design §7, "使わない部品の動作を exe に入れない"): for each class of actions, the actions that its part's rows
/// and handlers use, and the default rows of the contexts the part gives its nodes. The base type of each class of actions
/// registers its group when a handler of one of its actions is first added (<see cref="IAction.RegisterGroup"/>), which a part does
/// when it is first made; the group of a part an app never makes, with its actions' types, is trimmed out of the executable.
/// </summary>
/// <remarks>
/// A group is registered once a process and never taken out; a call after the first reads one static field. The rows of a part
/// have a fixed number, the order <see cref="PrimitiveKeyBindings"/> added them in before Issue #1604, so the row that wins does
/// not depend on which part is made first. A part made inside another (the text field of a select) registers its own group.
/// </remarks>
internal static class PrimitiveGroups
{
    // The numbers of the parts' rows, in the order they had before the groups.
    private const int SearchFieldRows = 1;
    private const int EditableLabelRows = 2;
    private const int TextFieldRows = 3;
    private const int NumberBoxRows = 4;
    private const int TreeSelectSearchRows = 5;
    private const int PasswordFieldRows = 6;
    private const int EditableComboBoxRows = 7;
    private const int TokenFieldRows = 8;
    private const int SelectionAreaRows = 9;
    private const int MenuRows = 10;
    private const int SelectRows = 11;
    private const int MenuBarRows = 12;
    private const int RadioGroupRows = 13;
    private const int DropDownButtonRows = 14;
    private const int SplitButtonRows = 15;
    private const int SegmentedButtonRows = 16;
    private const int CommandBarRows = 17;
    private const int CommandBarFlyoutRows = 18;
    private const int SliderRows = 19;
    private const int DialogRows = 20;
    private const int RatingRows = 21;
    private const int SwatchPickerRows = 22;
    private const int CalendarRows = 23;
    private const int DatePickerRows = 24;
    private const int RollingPickerRows = 25;
    private const int DateTimeFieldRows = 26;
    private const int ListBoxRows = 27;
    private const int GridViewRows = 28;
    private const int TableRows = 29;
    private const int TabsRows = 30;
    private const int SplitterRows = 31;
    private const int PageStackRows = 32;
    private const int NavigationViewRows = 33;
    private const int OverflowListRows = 34;
    private const int BreadcrumbBarRows = 35;
    private const int PagersRows = 36;
    private const int FlipViewRows = 37;
    private const int TabOverviewRows = 38;
    private const int ShortcutInputRows = 39;
    private const int DataGridRows = 40;
    private const int ScheduleRows = 41;
    private const int CodeFieldRows = 42;
    private const int DockRows = 43;
    private const int DocumentViewRows = 44;

    private static readonly Lock Gate = new();

    private static bool _text;
    private static bool _candidates;
    private static bool _menu;
    private static bool _select;
    private static bool _menuBar;
    private static bool _searchField;
    private static bool _editableLabel;
    private static bool _passwordField;
    private static bool _tokenField;
    private static bool _numberBox;
    private static bool _slider;
    private static bool _colorArea;
    private static bool _radioGroup;
    private static bool _swatchPicker;
    private static bool _dropDownButton;
    private static bool _splitButton;
    private static bool _segmentedButton;
    private static bool _commandBar;
    private static bool _commandBarFlyout;
    private static bool _dialog;
    private static bool _calendar;
    private static bool _list;
    private static bool _tree;
    private static bool _columnView;
    private static bool _table;
    private static bool _tabStrip;
    private static bool _tabs;
    private static bool _splitter;
    private static bool _pageStack;
    private static bool _navigationView;
    private static bool _overflowList;
    private static bool _breadcrumbBar;
    private static bool _pager;
    private static bool _flipView;
    private static bool _tabOverview;
    private static bool _shortcutInput;
    private static bool _dataGrid;
    private static bool _schedule;
    private static bool _codeField;
    private static bool _dock;
    private static bool _documentView;

    private static bool _breadcrumbBarActions;
    private static bool _calendarActions;
    private static bool _candidatesActions;
    private static bool _columnViewActions;
    private static bool _colorAreaActions;
    private static bool _commandBarActions;
    private static bool _commandBarFlyoutActions;
    private static bool _dataGridActions;
    private static bool _codeFieldActions;
    private static bool _documentViewActions;
    private static bool _dialogActions;
    private static bool _dockActions;
    private static bool _dropDownButtonActions;
    private static bool _editableLabelActions;
    private static bool _flipViewActions;
    private static bool _listActions;
    private static bool _menuActions;
    private static bool _menuBarActions;
    private static bool _navigationViewActions;
    private static bool _numberBoxActions;
    private static bool _overflowListActions;
    private static bool _pageStackActions;
    private static bool _pagerActions;
    private static bool _passwordFieldActions;
    private static bool _radioGroupActions;
    private static bool _scheduleActions;
    private static bool _searchFieldActions;
    private static bool _segmentedButtonActions;
    private static bool _selectActions;
    private static bool _sliderActions;
    private static bool _splitButtonActions;
    private static bool _splitterActions;
    private static bool _swatchPickerActions;
    private static bool _tabOverviewActions;
    private static bool _shortcutInputActions;
    private static bool _tabStripActions;
    private static bool _tableActions;
    private static bool _tabsActions;
    private static bool _textActions;
    private static bool _tokenFieldActions;
    private static bool _treeActions;

    /// <summary>
    /// Registers every group, as an app that makes every part does: for a test that reads the rows or the actions of parts it does
    /// not make.
    /// </summary>
    internal static void RegisterAll()
    {
        Text();
        Candidates();
        Menu();
        Select();
        MenuBar();
        SearchField();
        EditableLabel();
        PasswordField();
        TokenField();
        NumberBox();
        Slider();
        ColorArea();
        RadioGroup();
        SwatchPicker();
        DropDownButton();
        SplitButton();
        SegmentedButton();
        CommandBar();
        CommandBarFlyout();
        Dialog();
        Calendar();
        List();
        Tree();
        ColumnView();
        Table();
        TabStrip();
        Tabs();
        Splitter();
        PageStack();
        NavigationView();
        OverflowList();
        BreadcrumbBar();
        Pager();
        FlipView();
        TabOverview();
        ShortcutInput();
        DataGrid();
        Schedule();
        CodeField();
        Dock();
        DocumentView();
    }

    /// <summary>
    /// Adds every part's rows to a set of default rows, under the package's method, as an app that makes every part has them: for
    /// a test, which compares them with the rows from before the groups.
    /// </summary>
    /// <param name="defaults">The set, where <see cref="PrimitiveKeyBindings.AddDefaults"/> is registered or will be.</param>
    /// <param name="reverse">Whether the groups are registered from the last to the first.</param>
    internal static void AddAll(KeymapDefaults defaults, bool reverse)
    {
        (int Number, Action<Keymap> Add)[] all =
        [
            (SearchFieldRows, PrimitiveKeyBindings.AddSearchField),
            (EditableLabelRows, PrimitiveKeyBindings.AddEditableLabel),
            (TextFieldRows, PrimitiveKeyBindings.AddTextField),
            (NumberBoxRows, PrimitiveKeyBindings.AddNumberBox),
            (TreeSelectSearchRows, PrimitiveKeyBindings.AddTreeSelectSearch),
            (PasswordFieldRows, PrimitiveKeyBindings.AddPasswordField),
            (EditableComboBoxRows, PrimitiveKeyBindings.AddEditableComboBox),
            (TokenFieldRows, PrimitiveKeyBindings.AddTokenField),
            (SelectionAreaRows, PrimitiveKeyBindings.AddSelectionArea),
            (MenuRows, PrimitiveKeyBindings.AddMenu),
            (SelectRows, PrimitiveKeyBindings.AddSelect),
            (MenuBarRows, PrimitiveKeyBindings.AddMenuBar),
            (RadioGroupRows, PrimitiveKeyBindings.AddRadioGroup),
            (DropDownButtonRows, PrimitiveKeyBindings.AddDropDownButton),
            (SplitButtonRows, PrimitiveKeyBindings.AddSplitButton),
            (SegmentedButtonRows, PrimitiveKeyBindings.AddSegmentedButton),
            (CommandBarRows, PrimitiveKeyBindings.AddCommandBar),
            (CommandBarFlyoutRows, PrimitiveKeyBindings.AddCommandBarFlyout),
            (SliderRows, PrimitiveKeyBindings.AddSlider),
            (DialogRows, PrimitiveKeyBindings.AddDialog),
            (RatingRows, PrimitiveKeyBindings.AddRating),
            (SwatchPickerRows, PrimitiveKeyBindings.AddSwatchPicker),
            (CalendarRows, PrimitiveKeyBindings.AddCalendar),
            (DatePickerRows, PrimitiveKeyBindings.AddDatePicker),
            (RollingPickerRows, PrimitiveKeyBindings.AddRollingPicker),
            (DateTimeFieldRows, PrimitiveKeyBindings.AddDateTimeField),
            (ListBoxRows, PrimitiveKeyBindings.AddListBox),
            (GridViewRows, PrimitiveKeyBindings.AddGridView),
            (TableRows, PrimitiveKeyBindings.AddTable),
            (TabsRows, PrimitiveKeyBindings.AddTabs),
            (SplitterRows, PrimitiveKeyBindings.AddSplitter),
            (PageStackRows, PrimitiveKeyBindings.AddPageStack),
            (NavigationViewRows, PrimitiveKeyBindings.AddNavigationView),
            (OverflowListRows, PrimitiveKeyBindings.AddOverflowList),
            (BreadcrumbBarRows, PrimitiveKeyBindings.AddBreadcrumbBar),
            (PagersRows, PrimitiveKeyBindings.AddPagers),
            (FlipViewRows, PrimitiveKeyBindings.AddFlipView),
            (TabOverviewRows, PrimitiveKeyBindings.AddTabOverview),
            (ShortcutInputRows, PrimitiveKeyBindings.AddShortcutInput),
            (DataGridRows, PrimitiveKeyBindings.AddDataGrid),
            (ScheduleRows, PrimitiveKeyBindings.AddSchedule),
            (CodeFieldRows, PrimitiveKeyBindings.AddCodeField),
            (DockRows, PrimitiveKeyBindings.AddDock),
            (DocumentViewRows, PrimitiveKeyBindings.AddDocumentView),
        ];
        if (reverse)
        {
            Array.Reverse(all);
        }

        foreach ((int number, Action<Keymap> add) in all)
        {
            defaults.RegisterGroup(PrimitiveKeyBindings.AddDefaults, number, add);
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Text</c> once a process.
    /// </summary>
    internal static void Text()
    {
        if (!Volatile.Read(ref _text))
        {
            Register(ref _text, static () =>
            {
                TextActions();
                MenuActions();
                SelectActions();
                CandidatesActions();
                SliderActions();
                Rows(TextFieldRows, PrimitiveKeyBindings.AddTextField);
                Rows(SelectionAreaRows, PrimitiveKeyBindings.AddSelectionArea);
                Rows(DateTimeFieldRows, PrimitiveKeyBindings.AddDateTimeField);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Candidates</c> once a process.
    /// </summary>
    internal static void Candidates()
    {
        if (!Volatile.Read(ref _candidates))
        {
            Register(ref _candidates, static () =>
            {
                CandidatesActions();
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Menu</c> once a process.
    /// </summary>
    internal static void Menu()
    {
        if (!Volatile.Read(ref _menu))
        {
            Register(ref _menu, static () =>
            {
                MenuActions();
                Rows(MenuRows, PrimitiveKeyBindings.AddMenu);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Select</c> once a process.
    /// </summary>
    internal static void Select()
    {
        if (!Volatile.Read(ref _select))
        {
            Register(ref _select, static () =>
            {
                SelectActions();
                MenuActions();
                MenuBarActions();
                Rows(EditableComboBoxRows, PrimitiveKeyBindings.AddEditableComboBox);
                Rows(SelectRows, PrimitiveKeyBindings.AddSelect);
                Rows(TreeSelectSearchRows, PrimitiveKeyBindings.AddTreeSelectSearch);
                Rows(DatePickerRows, PrimitiveKeyBindings.AddDatePicker);
                Rows(RollingPickerRows, PrimitiveKeyBindings.AddRollingPicker);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>MenuBar</c> once a process.
    /// </summary>
    internal static void MenuBar()
    {
        if (!Volatile.Read(ref _menuBar))
        {
            Register(ref _menuBar, static () =>
            {
                MenuBarActions();
                Rows(MenuBarRows, PrimitiveKeyBindings.AddMenuBar);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>SearchField</c> once a process.
    /// </summary>
    internal static void SearchField()
    {
        if (!Volatile.Read(ref _searchField))
        {
            Register(ref _searchField, static () =>
            {
                SearchFieldActions();
                Rows(SearchFieldRows, PrimitiveKeyBindings.AddSearchField);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>EditableLabel</c> once a process.
    /// </summary>
    internal static void EditableLabel()
    {
        if (!Volatile.Read(ref _editableLabel))
        {
            Register(ref _editableLabel, static () =>
            {
                EditableLabelActions();
                Rows(EditableLabelRows, PrimitiveKeyBindings.AddEditableLabel);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>PasswordField</c> once a process.
    /// </summary>
    internal static void PasswordField()
    {
        if (!Volatile.Read(ref _passwordField))
        {
            Register(ref _passwordField, static () =>
            {
                PasswordFieldActions();
                Rows(PasswordFieldRows, PrimitiveKeyBindings.AddPasswordField);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>TokenField</c> once a process.
    /// </summary>
    internal static void TokenField()
    {
        if (!Volatile.Read(ref _tokenField))
        {
            Register(ref _tokenField, static () =>
            {
                TokenFieldActions();
                Rows(TokenFieldRows, PrimitiveKeyBindings.AddTokenField);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>NumberBox</c> once a process.
    /// </summary>
    internal static void NumberBox()
    {
        if (!Volatile.Read(ref _numberBox))
        {
            Register(ref _numberBox, static () =>
            {
                NumberBoxActions();
                SliderActions();
                Rows(NumberBoxRows, PrimitiveKeyBindings.AddNumberBox);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Slider</c> once a process.
    /// </summary>
    internal static void Slider()
    {
        if (!Volatile.Read(ref _slider))
        {
            Register(ref _slider, static () =>
            {
                SliderActions();
                ColorAreaActions();
                Rows(SliderRows, PrimitiveKeyBindings.AddSlider);
                Rows(RatingRows, PrimitiveKeyBindings.AddRating);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>ColorArea</c> once a process: the rows of a color area are among a slider's.
    /// </summary>
    internal static void ColorArea()
    {
        if (!Volatile.Read(ref _colorArea))
        {
            Register(ref _colorArea, static () =>
            {
                SliderActions();
                ColorAreaActions();
                Rows(SliderRows, PrimitiveKeyBindings.AddSlider);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>RadioGroup</c> once a process.
    /// </summary>
    internal static void RadioGroup()
    {
        if (!Volatile.Read(ref _radioGroup))
        {
            Register(ref _radioGroup, static () =>
            {
                RadioGroupActions();
                Rows(RadioGroupRows, PrimitiveKeyBindings.AddRadioGroup);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>SwatchPicker</c> once a process.
    /// </summary>
    internal static void SwatchPicker()
    {
        if (!Volatile.Read(ref _swatchPicker))
        {
            Register(ref _swatchPicker, static () =>
            {
                SwatchPickerActions();
                RadioGroupActions();
                Rows(SwatchPickerRows, PrimitiveKeyBindings.AddSwatchPicker);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>DropDownButton</c> once a process.
    /// </summary>
    internal static void DropDownButton()
    {
        if (!Volatile.Read(ref _dropDownButton))
        {
            Register(ref _dropDownButton, static () =>
            {
                DropDownButtonActions();
                Rows(DropDownButtonRows, PrimitiveKeyBindings.AddDropDownButton);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>SplitButton</c> once a process.
    /// </summary>
    internal static void SplitButton()
    {
        if (!Volatile.Read(ref _splitButton))
        {
            Register(ref _splitButton, static () =>
            {
                SplitButtonActions();
                Rows(SplitButtonRows, PrimitiveKeyBindings.AddSplitButton);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>SegmentedButton</c> once a process.
    /// </summary>
    internal static void SegmentedButton()
    {
        if (!Volatile.Read(ref _segmentedButton))
        {
            Register(ref _segmentedButton, static () =>
            {
                SegmentedButtonActions();
                Rows(SegmentedButtonRows, PrimitiveKeyBindings.AddSegmentedButton);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>CommandBar</c> once a process.
    /// </summary>
    internal static void CommandBar()
    {
        if (!Volatile.Read(ref _commandBar))
        {
            Register(ref _commandBar, static () =>
            {
                CommandBarActions();
                Rows(CommandBarRows, PrimitiveKeyBindings.AddCommandBar);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>CommandBarFlyout</c> once a process.
    /// </summary>
    internal static void CommandBarFlyout()
    {
        if (!Volatile.Read(ref _commandBarFlyout))
        {
            Register(ref _commandBarFlyout, static () =>
            {
                CommandBarFlyoutActions();
                Rows(CommandBarFlyoutRows, PrimitiveKeyBindings.AddCommandBarFlyout);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Dialog</c> once a process.
    /// </summary>
    internal static void Dialog()
    {
        if (!Volatile.Read(ref _dialog))
        {
            Register(ref _dialog, static () =>
            {
                DialogActions();
                Rows(DialogRows, PrimitiveKeyBindings.AddDialog);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Calendar</c> once a process.
    /// </summary>
    internal static void Calendar()
    {
        if (!Volatile.Read(ref _calendar))
        {
            Register(ref _calendar, static () =>
            {
                CalendarActions();
                Rows(CalendarRows, PrimitiveKeyBindings.AddCalendar);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Schedule</c> once a process.
    /// </summary>
    internal static void Schedule()
    {
        if (!Volatile.Read(ref _schedule))
        {
            Register(ref _schedule, static () =>
            {
                ScheduleActions();
                Rows(ScheduleRows, PrimitiveKeyBindings.AddSchedule);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Dock</c> once a process.
    /// </summary>
    internal static void Dock()
    {
        if (!Volatile.Read(ref _dock))
        {
            Register(ref _dock, static () =>
            {
                DockActions();
                Rows(DockRows, PrimitiveKeyBindings.AddDock);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>List</c> once a process.
    /// </summary>
    internal static void List()
    {
        if (!Volatile.Read(ref _list))
        {
            Register(ref _list, static () =>
            {
                ListActions();
                TreeActions();
                ColumnViewActions();
                Rows(ListBoxRows, PrimitiveKeyBindings.AddListBox);
                Rows(GridViewRows, PrimitiveKeyBindings.AddGridView);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Tree</c> once a process.
    /// </summary>
    internal static void Tree()
    {
        if (!Volatile.Read(ref _tree))
        {
            Register(ref _tree, static () =>
            {
                ListActions();
                TreeActions();
                ColumnViewActions();
                Rows(ListBoxRows, PrimitiveKeyBindings.AddListBox);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>ColumnView</c> once a process.
    /// </summary>
    internal static void ColumnView()
    {
        if (!Volatile.Read(ref _columnView))
        {
            Register(ref _columnView, static () =>
            {
                ListActions();
                TreeActions();
                ColumnViewActions();
                Rows(ListBoxRows, PrimitiveKeyBindings.AddListBox);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Table</c> once a process.
    /// </summary>
    internal static void Table()
    {
        if (!Volatile.Read(ref _table))
        {
            Register(ref _table, static () =>
            {
                TableActions();
                Rows(TableRows, PrimitiveKeyBindings.AddTable);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>DataGrid</c> once a process: its rows are a list's too, and its Control with Home and
    /// End are the list's actions, so it registers the list's group with its own.
    /// </summary>
    internal static void DataGrid()
    {
        if (!Volatile.Read(ref _dataGrid))
        {
            Register(ref _dataGrid, static () =>
            {
                ListActions();
                TreeActions();
                ColumnViewActions();
                DataGridActions();
                TextActions();
                Rows(ListBoxRows, PrimitiveKeyBindings.AddListBox);
                Rows(DataGridRows, PrimitiveKeyBindings.AddDataGrid);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>DocumentView</c> once a process.
    /// </summary>
    internal static void DocumentView()
    {
        if (!Volatile.Read(ref _documentView))
        {
            Register(ref _documentView, static () =>
            {
                DocumentViewActions();
                Rows(DocumentViewRows, PrimitiveKeyBindings.AddDocumentView);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>CodeField</c> once a process: its rows come after the text field's, whose keys it takes
    /// too.
    /// </summary>
    internal static void CodeField()
    {
        if (!Volatile.Read(ref _codeField))
        {
            Register(ref _codeField, static () =>
            {
                CodeFieldActions();
                Rows(CodeFieldRows, PrimitiveKeyBindings.AddCodeField);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>TabStrip</c> once a process.
    /// </summary>
    internal static void TabStrip()
    {
        if (!Volatile.Read(ref _tabStrip))
        {
            Register(ref _tabStrip, static () =>
            {
                TabStripActions();
                TabsActions();
                Rows(TabsRows, PrimitiveKeyBindings.AddTabs);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Tabs</c> once a process.
    /// </summary>
    internal static void Tabs()
    {
        if (!Volatile.Read(ref _tabs))
        {
            Register(ref _tabs, static () =>
            {
                TabStripActions();
                TabsActions();
                Rows(TabsRows, PrimitiveKeyBindings.AddTabs);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Splitter</c> once a process.
    /// </summary>
    internal static void Splitter()
    {
        if (!Volatile.Read(ref _splitter))
        {
            Register(ref _splitter, static () =>
            {
                SplitterActions();
                Rows(SplitterRows, PrimitiveKeyBindings.AddSplitter);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>PageStack</c> once a process.
    /// </summary>
    internal static void PageStack()
    {
        if (!Volatile.Read(ref _pageStack))
        {
            Register(ref _pageStack, static () =>
            {
                PageStackActions();
                Rows(PageStackRows, PrimitiveKeyBindings.AddPageStack);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>NavigationView</c> once a process.
    /// </summary>
    internal static void NavigationView()
    {
        if (!Volatile.Read(ref _navigationView))
        {
            Register(ref _navigationView, static () =>
            {
                NavigationViewActions();
                Rows(NavigationViewRows, PrimitiveKeyBindings.AddNavigationView);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>OverflowList</c> once a process.
    /// </summary>
    internal static void OverflowList()
    {
        if (!Volatile.Read(ref _overflowList))
        {
            Register(ref _overflowList, static () =>
            {
                OverflowListActions();
                Rows(OverflowListRows, PrimitiveKeyBindings.AddOverflowList);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>BreadcrumbBar</c> once a process.
    /// </summary>
    internal static void BreadcrumbBar()
    {
        if (!Volatile.Read(ref _breadcrumbBar))
        {
            Register(ref _breadcrumbBar, static () =>
            {
                BreadcrumbBarActions();
                Rows(BreadcrumbBarRows, PrimitiveKeyBindings.AddBreadcrumbBar);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>Pager</c> once a process.
    /// </summary>
    internal static void Pager()
    {
        if (!Volatile.Read(ref _pager))
        {
            Register(ref _pager, static () =>
            {
                PagerActions();
                Rows(PagersRows, PrimitiveKeyBindings.AddPagers);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>FlipView</c> once a process.
    /// </summary>
    internal static void FlipView()
    {
        if (!Volatile.Read(ref _flipView))
        {
            Register(ref _flipView, static () =>
            {
                FlipViewActions();
                Rows(FlipViewRows, PrimitiveKeyBindings.AddFlipView);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>TabOverview</c> once a process.
    /// </summary>
    internal static void TabOverview()
    {
        if (!Volatile.Read(ref _tabOverview))
        {
            Register(ref _tabOverview, static () =>
            {
                TabOverviewActions();
                Rows(TabOverviewRows, PrimitiveKeyBindings.AddTabOverview);
            });
        }
    }

    /// <summary>
    /// Registers the group of the actions of <c>ShortcutInput</c> once a process.
    /// </summary>
    internal static void ShortcutInput()
    {
        if (!Volatile.Read(ref _shortcutInput))
        {
            Register(ref _shortcutInput, static () =>
            {
                ShortcutInputActions();
                Rows(ShortcutInputRows, PrimitiveKeyBindings.AddShortcutInput);
            });
        }
    }

    // Registers a group once, under the lock: a second thread that adds a handler of the group's actions meanwhile waits until the
    // group is in. The flag is read without the lock first, so that a part made again reads one field.
    private static void Register(ref bool done, Action register)
    {
        lock (Gate)
        {
            if (done)
            {
                return;
            }

            register();
            Volatile.Write(ref done, true);
        }
    }

    // Registers the actions of a class once; called under the lock, by the groups that use them.
    private static void Table(ref bool done, Action register)
    {
        if (!done)
        {
            register();
            done = true;
        }
    }

    // Adds a group of rows to the keymaps made before and after, at the place of its number.
    private static void Rows(int number, Action<Keymap> add) => KeymapDefaults.Shared.RegisterGroup(PrimitiveKeyBindings.AddDefaults, number, add);

    private static void BreadcrumbBarActions() => Table(ref _breadcrumbBarActions, XylemUI_PrimitivesActions.RegisterBreadcrumbBarActions);

    private static void CalendarActions() => Table(ref _calendarActions, XylemUI_PrimitivesActions.RegisterCalendarActions);

    private static void CandidatesActions() => Table(ref _candidatesActions, XylemUI_PrimitivesActions.RegisterCandidatesActions);

    private static void ColumnViewActions() => Table(ref _columnViewActions, XylemUI_PrimitivesActions.RegisterColumnViewActions);

    private static void ColorAreaActions() => Table(ref _colorAreaActions, XylemUI_PrimitivesActions.RegisterColorAreaActions);

    private static void CodeFieldActions() => Table(ref _codeFieldActions, XylemUI_PrimitivesActions.RegisterCodeFieldActions);

    private static void DocumentViewActions() => Table(ref _documentViewActions, XylemUI_PrimitivesActions.RegisterDocumentViewActions);

    private static void DataGridActions() => Table(ref _dataGridActions, XylemUI_PrimitivesActions.RegisterDataGridActions);

    private static void CommandBarActions() => Table(ref _commandBarActions, XylemUI_PrimitivesActions.RegisterCommandBarActions);

    private static void CommandBarFlyoutActions() => Table(ref _commandBarFlyoutActions, XylemUI_PrimitivesActions.RegisterCommandBarFlyoutActions);

    private static void DialogActions() => Table(ref _dialogActions, XylemUI_PrimitivesActions.RegisterDialogActions);

    private static void DockActions() => Table(ref _dockActions, XylemUI_PrimitivesActions.RegisterDockActions);

    private static void DropDownButtonActions() => Table(ref _dropDownButtonActions, XylemUI_PrimitivesActions.RegisterDropDownButtonActions);

    private static void EditableLabelActions() => Table(ref _editableLabelActions, XylemUI_PrimitivesActions.RegisterEditableLabelActions);

    private static void FlipViewActions() => Table(ref _flipViewActions, XylemUI_PrimitivesActions.RegisterFlipViewActions);

    private static void ListActions() => Table(ref _listActions, XylemUI_PrimitivesActions.RegisterListActions);

    private static void MenuActions() => Table(ref _menuActions, XylemUI_PrimitivesActions.RegisterMenuActions);

    private static void MenuBarActions() => Table(ref _menuBarActions, XylemUI_PrimitivesActions.RegisterMenuBarActions);

    private static void NavigationViewActions() => Table(ref _navigationViewActions, XylemUI_PrimitivesActions.RegisterNavigationViewActions);

    private static void NumberBoxActions() => Table(ref _numberBoxActions, XylemUI_PrimitivesActions.RegisterNumberBoxActions);

    private static void OverflowListActions() => Table(ref _overflowListActions, XylemUI_PrimitivesActions.RegisterOverflowListActions);

    private static void PageStackActions() => Table(ref _pageStackActions, XylemUI_PrimitivesActions.RegisterPageStackActions);

    private static void PagerActions() => Table(ref _pagerActions, XylemUI_PrimitivesActions.RegisterPagerActions);

    private static void PasswordFieldActions() => Table(ref _passwordFieldActions, XylemUI_PrimitivesActions.RegisterPasswordFieldActions);

    private static void RadioGroupActions() => Table(ref _radioGroupActions, XylemUI_PrimitivesActions.RegisterRadioGroupActions);

    private static void ScheduleActions() => Table(ref _scheduleActions, XylemUI_PrimitivesActions.RegisterScheduleActions);

    private static void SearchFieldActions() => Table(ref _searchFieldActions, XylemUI_PrimitivesActions.RegisterSearchFieldActions);

    private static void SegmentedButtonActions() => Table(ref _segmentedButtonActions, XylemUI_PrimitivesActions.RegisterSegmentedButtonActions);

    private static void SelectActions() => Table(ref _selectActions, XylemUI_PrimitivesActions.RegisterSelectActions);

    private static void ShortcutInputActions() => Table(ref _shortcutInputActions, XylemUI_PrimitivesActions.RegisterShortcutInputActions);

    private static void SliderActions() => Table(ref _sliderActions, XylemUI_PrimitivesActions.RegisterSliderActions);

    private static void SplitButtonActions() => Table(ref _splitButtonActions, XylemUI_PrimitivesActions.RegisterSplitButtonActions);

    private static void SplitterActions() => Table(ref _splitterActions, XylemUI_PrimitivesActions.RegisterSplitterActions);

    private static void SwatchPickerActions() => Table(ref _swatchPickerActions, XylemUI_PrimitivesActions.RegisterSwatchPickerActions);

    private static void TabOverviewActions() => Table(ref _tabOverviewActions, XylemUI_PrimitivesActions.RegisterTabOverviewActions);

    private static void TabStripActions() => Table(ref _tabStripActions, XylemUI_PrimitivesActions.RegisterTabStripActions);

    private static void TableActions() => Table(ref _tableActions, XylemUI_PrimitivesActions.RegisterTableActions);

    private static void TabsActions() => Table(ref _tabsActions, XylemUI_PrimitivesActions.RegisterTabsActions);

    private static void TextActions() => Table(ref _textActions, XylemUI_PrimitivesActions.RegisterTextActions);

    private static void TokenFieldActions() => Table(ref _tokenFieldActions, XylemUI_PrimitivesActions.RegisterTokenFieldActions);

    private static void TreeActions() => Table(ref _treeActions, XylemUI_PrimitivesActions.RegisterTreeActions);
}
