namespace XylemUI.Primitives;

/// <summary>
/// A column of a data grid that holds a value of its own type and can edit it (design §13.1, "編集できる表", "編集の公開の形"; the
/// owner's decision on Issue #931's comment 8068583049): its key, its header, the value of a row's item, and its width, with how the
/// value shows as text, how the app takes an edited value, and the editor. A column with no <see cref="Commit"/> only shows its
/// cells.
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
/// <typeparam name="TValue">The type of the column's value.</typeparam>
public sealed class DataGridColumn<T, TColumnKey, TValue> : IDataGridColumn<T, TColumnKey>
    where TColumnKey : notnull
{
    private readonly Func<Element> _header;
    private readonly Signal<ColumnWidth> _width;
    private TableColumn<T, TColumnKey>? _table;

    // The formats of the grid's text of the column's type, which the column's cells share.
    private CellFormats _formats;
    private CellFormats _filterFormats;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataGridColumn{T, TColumnKey, TValue}"/> class.
    /// </summary>
    /// <param name="key">The column's key; the keys of a grid's columns differ.</param>
    /// <param name="header">Makes the content of the column's header, once for each header cell the grid makes.</param>
    /// <param name="value">The column's value of a row's item.</param>
    /// <param name="width">The column's width, which the grid writes when the user changes it.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public DataGridColumn(TColumnKey key, Func<Element> header, Func<T, TValue> value, Signal<ColumnWidth> width)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(width);
        Key = key;
        _header = header;
        Value = value;
        _width = width;
    }

    /// <inheritdoc/>
    public TColumnKey Key { get; }

    /// <summary>
    /// Gets the column's value of a row's item.
    /// </summary>
    public Func<T, TValue> Value { get; }

    /// <summary>
    /// Gets how a value shows as the text of its cell; <see langword="null"/>, the default, for the grid's text of the column's type
    /// (design §13.1, "列の型ごとの既定の編集の部品"): a <see cref="string"/> as it is; an <see cref="int"/> with the locale's grouping;
    /// a <see cref="double"/> or a <see cref="decimal"/> with the grouping and at most 3 fraction digits; a <see cref="DateOnly"/> as a
    /// date picker writes it and a <see cref="DateTime"/> as a date and time field writes it; <see langword="null"/> as no text. A column
    /// of another type gives it.
    /// </summary>
    public Func<TValue, string>? Format { get; init; }

    /// <summary>
    /// Gets how the app takes an edited value of a row's item (the owner's decision on Issue #931's comment 8068583458): it returns
    /// <see langword="null"/> when it accepts the value, which it has written, and the reason when it refuses it, which the grid shows
    /// beside the cell while the cell stays in editing. <see langword="null"/>, the default, leaves the column's cells read-only.
    /// </summary>
    public Func<T, TValue, string?>? Commit { get; init; }

    /// <summary>
    /// Gets whether a row's cell of a column with <see cref="Commit"/> can be edited (design §13.1, "行ごとに直せるか"; the owner's
    /// decision on Issue #1822's comment 8088015154), read when its editing would start: a cell it refuses is read-only as a cell of a
    /// column with no <see cref="Commit"/>, so that F2 and a second press start no editing, a check box's press and Space do not turn it,
    /// and Tab passes it on its way to the next editable cell. <see langword="null"/>, the default, lets every cell of the column edit.
    /// </summary>
    public Func<T, bool>? CanEdit { get; init; }

    /// <summary>
    /// Gets what makes the editor of a cell (the owner's decision on Issue #931's comment 8068584343), which edits the look's value;
    /// <see langword="null"/>, the default, makes the grid's editor of the column's type (design §13.1, "列の型ごとの既定の編集の部品"): a
    /// text field for a <see cref="string"/>; a number box for an <see cref="int"/>, a <see cref="double"/>, or a <see cref="decimal"/>,
    /// which shows every digit; a date picker for a <see cref="DateOnly"/>; a date and time field for a <see cref="DateTime"/>; their
    /// nullable types take an empty text as <see langword="null"/>, which the others refuse. A column of another type that edits gives
    /// it.
    /// </summary>
    public Func<DataGridEditorLook<TValue>, Element>? Editor { get; init; }

    /// <summary>
    /// Gets how two values of the column compare when the rows are sorted by it (design §13.1, "並べ替えの公開の形");
    /// <see langword="null"/>, the default, for the type's own order, a <see cref="string"/>'s by its UTF-16 code units
    /// (<see cref="StringComparer.Ordinal"/>).
    /// </summary>
    public IComparer<TValue>? Comparer { get; init; }

    /// <summary>
    /// Gets a value indicating whether the rows can be sorted by the column (design §13.1, "並べ替えの公開の形"): a header of a column
    /// that cannot sorts nothing when it is pressed, and Enter and Space on it do not either; <see langword="true"/> by default.
    /// </summary>
    public bool CanSort { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the rows can be filtered by the column (design §13.1, "絞り込みの形"): a column that cannot has
    /// no filter button, and the column menu's filter items do nothing on its header; <see langword="true"/> by default.
    /// </summary>
    public bool CanFilter { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the user can move the column (design §13.1, "列の順"; the owner's answers on Issue #1822's
    /// comments 8088157260 and 8088229329): a header of a column that cannot is not grabbed, and Control with Shift and the arrows
    /// across on it ask for no move. It still moves along when another column moves past it; a column that keeps its place is a
    /// frozen one. <see langword="true"/> by default. The grid moves columns only with <c>MoveColumnRequested</c>.
    /// </summary>
    public bool CanMove { get; init; } = true;

    /// <summary>
    /// Gets the narrowest the column is, in logical pixels; 0 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float MinWidth
    {
        get;
        init =>
            field =
                float.IsFinite(value) && value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(MinWidth), value, "A column's minimum width is a finite number of at least 0.");
    }

    /// <summary>
    /// Gets the widest the column is, in logical pixels; no bound (<see cref="float.PositiveInfinity"/>) by default. Below
    /// <see cref="MinWidth"/>, the minimum wins.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
    public float MaxWidth
    {
        get;
        init =>
            field =
                !float.IsNaN(value) && value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(MaxWidth), value, "A column's maximum width is a number of at least 0.");
    } = float.PositiveInfinity;

    /// <summary>
    /// Gets a value indicating whether the user can change the column's width, by its header's edge and from the keyboard;
    /// <see langword="true"/> by default.
    /// </summary>
    public bool IsResizable { get; init; } = true;

    /// <summary>
    /// Gets the text a copy of the grid's rows gives the column's cell of a row's item (design §13.1, "表のコピー"; the owner's
    /// decision on Issue #2331's comment 8285285821); <see langword="null"/>, the default, for the value's: its <see cref="Format"/>
    /// when the column has one, and else the grid's text of the type, with every digit of a <see cref="double"/> or a
    /// <see cref="decimal"/> as its editor shows, and <c>True</c> or <c>False</c> for a <see cref="bool"/>.
    /// </summary>
    public Func<T, string?>? CopyText { get; init; }

    /// <inheritdoc/>
    public override string ToString() => "DataGridColumn";

    // The column as a table's, made once: the grid keeps a column by its instance.
    TableColumn<T, TColumnKey> IDataGridColumn<T, TColumnKey>.Table =>
        _table ??= new TableColumn<T, TColumnKey>(Key, _header, ShowCell, _width)
        {
            MinWidth = MinWidth,
            MaxWidth = MaxWidth,
            IsResizable = IsResizable,
        };

    bool IDataGridColumn<T, TColumnKey>.IsEditable => Commit is not null;

    bool IDataGridColumn<T, TColumnKey>.CanSort => CanSort;

    bool IDataGridColumn<T, TColumnKey>.CanFilter => CanFilter;

    // The text the filter goes by, as the cell writes it; a check box's cell, which writes none, goes by True and False, as its copy
    // does (the owner's answer on Issue #1822's comment 8087930978), and its empty value by the empty text.
    string IDataGridColumn<T, TColumnKey>.Text(T item, LocaleData locale, bool use24HourFormat)
    {
        TValue value = Value(item);
        if (Format is { } format)
        {
            return format(value) ?? string.Empty;
        }

        if (typeof(TValue) == typeof(string))
        {
            return (string?)(object?)value ?? string.Empty;
        }

        if (DataGridDefaults.Checks<TValue>())
        {
            return DataGridDefaults.CheckOf(value) switch
            {
                true => bool.TrueString,
                false => bool.FalseString,
                null => string.Empty,
            };
        }

        return DataGridDefaults.Text(value, ref _filterFormats, locale, use24HourFormat);
    }

    bool IDataGridColumn<T, TColumnKey>.CanMove => CanMove;

    DataGridSortKeys IDataGridColumn<T, TColumnKey>.SortKeys(IReadOnlyList<T> items)
    {
        var keys = new TValue[items.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = Value(items[i]);
        }

        return new DataGridSortKeys<TValue>(keys, Comparer);
    }

    bool IDataGridColumn<T, TColumnKey>.Edits(T item) => Commit is not null && (CanEdit?.Invoke(item) ?? true);

    bool IDataGridColumn<T, TColumnKey>.Turns => Commit is not null && Format is null && DataGridDefaults.Checks<TValue>();

    // A press or Space on a cell of a check box turns the value and commits it at once, with no editing (the owner's answers on Issue
    // #1822's comments 8087930676 and 8087929688; WCT's DataGridCheckBoxColumn.cs lines 152 to 197 and 316 to 327). A value the
    // column refuses leaves the cell as the app holds it.
    void IDataGridColumn<T, TColumnKey>.Turn(T item) =>
        _ = (Commit ?? throw new InvalidOperationException("A data grid's column with no commit function only shows its cells."))(
            item,
            DataGridDefaults.Turned(Value(item))
        );

    void IDataGridColumn<T, TColumnKey>.WriteCopy(T item, ref CopyWriter text)
    {
        if (CopyText is { } copy)
        {
            text.Write(copy(item));
        }
        else if (Format is { } format)
        {
            text.Write(format(Value(item)));
        }
        else
        {
            DataGridDefaults.WriteCopy(Value(item), ref _formats, ref text);
        }
    }

    // The check box of a cell of bool, which shows the row's value: assistive technology reads its state in the cell, and it takes
    // neither the presses, which are the grid's, nor a stop of Tab. Assistive technology's click still reaches the box and turns
    // it: a column that edits commits the turned value on a row its CanEdit allows, as a press does; then the box shows the app's
    // value again, so that a column that only shows, a row it refuses, or a value it refuses keeps the screen and the app's value the
    // same.
    private Element CheckCell(IReadOnlySignal<T> item)
    {
        Func<Signal<bool?>, CheckboxOptions, Element>? make = DataGridDefaults.CheckCell.Use();
        Signal<bool?> shown = Signal.Create<bool?>(null);
        _ = Effect.Create(() => shown.Set(DataGridDefaults.CheckOf(Value(item.Get()))));
        _ = Effect.Create(() =>
        {
            bool? box = shown.Get();

            // Only the box is tracked: the app's change of the value, read through a signal in Value, is the first effect's to show,
            // and if this one ran first on it, it would take the box's old state for a click and write the old value back.
            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                T now = item.Get();
                if (box == DataGridDefaults.CheckOf(Value(now)))
                {
                    return;
                }

                if (Commit is { } commit && (CanEdit?.Invoke(now) ?? true))
                {
                    _ = commit(now, DataGridDefaults.Turned(Value(now)));
                }

                shown.Set(DataGridDefaults.CheckOf(Value(item.Get())));
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        });
        var options = new CheckboxOptions { ThreeState = typeof(TValue) == typeof(bool?) };
        Element box = make?.Invoke(shown, options) ?? Primitive.Checkbox(Elements.Box(), shown, options);

        // In a box of its own: with no cell look, the content is the grid's cell, whose role would take the check box's place.
        return Elements.Box(box.HitTestVisible(false).TabStop(false));
    }

    DataGridEdit IDataGridColumn<T, TColumnKey>.Edit(T item, bool atEnd, Action commit, Action cancel, DataGridEditors editors)
    {
        Func<T, TValue, string?> take = Commit
            ?? throw new InvalidOperationException("A data grid's column with no commit function only shows its cells.");
        return new Editing(this, item, take, atEnd, commit, cancel, editors);
    }

    // The cell's text, which follows the row's item, and the locale and the form of the hours for the grid's text of a type.
    private Element ShowCell(IReadOnlySignal<T> item)
    {
        if (Format is { } format)
        {
            return Elements.Text(() => format(Value(item.Get())));
        }

        if (typeof(TValue) == typeof(string))
        {
            return Elements.Text(() => (string?)(object?)Value(item.Get()) ?? string.Empty);
        }

        if (DataGridDefaults.Checks<TValue>())
        {
            return CheckCell(item);
        }

        if (!DataGridDefaults.Knows<TValue>())
        {
            throw new InvalidOperationException("A data grid's column of a type it has no text for gives its Format.");
        }

        IReadOnlySignal<LocaleData> locale = Localization.Data.Use();
        IReadOnlySignal<bool>? use24 = Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? given) ? given : null;
        return Elements.Text(() => DataGridDefaults.Text(Value(item.Get()), ref _formats, locale.Get(), use24?.Get() ?? false));
    }

    // One cell's editing: a copy of the value, which the editor edits and the commit function takes.
    private sealed class Editing : DataGridEdit
    {
        private readonly T _item;
        private readonly Func<T, TValue, string?> _take;
        private readonly Signal<TValue> _value;
        private readonly Signal<string?> _error = Signal.Create<string?>(null);
        private readonly Signal<string?> _inputError = Signal.Create<string?>(null);

        // The default text field's selection and whether F2 started the editing; none for an editor the column makes.
        private readonly Signal<TextSelection>? _selection;
        private readonly bool _atEnd;

        // What writes the value of a default editor's part, which holds another type, to the copy before a commit.
        private readonly Action? _sync;

        public Editing(
            DataGridColumn<T, TColumnKey, TValue> column,
            T item,
            Func<T, TValue, string?> take,
            bool atEnd,
            Action commit,
            Action cancel,
            DataGridEditors editors
        )
        {
            _item = item;
            _take = take;
            _value = Signal.Create(column.Value(item));
            _atEnd = atEnd;
            var look = new DataGridEditorLook<TValue>(_value, _error, _inputError, atEnd, commit, cancel);
            if (column.Editor is { } make)
            {
                Editor = make(look);
            }
            else if (typeof(TValue) == typeof(string))
            {
                _selection = Signal.Create(default(TextSelection));
                Editor = TextEditor(look, _selection, editors.Text);
            }
            else
            {
                Editor = DataGridDefaults.Knows<TValue>()
                    ? DataGridDefaults.Editor(look, editors, out _sync)
                    : throw new InvalidOperationException("A data grid's column of a type it has no editor for that edits gives its Editor.");
            }
        }

        public override Element Editor { get; }

        public override IReadOnlySignal<string?> Error => _error;

        // An input the editor cannot read is refused with its reason, before the column's function sees a value (WCT refuses so on an
        // editing element's binding error, DataGrid.cs lines 5895 to 5902 and 6015 to 6019).
        public override bool Commit()
        {
            _sync?.Invoke();
            string? reason = _inputError.Peek() ?? _take(_item, _value.Peek());
            _error.Set(reason);
            return reason is null;
        }

        // The text field took the focus: the caret goes to the end after F2, and the text is all selected after a press (the owner's
        // decision on Issue #1822's comment 8066283374; WCT's DataGridTextColumn.cs lines 263 to 273).
        public override void Focused()
        {
            if (_selection is not null && _value is Signal<string> text)
            {
                int length = text.Peek().Length;
                _selection.Set(_atEnd ? TextSelection.Collapsed(length) : new TextSelection(0, length));
            }
        }

        // A text field for a column of string, the theme's when the grid has one, whose selection the editing places when the field
        // has the focus; Enter commits.
        private static Element TextEditor(
            DataGridEditorLook<TValue> look,
            Signal<TextSelection> selection,
            Func<Signal<string>, TextFieldOptions, Element>? textField
        )
        {
            if (look.Value is not Signal<string> text)
            {
                throw new InvalidOperationException("A data grid's column of a type other than string that edits gives its Editor.");
            }

            text.Set(text.Peek() ?? string.Empty);
            Action commit = look.Commit;
            var options = new TextFieldOptions { Selection = selection, OnSubmit = _ => commit() };
            return textField is null ? Primitive.TextField(text, options) : textField(text, options);
        }
    }
}
