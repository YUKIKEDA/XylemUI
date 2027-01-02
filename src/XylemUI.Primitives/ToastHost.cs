namespace XylemUI.Primitives;

/// <summary>
/// Shows toasts in a window (design §13.1, "The status and notification group", "Toast"): got from <see cref="Toasts.Use"/>, called
/// on the UI thread. A window shows one toast at a time; the others wait in its one queue, in the order they were shown, whichever
/// host showed them. A toast shows against the window, as a popup that takes no focus and that a press outside does not close; Tab
/// and F6 reach it. It closes by its close button, its action, its time running out, <see cref="ToastHandle.Close"/>, or the
/// disposal of the scope <see cref="Toasts.Use"/> was called in.
/// </summary>
/// <remarks>
/// A toast with no action closes by itself after its time. The time stops while the pointer is over the toast, while the focus is in
/// it, while the window is not active, and while a modal popup is in front of it; it goes on from at least 800 ms (zed's
/// <c>MINIMUM_RESUME_DURATION</c>). To assistive technology an informational or successful toast is a status, read when the person
/// is idle, and one with a warning or an error an alert, read at once; its name is the text of its title and its message.
/// </remarks>
public sealed class ToastHost
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ToastHost"/> class.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="owner">The scope that owns the toasts.</param>
    /// <param name="options">Where the toasts show, how they look, and how they move.</param>
    /// <param name="strings">The primitives' strings of the window's locale.</param>
    /// <param name="active">Whether the window is active; <see langword="null"/> where no window provides it, which counts as
    /// active.</param>
    internal ToastHost(
        UiWindow window,
        ScopeHandle owner,
        ToastHostOptions options,
        IReadOnlySignal<PrimitiveStrings> strings,
        IReadOnlySignal<bool>? active
    )
    {
        Window = window;
        Owner = owner;
        Options = options;
        Strings = strings;
        Active = active;
        Queue = ToastQueue.Of(window);
    }

    /// <summary>
    /// Gets the window.
    /// </summary>
    internal UiWindow Window { get; }

    /// <summary>
    /// Gets the scope that owns the toasts.
    /// </summary>
    internal ScopeHandle Owner { get; }

    /// <summary>
    /// Gets where the toasts show, how they look, and how they move.
    /// </summary>
    internal ToastHostOptions Options { get; }

    /// <summary>
    /// Gets the primitives' strings of the window's locale.
    /// </summary>
    internal IReadOnlySignal<PrimitiveStrings> Strings { get; }

    /// <summary>
    /// Gets whether the window is active; <see langword="null"/> where no window provides it.
    /// </summary>
    internal IReadOnlySignal<bool>? Active { get; }

    /// <summary>
    /// Gets the window's queue.
    /// </summary>
    internal ToastQueue Queue { get; }

    /// <summary>
    /// Shows a toast at the end of the window's queue: at once when no other toast shows or waits, else after them. While a toast
    /// with the same <see cref="ToastRequest.Key"/> shows or waits, it adds nothing and returns that toast's handle. A host whose
    /// scope is disposed shows nothing, and returns a handle closed already.
    /// </summary>
    /// <param name="request">The toast.</param>
    /// <returns>The toast's handle.</returns>
    /// <exception cref="ArgumentException">The request has no title, or its action has no label or no delegate.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The request's <see cref="ToastRequest.Duration"/> is not positive.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or it has no synchronization context to
    /// count the time on (a host sets one when it starts).</exception>
    public ToastHandle Show(ToastRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Title is null)
        {
            throw new ArgumentException("A toast has a title.", nameof(request));
        }

        if (request.Action is { } action && (action.Label is null || action.OnInvoke is null))
        {
            throw new ArgumentException("A toast's action has a label and a delegate.", nameof(request));
        }

        if (request.Duration is { } duration && duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(request), duration, "A toast's duration is positive.");
        }

        UiThread.VerifyAccess();
        if (SynchronizationContext.Current is not { } ui)
        {
            throw new InvalidOperationException(
                "A toast needs the UI thread's synchronization context, which a host sets (XylemApp.Run, HeadlessSession)."
            );
        }

        if (!Scope.IsAlive(Owner))
        {
            return new ToastHandle(null);
        }

        return Queue.Add(this, request, ui);
    }

    /// <summary>
    /// Closes the toast that shows in the window and empties the window's queue, whichever host showed them.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    public void CloseAll()
    {
        UiThread.VerifyAccess();
        Queue.CloseAll();
    }

    /// <summary>
    /// Closes the toasts of this host, shown or waiting: its scope is disposed.
    /// </summary>
    internal void OwnerGone() => Queue.CloseOf(this);
}
