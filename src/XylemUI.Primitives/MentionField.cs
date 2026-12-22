namespace XylemUI.Primitives;

/// <content>
/// The field that offers candidates after a trigger such as <c>@</c> (design §13.1, "文字の入力の組", "`@` の欄とトークンの欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a field that offers candidates after a trigger such as <c>@</c> (design §13.1, "文字の入力の組", "`@` の欄とトークンの欄"): a
    /// text field whose candidate list opens, placed at the word, while the user types a word that starts with a trigger
    /// (<see cref="MentionFieldOptions{T}.Triggers"/>, <see cref="MentionFieldOptions{T}.FindWord"/>), and filters by that word. A
    /// caret moved with no edit (an arrow, a press in the field, Home, End) closes the list; a keystroke reads the word again and opens
    /// or closes it. Choosing a candidate replaces the word with the candidate's text as an atomic range tagged with
    /// <see cref="MentionFieldOptions{T}.TagOf"/>, followed by a space unless a white space follows the word: the caret skips the range,
    /// and Backspace deletes it whole. The text stays the text the user sees; the ranges are read from
    /// <see cref="MentionFieldOptions{T}.Editing"/>. The field is a combo box the user types in to assistive technology. It has no
    /// look of its own.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the look of a row from the signal of its candidate (<c>CandidateList</c>).</param>
    /// <param name="textOf">The text a chosen candidate puts in place of the word, such as <c>"@Yamada"</c>; not empty.</param>
    /// <param name="options">The triggers, the word rule, the tags, the filter, and the list's place and look; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element MentionField<T>(
        Signal<string> text,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        MentionFieldOptions<T>? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(textOf);
        RequireScope(nameof(MentionField));
        return new MentionFieldState<T>(text, items, item, textOf, options ?? new MentionFieldOptions<T>()).Build();
    }

    // One @ field: its text field, its candidate list, and the word the list is placed at.
    private sealed class MentionFieldState<T>(
        Signal<string> text,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        MentionFieldOptions<T> options
    )
    {
        private readonly TextEditing _editing = options.Editing ?? new TextEditing();
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly Signal<TextSelection?> _word = Signal.Create<TextSelection?>(null);

        public Element Build()
        {
            var settings = new TextFieldOptions
            {
                Placeholder = options.Placeholder,
                Multiline = options.Multiline,
                Editing = _editing,
                Decorate = options.Decorate,
                Dress = options.Dress,
            };
            Element field = TextField(text, settings)
                .CandidateList(
                    items,
                    item,
                    Choose,
                    new CandidateListOptions<T>(_editing)
                    {
                        Filter = options.Filter,
                        IsOpen = _open,
                        AnchorRange = _word,
                        Placement = options.Placement,
                        MaxDropDownHeight = options.MaxDropDownHeight,
                        Panel = options.Panel,
                        ScrollBars = options.ScrollBars,
                        Query = Query,
                        Opens = Opens,
                    }
                );

            // A caret moved with no edit closes the list (design §13.1, "キャレットが語の外へ出た時"), as zed hides its completions
            // when the selection moves (editor/src/selection.rs, lines 1631 to 1659).
            TextEditing editing = _editing;
            Action moved = Moved;
            editing.Moved = moved;
            Scope.OnCleanup(() =>
            {
                if (editing.Moved == moved)
                {
                    editing.Moved = null;
                }
            });
            return field;
        }

        // The word at the caret, by the app's rule or the default one; none outside the text the field shows, or not around the caret.
        private TextSelection? Word()
        {
            TextEditingValue value = _editing.Current;
            int caret = _editing.Selection.Caret;
            if (!_editing.Selection.IsCollapsed)
            {
                return null;
            }

            if (options.FindWord is { } find)
            {
                return
                    find(value.Text, caret) is { } found
                    && found.Start >= 0
                    && found.End <= value.Text.Length
                    && found.Start <= caret
                    && caret <= found.End
                    ? found
                    : null;
            }

            return MentionWord.Find(value.Text, caret, options.Triggers, _editing.Ranges);
        }

        // After the user's edit: the list opens while the caret is in a word, at the word, and closes otherwise (design §13.1,
        // "キャレットが語の外へ出た時"; zed reads the word again at each keystroke, editor/src/completions.rs, lines 397 to 401).
        private bool Opens()
        {
            TextSelection? word = Word();
            if (word is not null)
            {
                _word.Set(word);
            }

            return word is not null;
        }

        // The word the filter receives, its trigger included.
        private string Query() => Word() is { } word ? _editing.Current.Text.Substring(word.Start, word.Length) : string.Empty;

        private void Moved()
        {
            if (_open.Peek())
            {
                _open.Set(false);
            }
        }

        // The word becomes the candidate's text as an atomic range, with a space after it unless one follows (zed's mention text ends
        // in a space that the crease leaves out, completion_provider.rs, lines 566 and 583).
        private void Choose(T chosen)
        {
            if (Word() is not { } word || _editing.Inserter is not { } insert)
            {
                return;
            }

            string put = textOf(chosen);
            if (string.IsNullOrEmpty(put))
            {
                return;
            }

            string shown = _editing.Current.Text;
            string after = word.End < shown.Length && char.IsWhiteSpace(shown[word.End]) ? string.Empty : " ";
            insert(new TextSelection(word.Start, word.End), put, after, options.TagOf?.Invoke(chosen));
        }
    }
}
