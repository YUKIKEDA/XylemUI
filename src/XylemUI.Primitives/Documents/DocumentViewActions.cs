namespace XylemUI.Primitives;

/// <summary>
/// An action of a document view (design §13.1, "文書の表示", "キーボード"; §7, "The default keys and actions"): the base type of the
/// view's actions, so that the view has one handler for them all.
/// </summary>
public abstract class DocumentViewAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.DocumentView();

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentViewAction"/> class.
    /// </summary>
    private protected DocumentViewAction() { }
}

/// <summary>
/// The actions of a document view (design §13.1, "文書の表示", "キーボード"; §7, "The default keys and actions").
/// </summary>
public static class DocumentViewActions
{
    /// <summary>
    /// Opens the link that has the focus, as a click on it does (design §13.1, "文書の表示", "リンク"); the default of Enter in the
    /// context <see cref="PrimitiveKeyBindings.DocumentLinkContext"/>.
    /// </summary>
    [Action("document::OpenLink")]
    public sealed class OpenLink : DocumentViewAction;
}
