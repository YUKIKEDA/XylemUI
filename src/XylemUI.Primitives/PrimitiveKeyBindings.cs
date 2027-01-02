[assembly: XylemUI.DefaultKeyBindings(typeof(XylemUI.Primitives.PrimitiveKeyBindings))]

namespace XylemUI.Primitives;

/// <summary>
/// The default key bindings of <c>XylemUI.Primitives</c> on Windows (design §7, "The default keys and actions"). An app's
/// generated module initializer registers <see cref="AddDefaults"/> after <see cref="CoreKeyBindings.AddDefaults"/>.
/// </summary>
/// <remarks>
/// Each part gives its node a context, and the rows here name it: a row of a part is then deeper than the rows of
/// <see cref="CoreKeyBindings"/>, which have the tree's own context, and wins over them. The part handles the row's action on
/// its node; when it does not, the next row of the keys is tried, the one of <see cref="CoreKeyBindings"/> last.
/// </remarks>
public static class PrimitiveKeyBindings
{
    /// <summary>
    /// The context of a text field's node; a field of many lines also has <see cref="MultilineContext"/>.
    /// </summary>
    public const string TextFieldContext = "TextField";

    /// <summary>
    /// The name a text field of many lines adds to <see cref="TextFieldContext"/>.
    /// </summary>
    public const string MultilineContext = "multiline";

    /// <summary>
    /// The name a text field adds to <see cref="TextFieldContext"/> while a candidate list attached to it shows candidates
    /// (<see cref="Primitive.CandidateList{T}"/>; design §7.3, "The keys of the second kind").
    /// </summary>
    public const string CandidatesContext = "candidates";

    /// <summary>
    /// The context of a selection area's node.
    /// </summary>
    public const string SelectionAreaContext = "SelectionArea";

    /// <summary>
    /// The context of a menu's panel.
    /// </summary>
    public const string MenuContext = "Menu";

    /// <summary>
    /// The context of a select's box.
    /// </summary>
    public const string SelectContext = "Select";

    /// <summary>
    /// The context of a select's open list.
    /// </summary>
    public const string SelectListContext = "SelectList";

    /// <summary>
    /// The context of a menu bar's item.
    /// </summary>
    public const string MenuBarContext = "MenuBar";

    /// <summary>
    /// The context of a radio group's node.
    /// </summary>
    public const string RadioGroupContext = "RadioGroup";

    /// <summary>
    /// The context of a drop-down button's node.
    /// </summary>
    public const string DropDownButtonContext = "DropDownButton";

    /// <summary>
    /// The context of the node of a split button and of a toggle split button.
    /// </summary>
    public const string SplitButtonContext = "SplitButton";

    /// <summary>
    /// The context of a segmented button's node, which holds its segments.
    /// </summary>
    public const string SegmentedButtonContext = "SegmentedButton";

    /// <summary>
    /// The context of a command bar's node, which holds its items in a row.
    /// </summary>
    public const string CommandBarContext = "CommandBar";

    /// <summary>
    /// The context of a vertical command bar's node, which holds its items in a column.
    /// </summary>
    public const string VerticalCommandBarContext = "VerticalCommandBar";

    /// <summary>
    /// The context of a command bar flyout's content, which holds its bar and the list of its secondary items.
    /// </summary>
    public const string CommandBarFlyoutContext = "CommandBarFlyout";

    /// <summary>
    /// The context of a slider's node.
    /// </summary>
    public const string SliderContext = "Slider";

    /// <summary>
    /// The context of a color slider's node (<see cref="Primitive.ColorSlider"/>): the keys of a slider, and Control with an arrow
    /// for the large step.
    /// </summary>
    public const string ColorSliderContext = "ColorSlider";

    /// <summary>
    /// The context of a color area's node (<see cref="Primitive.ColorArea"/>).
    /// </summary>
    public const string ColorAreaContext = "ColorArea";

    /// <summary>
    /// The context of a dialog's surface while its content has a row of buttons (<see cref="Primitive.DialogButtons{T}"/>).
    /// </summary>
    public const string DialogContext = "Dialog";

    /// <summary>
    /// The context of a rating's node.
    /// </summary>
    public const string RatingContext = "Rating";

    /// <summary>
    /// The context of a swatch picker's node, which holds its swatches.
    /// </summary>
    public const string SwatchPickerContext = "SwatchPicker";

    /// <summary>
    /// The context of a calendar's grid.
    /// </summary>
    public const string CalendarContext = "Calendar";

    /// <summary>
    /// The context of a calendar date picker's field and button, whose keys open its calendar.
    /// </summary>
    public const string DatePickerContext = "DatePicker";

    /// <summary>
    /// The context of a calendar date picker's open popup, whose keys close it and take Tab past its ends.
    /// </summary>
    public const string DatePickerPopupContext = "DatePickerPopup";

    /// <summary>
    /// The context of a segmented date and time field's node, which holds its segments.
    /// </summary>
    public const string DateTimeFieldContext = "DateTimeField";

    /// <summary>
    /// The context of a date picker's field, whose keys open its columns.
    /// </summary>
    public const string PickerFieldContext = "PickerField";

    /// <summary>
    /// The context of a column of a date or a time picker's popup, whose keys move its value (a row, a page, or to an end) and move
    /// between the columns.
    /// </summary>
    public const string PickerColumnContext = "PickerColumn";

    /// <summary>
    /// The context of the popup of a date or a time picker, whose keys close it and take Tab past its ends.
    /// </summary>
    public const string PickerPopupContext = "PickerPopup";

    /// <summary>
    /// The context of a list box's node, which holds its rows; a list whose rows run across also has <see cref="HorizontalContext"/>.
    /// </summary>
    public const string ListBoxContext = "ListBox";

    /// <summary>
    /// The context of a grid view's node, which holds its tiles (design §13.1, "GridView", G7); a grid that scrolls across also has
    /// <see cref="HorizontalContext"/>. The arrows along a line move to the item before and after, and the arrows across the lines to
    /// the item in the line before and after.
    /// </summary>
    public const string GridViewContext = "GridView";

    /// <summary>
    /// The name a list whose rows run across adds to its context, so that the left and the right arrows move in it.
    /// </summary>
    public const string HorizontalContext = "horizontal";

    /// <summary>
    /// The name a tree adds to <see cref="ListBoxContext"/>: its rows take the list's keys, and the left and the right arrows close and
    /// open its nodes.
    /// </summary>
    public const string TreeContext = "tree";

    /// <summary>
    /// The name a column view's columns add to <see cref="ListBoxContext"/>: their rows take the list's keys, and the left and the right
    /// arrows move to the column before and after.
    /// </summary>
    public const string ColumnViewContext = "columnview";

    /// <summary>
    /// The context of a table's root, which holds its header and its rows (design §13.1, "Table"); the rows' box has
    /// <see cref="ListBoxContext"/>, and takes the list's keys.
    /// </summary>
    public const string TableContext = "Table";

    /// <summary>
    /// The context of a code field's box, and the name its text adds to <see cref="TextFieldContext"/> (design §13.1,
    /// "文書とコードの表示", "キーと動作").
    /// </summary>
    public const string CodeFieldContext = "CodeField";

    /// <summary>
    /// The name the text of a field that edits a document adds to <see cref="TextFieldContext"/> and <see cref="MultilineContext"/>
    /// (design §13.1, "書式のある文字を編集する欄", "キーと動作").
    /// </summary>
    public const string RichTextFieldContext = "RichTextField";

    /// <summary>
    /// The context of a code field's bar that goes to a line.
    /// </summary>
    public const string GoToLineBarContext = "GoToLineBar";

    /// <summary>
    /// The name a data grid's rows add to <see cref="ListBoxContext"/> (design §13.1, "編集できる表", "今のセルのキー"): their rows take
    /// the list's keys, the left and the right arrows, Home, and End move the current cell along its row, and Control with Home and
    /// End move to the first and the last row.
    /// </summary>
    public const string DataGridContext = "datagrid";

    /// <summary>
    /// The key context of the box that holds a data grid's cell of an editable column, around its editor while it edits.
    /// </summary>
    public const string DataGridEditContext = "DataGridEdit";

    /// <summary>
    /// The context of a schedule (design §13.1, "予定表", "キーと a11y"): the arrows move from its slot or its appointment that has the
    /// focus, Page Up and Page Down show the days before and after, the arrows with Shift stretch the times from the slot, Enter opens
    /// an editor, Delete deletes the appointment, and Escape ends a drag or lets go of the times stretched.
    /// </summary>
    public const string ScheduleContext = "Schedule";

    /// <summary>
    /// The context of a dock (design §13.1, "ドッキング"): Control+W closes the selected tab of the group that has the focus, Alt and a
    /// digit select one of its tabs, F6 and Shift+F6 move the focus among the groups, and Control+Alt and an arrow move the tab.
    /// </summary>
    public const string DockContext = "Dock";

    /// <summary>
    /// The context of a table's header row, whose cells take the focus: the left and the right arrows, Home, and End move among them,
    /// and Alt and the arrows change the focused column's width. While a header changes a width from the keyboard, the row also has
    /// <see cref="ResizingContext"/>.
    /// </summary>
    public const string TableHeaderContext = "TableHeader";

    /// <summary>
    /// The name a table's header row adds to <see cref="TableHeaderContext"/> while it changes a column's width from the keyboard: the
    /// arrows change the width, Enter keeps it, and Esc puts it back.
    /// </summary>
    public const string ResizingContext = "resizing";

    /// <summary>
    /// The context of a tab strip's node, which holds its tabs; a strip whose tabs run across also has <see cref="HorizontalContext"/>,
    /// and one that selects by hand <see cref="ManualContext"/>.
    /// </summary>
    public const string TabStripContext = "TabStrip";

    /// <summary>
    /// The name a tab strip that selects by hand (<see cref="TabSelection.Manual"/>, a stepper's included) adds to
    /// <see cref="TabStripContext"/>, so that Enter and Space select the focused tab.
    /// </summary>
    public const string ManualContext = "manual";

    /// <summary>
    /// The context of the root of a set of tabs (<see cref="Primitive.Tabs"/>), which holds its strip and its content.
    /// </summary>
    public const string TabsContext = "Tabs";

    /// <summary>
    /// The context of a page stack's box (<see cref="Primitive.PageStack"/>), which holds its pages.
    /// </summary>
    public const string PageStackContext = "PageStack";

    /// <summary>
    /// The context of a split view's splitter; a splitter between panes side by side also has <see cref="HorizontalContext"/>, so
    /// that the left and the right arrows move it.
    /// </summary>
    public const string SplitterContext = "Splitter";

    /// <summary>
    /// The name a number box adds to its field's <see cref="TextFieldContext"/>, whose keys move the value (design §13.1,
    /// "NumberBox", "キー").
    /// </summary>
    public const string NumberBoxContext = "NumberBox";

    /// <summary>
    /// The name a tree select's search adds to its field's <see cref="TextFieldContext"/> (design §13.1, "ツリーから選ぶ Select"): Down
    /// and Alt+Down open the tree.
    /// </summary>
    public const string TreeSelectSearchContext = "TreeSelectSearch";

    /// <summary>
    /// The name a tree select's search field adds while its tree is open: the arrows, the page keys, and Enter act on the tree's
    /// active row, and Esc and Alt+Up close it, while the focus stays in the field (Issue #1595's decision 14).
    /// </summary>
    public const string TreeSelectOpenContext = "TreeSelectOpen";

    /// <summary>
    /// The context of the open tree of a tree select that takes no search (design §13.1, "ツリーから選ぶ Select"), whose Tab and
    /// Shift+Tab close the tree and move the focus on from the box.
    /// </summary>
    public const string TreeSelectListContext = "TreeSelectList";

    /// <summary>
    /// The name a password field adds to its field's <see cref="TextFieldContext"/>, whose key shows the text (design §13.1,
    /// "パスワードの欄").
    /// </summary>
    public const string PasswordFieldContext = "PasswordField";

    /// <summary>
    /// The name a search field adds to its field's <see cref="TextFieldContext"/>, whose key empties the text (design §13.1,
    /// "検索の欄").
    /// </summary>
    public const string SearchFieldContext = "SearchField";

    /// <summary>
    /// The context of an editable label's button while the label is not being edited, whose key starts editing it (design §13.1,
    /// "文字の入力の組", "その場で編集できるラベル").
    /// </summary>
    public const string EditableLabelContext = "EditableLabel";

    /// <summary>
    /// The name an editable label adds to its field's <see cref="TextFieldContext"/> while it is being edited, whose key ends the
    /// editing without writing the text (design §13.1, "文字の入力の組", "その場で編集できるラベル").
    /// </summary>
    public const string EditableLabelFieldContext = "EditableLabelField";

    /// <summary>
    /// The name an auto-complete field with its open button adds to its field's <see cref="TextFieldContext"/>, whose keys open and
    /// close its list (design §13.1, "文字の入力の組", "打てる ComboBox").
    /// </summary>
    public const string EditableComboBoxContext = "EditableComboBox";

    /// <summary>
    /// The name a token field adds to its field's <see cref="TextFieldContext"/>, whose keys go to the chips and make a chip (design
    /// §13.1, "文字の入力の組", "チップの消し方").
    /// </summary>
    public const string TokenFieldContext = "TokenField";

    /// <summary>
    /// The context of a token field's row of chips, whose keys move the focus among the chips and remove one (design §13.1, "文字の入力の組",
    /// "チップのキーと a11y").
    /// </summary>
    public const string TokenChipsContext = "TokenChips";

    /// <summary>
    /// The context of a navigation view's list of items: the main list, the list at the pane's foot, and the list of a flyout of
    /// children (design §13.1, "The navigation group", "Keys").
    /// </summary>
    public const string NavigationViewContext = "NavigationView";

    /// <summary>
    /// The context of an overflow list's list of items
    /// (<see cref="Primitive.OverflowList(Element, Signal{bool}, Func{Element}, OverflowListOptions?)"/>; design §13.1, "そのほかの組",
    /// "「+N」の一覧").
    /// </summary>
    public const string OverflowListContext = "OverflowList";

    /// <summary>
    /// The context of a breadcrumb bar (design §13.1, "The navigation group", "BreadcrumbBar", "Keys").
    /// </summary>
    public const string BreadcrumbBarContext = "BreadcrumbBar";

    /// <summary>
    /// The context of a horizontal pips pager's row of pips (design §13.1, "The navigation group", "PipsPager", "Keys").
    /// </summary>
    public const string PipsPagerContext = "PipsPager";

    /// <summary>
    /// The context of a vertical pips pager's row of pips (design §13.1, "The navigation group", "PipsPager", Q28).
    /// </summary>
    public const string PipsPagerVerticalContext = "PipsPagerVertical";

    /// <summary>
    /// The context of a pager control's row of page buttons (design §13.1, "The navigation group", "PagerControl", "Keys").
    /// </summary>
    public const string PagerControlContext = "PagerControl";

    /// <summary>
    /// The context of a shortcut input's node (<see cref="Primitive.ShortcutInput"/>), whose keys start a recording and empty the field.
    /// </summary>
    public const string ShortcutInputContext = "ShortcutInput";

    /// <summary>
    /// The context of a flip view's box, which holds its pages (<see cref="Primitive.FlipView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Signal{TKey}, Func{IReadOnlySignal{T}, Element}, FlipViewOptions{T}?)"/>;
    /// design §13.1, "FlipView").
    /// </summary>
    public const string FlipViewContext = "FlipView";

    /// <summary>
    /// The context of an open tab overview (<see cref="Primitive.TabOverview"/>; design §13.1, "タブの一覧"), which holds its search
    /// field and its cards.
    /// </summary>
    public const string TabOverviewContext = "TabOverview";

    /// <summary>
    /// The context of a tab overview's grid, which holds its cards.
    /// </summary>
    public const string TabOverviewGridContext = "TabOverviewGrid";

    /// <summary>
    /// Adds the default rows of the package that are in no part's group: none. Each part's rows are in its group, which the part
    /// registers when it is first made (design §7, "使わない部品の動作を exe に入れない"), at the place its number gives; the app's
    /// module initializer registers this method to give the package its place among the packages.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    public static void AddDefaults(Keymap keymap) => ArgumentNullException.ThrowIfNull(keymap);

    /// <summary>
    /// Before the field's rows, so that Esc closes a candidate list that shows candidates (its row comes later) and empties the
    /// text otherwise (design §13.1, "検索の欄", "Esc").
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSearchField(Keymap keymap) => _ = keymap.Bind("escape", new SearchFieldActions.Clear(), SearchFieldContext);

    /// <summary>
    /// The rows of an editable label: Esc in its field and F2 on its button.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddEditableLabel(Keymap keymap)
    {
        _ = keymap.Bind("escape", new EditableLabelActions.Cancel(), EditableLabelFieldContext);
        _ = keymap.Bind("f2", new EditableLabelActions.Edit(), EditableLabelContext);
    }

    /// <summary>
    /// The rows of a password field: Alt+F8 shows or hides the text.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddPasswordField(Keymap keymap) => _ = keymap.Bind("alt-f8", new PasswordFieldActions.ToggleReveal(), PasswordFieldContext);

    /// <summary>
    /// The rows of an editable combo box: Alt with an arrow and F4 open and close its list.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddEditableComboBox(Keymap keymap)
    {
        _ = keymap.Bind("alt-up", new SelectActions.Toggle(), EditableComboBoxContext);
        _ = keymap.Bind("alt-down", new SelectActions.Toggle(), EditableComboBoxContext);
        _ = keymap.Bind("f4", new SelectActions.Toggle(), EditableComboBoxContext);
    }

    /// <summary>
    /// The rows of a selection area: select all and copy.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSelectionArea(Keymap keymap)
    {
        _ = keymap.Bind("ctrl-a", new TextActions.SelectAll(), SelectionAreaContext);
        _ = keymap.Bind("ctrl-insert", new TextActions.Copy(), SelectionAreaContext);
        _ = keymap.Bind("ctrl-c", new TextActions.Copy(), SelectionAreaContext);
    }

    /// <summary>
    /// The rows of a menu's panel, and Shift+F10 anywhere in the window, which opens the focused node's context menu.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddMenu(Keymap keymap)
    {
        _ = keymap.Bind("up", new MenuActions.SelectPrevious(), MenuContext);
        _ = keymap.Bind("down", new MenuActions.SelectNext(), MenuContext);
        _ = keymap.Bind("home", new MenuActions.SelectFirst(), MenuContext);
        _ = keymap.Bind("end", new MenuActions.SelectLast(), MenuContext);
        _ = keymap.Bind("enter", new MenuActions.Confirm(), MenuContext);
        _ = keymap.Bind("space", new MenuActions.Confirm(), MenuContext);
        _ = keymap.Bind("right", new MenuActions.OpenSubmenu(), MenuContext);
        _ = keymap.Bind("left", new MenuActions.CloseSubmenu(), MenuContext);
        _ = keymap.Bind("shift-f10", new MenuActions.OpenContextMenu(), CoreKeyBindings.WindowContext);
    }

    /// <summary>
    /// The rows of a select's box and its open list.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSelect(Keymap keymap)
    {
        _ = keymap.Bind("alt-up", new SelectActions.Toggle(), SelectContext);
        _ = keymap.Bind("alt-down", new SelectActions.Toggle(), SelectContext);
        _ = keymap.Bind("f4", new SelectActions.Toggle(), SelectContext);
        _ = keymap.Bind("enter", new SelectActions.Open(), SelectContext);
        _ = keymap.Bind("space", new SelectActions.Open(), SelectContext);
        _ = keymap.Bind("up", new SelectActions.Previous(), SelectContext);
        _ = keymap.Bind("down", new SelectActions.Next(), SelectContext);
        _ = keymap.Bind("up", new MenuActions.SelectPrevious(), SelectListContext);
        _ = keymap.Bind("down", new MenuActions.SelectNext(), SelectListContext);
        _ = keymap.Bind("home", new MenuActions.SelectFirst(), SelectListContext);
        _ = keymap.Bind("end", new MenuActions.SelectLast(), SelectListContext);
        _ = keymap.Bind("pageup", new SelectActions.PageUp(), SelectListContext);
        _ = keymap.Bind("pagedown", new SelectActions.PageDown(), SelectListContext);
        _ = keymap.Bind("enter", new MenuActions.Confirm(), SelectListContext);
        _ = keymap.Bind("space", new MenuActions.Confirm(), SelectListContext);
        _ = keymap.Bind("tab", new SelectActions.CloseAndFocusNext(), SelectListContext);
        _ = keymap.Bind("shift-tab", new SelectActions.CloseAndFocusPrevious(), SelectListContext);
    }

    /// <summary>
    /// The rows of a menu bar.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddMenuBar(Keymap keymap)
    {
        _ = keymap.Bind("left", new MenuBarActions.Previous(), MenuBarContext);
        _ = keymap.Bind("right", new MenuBarActions.Next(), MenuBarContext);
        _ = keymap.Bind("down", new MenuBarActions.Open(), MenuBarContext);
        _ = keymap.Bind("enter", new MenuBarActions.Open(), MenuBarContext);
        _ = keymap.Bind("space", new MenuBarActions.Open(), MenuBarContext);
        _ = keymap.Bind("up", new MenuBarActions.Open { Last = true }, MenuBarContext);
    }

    /// <summary>
    /// The rows of a dialog with a row of buttons: Enter confirms and Esc cancels.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddDialog(Keymap keymap)
    {
        _ = keymap.Bind("enter", new DialogActions.Confirm(), DialogContext);
        _ = keymap.Bind("escape", new DialogActions.Cancel(), DialogContext);
    }

    /// <summary>
    /// The rows of a shortcut input: Enter starts a recording and Delete empties the field.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddShortcutInput(Keymap keymap)
    {
        _ = keymap.Bind("enter", new ShortcutInputActions.StartRecording(), ShortcutInputContext);
        _ = keymap.Bind("delete", new ShortcutInputActions.ClearKeystrokes(), ShortcutInputContext);
    }

    /// <summary>
    /// The rows of a tab overview (design §13.1, "The navigation group", the table of the keys, Q27): Esc and Control+F, Command+F on
    /// macOS (libadwaita's adw-tab-overview.c lines 1808 to 1822), anywhere in it, and the arrows, Enter, and Delete on a card. With
    /// Shift, no key has a row.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddTabOverview(Keymap keymap)
    {
        _ = keymap.Bind("escape", new TabOverviewActions.Close(), TabOverviewContext);
        _ = keymap.Bind("secondary-f", new TabOverviewActions.Search(), TabOverviewContext);
        _ = keymap.Bind("left", new TabOverviewActions.FocusPrevious(), TabOverviewGridContext);
        _ = keymap.Bind("right", new TabOverviewActions.FocusNext(), TabOverviewGridContext);
        _ = keymap.Bind("up", new TabOverviewActions.FocusAbove(), TabOverviewGridContext);
        _ = keymap.Bind("down", new TabOverviewActions.FocusBelow(), TabOverviewGridContext);
        _ = keymap.Bind("enter", new TabOverviewActions.Select(), TabOverviewGridContext);
        _ = keymap.Bind("delete", new TabOverviewActions.CloseTab(), TabOverviewGridContext);
    }

    /// <summary>
    /// The bar of a breadcrumb (design §13.1, "The navigation group", "Keys"): left and right move the focus to the item before and
    /// after that is shown and stop at the ends (WinUI's MoveFocusPrevious and MoveFocusNext, Breadcrumb/BreadcrumbBar.cpp lines
    /// 462 to 505, whose loop at line 441 ends past either end), where the key goes on to the ancestors. Enter and Space are the
    /// items' and the "…" button's own button keys.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddBreadcrumbBar(Keymap keymap)
    {
        _ = keymap.Bind("left", new BreadcrumbBarActions.FocusPrevious(), BreadcrumbBarContext);
        _ = keymap.Bind("right", new BreadcrumbBarActions.FocusNext(), BreadcrumbBarContext);
    }

    /// <summary>
    /// The rows of a pips pager and of a pager control's page buttons (design §13.1, "The navigation group", the table of the keys, Q15,
    /// Q16, Q28): the arrows along the row move the focus to the pip or the button before and after, and stop at the ends, where the
    /// key goes on to the ancestors; the selection stays (WinUI's PipsPager::OnKeyDown, PipsPager.cpp lines 160 to 190, moves the
    /// focus only). A vertical pips pager takes up and down. Enter and Space are the pips' and the buttons' own button keys.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddPagers(Keymap keymap)
    {
        _ = keymap.Bind("left", new PagerActions.FocusPrevious(), PipsPagerContext);
        _ = keymap.Bind("right", new PagerActions.FocusNext(), PipsPagerContext);
        _ = keymap.Bind("up", new PagerActions.FocusPrevious(), PipsPagerVerticalContext);
        _ = keymap.Bind("down", new PagerActions.FocusNext(), PipsPagerVerticalContext);
        _ = keymap.Bind("left", new PagerActions.FocusPrevious(), PagerControlContext);
        _ = keymap.Bind("right", new PagerActions.FocusNext(), PagerControlContext);
    }

    /// <summary>
    /// A token field (design §13.1, "文字の入力の組", "チップの消し方", "チップのキーと a11y"): after the field's rows, so that Backspace
    /// and Left at the start of the text go to the last chip, as Fluent's tag picker sends them (useTagPickerInput.tsx, lines 152 to
    /// 162), and Enter makes a chip while no candidate shows (the candidate list's Enter wins while one does). On a chip, the arrows
    /// move among the chips and stop at the first, Right from the last goes back to the text (useTagPickerGroup.ts, lines 34 to 54), and
    /// Backspace and Delete remove it (useTag.tsx, lines 49 to 54).
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddTokenField(Keymap keymap)
    {
        const string Field = TextFieldContext + " && " + TokenFieldContext;
        const string Commit = Field + " && !" + CandidatesContext;
        const string Chips = TokenChipsContext;
        _ = keymap.Bind("backspace", new TokenFieldActions.FocusLastChip { Deletes = true }, Field);
        _ = keymap.Bind("left", new TokenFieldActions.FocusLastChip(), Field);
        _ = keymap.Bind("enter", new TokenFieldActions.Commit(), Commit);
        _ = keymap.Bind("left", new TokenFieldActions.FocusPrevious(), Chips);
        _ = keymap.Bind("up", new TokenFieldActions.FocusPrevious(), Chips);
        _ = keymap.Bind("right", new TokenFieldActions.FocusNext(), Chips);
        _ = keymap.Bind("down", new TokenFieldActions.FocusNext(), Chips);
        _ = keymap.Bind("backspace", new TokenFieldActions.Remove(), Chips);
        _ = keymap.Bind("delete", new TokenFieldActions.Remove(), Chips);
    }

    /// <summary>
    /// A code field (design §13.1, "文書とコードの表示", "キーと動作"): after the text field's rows. Tab and Shift+Tab indent (zed's
    /// default-windows.json lines 65 and 66), and go on to the window's rows when the field lets the focus move; Control+M, on macOS
    /// Control+Shift+M, turns the two (VS Code's toggleTabFocusMode.ts lines 23 and 24); Control+G opens the bar that goes to a line (default-windows.json line 630).
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddCodeField(Keymap keymap)
    {
        const string Text = TextFieldContext + " && " + CodeFieldContext;
        _ = keymap.Bind("tab", new CodeFieldActions.Indent(), Text);
        _ = keymap.Bind("shift-tab", new CodeFieldActions.Outdent(), Text);
        _ = keymap.Bind(OperatingSystem.IsMacOS() ? "ctrl-shift-m" : "ctrl-m", new CodeFieldActions.ToggleTabMovesFocus(), Text);
        _ = keymap.Bind("ctrl-g", new CodeFieldActions.GoToLine(), CodeFieldContext);
        _ = keymap.Bind("enter", new CodeFieldActions.ConfirmLine(), GoToLineBarContext);
        _ = keymap.Bind("escape", new CodeFieldActions.CloseGoToLine(), GoToLineBarContext);
    }

    /// <summary>
    /// The rows of a field that edits a document beyond the text field's (design §13.1, "書式のある文字を編集する欄", "キーと動作"):
    /// Enter sends with the field's <see cref="RichTextFieldOptions.OnSubmit"/>, and splits the block where the field does not send
    /// with it; Control+Enter (Command+Enter on macOS) sends too; Shift+Enter keeps the multiline field's row, a line break in the
    /// block. Control and the up and down arrows (Option on macOS) move by paragraphs, with Shift extending the selection.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddRichTextField(Keymap keymap)
    {
        const string Rich = TextFieldContext + " && " + RichTextFieldContext;

        // The split first: a Submit the field does not take, with no OnSubmit or with SubmitWithModifier, goes on to it.
        _ = keymap.Bind("enter", new TextActions.SplitBlock(), Rich);
        _ = keymap.Bind("enter", new TextActions.Submit(), Rich);
        _ = keymap.Bind("secondary-enter", new TextActions.Submit { WithModifier = true }, Rich);

        // Option and the arrows on macOS, whose Command and the arrows go to the ends of the text (derived; design §13.1, "キーと動作").
        string paragraph = OperatingSystem.IsMacOS() ? "alt" : "ctrl";
        _ = keymap.Bind(paragraph + "-up", new TextActions.MoveParagraphUp(), Rich);
        _ = keymap.Bind(paragraph + "-down", new TextActions.MoveParagraphDown(), Rich);
        _ = keymap.Bind(paragraph + "-shift-up", new TextActions.SelectParagraphUp(), Rich);
        _ = keymap.Bind(paragraph + "-shift-down", new TextActions.SelectParagraphDown(), Rich);
    }

    /// <summary>
    /// The pages of a flip view (design §13.1, "FlipView", "キー"): the left and the up arrows and Page Up show the page before, the
    /// right and the down arrows and Page Down the page after, in either orientation, and Home and End the first and the last. The
    /// flip view takes them at the ends too, as WinUI's FlipViewItem does (FlipViewItem_Partial.cpp lines 125 to 236).
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddFlipView(Keymap keymap)
    {
        const string Pages = FlipViewContext;
        _ = keymap.Bind("left", new FlipViewActions.Previous(), Pages);
        _ = keymap.Bind("up", new FlipViewActions.Previous(), Pages);
        _ = keymap.Bind("pageup", new FlipViewActions.Previous(), Pages);
        _ = keymap.Bind("right", new FlipViewActions.Next(), Pages);
        _ = keymap.Bind("down", new FlipViewActions.Next(), Pages);
        _ = keymap.Bind("pagedown", new FlipViewActions.Next(), Pages);
        _ = keymap.Bind("home", new FlipViewActions.First(), Pages);
        _ = keymap.Bind("end", new FlipViewActions.Last(), Pages);
    }

    /// <summary>
    /// The items of an overflow list (design §13.1, "そのほかの組", "「+N」の一覧"; Issue #1462): up and down move the focus and stop
    /// at the ends, as WinUI's ListView does (ListViewBase_Partial_Interaction.cpp lines 809 to 820 and 3385 to 3389), and Home and
    /// End go to the ends.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddOverflowList(Keymap keymap)
    {
        const string List = OverflowListContext;
        _ = keymap.Bind("up", new OverflowListActions.FocusPrevious(), List);
        _ = keymap.Bind("down", new OverflowListActions.FocusNext(), List);
        _ = keymap.Bind("home", new OverflowListActions.FocusFirst(), List);
        _ = keymap.Bind("end", new OverflowListActions.FocusLast(), List);
    }

    /// <summary>
    /// The rows of a navigation view's list (design §13.1, "The navigation group", "Keys"): up and down move the focus alone and stop
    /// at the ends (WinUI's FocusNextDownItem and FocusNextUpItem, NavigationView.cpp lines 3282 to 3287), Home and End go to the ends
    /// (lines 3274 to 3281), and Enter and Space invoke the item (lines 3260 to 3272). Alt+Space and the keys with Shift have no row:
    /// they go on to the ancestors. In the top form's band, whose items run across, the left and the right arrows move the focus
    /// instead (design §13.1, the table of the keys, PR #1262's question 1).
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddNavigationView(Keymap keymap)
    {
        const string List = NavigationViewContext;
        const string Across = NavigationViewContext + " && " + HorizontalContext;
        const string Down = NavigationViewContext + " && !" + HorizontalContext;
        _ = keymap.Bind("up", new NavigationViewActions.FocusPrevious(), Down);
        _ = keymap.Bind("down", new NavigationViewActions.FocusNext(), Down);
        _ = keymap.Bind("left", new NavigationViewActions.FocusPrevious(), Across);
        _ = keymap.Bind("right", new NavigationViewActions.FocusNext(), Across);
        _ = keymap.Bind("home", new NavigationViewActions.FocusFirst(), List);
        _ = keymap.Bind("end", new NavigationViewActions.FocusLast(), List);
        _ = keymap.Bind("enter", new NavigationViewActions.Invoke(), List);
        _ = keymap.Bind("space", new NavigationViewActions.Invoke(), List);
    }

    /// <summary>
    /// The rows of a page stack (design §13.1, "The page stack", "Keys"): Alt+Left and the browser's back key go back, as zed's pane
    /// does (assets/keymaps/default-windows.json lines 516 and 518) and Avalonia's NavigationPage (Page/NavigationPage.cs line 2163).
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddPageStack(Keymap keymap)
    {
        _ = keymap.Bind("alt-left", new PageStackActions.GoBack(), PageStackContext);
        _ = keymap.Bind("back", new PageStackActions.GoBack(), PageStackContext);
    }

    /// <summary>
    /// The rows of a split view's splitter (design §13.1, "The container group", "Keys"): the two arrows along its move, the other
    /// two left to the ancestors; Home and End; Enter, which collapses; and Escape, which ends a drag.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSplitter(Keymap keymap)
    {
        const string Across = SplitterContext + " && " + HorizontalContext;
        const string Down = SplitterContext + " && !" + HorizontalContext;
        _ = keymap.Bind("left", new SplitterActions.MoveBackward(), Across);
        _ = keymap.Bind("right", new SplitterActions.MoveForward(), Across);
        _ = keymap.Bind("up", new SplitterActions.MoveBackward(), Down);
        _ = keymap.Bind("down", new SplitterActions.MoveForward(), Down);
        _ = keymap.Bind("home", new SplitterActions.ToMinimum(), SplitterContext);
        _ = keymap.Bind("end", new SplitterActions.ToMaximum(), SplitterContext);
        _ = keymap.Bind("enter", new SplitterActions.ToggleCollapse(), SplitterContext);
        _ = keymap.Bind("escape", new SplitterActions.CancelDrag(), SplitterContext);
    }

    /// <summary>
    /// The rows of a tab strip and of a set of tabs (design §13.1, "The container group", "Keys"): the arrows along the strip, the
    /// ends, Delete, and, in a strip that selects by hand, Enter and Space; and, from anywhere in a set of tabs, Control+Tab, Control
    /// with the pages, Control+Shift with the pages, and Control+F4. In a strip that selects automatically, Enter and Space have no
    /// row: they go on to the ancestors.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddTabs(Keymap keymap)
    {
        const string Across = TabStripContext + " && " + HorizontalContext;
        const string Down = TabStripContext + " && !" + HorizontalContext;
        _ = keymap.Bind("left", new TabStripActions.SelectPrevious(), Across);
        _ = keymap.Bind("right", new TabStripActions.SelectNext(), Across);
        _ = keymap.Bind("up", new TabStripActions.SelectPrevious(), Down);
        _ = keymap.Bind("down", new TabStripActions.SelectNext(), Down);
        _ = keymap.Bind("home", new TabStripActions.SelectFirst(), TabStripContext);
        _ = keymap.Bind("end", new TabStripActions.SelectLast(), TabStripContext);
        _ = keymap.Bind("ctrl-pagedown", new TabsActions.SelectNext(), TabsContext);
        _ = keymap.Bind("ctrl-tab", new TabsActions.SelectNext(), TabsContext);
        _ = keymap.Bind("ctrl-pageup", new TabsActions.SelectPrevious(), TabsContext);
        _ = keymap.Bind("ctrl-shift-tab", new TabsActions.SelectPrevious(), TabsContext);
        _ = keymap.Bind("delete", new TabStripActions.Close(), TabStripContext);
        _ = keymap.Bind("enter", new TabStripActions.Select(), TabStripContext + " && " + ManualContext);
        _ = keymap.Bind("space", new TabStripActions.Select(), TabStripContext + " && " + ManualContext);
        _ = keymap.Bind("ctrl-shift-pageup", new TabsActions.MovePrevious(), TabsContext);
        _ = keymap.Bind("ctrl-shift-pagedown", new TabsActions.MoveNext(), TabsContext);
        _ = keymap.Bind("ctrl-f4", new TabsActions.Close(), TabsContext);
    }

    /// <summary>
    /// The rows of a segmented date and time field (design §13.1, "区切られた欄", "キーと文字"; Issue #1002, PR 3's question 12): the
    /// actions of a text field and a slider that do the same there. The arrows move between the segments and step one, Backspace and
    /// Delete empty it, Enter reads the field, the clipboard's keys paste and copy its text, and Alt+Down, Alt+Up, and F4 open and close
    /// its calendar (design §13.1, "カレンダーのボタン（行 B12a）"), or a time picker's columns.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddDateTimeField(Keymap keymap)
    {
        const string Field = DateTimeFieldContext;
        _ = keymap.Bind("left", new TextActions.MoveLeft(), Field);
        _ = keymap.Bind("right", new TextActions.MoveRight(), Field);
        _ = keymap.Bind("up", new SliderActions.Increase(), Field);
        _ = keymap.Bind("down", new SliderActions.Decrease(), Field);
        _ = keymap.Bind("backspace", new TextActions.DeleteBackward(), Field);
        _ = keymap.Bind("delete", new TextActions.DeleteForward(), Field);
        _ = keymap.Bind("enter", new TextActions.Submit(), Field);
        _ = keymap.Bind("ctrl-v", new TextActions.Paste(), Field);
        _ = keymap.Bind("shift-insert", new TextActions.Paste(), Field);
        _ = keymap.Bind("ctrl-c", new TextActions.Copy(), Field);
        _ = keymap.Bind("ctrl-insert", new TextActions.Copy(), Field);
        _ = keymap.Bind("alt-up", new SelectActions.Toggle(), Field);
        _ = keymap.Bind("alt-down", new SelectActions.Toggle(), Field);
        _ = keymap.Bind("f4", new SelectActions.Toggle(), Field);
    }

    /// <summary>
    /// The rows of a calendar's grid (design §13.1, "The date and time group", the table of the grid's keys). Control and Home or End
    /// have no row (APG's table has none), so they go on to the rows outside the calendar.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddCalendar(Keymap keymap)
    {
        const string Grid = CalendarContext;
        _ = keymap.Bind("left", new CalendarActions.Previous(), Grid);
        _ = keymap.Bind("right", new CalendarActions.Next(), Grid);
        _ = keymap.Bind("up", new CalendarActions.Up(), Grid);
        _ = keymap.Bind("down", new CalendarActions.Down(), Grid);
        _ = keymap.Bind("home", new CalendarActions.First(), Grid);
        _ = keymap.Bind("end", new CalendarActions.Last(), Grid);
        _ = keymap.Bind("shift-left", new CalendarActions.Previous { Extend = true }, Grid);
        _ = keymap.Bind("shift-right", new CalendarActions.Next { Extend = true }, Grid);
        _ = keymap.Bind("shift-up", new CalendarActions.Up { Extend = true }, Grid);
        _ = keymap.Bind("shift-down", new CalendarActions.Down { Extend = true }, Grid);
        _ = keymap.Bind("shift-home", new CalendarActions.First { Extend = true }, Grid);
        _ = keymap.Bind("shift-end", new CalendarActions.Last { Extend = true }, Grid);
        _ = keymap.Bind("pageup", new CalendarActions.PreviousPage(), Grid);
        _ = keymap.Bind("pagedown", new CalendarActions.NextPage(), Grid);
        _ = keymap.Bind("shift-pageup", new CalendarActions.PreviousYear(), Grid);
        _ = keymap.Bind("shift-pagedown", new CalendarActions.NextYear(), Grid);
        _ = keymap.Bind("ctrl-up", new CalendarActions.UpperView(), Grid);
        _ = keymap.Bind("ctrl-down", new CalendarActions.LowerView(), Grid);
        _ = keymap.Bind("enter", new CalendarActions.Choose(), Grid);
        _ = keymap.Bind("space", new CalendarActions.Choose(), Grid);
        _ = keymap.Bind("shift-enter", new CalendarActions.Choose { Extend = true }, Grid);
        _ = keymap.Bind("shift-space", new CalendarActions.Choose { Extend = true }, Grid);
    }

    /// <summary>
    /// The rows of a calendar date picker (design §13.1, "CalendarDatePicker", "開閉"): Alt+Down, Alt+Up, and F4 open and close its
    /// calendar, as they open and close a select's list, with the same action; in the popup, Tab and Shift+Tab move through it and
    /// close it past its ends.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddDatePicker(Keymap keymap)
    {
        _ = keymap.Bind("alt-up", new SelectActions.Toggle(), DatePickerContext);
        _ = keymap.Bind("alt-down", new SelectActions.Toggle(), DatePickerContext);
        _ = keymap.Bind("f4", new SelectActions.Toggle(), DatePickerContext);
        _ = keymap.Bind("alt-up", new SelectActions.Toggle(), DatePickerPopupContext);
        _ = keymap.Bind("alt-down", new SelectActions.Toggle(), DatePickerPopupContext);
        _ = keymap.Bind("f4", new SelectActions.Toggle(), DatePickerPopupContext);
        _ = keymap.Bind("tab", new SelectActions.CloseAndFocusNext(), DatePickerPopupContext);
        _ = keymap.Bind("shift-tab", new SelectActions.CloseAndFocusPrevious(), DatePickerPopupContext);
    }

    /// <summary>
    /// The rows of a date picker's field, and of the columns and the popup of a date or a time picker (design §13.1, "DatePicker と
    /// TimePicker", "キー" and "開閉"): the field opens on Enter and Space, and opens and closes on Alt+Down, Alt+Up, and F4, as a
    /// calendar date picker's (a time picker's field takes DatePickerContext's keys, its segments take Enter and Space); in a column
    /// Up and Down move one row and PageUp and PageDown four (Avalonia's DateTimePickerPanel.cs lines 365 to 387 at 12.1.4), Left and
    /// Right move between the columns, and Enter confirms. Alt+Up, Alt+Down, and F4 close the popup; Tab moves through it.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddRollingPicker(Keymap keymap)
    {
        _ = keymap.Bind("alt-up", new SelectActions.Toggle(), PickerFieldContext);
        _ = keymap.Bind("alt-down", new SelectActions.Toggle(), PickerFieldContext);
        _ = keymap.Bind("f4", new SelectActions.Toggle(), PickerFieldContext);
        _ = keymap.Bind("enter", new SelectActions.Open(), PickerFieldContext);
        _ = keymap.Bind("space", new SelectActions.Open(), PickerFieldContext);
        _ = keymap.Bind("up", new MenuActions.SelectPrevious(), PickerColumnContext);
        _ = keymap.Bind("down", new MenuActions.SelectNext(), PickerColumnContext);
        _ = keymap.Bind("home", new MenuActions.SelectFirst(), PickerColumnContext);
        _ = keymap.Bind("end", new MenuActions.SelectLast(), PickerColumnContext);
        _ = keymap.Bind("pageup", new SelectActions.PageUp(), PickerColumnContext);
        _ = keymap.Bind("pagedown", new SelectActions.PageDown(), PickerColumnContext);
        _ = keymap.Bind("left", new MenuBarActions.Previous(), PickerColumnContext);
        _ = keymap.Bind("right", new MenuBarActions.Next(), PickerColumnContext);
        _ = keymap.Bind("enter", new MenuActions.Confirm(), PickerColumnContext);
        _ = keymap.Bind("alt-up", new SelectActions.Toggle(), PickerPopupContext);
        _ = keymap.Bind("alt-down", new SelectActions.Toggle(), PickerPopupContext);
        _ = keymap.Bind("f4", new SelectActions.Toggle(), PickerPopupContext);
        _ = keymap.Bind("tab", new SelectActions.CloseAndFocusNext(), PickerPopupContext);
        _ = keymap.Bind("shift-tab", new SelectActions.CloseAndFocusPrevious(), PickerPopupContext);
    }

    /// <summary>
    /// The rows of a list box (design §13.1, "The list and data group", "Keys"): the arrows along the list, the ends, and the pages,
    /// each alone, with Control (the focus only), with Shift (the range from the anchor), and with both (the range added), but the
    /// pages, which take Shift alone; Space, Control+A, Enter, and Alt with the arrows along the list to move rows.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddListBox(Keymap keymap)
    {
        const string Vertical = ListBoxContext + " && !" + HorizontalContext;
        const string Horizontal = ListBoxContext + " && " + HorizontalContext;
        foreach (
            (string prefix, bool extend, bool keep) in new[]
            {
                (string.Empty, false, false),
                ("ctrl-", false, true),
                ("shift-", true, false),
                ("ctrl-shift-", true, true),
            }
        )
        {
            _ = keymap.Bind(prefix + "up", new ListActions.SelectPrevious { Extend = extend, Keep = keep }, Vertical);
            _ = keymap.Bind(prefix + "down", new ListActions.SelectNext { Extend = extend, Keep = keep }, Vertical);
            _ = keymap.Bind(prefix + "left", new ListActions.SelectPrevious { Extend = extend, Keep = keep }, Horizontal);
            _ = keymap.Bind(prefix + "right", new ListActions.SelectNext { Extend = extend, Keep = keep }, Horizontal);
        }

        AddListKeys(keymap, ListBoxContext);

        // The requests to move rows (design §13.1, "Reordering"), along the list.
        _ = keymap.Bind("alt-up", new ListActions.MovePrevious(), Vertical);
        _ = keymap.Bind("alt-down", new ListActions.MoveNext(), Vertical);
        _ = keymap.Bind("alt-left", new ListActions.MovePrevious(), Horizontal);
        _ = keymap.Bind("alt-right", new ListActions.MoveNext(), Horizontal);

        // A tree's nodes (design §13.1, "Keys"; the answer to question 40): the arrows across open and close them as APG's tree view
        // does, and * opens the siblings, typed with Shift or not.
        const string Tree = ListBoxContext + " && " + TreeContext;
        _ = keymap.Bind("right", new TreeActions.Expand(), Tree);
        _ = keymap.Bind("left", new TreeActions.Collapse(), Tree);
        _ = keymap.Bind("*", new TreeActions.ExpandSiblings(), Tree);

        // A column view's columns (design §13.1, "Keys"; the answer to question 44 asked on Issue #1323): the arrows across move to
        // the parent and the first child.
        const string Columns = ListBoxContext + " && " + ColumnViewContext;
        _ = keymap.Bind("left", new ColumnViewActions.Parent(), Columns);
        _ = keymap.Bind("right", new ColumnViewActions.Child(), Columns);
    }

    // The keys a list box and a grid view share (design §13.1, the table of the keys, and "GridView", G6 and G7), in one place so that
    // the grid has every key the list has: Home and End alone, with Control, Shift, and both; the pages alone and with Shift
    // (Control and a page is the tabs'); Space, Control+A, and Enter.
    private static void AddListKeys(Keymap keymap, string context)
    {
        foreach (
            (string prefix, bool extend, bool keep) in new[]
            {
                (string.Empty, false, false),
                ("ctrl-", false, true),
                ("shift-", true, false),
                ("ctrl-shift-", true, true),
            }
        )
        {
            _ = keymap.Bind(prefix + "home", new ListActions.SelectFirst { Extend = extend, Keep = keep }, context);
            _ = keymap.Bind(prefix + "end", new ListActions.SelectLast { Extend = extend, Keep = keep }, context);
        }

        _ = keymap.Bind("pageup", new ListActions.SelectPageUp(), context);
        _ = keymap.Bind("pagedown", new ListActions.SelectPageDown(), context);
        _ = keymap.Bind("shift-pageup", new ListActions.SelectPageUp { Extend = true }, context);
        _ = keymap.Bind("shift-pagedown", new ListActions.SelectPageDown { Extend = true }, context);

        _ = keymap.Bind("space", new ListActions.SelectFocused(), context);
        _ = keymap.Bind("ctrl-space", new ListActions.SelectFocused { Keep = true }, context);
        _ = keymap.Bind("shift-space", new ListActions.SelectFocused { Extend = true }, context);
        _ = keymap.Bind("ctrl-a", new ListActions.SelectAll(), context);
        _ = keymap.Bind("enter", new ListActions.Invoke(), context);
    }

    /// <summary>
    /// The tiles of a grid view (design §13.1, "GridView", G2, G3, G5 to G7, and PR #1505's proposal 11): the arrows along a line
    /// move to the item before and after, the arrows across the lines to the item in the line before and after, each alone, with
    /// Control, Shift, and both; the ends, the pages, Space, Control+A, and Enter as a list box's (AddListKeys); Alt and the arrows ask
    /// to move rows.
    /// In one context an arrow has one meaning, so the grid has a context of its own and not the list box's.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddGridView(Keymap keymap)
    {
        const string Vertical = GridViewContext + " && !" + HorizontalContext;
        const string Horizontal = GridViewContext + " && " + HorizontalContext;
        foreach (
            (string prefix, bool extend, bool keep) in new[]
            {
                (string.Empty, false, false),
                ("ctrl-", false, true),
                ("shift-", true, false),
                ("ctrl-shift-", true, true),
            }
        )
        {
            _ = keymap.Bind(prefix + "left", new ListActions.SelectPrevious { Extend = extend, Keep = keep }, Vertical);
            _ = keymap.Bind(prefix + "right", new ListActions.SelectNext { Extend = extend, Keep = keep }, Vertical);
            _ = keymap.Bind(prefix + "up", new ListActions.SelectAbove { Extend = extend, Keep = keep }, Vertical);
            _ = keymap.Bind(prefix + "down", new ListActions.SelectBelow { Extend = extend, Keep = keep }, Vertical);
            _ = keymap.Bind(prefix + "up", new ListActions.SelectPrevious { Extend = extend, Keep = keep }, Horizontal);
            _ = keymap.Bind(prefix + "down", new ListActions.SelectNext { Extend = extend, Keep = keep }, Horizontal);
            _ = keymap.Bind(prefix + "left", new ListActions.SelectAbove { Extend = extend, Keep = keep }, Horizontal);
            _ = keymap.Bind(prefix + "right", new ListActions.SelectBelow { Extend = extend, Keep = keep }, Horizontal);
        }

        AddListKeys(keymap, GridViewContext);

        _ = keymap.Bind("alt-left", new ListActions.MovePrevious(), Vertical);
        _ = keymap.Bind("alt-right", new ListActions.MoveNext(), Vertical);
        _ = keymap.Bind("alt-up", new ListActions.MoveAbove(), Vertical);
        _ = keymap.Bind("alt-down", new ListActions.MoveBelow(), Vertical);
        _ = keymap.Bind("alt-up", new ListActions.MovePrevious(), Horizontal);
        _ = keymap.Bind("alt-down", new ListActions.MoveNext(), Horizontal);
        _ = keymap.Bind("alt-left", new ListActions.MoveAbove(), Horizontal);
        _ = keymap.Bind("alt-right", new ListActions.MoveBelow(), Horizontal);
    }

    /// <summary>
    /// A table's header (design §13.1, "Table", "Keys"; round 2's question 6, and the answers to questions 10 and 12 of row B4's
    /// seventh PR): the arrows across, Home, and End move among the column headers; Alt and the arrows across change the focused
    /// column's width, as WinUI's table view does, and four times as much with Shift; while the header changes a width from the
    /// keyboard, the arrows change it, Enter keeps it, and Esc puts it back.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddTable(Keymap keymap)
    {
        const string Header = TableHeaderContext + " && !" + ResizingContext;
        const string Resizing = TableHeaderContext + " && " + ResizingContext;
        _ = keymap.Bind("left", new TableActions.PreviousColumn(), Header);
        _ = keymap.Bind("right", new TableActions.NextColumn(), Header);
        _ = keymap.Bind("home", new TableActions.FirstColumn(), Header);
        _ = keymap.Bind("end", new TableActions.LastColumn(), Header);
        _ = keymap.Bind("alt-left", new TableActions.NarrowColumn(), Header);
        _ = keymap.Bind("alt-right", new TableActions.WidenColumn(), Header);
        _ = keymap.Bind("alt-shift-left", new TableActions.NarrowColumn { Large = true }, Header);
        _ = keymap.Bind("alt-shift-right", new TableActions.WidenColumn { Large = true }, Header);
        _ = keymap.Bind("left", new TableActions.NarrowColumn(), Resizing);
        _ = keymap.Bind("right", new TableActions.WidenColumn(), Resizing);
        _ = keymap.Bind("shift-left", new TableActions.NarrowColumn { Large = true }, Resizing);
        _ = keymap.Bind("shift-right", new TableActions.WidenColumn { Large = true }, Resizing);
        _ = keymap.Bind("enter", new TableActions.CommitResize(), Resizing);
        _ = keymap.Bind("escape", new TableActions.CancelResize(), Resizing);
    }

    /// <summary>
    /// A data grid's rows (design §13.1, "編集できる表", "今のセルのキー"; the owner's decision on Issue #1822's comment 8015293964):
    /// the left and the right arrows move the current cell along its row and leave the selection; Home and End, with Shift or not,
    /// and Control with the arrows across move it to the row's first and last cells, as WCT's DataGrid does (<c>DataGrid.cs</c> lines
    /// 7181, 7051, and 7516); Control with Home and End move to the first and the last row, as the list's Home and End do, and with
    /// Shift select the range there. The grid's current column goes with these to the first and the last.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddDataGrid(Keymap keymap)
    {
        const string Grid = ListBoxContext + " && " + DataGridContext;
        _ = keymap.Bind("left", new DataGridActions.PreviousCell(), Grid);
        _ = keymap.Bind("right", new DataGridActions.NextCell(), Grid);
        foreach (string prefix in new[] { string.Empty, "shift-" })
        {
            _ = keymap.Bind(prefix + "home", new DataGridActions.FirstCell(), Grid);
            _ = keymap.Bind(prefix + "end", new DataGridActions.LastCell(), Grid);
        }

        _ = keymap.Bind("ctrl-left", new DataGridActions.FirstCell(), Grid);
        _ = keymap.Bind("ctrl-right", new DataGridActions.LastCell(), Grid);
        _ = keymap.Bind("ctrl-home", new ListActions.SelectFirst(), Grid);
        _ = keymap.Bind("ctrl-end", new ListActions.SelectLast(), Grid);
        _ = keymap.Bind("ctrl-shift-home", new ListActions.SelectFirst { Extend = true }, Grid);
        _ = keymap.Bind("ctrl-shift-end", new ListActions.SelectLast { Extend = true }, Grid);
        _ = keymap.Bind("f2", new DataGridActions.Edit(), Grid);
        _ = keymap.Bind("ctrl-c", new TextActions.Copy(), Grid);
        _ = keymap.Bind("ctrl-insert", new TextActions.Copy(), Grid);

        // On a header (design §13.1, "並べ替えの順"): Enter and Space sort by its column, and with Shift add it.
        const string Header = TableHeaderContext + " && !resizing && " + DataGridContext;
        foreach (string key in new[] { "enter", "space" })
        {
            _ = keymap.Bind(key, new DataGridActions.SortColumn(), Header);
            _ = keymap.Bind("shift-" + key, new DataGridActions.SortColumn { Extend = true }, Header);
        }

        // On a header (design §13.1, "列の順"): Control and Shift with the arrows across move its column; Escape ends a drag of it.
        _ = keymap.Bind("ctrl-shift-left", new DataGridActions.MoveColumnPrevious(), Header);
        _ = keymap.Bind("ctrl-shift-right", new DataGridActions.MoveColumnNext(), Header);
        _ = keymap.Bind("escape", new DataGridActions.CancelColumnMove(), Header);

        // In an editor (design §13.1, "編集の終わり方"): Enter, Tab, and Shift with Tab commit and move; Esc cancels. An editor's own
        // keys win over these, as a text field's Enter does, which commits through the editor's look.
        const string Edit = DataGridEditContext;
        _ = keymap.Bind("enter", new DataGridActions.CommitDown(), Edit);
        _ = keymap.Bind("tab", new DataGridActions.CommitNext(), Edit);
        _ = keymap.Bind("shift-tab", new DataGridActions.CommitPrevious(), Edit);
        _ = keymap.Bind("escape", new DataGridActions.Cancel(), Edit);
    }

    /// <summary>
    /// A schedule (design §13.1, "予定表", "キーと a11y").
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSchedule(Keymap keymap)
    {
        const string Schedule = ScheduleContext;
        _ = keymap.Bind("left", new ScheduleActions.Previous(), Schedule);
        _ = keymap.Bind("right", new ScheduleActions.Next(), Schedule);
        _ = keymap.Bind("up", new ScheduleActions.Up(), Schedule);
        _ = keymap.Bind("down", new ScheduleActions.Down(), Schedule);
        _ = keymap.Bind("pageup", new ScheduleActions.PageUp(), Schedule);
        _ = keymap.Bind("pagedown", new ScheduleActions.PageDown(), Schedule);
        _ = keymap.Bind("escape", new ScheduleActions.CancelDrag(), Schedule);
        _ = keymap.Bind("enter", new ScheduleActions.Open(), Schedule);
        _ = keymap.Bind("delete", new ScheduleActions.Delete(), Schedule);
        _ = keymap.Bind("shift-up", new ScheduleActions.StretchUp(), Schedule);
        _ = keymap.Bind("shift-down", new ScheduleActions.StretchDown(), Schedule);
        _ = keymap.Bind("shift-left", new ScheduleActions.StretchPrevious(), Schedule);
        _ = keymap.Bind("shift-right", new ScheduleActions.StretchNext(), Schedule);
        _ = keymap.Bind("alt-pageup", new ScheduleActions.PreviousPage(), Schedule);
        _ = keymap.Bind("alt-pagedown", new ScheduleActions.NextPage(), Schedule);
    }

    /// <summary>
    /// A dock (design §13.1, "ドッキング"): VS Code's keys for closing a tab, selecting one by its number, going to the next part, and
    /// moving a tab to the group beside.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddDock(Keymap keymap)
    {
        const string Dock = DockContext;
        _ = keymap.Bind("ctrl-w", new DockActions.Close(), Dock);
        _ = keymap.Bind("alt-1", new DockActions.SelectTab(1), Dock);
        _ = keymap.Bind("alt-2", new DockActions.SelectTab(2), Dock);
        _ = keymap.Bind("alt-3", new DockActions.SelectTab(3), Dock);
        _ = keymap.Bind("alt-4", new DockActions.SelectTab(4), Dock);
        _ = keymap.Bind("alt-5", new DockActions.SelectTab(5), Dock);
        _ = keymap.Bind("alt-6", new DockActions.SelectTab(6), Dock);
        _ = keymap.Bind("alt-7", new DockActions.SelectTab(7), Dock);
        _ = keymap.Bind("alt-8", new DockActions.SelectTab(8), Dock);
        _ = keymap.Bind("alt-9", new DockActions.SelectTab(9), Dock);
        _ = keymap.Bind("alt-0", new DockActions.SelectLastTab(), Dock);
        _ = keymap.Bind("f6", new DockActions.NextPart(), Dock);
        _ = keymap.Bind("shift-f6", new DockActions.PreviousPart(), Dock);
        _ = keymap.Bind("ctrl-alt-left", new DockActions.MoveLeft(), Dock);
        _ = keymap.Bind("ctrl-alt-right", new DockActions.MoveRight(), Dock);
        _ = keymap.Bind("ctrl-alt-up", new DockActions.MoveUp(), Dock);
        _ = keymap.Bind("ctrl-alt-down", new DockActions.MoveDown(), Dock);
    }

    /// <summary>
    /// The rows of a rating (design §13.1, "The selection group", "Keys"): the arrows and the ends, with the slider's actions, as a
    /// rating is a slider to assistive technology. Page Up and Page Down have no row (WinUI's RatingControl.cpp lines 1013 to 1028).
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddRating(Keymap keymap)
    {
        const string Rating = RatingContext;
        _ = keymap.Bind("right", new SliderActions.Increase(), Rating);
        _ = keymap.Bind("up", new SliderActions.Increase(), Rating);
        _ = keymap.Bind("left", new SliderActions.Decrease(), Rating);
        _ = keymap.Bind("down", new SliderActions.Decrease(), Rating);
        _ = keymap.Bind("home", new SliderActions.ToMinimum(), Rating);
        _ = keymap.Bind("end", new SliderActions.ToMaximum(), Rating);
    }

    /// <summary>
    /// The rows of a swatch picker (design §13.1, "Pick from swatches"): left and right as a radio group's, and its own up and down,
    /// which move by a column in a grid.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSwatchPicker(Keymap keymap)
    {
        const string Picker = SwatchPickerContext;
        _ = keymap.Bind("left", new RadioGroupActions.SelectPrevious(), Picker);
        _ = keymap.Bind("right", new RadioGroupActions.SelectNext(), Picker);
        _ = keymap.Bind("up", new SwatchPickerActions.SelectUp(), Picker);
        _ = keymap.Bind("down", new SwatchPickerActions.SelectDown(), Picker);
        _ = keymap.Bind("ctrl-left", new RadioGroupActions.FocusPrevious(), Picker);
        _ = keymap.Bind("ctrl-right", new RadioGroupActions.FocusNext(), Picker);
        _ = keymap.Bind("ctrl-up", new SwatchPickerActions.FocusUp(), Picker);
        _ = keymap.Bind("ctrl-down", new SwatchPickerActions.FocusDown(), Picker);
    }

    /// <summary>
    /// The rows of a slider (design §13.1, "The selection group", "Keys"): the four arrows whatever its orientation, the pages, and
    /// the ends.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSlider(Keymap keymap)
    {
        AddSliderKeys(keymap, SliderContext);

        // A color slider's large step is also Control with an arrow (design §13.1, "選ぶ組の残り", "色の選択", Issue #1595's decision 5).
        AddSliderKeys(keymap, ColorSliderContext);
        _ = keymap.Bind("ctrl-right", new SliderActions.IncreaseLarge(), ColorSliderContext);
        _ = keymap.Bind("ctrl-up", new SliderActions.IncreaseLarge(), ColorSliderContext);
        _ = keymap.Bind("ctrl-left", new SliderActions.DecreaseLarge(), ColorSliderContext);
        _ = keymap.Bind("ctrl-down", new SliderActions.DecreaseLarge(), ColorSliderContext);

        // A color area: the arrows move the saturation and the value by 1 percent, and with Control by 10 (Issue #1595's decision 5).
        _ = keymap.Bind("left", new ColorAreaActions.Left(), ColorAreaContext);
        _ = keymap.Bind("right", new ColorAreaActions.Right(), ColorAreaContext);
        _ = keymap.Bind("up", new ColorAreaActions.Up(), ColorAreaContext);
        _ = keymap.Bind("down", new ColorAreaActions.Down(), ColorAreaContext);
        _ = keymap.Bind("ctrl-left", new ColorAreaActions.Left { Large = true }, ColorAreaContext);
        _ = keymap.Bind("ctrl-right", new ColorAreaActions.Right { Large = true }, ColorAreaContext);
        _ = keymap.Bind("ctrl-up", new ColorAreaActions.Up { Large = true }, ColorAreaContext);
        _ = keymap.Bind("ctrl-down", new ColorAreaActions.Down { Large = true }, ColorAreaContext);

        // Home and End take the saturation to its edges, as a slider's ends (design §13.1, "色の選択", "キー").
        _ = keymap.Bind("home", new ColorAreaActions.Home(), ColorAreaContext);
        _ = keymap.Bind("end", new ColorAreaActions.End(), ColorAreaContext);
    }

    // The rows of a slider in a context: the four arrows whatever its orientation, the pages, and the ends.
    private static void AddSliderKeys(Keymap keymap, string context)
    {
        _ = keymap.Bind("right", new SliderActions.Increase(), context);
        _ = keymap.Bind("up", new SliderActions.Increase(), context);
        _ = keymap.Bind("left", new SliderActions.Decrease(), context);
        _ = keymap.Bind("down", new SliderActions.Decrease(), context);
        _ = keymap.Bind("pageup", new SliderActions.IncreaseLarge(), context);
        _ = keymap.Bind("pagedown", new SliderActions.DecreaseLarge(), context);
        _ = keymap.Bind("home", new SliderActions.ToMinimum(), context);
        _ = keymap.Bind("end", new SliderActions.ToMaximum(), context);
    }

    /// <summary>
    /// The rows of a radio group (design §13.1, "The selection group", "Keys"): the arrows choose, and with Control only move the focus.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddRadioGroup(Keymap keymap)
    {
        const string Group = RadioGroupContext;
        _ = keymap.Bind("left", new RadioGroupActions.SelectPrevious(), Group);
        _ = keymap.Bind("up", new RadioGroupActions.SelectPrevious(), Group);
        _ = keymap.Bind("right", new RadioGroupActions.SelectNext(), Group);
        _ = keymap.Bind("down", new RadioGroupActions.SelectNext(), Group);
        _ = keymap.Bind("ctrl-left", new RadioGroupActions.FocusPrevious(), Group);
        _ = keymap.Bind("ctrl-up", new RadioGroupActions.FocusPrevious(), Group);
        _ = keymap.Bind("ctrl-right", new RadioGroupActions.FocusNext(), Group);
        _ = keymap.Bind("ctrl-down", new RadioGroupActions.FocusNext(), Group);
    }

    /// <summary>
    /// The rows of a drop-down button, the first of the buttons that open and choose (design §13.1, "The button group", "Keys"):
    /// the keys of one moment. Enter and Space, which press and release, are the parts' handlers.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddDropDownButton(Keymap keymap)
    {
        _ = keymap.Bind("down", new DropDownButtonActions.Open(), DropDownButtonContext);
        _ = keymap.Bind("up", new DropDownButtonActions.Open { Last = true }, DropDownButtonContext);
    }

    /// <summary>
    /// The rows of a split button.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSplitButton(Keymap keymap)
    {
        _ = keymap.Bind("f4", new SplitButtonActions.Open(), SplitButtonContext);
        _ = keymap.Bind("alt-down", new SplitButtonActions.Open(), SplitButtonContext);
        _ = keymap.Bind("down", new SplitButtonActions.Open(), SplitButtonContext);
    }

    /// <summary>
    /// The rows of a segmented button.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddSegmentedButton(Keymap keymap)
    {
        _ = keymap.Bind("left", new SegmentedButtonActions.Previous(), SegmentedButtonContext);
        _ = keymap.Bind("up", new SegmentedButtonActions.Previous(), SegmentedButtonContext);
        _ = keymap.Bind("right", new SegmentedButtonActions.Next(), SegmentedButtonContext);
        _ = keymap.Bind("down", new SegmentedButtonActions.Next(), SegmentedButtonContext);
    }

    /// <summary>
    /// The rows of a command bar, laid out across or down.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddCommandBar(Keymap keymap)
    {
        _ = keymap.Bind("left", new CommandBarActions.Previous(), CommandBarContext);
        _ = keymap.Bind("right", new CommandBarActions.Next(), CommandBarContext);
        _ = keymap.Bind("up", new CommandBarActions.Previous(), VerticalCommandBarContext);
        _ = keymap.Bind("down", new CommandBarActions.Next(), VerticalCommandBarContext);
    }

    /// <summary>
    /// The rows of a command bar flyout.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddCommandBarFlyout(Keymap keymap)
    {
        _ = keymap.Bind("up", new CommandBarFlyoutActions.Previous(), CommandBarFlyoutContext);
        _ = keymap.Bind("down", new CommandBarFlyoutActions.Next(), CommandBarFlyoutContext);
    }

    /// <summary>
    /// The rows of a number box's field (design §13.1, "NumberBox", the table of the keys), after the field's, so that they win over
    /// its rows of the same keys: the arrows and the page keys move the value whatever the modifiers (PR #1212's question 12), Home
    /// and End with no Shift go to an end there is (or on to the field's rows), and Esc puts the value's text back.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddNumberBox(Keymap keymap)
    {
        const string Box = NumberBoxContext;
        foreach (string modifiers in (string[])[string.Empty, "shift-", "ctrl-", "alt-", "ctrl-shift-", "alt-shift-", "ctrl-alt-", "ctrl-alt-shift-"])
        {
            _ = keymap.Bind(modifiers + "up", new SliderActions.Increase(), Box);
            _ = keymap.Bind(modifiers + "down", new SliderActions.Decrease(), Box);
            _ = keymap.Bind(modifiers + "pageup", new SliderActions.IncreaseLarge(), Box);
            _ = keymap.Bind(modifiers + "pagedown", new SliderActions.DecreaseLarge(), Box);
        }

        _ = keymap.Bind("home", new SliderActions.ToMinimum(), Box);
        _ = keymap.Bind("end", new SliderActions.ToMaximum(), Box);
        _ = keymap.Bind("escape", new NumberBoxActions.Revert(), Box);
    }

    /// <summary>
    /// The rows of a tree select's search field and open tree (design §13.1, "ツリーから選ぶ Select"), after the field's, so that they
    /// win over its rows of the same keys. While the tree is open the field sends the keys to it, as rc-tree-select v5.27.0's
    /// OptionList.tsx does (lines 274 to 300): the arrows the left and the right ones included, Enter, and Esc; Home and End stay
    /// the field's.
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddTreeSelectSearch(Keymap keymap)
    {
        const string Closed = TreeSelectSearchContext + " && !" + TreeSelectOpenContext;
        const string Open = TreeSelectSearchContext + " && " + TreeSelectOpenContext;
        _ = keymap.Bind("down", new SelectActions.Open(), Closed);
        _ = keymap.Bind("alt-down", new SelectActions.Open(), Closed);
        _ = keymap.Bind("tab", new SelectActions.CloseAndFocusNext(), Open);
        _ = keymap.Bind("shift-tab", new SelectActions.CloseAndFocusPrevious(), Open);
        _ = keymap.Bind("tab", new SelectActions.CloseAndFocusNext(), TreeSelectListContext);
        _ = keymap.Bind("shift-tab", new SelectActions.CloseAndFocusPrevious(), TreeSelectListContext);
        _ = keymap.Bind("up", new ListActions.SelectPrevious(), Open);
        _ = keymap.Bind("down", new ListActions.SelectNext(), Open);
        _ = keymap.Bind("pageup", new ListActions.SelectPageUp(), Open);
        _ = keymap.Bind("pagedown", new ListActions.SelectPageDown(), Open);
        _ = keymap.Bind("right", new TreeActions.Expand(), Open);
        _ = keymap.Bind("left", new TreeActions.Collapse(), Open);
        _ = keymap.Bind("enter", new ListActions.Invoke(), Open);
        _ = keymap.Bind("escape", new CandidatesActions.Close(), Open);
        _ = keymap.Bind("alt-up", new CandidatesActions.Close(), Open);
    }

    /// <summary>
    /// The rows of design §7's table for the text field (design §4.9, the table of the field's keys).
    /// </summary>
    /// <param name="keymap">The keymap.</param>
    internal static void AddTextField(Keymap keymap)
    {
        const string Field = TextFieldContext;
        const string Many = TextFieldContext + " && " + MultilineContext;
        const string One = TextFieldContext + " && !" + MultilineContext;
        _ = keymap.Bind("left", new TextActions.MoveLeft(), Field);
        _ = keymap.Bind("right", new TextActions.MoveRight(), Field);
        _ = keymap.Bind("shift-left", new TextActions.SelectLeft(), Field);
        _ = keymap.Bind("shift-right", new TextActions.SelectRight(), Field);
        _ = keymap.Bind("ctrl-left", new TextActions.MoveWordLeft(), Field);
        _ = keymap.Bind("ctrl-right", new TextActions.MoveWordRight(), Field);
        _ = keymap.Bind("ctrl-shift-left", new TextActions.SelectWordLeft(), Field);
        _ = keymap.Bind("ctrl-shift-right", new TextActions.SelectWordRight(), Field);
        _ = keymap.Bind("home", new TextActions.MoveToLineStart(), Field);
        _ = keymap.Bind("end", new TextActions.MoveToLineEnd(), Field);
        _ = keymap.Bind("shift-home", new TextActions.SelectToLineStart(), Field);
        _ = keymap.Bind("shift-end", new TextActions.SelectToLineEnd(), Field);
        _ = keymap.Bind("ctrl-home", new TextActions.MoveToStart(), Field);
        _ = keymap.Bind("ctrl-end", new TextActions.MoveToEnd(), Field);
        _ = keymap.Bind("ctrl-shift-home", new TextActions.SelectToStart(), Field);
        _ = keymap.Bind("ctrl-shift-end", new TextActions.SelectToEnd(), Field);
        _ = keymap.Bind("up", new TextActions.MoveUp(), Many);
        _ = keymap.Bind("down", new TextActions.MoveDown(), Many);
        _ = keymap.Bind("shift-up", new TextActions.SelectUp(), Many);
        _ = keymap.Bind("shift-down", new TextActions.SelectDown(), Many);
        _ = keymap.Bind("pageup", new TextActions.MovePageUp(), Many);
        _ = keymap.Bind("pagedown", new TextActions.MovePageDown(), Many);
        _ = keymap.Bind("shift-pageup", new TextActions.SelectPageUp(), Many);
        _ = keymap.Bind("shift-pagedown", new TextActions.SelectPageDown(), Many);
        _ = keymap.Bind("backspace", new TextActions.DeleteBackward(), Field);
        _ = keymap.Bind("delete", new TextActions.DeleteForward(), Field);
        _ = keymap.Bind("ctrl-backspace", new TextActions.DeleteWordBackward(), Field);
        _ = keymap.Bind("ctrl-delete", new TextActions.DeleteWordForward(), Field);

        // Of two keys for one action, the one a menu shows is added last (KeyBindingFor returns the row added later).
        _ = keymap.Bind("shift-delete", new TextActions.Cut(), Field);
        _ = keymap.Bind("ctrl-x", new TextActions.Cut(), Field);
        _ = keymap.Bind("ctrl-insert", new TextActions.Copy(), Field);
        _ = keymap.Bind("ctrl-c", new TextActions.Copy(), Field);
        _ = keymap.Bind("shift-insert", new TextActions.Paste(), Field);
        _ = keymap.Bind("ctrl-v", new TextActions.Paste(), Field);
        _ = keymap.Bind("ctrl-a", new TextActions.SelectAll(), Field);
        _ = keymap.Bind("ctrl-z", new TextActions.Undo(), Field);
        _ = keymap.Bind("ctrl-shift-z", new TextActions.Redo(), Field);
        _ = keymap.Bind("ctrl-y", new TextActions.Redo(), Field);
        _ = keymap.Bind("shift-enter", new TextActions.InsertNewline(), Many);
        _ = keymap.Bind("enter", new TextActions.InsertNewline(), Many);
        _ = keymap.Bind("enter", new TextActions.Submit(), One);

        // While a candidate list shows candidates: after the field's rows, so that they win over the rows of the same depth, the up
        // and down of a field of many lines among them (design §7.3, "The keys of the second kind").
        const string Candidates = TextFieldContext + " && " + CandidatesContext;
        _ = keymap.Bind("up", new MenuActions.SelectPrevious(), Candidates);
        _ = keymap.Bind("down", new MenuActions.SelectNext(), Candidates);
        _ = keymap.Bind("ctrl-home", new MenuActions.SelectFirst(), Candidates);
        _ = keymap.Bind("ctrl-end", new MenuActions.SelectLast(), Candidates);
        _ = keymap.Bind("pageup", new SelectActions.PageUp(), Candidates);
        _ = keymap.Bind("pagedown", new SelectActions.PageDown(), Candidates);
        _ = keymap.Bind("enter", new MenuActions.Confirm(), Candidates);
        _ = keymap.Bind("escape", new CandidatesActions.Close(), Candidates);
    }
}
