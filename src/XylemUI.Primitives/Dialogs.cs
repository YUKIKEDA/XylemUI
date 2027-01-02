namespace XylemUI.Primitives;

/// <summary>
/// Opens dialogs whose result is awaited (design §13.1, "The dialog and flyout group", "Where it opens").
/// </summary>
public static class Dialogs
{
    /// <summary>
    /// Returns what opens dialogs from the place it is called: the current scope, which owns them, and its window. Call it while the
    /// part is made, and keep it for the handlers, which run outside the scope.
    /// </summary>
    /// <returns>The host.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static DialogHost Use()
    {
        UiThread.VerifyAccess();
        if (Scope.CurrentRef.IsNone || UiWindow.Current is not { } window)
        {
            throw new InvalidOperationException("Dialogs.Use is called while a window's part is made, in its scope.");
        }

        return new DialogHost(window, Scope.Current, PrimitiveStrings.Use());
    }
}
