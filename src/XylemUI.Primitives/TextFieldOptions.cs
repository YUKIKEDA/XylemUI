using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a text field does beyond holding text (design §4.9): one line or many, the selection the app shares, Enter, the
/// placeholder, read-only, hidden text, the most clusters it holds, the colors of its caret and its selection, and its context menu;
/// and the edit path of design §13.1 ("文字の入力の組", "編集の通り道"): the lines of a field of many, the frames before and after the
/// text, the formatters, and the decorations.
/// </summary>
public sealed record TextFieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextFieldOptions";
        }

        var text = RecordText.Begin("TextFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether the field holds many lines: it wraps them and scrolls down, also with the wheel, under a
    /// vertical scroll bar (<see cref="ScrollBars"/>), and Enter breaks a line. A field of one line scrolls sideways, only to show the
    /// caret, with no bar, and keeps a pasted text's first line. <see langword="false"/> by default.
    /// </summary>
    public bool Multiline { get; init; }

    /// <summary>
    /// Gets the selection the app shares with the field, written both ways; <see langword="null"/> for one the field keeps. A
    /// selection the app writes that holds text widens over each atomic range it cuts; a caret it puts inside one goes to the nearer
    /// end.
    /// </summary>
    public Signal<TextSelection>? Selection { get; init; }

    /// <summary>
    /// Gets what the field writes the text it shows to, the text being composed included (design §4.7, "The signal with the text
    /// being composed"); <see langword="null"/> for none. One <see cref="Primitives.TextEditing"/> goes to one
    /// field at a time.
    /// </summary>
    public TextEditing? Editing { get; init; }

    /// <summary>
    /// Gets what Enter runs in a field of one line, with the text: the key is then stopped, and the focus stays. With none, Enter goes
    /// on to the field's ancestors.
    /// </summary>
    public Action<string>? OnSubmit { get; init; }

    /// <summary>
    /// Gets the text shown, at half the opacity, while the field is empty; <see langword="null"/> for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets the placeholder of a part's field that changes with the signals it reads, in place of <see cref="Placeholder"/>: a date
    /// picker's hint follows the locale, and its field stays the node a form field relates to.
    /// </summary>
    internal Func<string>? PlaceholderSource { get; init; }

    /// <summary>
    /// Gets a value indicating whether the text cannot be changed: it can still be selected and copied.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <summary>
    /// Gets a value indicating whether the text is hidden, one ● for each grapheme cluster: it is not copied or cut, and a move by
    /// word goes to the end.
    /// </summary>
    public bool Password { get; init; }

    /// <summary>
    /// Gets what decides the direction each paragraph of the text and of the placeholder is read in (design §4.2);
    /// <see langword="null"/>, the default, for what the nodes around the field give (<c>ReadingOrder</c> of an element), else
    /// <see cref="TextReadingOrder.Content"/>. The text of a field with <see cref="Password"/> follows the layout's direction
    /// whatever this says, since its direction would tell the language of what is hidden.
    /// </summary>
    public TextReadingOrder? ReadingOrder { get; init; }

    /// <summary>
    /// Gets whether a password field shows its text, which its part writes (design §13.1, "パスワードの欄"); <see langword="null"/>
    /// for a field that always hides it. Only a field with <see cref="Password"/> reads it.
    /// </summary>
    internal IReadOnlySignal<bool>? Revealed { get; init; }

    /// <summary>
    /// Gets the name of the key context a part built on the field adds to the field's (design §13.1, "NumberBox", "キー"), whose
    /// rows win over the field's; <see langword="null"/> for none.
    /// </summary>
    internal string? KeyContext { get; init; }

    /// <summary>
    /// Gets what a part built on the field runs with the field's focusable element when it is made, before its frame; the part
    /// reads its keys, its focus, and its accessibility there. <see langword="null"/> for none.
    /// </summary>
    internal Action<Element>? FieldMade { get; init; }

    /// <summary>
    /// Gets what a part built on the field runs at a user's edit of the text, before the text's signal takes it; an app's write of
    /// the signal, and an edit that leaves the committed text as it was, run nothing. <see langword="null"/> for none.
    /// </summary>
    internal Action? UserEdited { get; init; }

    /// <summary>
    /// Gets the field's name when the app gives none and no label names it: a color field's channel or "Hex". It is read again when
    /// a signal it reads changes (the window locale's strings).
    /// </summary>
    internal Func<string>? DefaultName { get; init; }

    /// <summary>
    /// Gets what a theme runs to give the field its look; <see langword="null"/> for none. With one, the field is always in its frame
    /// row, which the theme draws as the field's box.
    /// </summary>
    internal TextFieldDress? Dress { get; init; }

    /// <summary>
    /// Gets the kind of text the field takes, which the input method and the touch keyboard read (design §4.7, "The kinds of
    /// input"): a URL, an email address, a number, or a telephone number lay out their keys for it. <see cref="TextInputKind.Text"/>
    /// by default. A field with <see cref="Password"/> is a password field whatever this says.
    /// </summary>
    public TextInputKind InputKind { get; init; } = TextInputKind.Text;

    /// <summary>
    /// Gets the most grapheme clusters the text holds; <see langword="null"/> for no limit. Each edit but undo is cut to fit by
    /// <see cref="TextFormatters.MaxLength(int)"/>, which runs after <see cref="Formatters"/>; the app's writes are not.
    /// </summary>
    public int? MaxLength { get; init; }

    /// <summary>
    /// Gets the caret's color; <see langword="null"/> for the color of the field's text.
    /// </summary>
    public Color? CaretColor { get; init; }

    /// <summary>
    /// Gets the selection's background; <see langword="null"/> for the OS's (Windows' <c>COLOR_HIGHLIGHT</c>).
    /// </summary>
    public Color? SelectionBackground { get; init; }

    /// <summary>
    /// Gets the selected text's color; <see langword="null"/> for the OS's (Windows' <c>COLOR_HIGHLIGHTTEXT</c>).
    /// </summary>
    public Color? SelectionForeground { get; init; }

    /// <summary>
    /// Gets the field's context menu (design §4.9, "The context menu"): the panel of a menu, made each time the menu opens, at the
    /// pointer on the up of the right button and at the caret on Shift+F10 or the application key. Its items name the field's
    /// actions (<see cref="Primitive.MenuItem(IAction, Func{Computed{KeyBinding}, Element})"/> with <see cref="TextActions.Cut"/>,
    /// <see cref="TextActions.Copy"/>, <see cref="TextActions.Paste"/>, <see cref="TextActions.SelectAll"/>): the field answers
    /// whether it can take each now, and the item shows the action's keys. <see langword="null"/> for no menu.
    /// </summary>
    public Func<Element>? ContextMenu { get; init; }

    /// <summary>
    /// Gets the fewest lines a field of many lines is high (<see cref="Multiline"/>), at the line height of its text; 1 by default. A
    /// field of one line does not read it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1, or more than <see cref="MaxLines"/>.</exception>
    public int MinLines
    {
        get;
        init =>
            field =
                value >= 1 && !(value > MaxLines)
                    ? value
                    : throw new ArgumentOutOfRangeException(
                        nameof(MinLines),
                        value,
                        "The MinLines of a text field is at least 1 and at most its MaxLines."
                    );
    } = 1;

    /// <summary>
    /// Gets the most lines a field of many lines is high; past them it scrolls down. <see langword="null"/> for no limit. A field of
    /// one line does not read it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than <see cref="MinLines"/>.</exception>
    public int? MaxLines
    {
        get;
        init =>
            field = !(value < MinLines)
                ? value
                : throw new ArgumentOutOfRangeException(nameof(MaxLines), value, "The MaxLines of a text field is at least its MinLines.");
    }

    /// <summary>
    /// Gets what makes the frame before the text, inside the field's box (an icon); <see langword="null"/> for none. A press on the
    /// frame gives the field the focus, unless it falls on a node there that takes the focus itself.
    /// </summary>
    public Func<Element>? Leading { get; init; }

    /// <summary>
    /// Gets what makes the frame after the text, inside the field's box (a button that clears or shows the text); <see langword="null"/>
    /// for none. A press on the frame gives the field the focus, unless it falls on a node there that takes the focus itself.
    /// </summary>
    public Func<Element>? Trailing { get; init; }

    /// <summary>
    /// Gets the formatters every edit passes, in order, before the field writes its text (typing, pasting, deleting, the commands
    /// but undo and redo, the input method's commit, and assistive technology's SetValue); <see langword="null"/> for none. The text
    /// being composed passes them when it is committed, and the app's writes to the text signal pass none. Undo takes back the edit as
    /// the formatters left it.
    /// </summary>
    public IReadOnlyList<TextFormatter>? Formatters { get; init; }

    /// <summary>
    /// Gets what computes the decorations of the committed text (a mention's color, a mask's prompt characters) when the field writes
    /// its text for the layout; <see langword="null"/> for none.
    /// </summary>
    public TextDecorator? Decorate { get; init; }

    /// <summary>
    /// Gets when the scroll bar of a field of many lines shows, how thick it is, and what draws it (design §13.1, "The parts that take
    /// scroll bars"); <see langword="null"/> for the defaults, which follow the OS and draw nothing. The field puts it over its text
    /// with <see cref="Primitive.ScrollBars"/>; a theme passes its own, such as Fluent's. A field of one line has no bar and does not
    /// read it.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }
}
