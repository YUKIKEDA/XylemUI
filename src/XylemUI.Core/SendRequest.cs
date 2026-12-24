using System.Runtime.ExceptionServices;

namespace XylemUI;

/// <summary>
/// A callback that a worker sent to the UI thread and waits for (<see cref="UiSynchronizationContext.Send"/>, design §2.12): the UI
/// thread runs it, or its host ends and cancels it.
/// </summary>
/// <param name="callback">The callback.</param>
/// <param name="state">The object passed to <paramref name="callback"/>.</param>
internal sealed class SendRequest(SendOrPostCallback callback, object? state)
{
    /// <summary>
    /// The callback a request is queued with: it runs the request, which is its state.
    /// </summary>
    public static readonly SendOrPostCallback RunCallback = static request => ((SendRequest)request!).Run();

    // Held to read and write the fields below, and waited on by the sender: Monitor needs an object, not a Lock.
    private readonly object _gate = new();
    private Progress _progress;
    private Exception? _error;

    private enum Progress
    {
        Queued,
        Running,
        Ended,
        Canceled,
    }

    /// <summary>
    /// Gives the request up, so that its callback never runs. Does nothing once the callback has started.
    /// </summary>
    public void Cancel()
    {
        lock (_gate)
        {
            if (_progress == Progress.Queued)
            {
                _progress = Progress.Canceled;
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>
    /// Waits until the callback has run, and throws again what it threw.
    /// </summary>
    /// <exception cref="OperationCanceledException">The request was given up.</exception>
    public void Wait()
    {
        lock (_gate)
        {
            while (_progress is Progress.Queued or Progress.Running)
            {
                _ = Monitor.Wait(_gate);
            }
        }

        if (_progress == Progress.Canceled)
        {
            throw new OperationCanceledException("The UI thread's host ended before it ran the callback.");
        }

        if (_error is not null)
        {
            ExceptionDispatchInfo.Throw(_error);
        }
    }

    // Runs the callback on the UI thread. Its exception is the sender's; an invariant violation goes on out of the drain too, as no
    // code goes on from one (design §0.1).
    private void Run()
    {
        lock (_gate)
        {
            if (_progress == Progress.Canceled)
            {
                return;
            }

            _progress = Progress.Running;
        }

        try
        {
            callback(state);
        }
        catch (Exception exception)
        {
            _error = exception;
            if (exception is InvariantViolationException)
            {
                throw;
            }
        }
        finally
        {
            lock (_gate)
            {
                _progress = Progress.Ended;
                Monitor.PulseAll(_gate);
            }
        }
    }
}
