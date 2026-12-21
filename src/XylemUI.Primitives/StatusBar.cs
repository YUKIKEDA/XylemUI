namespace XylemUI.Primitives;

/// <content>
/// The status bar (design §13.1, "The navigation group", "ステータスバー").
/// </content>
public static partial class Primitive
{
    // The status bar's role: Status, whose live region is polite by default (design §4.4.1, the table of roles).
    private static readonly AccessibilityInfo StatusBarInfo = new() { Role = SemanticsRole.Status };

    /// <summary>
    /// Makes a status bar (design §13.1, "The navigation group", "ステータスバー"; WPF's StatusBar, Qt's QStatusBar): the content in a box
    /// that assistive technology reads as a status, a polite live region, so that a change of the text in it is read without moving
    /// the focus. Where it lies and what it holds are the app's; it has no look.
    /// </summary>
    /// <param name="content">The content, a node of the current tree with no parent.</param>
    /// <returns>The status bar, a box that holds the content.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element StatusBar(Element content)
    {
        RequireScope(nameof(StatusBar));
        Element bar = Elements.Box(content);
        bar.Tree!.SetPartAccessibility(bar.Node, StatusBarInfo);
        return bar;
    }
}
