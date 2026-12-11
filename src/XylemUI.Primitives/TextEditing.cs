using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text a field shows, the text being composed included, which the app reads and the field writes (design §4.7, "The signal with
/// the text being composed"): the app makes one, gives it to one field (<see cref="TextFieldOptions.Editing"/>), and reads
/// <see cref="Value"/>, as Flutter's <c>TextEditingController</c> holds its <c>composing</c> range. The field's own text signal still
/// takes committed text only. A candidate list filters by it (design §13.1, "The candidate list").
/// </summary>
public sealed class TextEditing
{
    private readonly Signal<TextEditingValue> _value = Signal.Create(new TextEditingValue(string.Empty, null));

    /// <summary>
    /// Initializes a new instance of the <see cref="TextEditing"/> class, on the UI thread (design §2.12).
    /// </summary>
    /// <exception cref="InvalidOperationException">The thread is not the UI thread.</exception>
    public TextEditing() => UiThread.VerifyAccess();

    /// <summary>
    /// Gets the text the field shows and the range of the text being composed in it, which the field writes after each edit and each
    /// change of the composition; <c>("", null)</c> before the field is made.
    /// </summary>
    public IReadOnlySignal<TextEditingValue> Value => _value;

    /// <summary>
    /// Gets the value now, without reading the signal.
    /// </summary>
    internal TextEditingValue Current => _value.Peek();

    /// <summary>
    /// Gets the field's text signal, for a part that writes the field's text as the app does (a candidate list's
    /// <see cref="CandidateListOptions{T}.TextOf"/>); <see langword="null"/> before the field is made.
    /// </summary>
    internal Signal<string>? Text { get; private set; }

    /// <summary>
    /// Gets the field's node; none before the field is made.
    /// </summary>
    internal Handle<UiNode> Field { get; private set; }

    /// <summary>
    /// Gets or sets what runs after the user changed the text the field shows (typing, pasting, an edit of the composition, undo), and
    /// not after the app or a part wrote the field's text signal (design §13.1, "The candidate list", "When it opens").
    /// </summary>
    internal Action? UserEdited { get; set; }

    /// <summary>
    /// Binds the field that writes this, once.
    /// </summary>
    /// <param name="field">The field's node.</param>
    /// <param name="text">The field's text signal.</param>
    /// <exception cref="InvalidOperationException">Another field took it already.</exception>
    internal void Bind(Handle<UiNode> field, Signal<string> text)
    {
        if (Text is not null)
        {
            throw new InvalidOperationException("A TextEditing is given to one text field only; make one for each field.");
        }

        Text = text;
        Field = field;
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
