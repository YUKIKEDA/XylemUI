namespace XylemUI.Primitives;

/// <content>
/// The progress dialog (design §13.1, "The status and notification group", "The progress dialog").
/// </content>
public sealed partial class DialogHost
{
    /// <summary>
    /// Opens a dialog of a title, a message, a progress, and a cancel button, runs the work, and closes the dialog when the work's
    /// task ends (design §13.1, "The status and notification group", "The progress dialog"). The dialog opens at once, with no wait
    /// before it, and is modal while the work runs. The work reports a value from 0 to 1, or <see langword="null"/> for
    /// indeterminate, on any thread; the progress shows the last one, and is indeterminate until the first. The cancel button, and
    /// Esc, cancel the work's token and disable the button; the dialog stays open until the work ends. Neither a press on the backdrop
    /// nor Esc with the focus outside the dialog closes it. When the owner's scope is disposed, the dialog goes and the token is
    /// cancelled. The progress's look is the provided presenter's <see cref="DialogPresenter.Progress"/>.
    /// </summary>
    /// <param name="title">The title, which names the dialog.</param>
    /// <param name="work">The work: it takes what reports its progress and the token the cancel button cancels, and returns its
    /// task.</param>
    /// <param name="options">The message, the cancel button's text, "Cancel" when <see langword="null"/>, and the dialog's
    /// options.</param>
    /// <returns>The task that ends when the dialog has closed: as the work's ended. An exception the work throws is put on it after
    /// the dialog closes; an <see cref="OperationCanceledException"/> ends it as cancelled.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the UI thread has no synchronization
    /// context to report the progress and close the dialog on (a host sets one when it starts).</exception>
    public Task ProgressAsync(string title, Func<IProgress<double?>, CancellationToken, Task> work, ProgressDialogOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(work);
        UiThread.VerifyAccess();
        if (SynchronizationContext.Current is not { } ui)
        {
            throw new InvalidOperationException(
                "A progress dialog needs the UI thread's synchronization context, which a host sets (XylemApp.Run, HeadlessSession)."
            );
        }

        return new ProgressRun(ui).RunAsync(this, title, work, options);
    }

    // One progress dialog: the value it shows, the token of the work, and the token that closes the dialog when the work ends. The
    // run disposes itself when it ends.
    private sealed class ProgressRun(SynchronizationContext ui) : IProgress<double?>, IDisposable
    {
        private readonly Signal<double?> _value = Signal.Create<double?>(null);
        private readonly Signal<bool> _cancelEnabled = Signal.Create(true);
        private readonly CancellationTokenSource _work = new();
        private readonly CancellationTokenSource _close = new();
        private readonly Lock _gate = new();

        // The last value reported on another thread and not yet shown, whether a post to the UI thread carries it, and whether the
        // work has ended, after which a report shows nothing.
        private double? _pending;
        private bool _posted;
        private bool _ended;

        public async Task RunAsync(
            DialogHost host,
            string title,
            Func<IProgress<double?>, CancellationToken, Task> work,
            ProgressDialogOptions? options
        )
        {
            PrimitiveStrings strings = host._strings.Get();
            DialogButton<bool>[] buttons =
            [
                new(options?.CancelLabel ?? strings.CancelButtonLabel, false, DialogButtonKind.Cancel) { Enabled = _cancelEnabled },
            ];
            var request = new DialogRequest<bool>(title, buttons)
            {
                Message = options?.Message,
                Content = () =>
                    Primitive.Progress(_value, DialogPresenter.Current.Use().Progress is { } look ? new ProgressOptions { Indicator = look } : null),
                Dialog = options?.Dialog,
            };

            // The cancel button and Esc cancel the work and keep the dialog open; the dialog closes only when the work ends.
            Task<bool> dialog = host.Show(request, Cancel, _close.Token, keepsOpen: true);

            Task task;
            try
            {
                task = work(this, _work.Token) ?? throw new InvalidOperationException("The work of a progress dialog returned no task.");
            }
            catch (Exception exception)
            {
                task = Task.FromException(exception);
            }

            // The dialog gone before the work ends, as when its owner's scope is disposed, cancels the work, on the UI thread: the
            // continuation, which runs however the dialog's task ended, is posted to its context when the dialog ends, with no hop
            // through the thread pool (Task.WhenAny's), so that the cancel is not left behind a settled queue.
            _ = dialog.ContinueWith(
                static (_, state) => ((ProgressRun)state!).CancelWork(),
                this,
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.FromCurrentSynchronizationContext()
            );

            try
            {
                await task.ConfigureAwait(true);
            }
            catch (Exception)
            {
                // What the work threw goes on this task after the dialog has closed, below.
            }

            lock (_gate)
            {
                _ended = true;
            }

            try
            {
                _close.Cancel();
                _ = await dialog.ConfigureAwait(true);
            }
            finally
            {
                Dispose();
            }

            await task.ConfigureAwait(true);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _work.Dispose();
            _close.Dispose();
        }

        /// <inheritdoc/>
        public void Report(double? value)
        {
            if (UiThread.CheckAccess())
            {
                if (!_ended)
                {
                    _value.Set(value);
                }

                return;
            }

            // A report on another thread is shown on the UI thread; reports that come faster than it shows them keep the last.
            lock (_gate)
            {
                if (_ended)
                {
                    return;
                }

                _pending = value;
                if (_posted)
                {
                    return;
                }

                _posted = true;
            }

            ui.Post(static state => ((ProgressRun)state!).ShowPending(), this);
        }

        private void ShowPending()
        {
            double? value;
            lock (_gate)
            {
                _posted = false;
                if (_ended)
                {
                    return;
                }

                value = _pending;
            }

            _value.Set(value);
        }

        // The cancel button's press, or Esc: the work's token is cancelled and the button disabled; the dialog stays open.
        private (bool Accept, bool Value) Cancel(bool value)
        {
            _cancelEnabled.Set(false);
            CancelWork();
            return (false, value);
        }

        // On the UI thread, which alone ends the run.
        private void CancelWork()
        {
            if (!_ended)
            {
                _work.Cancel();
            }
        }
    }
}
