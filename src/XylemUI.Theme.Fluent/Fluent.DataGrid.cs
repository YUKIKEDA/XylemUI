using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent data grid of row DG1 (design §13.1, "編集できる表"): the Fluent table's looks, with the focus ring on the current cell
// instead of the row (the owner's form A, Issue #1822's comment 8018120785). WCT is the Windows Community Toolkit's DataGrid at
// winui-7.1.2, CommunityToolkit.WinUI.UI.Controls.DataGrid/DataGrid/DataGrid.xaml.
public static partial class Fluent
{
    /// <summary>
    /// Makes a data grid (<see cref="Primitive.DataGrid{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>)
    /// drawn as the Fluent table (<see cref="Table{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, TableOptions{T, TKey, TColumnKey}?, TableStyle?)"/>),
    /// but for the focus ring: while a row has the focus, after a press as after a key, its current cell draws a ring of 2 in
    /// colorStrokeFocus2 with one of 1 in colorStrokeFocus1 inside it, with the corners 4 and 1 below the cell's top, and the row draws
    /// none (WCT's cell's focus visual, DataGrid.xaml lines 484 to 490, which DataGridCell.cs lines 286 to 295 show while the grid has
    /// the focus). In high contrast the rings are WindowText and Window. While a header has the focus, or the focus is outside the grid,
    /// no cell draws a ring. The options' own values win.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the grid looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's frame, which holds the grid.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DataGrid<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.DataGrid(items, key, columns, selection, look.GridOptions(options)));
    }

    /// <summary>
    /// Makes a data grid of the items of a list signal
    /// (<see cref="Primitive.DataGrid{T, TKey, TColumnKey}(ListSignal{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>),
    /// drawn as the other overload's.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the grid looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's frame, which holds the grid.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DataGrid<T, TKey, TColumnKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.DataGrid(items, columns, selection, look.GridOptions(options)));
    }

    private sealed partial class TableLook<T, TKey, TColumnKey>
    {
        public DataGridOptions<T, TKey, TColumnKey> GridOptions(DataGridOptions<T, TKey, TColumnKey>? options)
        {
            DataGridOptions<T, TKey, TColumnKey> given = options ?? new DataGridOptions<T, TKey, TColumnKey>();
            return given with
            {
                Row = given.Row ?? GridRow,
                Cell = given.Cell ?? GridCell,
                ErrorFrame = given.ErrorFrame ?? ErrorFrame,
                TextEditor = given.TextEditor ?? TextEditor,
                NumberEditor = given.NumberEditor ?? NumberEditor,
                DecimalEditor = given.DecimalEditor ?? DecimalEditor,
                DateEditor = given.DateEditor ?? DateEditor,
                DateTimeEditor = given.DateTimeEditor ?? DateTimeEditor,
                CheckCell = given.CheckCell ?? CheckCell,
                HeaderCell = given.HeaderCell ?? HeaderCell,
                HeaderRow = given.HeaderRow ?? HeaderRow,
                FilterPanel = given.FilterPanel ?? FilterPanel,
                FilterButtonContent = given.FilterButtonContent ?? FilterIcon,
                ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
            };
        }

        private Element GridRow(TableRowLook<T> look) => Row(look, focusRing: false);

        // A cell of the table with the current cell's ring over it, in the row's state group so that it shows while the row has the
        // focus, also after a press (the owner's answer, Issue #1822's comment 8022661499: unlike the other parts' rings, which follow
        // focus-visible); 1 below the cell's top, so that it does not meet the line of the row above, and the corners 4 of the row's
        // ground.
        private Element GridCell(DataGridCellLook look)
        {
            Element ring = Elements.Box().Absolute(0, 1, 0, 0).CornerRadius(4).HitTestVisible(false);
            Element cell = ThemeLayout.Append(Cell(new TableCellLook(look.Content, null, look.IsLast, look.MeetsEnd)), ring);
            IReadOnlySignal<bool> isCurrent = look.IsCurrent;
            _ = Effect.Create(() =>
            {
                TableLooks looks = TableLooks.Of(theme.Get());
                _ = ring.GroupFocused(RowGroup, isCurrent.Get() ? looks.CellFocus : default);
            });
            return cell;
        }

        // The frame of a refused value over the editing cell, where the ring lies, square (the owner's decision A, Issue #1822's
        // comment 8082076484: WCT's InvalidVisualElement, a rectangle of 1 over the cell, DataGrid.xaml line 499); 2 in high contrast,
        // whose color is the lines' too, so that its width tells it from them (the owner's answer, PR #1937's comment 8086112169).
        private Element ErrorFrame(IReadOnlySignal<bool> shown)
        {
            Element frame = Elements.Box().Absolute(0, 1, 0, 0).HitTestVisible(false);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                float width = t.Variant == ThemeVariant.HighContrast ? 2 : 1;
                _ = frame.Border(width, shown.Get() ? TableLooks.Of(t).Invalid : default);
            });
            return frame;
        }

        // The default editor's field: the Fluent text field of the medium size, as wide as the cell and as high as the cell's padding
        // and a line, its text where the cell's was (the owner's form D, PR #1937's comment 8086111458, after WCT's
        // DataGridTextColumn, whose TextBox fills the cell, DataGridTextColumn.cs GenerateEditingElement). The field's text lies its
        // room and border in from the field's start, so the field starts that far before the cell's text; its end is the cell's line
        // at its end; its top and bottom are the row's, over the line below it, so that a row of the field's height keeps its height.
        // In a row higher than the field, it stands in the middle, where the cell's content is.
        private Element TextEditor(Signal<string> text, TextFieldOptions options)
        {
            return InCell(Fluent.TextField(text, options, size: InputSize.Medium));
        }

        // The default editors of the other types: the Fluent parts of the medium size, as wide as the cell, placed as the text
        // field is (design §13.1, "列の型ごとの既定の編集の部品").
        private Element NumberEditor(Signal<double?> value, NumberBoxOptions options) =>
            InCell(Fluent.NumberBox(value, options, size: NumberBoxSize.Medium));

        private Element DecimalEditor(Signal<decimal?> value, NumberBoxOptions options) =>
            InCell(Fluent.NumberBox(value, options, size: NumberBoxSize.Medium));

        private Element DateEditor(Signal<DateOnly?> value, CalendarDatePickerOptions options) => InCell(Fluent.CalendarDatePicker(value, options));

        private Element DateTimeEditor(Signal<DateTime?> value, DateTimeFieldOptions options) => InCell(Fluent.DateTimeField(value, options));

        // The panel of a column's filter (design §13.1, "絞り込みの形"): on the surface of Fluent's popover (Fluent.Flyout), 240 wide,
        // Fluent's text field of the medium size for the search, "(Select All)", the list 240 high, and the dialog buttons, 8 apart, as
        // WinUI.TableView's flyout stacks its search box, its select-all box, its list, and Ok and Cancel
        // (TableViewFilterItemsControl.xaml lines 24 to 84).
        private Element FilterPanel(DataGridFilterLook look)
        {
            // The settings have a placeholder and no name, and NVDA reads a field with no name by its role first. The name goes on as the
            // app's information, as the grid's own panel gives it: the field's box passes that to the node that takes the focus, and the
            // app cannot reach the field.
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            Element search = Fluent
                .TextField(look.Query, look.Search, size: InputSize.Medium)
                .Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().FilterSearchHint }));

            // The dialog's buttons side by side: a dialog stacks them in a window of 480 or less, which a popover of 240 does not follow.
            Element buttons = Primitive.DialogButtons(look.Buttons, look.Choose, new DialogButtonsOptions { Button = DialogButton }).Gap(DialogGap);
            Element list = look.List.Height(240);
            return PopoverSurface(theme, Elements.Column(search, look.SelectAll, list, buttons).Width(240).Gap(8));
        }

        // The filter button's icon: Filter of 16, filled while the column filters the rows, in every theme, so that high contrast,
        // which does not show the brand's color, shows it by the shape (the owner's decision on Issue #1822's comment 8296634910).
        private static Element FilterIcon(IReadOnlySignal<bool> filtered) =>
            Elements.Box(
                Elements.Show(
                    filtered,
                    static () => Primitive.Icon(FluentIcons.Filter16Filled, 16),
                    static () => Primitive.Icon(FluentIcons.Filter16Regular, 16)
                )
            );

        // A cell's check box: Fluent's of the medium size, with no label.
        private static Element CheckCell(Signal<bool?> state, CheckboxOptions options) => Fluent.Checkbox(Elements.Box(), state, options);

        private Element InCell(Element field)
        {
            _ = field.FlexGrow(1).MinWidth(0);
            float padding = Metrics.Padding;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                float start = InputDress.LineTextInset(t, InputSize.Medium) + t.Sizes.StrokeWidths.StrokeWidthThin;
                _ = field.Margin(-start, -padding, -12, -padding);
            });
            return field;
        }
    }
}
