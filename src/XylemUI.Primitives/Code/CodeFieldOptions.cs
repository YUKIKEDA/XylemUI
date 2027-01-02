using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a code field does beyond holding code (design §13.1, "文書とコードの表示").
/// </summary>
public sealed record CodeFieldOptions
{
    /// <summary>
    /// Gets what tells the kinds of the parts of each line; <see langword="null"/> for text in one color.
    /// </summary>
    public LineTokenizer? Tokenizer { get; init; }

    /// <summary>
    /// Gets the look of each kind; <see langword="null"/> for the field's text color. Its color, background, and decoration are used,
    /// and nothing that changes where the text is. The signals it reads are followed.
    /// </summary>
    public Func<TokenKind, SpanStyle>? TokenStyle { get; init; }

    /// <summary>
    /// Gets the colors of the line numbers and of the caret's line; <see langword="null"/> for those of the field's text. The signals it
    /// reads are followed.
    /// </summary>
    public Func<CodeFieldColors>? Colors { get; init; }

    /// <summary>
    /// Gets what the field does as the language is typed: the pairs it closes and puts around a selection, and how Enter indents;
    /// <see langword="null"/> for none of it, as by default.
    /// </summary>
    public CodeLanguage? Language { get; init; }

    /// <summary>
    /// Gets a value indicating whether the text can be read, selected, and copied, and not changed. Tab then moves the focus.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <summary>
    /// Gets a value indicating whether the lines' numbers are shown before them, as they are by default. They are not selected or copied.
    /// </summary>
    public bool LineNumbers { get; init; } = true;

    /// <summary>
    /// Gets the columns from one tab stop to the next, from 1 to 16; 4 by default.
    /// </summary>
    public int TabSize { get; init; } = 4;

    /// <summary>
    /// Gets a value indicating whether Tab indents with spaces, as it does by default, and not with a tab character.
    /// </summary>
    public bool IndentWithSpaces { get; init; } = true;

    /// <summary>
    /// Gets the largest text that is colored: by default 20 × 1024 × 1024 code units and 300,000 lines.
    /// </summary>
    public TokenizeLimit TokenizeLimit { get; init; } = new(20 * 1024 * 1024, 300_000);

    /// <summary>
    /// Gets what makes the bar that goes to a line, which Control+G opens at the field's top right; <see langword="null"/> for none, and
    /// Control+G is then not taken.
    /// </summary>
    public Func<GoToLineLook, Element>? GoToLineBar { get; init; }

    /// <summary>
    /// Gets what makes the bar that finds a text, which Control+F opens at the field's top right, and F3 when it was closed;
    /// <see langword="null"/> for none, and the keys of <see cref="FindActions"/> are then not taken.
    /// </summary>
    public Func<FindBarLook, Element>? FindBar { get; init; }

    /// <summary>
    /// Gets what runs a search on another thread; <see langword="null"/> for the pool. Tests run it themselves.
    /// </summary>
    internal Action<Action>? FindWorker { get; init; }

    /// <summary>
    /// Gets when the field shows its scroll bars; <see langword="null"/> for the defaults.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CodeFieldOptions";
        }

        var text = RecordText.Begin("CodeFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
