namespace XylemUI;

/// <summary>
/// The group "Style" of the tools' window (design §12.6, "画面で値を試す"): the values of the selected part that can be tried, each written
/// as <c>set_style</c> takes it. A value is tried at every keystroke, and can be taken back to what it was before the typing. It runs on the
/// UI thread.
/// </summary>
/// <param name="tried">The values that are tried on the app.</param>
internal sealed class StyleEditor(TriedParts tried)
{
    private readonly Signal<IReadOnlyList<StyleEntry>> _entries = Signal.Create<IReadOnlyList<StyleEntry>>([]);
    private readonly Signal<bool> _knowsLine = Signal.Create(false);

    private PartRow? _row;

    // The entry that is typed in, and what was tried before.
    private StyleEntry? _typed;
    private IReadOnlyList<TriedValue> _before = [];

    /// <summary>
    /// Gets the values shown.
    /// </summary>
    public IReadOnlySignal<IReadOnlyList<StyleEntry>> Entries => _entries;

    /// <summary>
    /// Gets the state whose look is shown, or none for the part's own values.
    /// </summary>
    public Signal<PseudoState> State { get; } = Signal.Create(PseudoState.None);

    /// <summary>
    /// Gets whether a value typed goes to all the parts that the part's line makes.
    /// </summary>
    public Signal<bool> ForAll { get; } = Signal.Create(false);

    /// <summary>
    /// Gets whether the line that made the part is known, so that <see cref="ForAll"/> can be on.
    /// </summary>
    public IReadOnlySignal<bool> KnowsLine => _knowsLine;

    /// <summary>
    /// Shows the values that a part has now. A field that is typed in keeps its text while the part is the same.
    /// </summary>
    /// <param name="row">The part, or <see langword="null"/> for none.</param>
    public void Show(PartRow? row)
    {
        if (row is not { IsAlive: true })
        {
            _typed = null;
            _row = null;
            _knowsLine.Set(false);
            _entries.Set([]);
            return;
        }

        if (row != _row)
        {
            // A value for all the parts of a line is asked for part by part: it would go unseen to those of the next one.
            _typed = null;
            _row = row;
            ForAll.Set(false);
        }

        PseudoState state = State.Peek();
        IReadOnlyList<StyleEntry> entries = _entries.Peek();
        if (entries.Count == 0 || entries[0].State != state)
        {
            _typed = null;
            entries = [.. StyleValues.Of(state).Select(value => new StyleEntry(state, value))];
            _entries.Set(entries);
        }

        _knowsLine.Set(row.Window.Core.Tree.PlaceOf(row.Node)?.Id is not null);
        foreach (StyleEntry entry in entries)
        {
            // What the user wrote and the tools have not taken yet is the user's too.
            if (entry != _typed && entry.Text.Peek() == entry.Known)
            {
                ShowValue(row, entry);
            }
        }
    }

    /// <summary>
    /// Takes the text of a field that the user wrote: tries it, or with no text shows the app's value again. What is no value changes
    /// nothing, and the entry says why.
    /// </summary>
    /// <param name="entry">The field's entry.</param>
    public void Type(StyleEntry entry)
    {
        string text = entry.Text.Peek();
        if (text == entry.Known || _row is not { IsAlive: true } row || !_entries.Peek().Contains(entry))
        {
            return;
        }

        if (_typed != entry)
        {
            End();
            _typed = entry;
            _before = tried.Snapshot();
        }

        try
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                if (Find(row, entry) is { } shown)
                {
                    tried.Remove(shown);
                }
            }
            else
            {
                tried.Add(new TriedValue(row.Window, entry.State, entry.Value, text, row.Node, ForAll.Peek()), row.Node);
            }

            entry.Take(text, null, Find(row, entry) is not null);
        }
        catch (DevToolsException e)
        {
            entry.Take(text, e.Message, Find(row, entry) is not null);
        }
    }

    /// <summary>
    /// Takes the typing back: the value is what it was before it.
    /// </summary>
    /// <param name="entry">The field's entry.</param>
    /// <returns>Whether there was a typing to take back.</returns>
    public bool Cancel(StyleEntry entry)
    {
        if (_typed != entry || _row is not { IsAlive: true } row)
        {
            return false;
        }

        _typed = null;
        tried.Restore(_before, row.Window, entry.State, entry.Value);
        ShowValue(row, entry);
        return true;
    }

    /// <summary>
    /// Ends the typing: its value stays, and the field shows it as the tools write it.
    /// </summary>
    public void End()
    {
        if (_typed is not { } entry)
        {
            return;
        }

        _typed = null;
        if (_row is { IsAlive: true } row)
        {
            ShowValue(row, entry);
        }
    }

    private TriedValue? Find(PartRow row, StyleEntry entry) => tried.Find(row.Window, row.Node, entry.State, entry.Value);

    private void ShowValue(PartRow row, StyleEntry entry)
    {
        TriedValue? shown = Find(row, entry);
        entry.Show(shown?.Text ?? entry.Value.AppValueOf(row.Window.Core.Tree, row.Node) ?? string.Empty, shown is not null);
    }
}
