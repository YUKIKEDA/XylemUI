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
    /// Gets how a value shows as the text of its cell; the text itself for a column of <see cref="string"/>, where
    /// <see langword="null"/> shows as no text. A column of another type gives it.
    /// </summary>
    public Func<TValue, string>? Format { get; init; }

    /// <summary>
    /// Gets how the app takes an edited value of a row's item (the owner's decision on Issue #931's comment 8068583458): it returns
    /// <see langword="null"/> when it accepts the value, which it has written, and the reason when it refuses it, which the grid shows
    /// beside the cell while the cell stays in editing. <see langword="null"/>, the default, leaves the column's cells read-only.
    /// </summary>
    public Func<T, TValue, string?>? Commit { get; init; }

    /// <summary>
    /// Gets what makes the editor of a cell (the owner's decision on Issue #931's comment 8068584343), which edits the look's value;
    /// <see langword="null"/>, the default, makes a text field for a column of <see cref="string"/>. A column of another type that
    /// edits gives it.
    /// </summary>
    public Func<DataGridEditorLook<TValue>, Element>? Editor { get; init; }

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

    DataGridEdit IDataGridColumn<T, TColumnKey>.Edit(
        T item,
        bool atEnd,
        Action commit,
        Action cancel,
        Func<Signal<string>, TextFieldOptions, Element>? textField
    )
    {
        Func<T, TValue, string?> take = Commit
            ?? throw new InvalidOperationException("A data grid's column with no commit function only shows its cells.");
        return new Editing(this, item, take, atEnd, commit, cancel, textField);
    }

    // The cell's text, which follows the row's item.
    private Element ShowCell(IReadOnlySignal<T> item)
    {
        Func<TValue, string> format = FormatOrThrow();
        return Elements.Text(() => format(Value(item.Get())));
    }

    private Func<TValue, string> FormatOrThrow() =>
        Format
        ?? (
            typeof(TValue) == typeof(string)
                ? static value => (string?)(object?)value ?? string.Empty
                : throw new InvalidOperationException("A data grid's column of a type other than string gives its Format.")
        );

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

        public Editing(
            DataGridColumn<T, TColumnKey, TValue> column,
            T item,
            Func<T, TValue, string?> take,
            bool atEnd,
            Action commit,
            Action cancel,
            Func<Signal<string>, TextFieldOptions, Element>? textField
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
            else
            {
                _selection = Signal.Create(default(TextSelection));
                Editor = TextEditor(look, _selection, textField);
            }
        }

        public override Element Editor { get; }

        public override IReadOnlySignal<string?> Error => _error;

        // An input the editor cannot read is refused with its reason, before the column's function sees a value (WCT refuses so on an
        // editing element's binding error, DataGrid.cs lines 5895 to 5902 and 6015 to 6019).
        public override bool Commit()
        {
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
