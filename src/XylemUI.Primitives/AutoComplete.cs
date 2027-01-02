using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The auto-complete field and the editable combo box (design §13.1, "文字の入力の組", "打てる ComboBox").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes an auto-complete field (design §13.1, "文字の入力の組", "打てる ComboBox"): a text field of one line with a candidate list
    /// that opens as the user types and filters by <see cref="AutoCompleteOptions{T}.Filter"/>. Choosing a candidate writes its text
    /// with <paramref name="textOf"/> and sends nothing; Esc closes the open list alone and goes on to the field's ancestors while it
    /// is closed; Tab closes it without choosing. While no candidate matches, the open list shows a row that says so, or, while the
    /// app loads the candidates, a row that says it loads (<see cref="AutoCompleteOptions{T}.NoResultsText"/>,
    /// <see cref="AutoCompleteOptions{T}.Loading"/>). With <see cref="AutoCompleteOptions{T}.SelectsFirst"/> off, no candidate is
    /// selected until an arrow key moves, and Enter that chooses none sends the text to <see cref="AutoCompleteOptions{T}.OnSubmit"/>.
    /// With <see cref="AutoCompleteOptions{T}.DropDownButton"/>, the field is an editable combo box: a button after the text, and
    /// Alt+Down, Alt+Up, and F4, open the list with every candidate until the user's next edit, and close it. The field is a combo box the user types in to assistive technology. It has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the look of a row from the signal of its candidate (<c>CandidateList</c>).</param>
    /// <param name="textOf">The text a candidate puts in the field when it is chosen.</param>
    /// <param name="options">The placeholder, the filter, the open button, and the list's place and look; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The field, or the row that holds the field and its open button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element AutoComplete<T>(
        Signal<string> text,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        AutoCompleteOptions<T>? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(textOf);
        RequireScope(nameof(AutoComplete));
        return new AutoCompleteState<T>(text, items, item, textOf, options ?? new AutoCompleteOptions<T>(), null).Build();
    }

    /// <summary>
    /// Makes an auto-complete field with its chosen candidate (design §13.1, "打てる ComboBox の値"), of a value type: as
    /// <see cref="AutoComplete{T}(Signal{string}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, AutoCompleteOptions{T}?)"/>,
    /// and each time the text or the candidates change, <paramref name="selected"/> takes the first candidate whose text is the
    /// field's text (compared ordinally), or <see langword="null"/> when there is none.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="selected">The candidate the text names; the field writes it.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the look of a row from the signal of its candidate (<c>CandidateList</c>).</param>
    /// <param name="textOf">The text of a candidate: what choosing it puts in the field, and what names it.</param>
    /// <param name="options">The placeholder, the filter, the open button, and the list's place and look; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The field, or the row that holds the field and its open button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element AutoComplete<T>(
        Signal<string> text,
        Signal<T?> selected,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        AutoCompleteOptions<T>? options = null
    )
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(textOf);
        RequireScope(nameof(AutoComplete));
        var state = new AutoCompleteState<T>(text, items, item, textOf, options ?? new AutoCompleteOptions<T>(), new ValueSelected<T>(selected));
        return state.Build();
    }

    /// <summary>
    /// Makes an auto-complete field with its chosen candidate (design §13.1, "打てる ComboBox の値"), of a reference type: as
    /// <see cref="AutoComplete{T}(Signal{string}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, AutoCompleteOptions{T}?)"/>,
    /// and each time the text or the candidates change, <paramref name="selected"/> takes the first candidate whose text is the
    /// field's text (compared ordinally), or <see langword="null"/> when there is none.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="selected">The candidate the text names; the field writes it.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the look of a row from the signal of its candidate (<c>CandidateList</c>).</param>
    /// <param name="textOf">The text of a candidate: what choosing it puts in the field, and what names it.</param>
    /// <param name="options">The placeholder, the filter, the open button, and the list's place and look; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The field, or the row that holds the field and its open button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element AutoComplete<T>(
        Signal<string> text,
        Signal<T?> selected,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        AutoCompleteOptions<T>? options = null
    )
        where T : class
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(textOf);
        RequireScope(nameof(AutoComplete));
        var state = new AutoCompleteState<T>(text, items, item, textOf, options ?? new AutoCompleteOptions<T>(), new ReferenceSelected<T>(selected));
        return state.Build();
    }

    // Where an auto-complete field writes the candidate its text names: one candidate, or none.
    private abstract class AutoCompleteSelected<T>
    {
        public abstract void Write(IReadOnlyList<T> items, int index);
    }

    // The chosen candidate of a value type, none as null.
    private sealed class ValueSelected<T>(Signal<T?> selected) : AutoCompleteSelected<T>
        where T : struct
    {
        public override void Write(IReadOnlyList<T> items, int index)
        {
            T? value = index < 0 ? null : items[index];
            if (!Nullable.Equals(selected.Peek(), value))
            {
                selected.Set(value);
            }
        }
    }

    // The chosen candidate of a reference type, none as null.
    private sealed class ReferenceSelected<T>(Signal<T?> selected) : AutoCompleteSelected<T>
        where T : class
    {
        public override void Write(IReadOnlyList<T> items, int index)
        {
            T? value = index < 0 ? null : items[index];
            if (!EqualityComparer<T>.Default.Equals(selected.Peek(), value))
            {
                selected.Set(value);
            }
        }
    }

    // One auto-complete field: its text field, its candidate list, its open button, and the candidate its text names.
    private sealed class AutoCompleteState<T>(
        Signal<string> text,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        AutoCompleteOptions<T> options,
        AutoCompleteSelected<T>? selected
    )
    {
        private readonly TextEditing _editing = new();
        private readonly Signal<bool> _open = Signal.Create(false);
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private UiTree _tree = null!;
        private NodeHandle _field;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            var settings = new TextFieldOptions
            {
                Placeholder = options.Placeholder,
                Editing = _editing,
                KeyContext = options.DropDownButton ? PrimitiveKeyBindings.EditableComboBoxContext : null,
                FieldMade = Made,
                Trailing = options.DropDownButton ? Button : (Func<Element>?)null,
                Dress = options.Dress,
                OnSubmit = options.OnSubmit,
            };
            Element field = TextField(text, settings)
                .CandidateList(
                    items,
                    item,
                    static _ => { },
                    new CandidateListOptions<T>(_editing)
                    {
                        Filter = options.Filter,
                        IsOpen = _open,
                        TextOf = textOf,
                        Placement = options.Placement,
                        MaxDropDownHeight = options.MaxDropDownHeight,
                        Panel = options.Panel,
                        ScrollBars = options.ScrollBars,
                        NoResultsText = options.NoResultsText is "" ? null : NoResults,
                        Loading = options.Loading,
                        LoadingText = options.LoadingText is "" ? null : LoadingText,
                        StatusLook = options.StatusLook,
                        SelectsFirst = options.SelectsFirst,
                        Submits = options.OnSubmit is not null,
                    }
                );

            // The candidate the text names: the first whose text is the field's, ordinally (design §13.1, "打てる ComboBox の値").
            if (selected is { } writer)
            {
                _ = Effect.Create(() =>
                {
                    string typed = text.Get();
                    IReadOnlyList<T> source = items.Get();
                    int found = -1;
                    for (int i = 0; i < source.Count && found < 0; i++)
                    {
                        if (string.Equals(textOf(source[i]), typed, StringComparison.Ordinal))
                        {
                            found = i;
                        }
                    }

                    writer.Write(source, found);
                });
            }

            return field;
        }

        // The rows in place of the candidates (design §13.1, "文字の入力の組", "合う候補が無い時", "読み込み中"): the app's text, else the
        // strings'.
        private string NoResults() => options.NoResultsText ?? _strings.Get().NoResultsFound;

        private string LoadingText() => options.LoadingText ?? _strings.Get().AutoCompleteLoading;

        private void Made(Element field)
        {
            _tree = field.Tree!;
            _field = field.Node;
            if (options.DropDownButton)
            {
                _ = field.OnAction<SelectActions.Toggle>(ToggleKey);
            }
        }

        // The open button: no tab stop, the focus kept where it is, named by the strings (design §13.1, "打てる ComboBox").
        private Element Button() =>
            FieldButton(
                options.DropDownContent?.Invoke() ?? Elements.Text("⌄"),
                Toggle,
                () => Roles.Button with { Name = _strings.Get().OpenButtonLabel },
                options.DropDownButtonLook
            );

        private void ToggleKey(in ActionEvent<SelectActions.Toggle> e) => Toggle();

        // Closes the list that shows, with candidates or with a row in their place; opens a closed one, or one open and hidden with no
        // candidate left, with every candidate, the focus moved to the field first, as Fluent's expand icon does (useCombobox.tsx,
        // lines 145 to 186). The field has the pseudo-state Open while the list shows.
        private void Toggle()
        {
            if (_open.Peek() && (_tree.Nodes.GetRef(_field).Pseudo & PseudoState.Open) != 0)
            {
                _open.Set(false);
                return;
            }

            if (_tree.WindowOfPart(_field).Focus.Focused != _field)
            {
                _ = _tree.WindowOfPart(_field).Focus.Focus(_field);
            }

            _editing.OpenAll?.Invoke();
        }
    }
}
