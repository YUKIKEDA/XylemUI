using System.Collections.ObjectModel;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text a field shows, the text being composed included, which the app reads and the field writes (design §4.7, "The signal with
/// the text being composed"): the app makes one, gives it to one field (<see cref="TextFieldOptions.Editing"/>), and reads
/// <see cref="Value"/>, as Flutter's <c>TextEditingController</c> holds its <c>composing</c> range. The field's own text signal still
/// takes committed text only. A field that is disposed (hidden by a <c>Show</c>) gives it back: it keeps the text last shown and the
/// atomic ranges, and the next field that takes it goes on with them; at one time it belongs to one field. A candidate list filters by it (design §13.1, "The candidate list"). It also holds the field's atomic
/// ranges (design §13.1, "文字の入力の組", "不可分の範囲の API").
/// </summary>
public sealed class TextEditing
{
    private readonly Signal<TextEditingValue> _value = Signal.Create(new TextEditingValue(string.Empty, null));
    private readonly List<AtomicRange> _ranges = [];
    private readonly ReadOnlyCollection<AtomicRange> _rangeView;
    private readonly Signal<IReadOnlyList<AtomicRange>> _rangeSignal;

    // The tree whose field holds it, for a hot reload's rebuild (HotReloadKeys.TreeNumber).
    private int _heldIn;

    // The field of the tree before that held it when a rebuild's new field took it: it holds it again when the new field goes and it
    // stays, as when the rebuild threw (design §2.13, "作り直しで例外が出た時").
    private Held? _before;

    /// <summary>
    /// Initializes a new instance of the <see cref="TextEditing"/> class, on the UI thread (design §2.12).
    /// </summary>
    /// <exception cref="InvalidOperationException">The thread is not the UI thread.</exception>
    public TextEditing()
    {
        UiThread.VerifyAccess();
        _rangeView = _ranges.AsReadOnly();
        _rangeSignal = Signal.Create<IReadOnlyList<AtomicRange>>(_rangeView, NeverEqual.Instance);
    }

    /// <summary>
    /// Gets the field's atomic ranges, in order of their starts, none overlapping: the field moves them at each edit, takes away the
    /// ones an edit overlaps, takes all away when the app writes the field's text, and brings them back with undo (design §13.1,
    /// "不可分の範囲の API"). The signal holds one list, which the field changes in place and then tells its readers of: a reader that
    /// keeps the ranges past the next edit copies them. While no field has this the ranges stay as they were; the next field keeps them
    /// when its text is <see cref="Value"/>'s, and takes them all away when it is not, as for a write of the app.
    /// </summary>
    public IReadOnlySignal<IReadOnlyList<AtomicRange>> AtomicRanges => _rangeSignal;

    /// <summary>
    /// Gets the text the field shows and the range of the text being composed in it, which the field writes after each edit and each
    /// change of the composition; <c>("", null)</c> before the field is made. After the field is disposed it keeps the text last shown,
    /// with no composition, and does not follow the field's text signal until another field takes this.
    /// </summary>
    public IReadOnlySignal<TextEditingValue> Value => _value;

    /// <summary>
    /// Gets the value now, without reading the signal.
    /// </summary>
    internal TextEditingValue Current => _value.Peek();

    /// <summary>
    /// Gets the field's text signal, for a part that writes the field's text as the app does (a candidate list's
    /// <see cref="CandidateListOptions{T}.TextOf"/>); <see langword="null"/> while no field has this.
    /// </summary>
    internal Signal<string>? Text { get; private set; }

    /// <summary>
    /// Gets the field's node; none while no field has this.
    /// </summary>
    internal Handle<UiNode> Field { get; private set; }

    /// <summary>
    /// Gets or sets what runs after the user changed the text the field shows (typing, pasting, an edit of the composition, undo), and
    /// not after the app or a part wrote the field's text signal (design §13.1, "The candidate list", "When it opens").
    /// </summary>
    internal Action? UserEdited { get; set; }

    /// <summary>
    /// Gets or sets what the field's part runs after a candidate list attached to the field chose a candidate and called its
    /// <c>onChoose</c>: a search field sends the text then (design §13.1, "文字の入力の組", "候補を選んだ時").
    /// </summary>
    internal Action? Chosen { get; set; }

    /// <summary>
    /// Gets or sets what opens the candidate list attached to the field with every candidate, the filter left out until the user's
    /// next edit: an editable combo box's open button and Alt+Down (design §13.1, "文字の入力の組", "打てる ComboBox").
    /// </summary>
    internal Action? OpenAll { get; set; }

    /// <summary>
    /// Gets or sets the field's selection, in the positions of <see cref="Value"/>'s text, which the field writes before that value
    /// at each edit and each move: a <c>@</c> field reads its word from it (design §13.1, "文字の入力の組", "語の見つけ方").
    /// </summary>
    internal TextSelection Selection { get; set; }

    /// <summary>
    /// Gets or sets what runs after the caret or the selection moved with no edit (a key that moves it, a press in the field, the app's
    /// selection) while nothing is composed: a <c>@</c> field closes its list then (design §13.1, "キャレットが語の外へ出た時").
    /// </summary>
    internal Action? Moved { get; set; }

    /// <summary>
    /// Gets or sets what forgets the field's edits to undo and to redo; called from a formatter, the edit it formats is forgotten too
    /// (design §13.1, "区切りの字").
    /// </summary>
    internal Action? ForgetUndo { get; set; }

    /// <summary>
    /// Gets or sets what tells whether the paragraph that holds the caret is read right to left, so that the left arrow goes on in the
    /// text: a token field finds the end of the text beside its chips with it (design §13.1, "チップの消し方").
    /// </summary>
    internal Func<bool>? ReadsRightToLeft { get; set; }

    /// <summary>
    /// Gets the ranges the field changes.
    /// </summary>
    internal List<AtomicRange> Ranges => _ranges;

    /// <summary>
    /// Gets or sets what inserts an atomic range into the field: its range of the text, the text, the plain text put after it in the
    /// same edit, and the tag.
    /// </summary>
    internal Action<TextSelection, string, string, object?>? Inserter { get; set; }

    /// <summary>
    /// Replaces a range of the field's text with text and makes that text an atomic range with a tag (a mention's text and the
    /// person's id): one undo takes it back, and no formatter runs on it (design §13.1, "不可分の範囲の API", "取り消しとやり直し"). The
    /// caret goes after the text. An atomic range the replaced range overlaps is taken away.
    /// </summary>
    /// <param name="range">The range of the field's text to replace, in UTF-16 code units; a collapsed one inserts.</param>
    /// <param name="text">The text, not empty.</param>
    /// <param name="tag">What the range holds for the app; <see langword="null"/> for nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> is not inside the field's text.</exception>
    /// <exception cref="InvalidOperationException">No field has this now, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void InsertAtomic(TextSelection range, string text, object? tag)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        UiThread.VerifyAccess();
        if (Inserter is not { } insert)
        {
            throw new InvalidOperationException("An atomic range is inserted while a text field has this TextEditing.");
        }

        insert(range, text, string.Empty, tag);
    }

    /// <summary>
    /// Tells the readers of <see cref="AtomicRanges"/> that the ranges changed.
    /// </summary>
    internal void RangesChanged() => _rangeSignal.Set(_rangeView);

    /// <summary>
    /// Binds the field that writes this, until <see cref="Unbind"/>. The value takes the field's text, and the atomic ranges a field
    /// before it left stay when that is the text they were in.
    /// </summary>
    /// <param name="field">The field's node.</param>
    /// <param name="text">The field's text signal.</param>
    /// <exception cref="InvalidOperationException">Another field took it already: a field of the same tree, or of the tree before when
    /// no hot reload's rebuild runs (design §2.13, "窓の外でアプリが持つ物").</exception>
    internal void Bind(Handle<UiNode> field, Signal<string> text)
    {
        if (Text is { } before)
        {
            if (!HotReloadKeys.TakesOver(_heldIn))
            {
                throw new InvalidOperationException("A TextEditing is given to one text field only; make one for each field.");
            }

            _before = new Held(Field, before, _heldIn, Inserter, ForgetUndo, ReadsRightToLeft, Selection);
        }

        Text = text;
        Field = field;
        _heldIn = HotReloadKeys.TreeNumber;
        string shown = text.Peek();
        if (_ranges.Count > 0 && _value.Peek().Text != shown)
        {
            _ranges.Clear();
            RangesChanged();
        }

        Selection = TextSelection.Collapsed(shown.Length);
        Write(shown, null);
    }

    /// <summary>
    /// Takes this from the field that has it, when the field is disposed. When a rebuild's new field goes and the field of the tree
    /// before stays, that field has it again.
    /// </summary>
    /// <param name="field">The field's node.</param>
    internal void Unbind(Handle<UiNode> field)
    {
        if (_before is { } before && before.Field == field)
        {
            _before = null;
            return;
        }

        if (Field != field)
        {
            return;
        }

        if (_before is { } held)
        {
            _before = null;
            Text = held.Text;
            Field = held.Field;
            _heldIn = held.HeldIn;
            Inserter = held.Inserter;
            ForgetUndo = held.ForgetUndo;
            ReadsRightToLeft = held.ReadsRightToLeft;
            Selection = held.Selection;
            Write(held.Text.Peek(), null);
            return;
        }

        Text = null;
        Field = default;
        Inserter = null;
        ForgetUndo = null;
        ReadsRightToLeft = null;
        Write(_value.Peek().Text, null);
    }

    /// <summary>
    /// Writes the value, when it changed.
    /// </summary>
    /// <param name="text">The text the field shows.</param>
    /// <param name="composition">The range of the text being composed; <see langword="null"/> for none.</param>
    internal void Write(string text, TextSelection? composition)
    {
        TextEditingValue now = _value.Peek();
        if ((!ReferenceEquals(now.Text, text) && now.Text != text) || now.Composition != composition)
        {
            _value.Set(new TextEditingValue(text, composition));
        }
    }

    // What the field of the tree before had bound.
    private sealed record Held(
        Handle<UiNode> Field,
        Signal<string> Text,
        int HeldIn,
        Action<TextSelection, string, string, object?>? Inserter,
        Action? ForgetUndo,
        Func<bool>? ReadsRightToLeft,
        TextSelection Selection
    )
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Held";
            }

            var text = RecordText.Begin("Held");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}

/// <summary>
/// A comparer by which no two lists are equal: a signal of one list changed in place tells its readers at each set.
/// </summary>
file sealed class NeverEqual : IEqualityComparer<IReadOnlyList<AtomicRange>>
{
    /// <summary>
    /// The comparer.
    /// </summary>
    public static readonly NeverEqual Instance = new();

    /// <inheritdoc/>
    public bool Equals(IReadOnlyList<AtomicRange>? x, IReadOnlyList<AtomicRange>? y) => false;

    /// <inheritdoc/>
    public int GetHashCode(IReadOnlyList<AtomicRange> obj) => 0;
}

/// <summary>
/// The text a field shows, the text being composed included, and the range of that composition (design §4.7, "The signal with the
/// text being composed").
/// </summary>
/// <param name="Text">The text the field shows: its committed text with the text being composed in place.</param>
/// <param name="Composition">The range of the text being composed in <paramref name="Text"/>, in UTF-16 code units;
/// <see langword="null"/> while nothing is composed.</param>
public readonly record struct TextEditingValue(string Text, TextSelection? Composition)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextEditingValue";
        }

        var text = RecordText.Begin("TextEditingValue");
        return RecordText.End(text, PrintMembers(text));
    }
}
