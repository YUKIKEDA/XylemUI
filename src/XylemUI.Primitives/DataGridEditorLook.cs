using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a data grid gives the editor a column makes (design §13.1, "編集できる表", "編集の公開の形"; the owner's decision on Issue
/// #931's comment 8068584343): the copy of the cell's value it edits, why the last commit was refused, how the editing started, and
/// the commit and the cancel. The grid puts the editor in the cell, moves the focus to its first part that takes it, and commits the
/// copy on Enter, on Tab, and when the focus leaves the grid; Esc cancels.
/// </summary>
/// <typeparam name="TValue">The type of the column's value.</typeparam>
/// <param name="Value">The copy of the cell's value, which the editor edits and the commit takes.</param>
/// <param name="Error">Why the column refused the value at the last commit; <see langword="null"/> while it refused none.</param>
/// <param name="AtEnd">Whether F2 started the editing, where a text puts its caret at the end; a press on the current cell selects it
/// all (the owner's decision on Issue #1822's comment 8066283374).</param>
/// <param name="Commit">Commits the copy and moves to the cell below, as Enter does: for an editor that takes Enter itself.</param>
/// <param name="Cancel">Cancels the editing, as Esc does: for an editor that takes Esc itself.</param>
public readonly record struct DataGridEditorLook<TValue>(
    Signal<TValue> Value,
    IReadOnlySignal<string?> Error,
    bool AtEnd,
    Action Commit,
    Action Cancel
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridEditorLook";
        }

        var text = RecordText.Begin("DataGridEditorLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
