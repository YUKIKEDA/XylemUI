namespace XylemUI.Primitives;

/// <summary>
/// An action of the bar that finds a text (design §13.1, "文書とコードの表示", "検索の欄", "キーと動作"; §7, "The default keys and actions"): the
/// base type of the bar's actions, which every part with such a bar takes.
/// </summary>
public abstract class FindAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Find();

    /// <summary>
    /// Initializes a new instance of the <see cref="FindAction"/> class.
    /// </summary>
    private protected FindAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract FindCommand Command { get; }
}

/// <summary>
/// What a <see cref="FindAction"/> does.
/// </summary>
internal enum FindCommand
{
    /// <summary>Opens the bar.</summary>
    OpenBar,

    /// <summary>Goes to the next match.</summary>
    Next,

    /// <summary>Goes to the match before.</summary>
    Previous,

    /// <summary>Closes the bar.</summary>
    CloseBar,

    /// <summary>Turns whether the case of letters matters.</summary>
    MatchCase,

    /// <summary>Turns whether whole words alone are found.</summary>
    WholeWord,
}

/// <summary>
/// The actions of the bar that finds a text, of every part that has one (design §13.1, "文書とコードの表示", "キーと動作").
/// </summary>
public static class FindActions
{
    /// <summary>
    /// Opens the bar that finds a text, or gives it the focus; the default of Control+F, and of Command+F on macOS.
    /// </summary>
    [Action("find::Open")]
    public sealed class Open : FindAction
    {
        /// <inheritdoc/>
        internal override FindCommand Command => FindCommand.OpenBar;
    }

    /// <summary>
    /// Goes to the next match, after the last to the first; the default of F3, and of Enter in the bar.
    /// </summary>
    [Action("find::Next")]
    public sealed class Next : FindAction
    {
        /// <inheritdoc/>
        internal override FindCommand Command => FindCommand.Next;
    }

    /// <summary>
    /// Goes to the match before, before the first to the last; the default of Shift+F3, and of Shift+Enter in the bar.
    /// </summary>
    [Action("find::Previous")]
    public sealed class Previous : FindAction
    {
        /// <inheritdoc/>
        internal override FindCommand Command => FindCommand.Previous;
    }

    /// <summary>
    /// Closes the bar and gives the focus back to the text, where the last match found stays selected; the default of Escape there.
    /// </summary>
    [Action("find::Close")]
    public sealed class Close : FindAction
    {
        /// <inheritdoc/>
        internal override FindCommand Command => FindCommand.CloseBar;
    }

    /// <summary>
    /// Turns whether uppercase and lowercase letters differ; the default of Alt+C in the bar.
    /// </summary>
    [Action("find::ToggleMatchCase")]
    public sealed class ToggleMatchCase : FindAction
    {
        /// <inheritdoc/>
        internal override FindCommand Command => FindCommand.MatchCase;
    }

    /// <summary>
    /// Turns whether whole words alone are found; the default of Alt+W in the bar.
    /// </summary>
    [Action("find::ToggleWholeWord")]
    public sealed class ToggleWholeWord : FindAction
    {
        /// <inheritdoc/>
        internal override FindCommand Command => FindCommand.WholeWord;
    }
}
