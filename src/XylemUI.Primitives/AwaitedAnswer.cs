namespace XylemUI.Primitives;

/// <summary>
/// Waits on the answer an app's function gives later (design §13.1, "絞り込みの形", the owner's decision on Issue #1822's comment
/// 8302238371): one ask at a time, each cancelling the one before it. A task that is already complete is its answer at once; the
/// answer of a task that is not comes on the UI thread, unless another ask or <see cref="Cancel"/> came first, and then it is
/// dropped. What the task or the function threw, or a cancellation that no ask or Cancel made, goes to
/// <see cref="ErrorReporting"/> and to the ask's failure, on the UI thread too.
/// </summary>
/// <remarks>
/// Only the next <see cref="Ask"/> or <see cref="Cancel"/> cancels an ask. Before an ask's answer or failure is handed on, the ask
/// is no longer under way (<see cref="Pending"/> is false), so that the code that takes it may ask again. Row DG1j waits on the
/// app's <c>SortRows</c> with it too.
/// </remarks>
/// <typeparam name="TResult">The type of the answer.</typeparam>
internal sealed class AwaitedAnswer<TResult> : IDisposable
{
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private CancellationTokenSource? _asking;

    // The number of the ask under way; an answer of another number is dropped.
    private long _asked;

    /// <summary>Gets a value indicating whether an ask waits for its answer.</summary>
    public bool Pending => _asking is not null;

    /// <summary>
    /// Asks, cancelling the ask before it.
    /// </summary>
    /// <param name="ask">The app's function, given the token that cancels it.</param>
    /// <param name="answered">What takes an answer that comes later, on the UI thread.</param>
    /// <param name="failed">What takes a failure, on the UI thread, after it is reported.</param>
    /// <param name="answer">The answer, when the task was complete.</param>
    /// <returns>
    /// <see langword="true"/> with the answer; <see langword="false"/> while it is awaited. A failure, even one at once, comes later.
    /// </returns>
    /// <exception cref="InvalidOperationException">The task is not complete, and the UI thread has no synchronization context.</exception>
    public bool Ask(Func<CancellationToken, Task<TResult>> ask, Action<TResult> answered, Action<Exception> failed, out TResult answer)
    {
        Cancel();
        var asking = new CancellationTokenSource();
        Task<TResult>? task;
        try
        {
            task = ask(asking.Token);
        }
        catch (Exception exception)
        {
            task = Task.FromException<TResult>(exception);
        }

        task ??= Task.FromException<TResult>(new InvalidOperationException("The app's function returned no task."));
        if (task.IsCompletedSuccessfully)
        {
            asking.Dispose();
            answer = task.Result;
            return true;
        }

        if (_ui is null)
        {
            asking.Dispose();
            throw new InvalidOperationException("An answer that comes later needs the UI thread's synchronization context.");
        }

        long number = ++_asked;
        _asking = asking;
        var waiting = new Waiting(this, number, task, answered, failed, asking.Token);
        _ = task.ContinueWith(
            static (_, state) => ((Waiting)state!).Post(),
            waiting,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        answer = default!;
        return false;
    }

    /// <summary>Cancels the ask under way, if any; its answer is dropped.</summary>
    public void Cancel()
    {
        if (_asking is not { } asking)
        {
            return;
        }

        _asking = null;
        _asked++;
        asking.Cancel();
        asking.Dispose();
    }

    /// <inheritdoc/>
    public void Dispose() => Cancel();

    // One ask's wait: its task ends on any thread, and its end is handled on the UI thread.
    private sealed class Waiting(
        AwaitedAnswer<TResult> owner,
        long number,
        Task<TResult> task,
        Action<TResult> answered,
        Action<Exception> failed,
        CancellationToken token
    )
    {
        public void Post() => owner._ui!.Post(static state => ((Waiting)state!).End(), this);

        private void End()
        {
            if (owner._asked != number)
            {
                return;
            }

            CancellationTokenSource? asking = owner._asking;
            owner._asking = null;
            asking?.Dispose();
            if (task.IsCompletedSuccessfully)
            {
                answered(task.Result);
                return;
            }

            // A later ask or Cancel changed the number, so a cancellation here is the app's own.
            Exception exception = task.Exception?.InnerException ?? new OperationCanceledException(token);
            ErrorReporting.Report(exception, ExceptionSource.Dispatch);
            failed(exception);
        }
    }
}
