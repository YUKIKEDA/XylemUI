namespace XylemUI;

/// <summary>
/// The focus scope of an open popup (design §7.2): the scopes are a stack over the window's, the top one the scope Tab goes round. A
/// standard popup pushes its scope when it opens; a <see cref="PopupShowMode.Transient"/> one, while the focus is in it.
/// </summary>
internal struct FocusScope
{
    /// <summary>
    /// The node that has the scope: the popup's root.
    /// </summary>
    public NodeHandle Owner;

    /// <summary>
    /// The node in the scope that had the focus last, or none.
    /// </summary>
    public NodeHandle FocusedChild;

    /// <summary>
    /// The node that had the focus when the scope was pushed, which takes it back when the scope is popped.
    /// </summary>
    public NodeHandle RestoreTo;

    /// <summary>
    /// Whether the focus cannot leave the scope, and the pointer is blocked behind it.
    /// </summary>
    public bool IsModal;

    /// <summary>
    /// Whether the scope is a <see cref="PopupShowMode.Transient"/> popup's, pushed when the focus entered the popup and popped when
    /// the focus leaves it (design §7.3, "Entering from the keyboard"). The name follows <see cref="PopupOptions.IsTransientShow"/>; a
    /// tooltip, whose option was named <c>IsTransient</c> before row PP1, pushes no scope.
    /// </summary>
    public bool IsTransientShow;
}
