namespace XylemUI.Primitives;

/// <summary>
/// A toast shown or waiting in its window (design §13.1, "The status and notification group", "Toast"): closes it, and tells when it
/// closed.
/// </summary>
public sealed class ToastHandle
{
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Toast? _toast;

    /// <summary>
    /// Initializes a new instance of the <see cref="ToastHandle"/> class.
    /// </summary>
    /// <param name="toast">The toast; <see langword="null"/> for one closed from the start.</param>
    internal ToastHandle(Toast? toast)
    {
        _toast = toast;
        if (toast is null)
        {
            _closed.SetResult();
        }
    }

    /// <summary>
    /// Gets the task that ends when the toast closes: once it has left, after its motion, or when it leaves the queue without
    /// showing (design §13.1, "Toast"). It says nothing of why it closed.
    /// </summary>
    public Task Closed => _closed.Task;

    /// <summary>
    /// Closes the toast: one that shows leaves, and one that waits leaves the queue. A toast already closed is left alone.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    public void Close()
    {
        UiThread.VerifyAccess();
        _toast?.Close();
    }

    /// <summary>
    /// Ends <see cref="Closed"/>; a second call does nothing.
    /// </summary>
    internal void End() => _ = _closed.TrySetResult();
}
