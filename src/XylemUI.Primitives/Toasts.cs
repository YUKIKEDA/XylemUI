namespace XylemUI.Primitives;

/// <summary>
/// Shows toasts in a window (design §13.1, "The status and notification group", "Toast"), as <see cref="Dialogs"/> opens dialogs.
/// </summary>
public static class Toasts
{
    /// <summary>
    /// Returns what shows toasts from the place it is called: the current scope, which owns them, and its window, whose one queue
    /// they wait in. Call it while the part is made, and keep it for the handlers, which run outside the scope. When the scope is
    /// disposed, its toasts close.
    /// </summary>
    /// <param name="options">Where the toasts show, how they look, and how they move; the defaults when <see langword="null"/>.</param>
    /// <returns>The host.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no tables of
    /// a locale are provided.</exception>
    public static ToastHost Use(ToastHostOptions? options = null)
    {
        UiThread.VerifyAccess();
        if (Scope.CurrentRef.IsNone || UiWindow.Current is not { } window)
        {
            throw new InvalidOperationException("Toasts.Use is called while a window's part is made, in its scope.");
        }

        IReadOnlySignal<bool>? active = WindowControls.Current.TryUse(out WindowControls? controls) ? controls.IsActive : null;
        var host = new ToastHost(window, Scope.Current, options ?? new ToastHostOptions(), PrimitiveStrings.Use(), active);
        Scope.OnCleanup(host.OwnerGone);
        return host;
    }
}
