namespace XylemUI.Primitives;

/// <summary>
/// An action of a code field (design §13.1, "文書とコードの表示", "キーと動作"; §7, "The default keys and actions"): the base type of the
/// part's actions, so that the field has one handler for them all. The moves and the edits of any text are the text field's
/// (<see cref="TextActions"/>).
/// </summary>
internal abstract class CodeFieldAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.CodeField();

    /// <summary>
    /// Initializes a new instance of the <see cref="CodeFieldAction"/> class.
    /// </summary>
    private protected CodeFieldAction() { }

    /// <summary>
    /// Gets what the field does.
    /// </summary>
    internal abstract CodeCommand Command { get; }
}

/// <summary>
/// What a <see cref="CodeFieldAction"/> does.
/// </summary>
internal enum CodeCommand
{
    /// <summary>Indents.</summary>
    Indent,

    /// <summary>Takes an indent back.</summary>
    Outdent,

    /// <summary>Turns Tab between indenting and moving the focus.</summary>
    ToggleTabMovesFocus,

    /// <summary>Opens the bar to go to a line.</summary>
    GoToLine,

    /// <summary>Goes to the line typed in the bar.</summary>
    ConfirmLine,

    /// <summary>Closes the bar.</summary>
    CloseGoToLine,
}

/// <summary>
/// The actions of a code field (design §13.1, "文書とコードの表示", "キーと動作").
/// </summary>
internal static class CodeFieldActions
{
    /// <summary>
    /// Indents: the lines the selection crosses, or the caret to the next tab stop; the default of Tab.
    /// </summary>
    [Action("code::Indent")]
    public sealed class Indent : CodeFieldAction
    {
        /// <inheritdoc/>
        internal override CodeCommand Command => CodeCommand.Indent;
    }

    /// <summary>
    /// Takes an indent back from the caret's line, or from the lines the selection crosses; the default of Shift+Tab.
    /// </summary>
    [Action("code::Outdent")]
    public sealed class Outdent : CodeFieldAction
    {
        /// <inheritdoc/>
        internal override CodeCommand Command => CodeCommand.Outdent;
    }

    /// <summary>
    /// Makes Tab and Shift+Tab move the focus in this field, or indent again; the default of Control+M.
    /// </summary>
    [Action("code::ToggleTabMovesFocus")]
    public sealed class ToggleTabMovesFocus : CodeFieldAction
    {
        /// <inheritdoc/>
        internal override CodeCommand Command => CodeCommand.ToggleTabMovesFocus;
    }

    /// <summary>
    /// Opens the bar that goes to a line; the default of Control+G.
    /// </summary>
    [Action("code::GoToLine")]
    public sealed class GoToLine : CodeFieldAction
    {
        /// <inheritdoc/>
        internal override CodeCommand Command => CodeCommand.GoToLine;
    }

    /// <summary>
    /// Goes to the line typed in the bar and closes it; the default of Enter there.
    /// </summary>
    [Action("code::ConfirmLine")]
    public sealed class ConfirmLine : CodeFieldAction
    {
        /// <inheritdoc/>
        internal override CodeCommand Command => CodeCommand.ConfirmLine;
    }

    /// <summary>
    /// Closes the bar and scrolls back to where the text was; the default of Escape there.
    /// </summary>
    [Action("code::CloseGoToLine")]
    public sealed class CloseGoToLine : CodeFieldAction
    {
        /// <inheritdoc/>
        internal override CodeCommand Command => CodeCommand.CloseGoToLine;
    }
}
