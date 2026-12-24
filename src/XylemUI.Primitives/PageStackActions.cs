namespace XylemUI.Primitives;

/// <summary>
/// The actions of a page stack (design §13.1, "The page stack", "Keys"). The innermost page stack that holds the focus handles
/// them; one that cannot go back leaves them to the stacks around it.
/// </summary>
public static class PageStackActions
{
    /// <summary>
    /// Goes back to the page below the last one; the default of Alt+Left and the browser's back key. A stack of one page leaves the
    /// key to the stacks around it.
    /// </summary>
    [Action("pagestack::GoBack")]
    public sealed class GoBack : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.PageStack();
    }
}
