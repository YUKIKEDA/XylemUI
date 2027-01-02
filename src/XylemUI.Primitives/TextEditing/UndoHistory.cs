namespace XylemUI.Primitives;

/// <summary>
/// The edits to undo and to redo, in groups (design §4.9): an edit of typing or deletion joins the last group when it comes less than
/// 300 ms after the last edit, with no move or other edit between. It knows nothing of what holds the text, so that the text field
/// (<see cref="TextEditor"/>), the code field (<c>CodeEditor</c>), and the document editor (<see cref="DocumentEditor"/>) group
/// their edits by the same rule.
/// </summary>
/// <typeparam name="TEdit">One edit, with what it needs to be applied back and again.</typeparam>
internal sealed class UndoHistory<TEdit>
{
    // Edits less than this apart join one group of undo (zed's text.rs lines 225 to 230).
    private static readonly TimeSpan GroupInterval = TimeSpan.FromMilliseconds(300);

    private readonly List<List<TEdit>> _undo = [];
    private readonly List<List<TEdit>> _redo = [];

    // Whether the next edit may join the last group: an edit of typing or deletion, with no move or other edit between.
    private bool _open;
    private TimeSpan _last;

    /// <summary>
    /// Gets a value indicating whether there is an edit to undo.
    /// </summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>
    /// Gets a value indicating whether there is an edit to redo.
    /// </summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// Ends the last group: the next edit starts one of its own.
    /// </summary>
    public void EndGroup() => _open = false;

    /// <summary>
    /// Forgets the edits to undo and to redo.
    /// </summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _open = false;
    }

    /// <summary>
    /// Records an edit, and forgets the edits to redo.
    /// </summary>
    /// <param name="edit">The edit.</param>
    /// <param name="joins">Whether the edit is typing or a deletion, which joins the last group and lets the next one join it.</param>
    /// <param name="now">The time of the edit.</param>
    public void Record(TEdit edit, bool joins, TimeSpan now)
    {
        if (joins && _open && _undo.Count > 0 && now - _last < GroupInterval)
        {
            _undo[^1].Add(edit);
        }
        else
        {
            _undo.Add([edit]);
        }

        _redo.Clear();
        _open = joins;
        _last = now;
    }

    /// <summary>
    /// Gets the last edit recorded, of the last group to undo. There must be one (<see cref="CanUndo"/>).
    /// </summary>
    public TEdit Last => _undo[^1][^1];

    /// <summary>
    /// Returns whether an edit at a time would join the last group: <see cref="Record"/> would add it there.
    /// </summary>
    /// <param name="joins">Whether the edit is typing or a deletion.</param>
    /// <param name="now">The time of the edit.</param>
    /// <returns>Whether the edit would join the last group.</returns>
    public bool Joins(bool joins, TimeSpan now) => joins && _open && _undo.Count > 0 && now - _last < GroupInterval;

    /// <summary>
    /// Puts an edit in the place of the last one, as <see cref="Record"/> records one: for an editor that keeps each group as one
    /// edit, the edit that does what the last one and a new one did (the document editor, design §13.1, "変更の単位").
    /// </summary>
    /// <param name="edit">The edit.</param>
    /// <param name="joins">Whether the edit is typing or a deletion, which lets the next one join its group.</param>
    /// <param name="now">The time of the edit.</param>
    public void ReplaceLast(TEdit edit, bool joins, TimeSpan now)
    {
        _undo[^1][^1] = edit;
        _redo.Clear();
        _open = joins;
        _last = now;
    }

    /// <summary>
    /// Moves the last group from the edits to undo to those to redo, or the other way, and returns it for the caller to apply: from
    /// its last edit to its first to undo, from the first to the last to redo.
    /// </summary>
    /// <param name="back">Whether to undo.</param>
    /// <returns>The group's edits; <see langword="null"/> when there is no group.</returns>
    public List<TEdit>? Step(bool back)
    {
        List<List<TEdit>> from = back ? _undo : _redo;
        if (from.Count == 0)
        {
            return null;
        }

        List<TEdit> group = from[^1];
        from.RemoveAt(from.Count - 1);
        (back ? _redo : _undo).Add(group);
        _open = false;
        return group;
    }
}
