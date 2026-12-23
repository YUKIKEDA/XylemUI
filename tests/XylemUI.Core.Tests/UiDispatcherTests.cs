namespace XylemUI.Tests;

// The static entry to the UI thread's dispatcher (row PL1, design §2.12): UiDispatcher.Current and UiDispatcher.Exchange use the
// process's one CurrentDispatcher. The process's value is the headless session's dispatcher, which every test project's UI thread
// sets, so the test puts back what it found.
[Collection(UiThreadGroup.Name)]
public sealed class UiDispatcherTests(UiThreadFixture ui)
{
    /// <summary>
    /// A host's exchange replaces what <see cref="UiDispatcher.Current"/> returns on every thread, and giving back the value it
    /// returned restores the one before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread of the headless session, which set <see cref="UiDispatcher.Current"/> when it started. A dispatcher
    ///   <c>host</c>.
    ///
    /// Steps:
    /// - Read <see cref="UiDispatcher.Current"/> as <c>before</c>; exchange <c>host</c> in; read it on the UI thread and on a
    ///   worker thread.
    /// - Exchange back what the first exchange returned; read it again.
    ///
    /// Expected:
    /// - The first exchange returned <c>before</c>; reading <c>before</c> did not throw.
    /// - Both reads after it returned <c>host</c>.
    /// - Giving back returned <c>host</c>, and <see cref="UiDispatcher.Current"/> is <c>before</c> again.
    /// </remarks>
    [Fact]
    public void Current_AHostExchangesItsDispatcherAndGivesTheOldOneBack_ReturnsTheHostsThenTheOldOne() =>
        ui.Invoke(() =>
        {
            IUiDispatcher before = UiDispatcher.Current;
            var host = new UiDispatcher(static () => { });
            IUiDispatcher? returned = UiDispatcher.Exchange(host);
            IUiDispatcher onUiThread;
            IUiDispatcher? onWorker = null;
            IUiDispatcher? givenBack;
            try
            {
                onUiThread = UiDispatcher.Current;
                var worker = new Thread(() => onWorker = UiDispatcher.Current);
                worker.Start();
                worker.Join();
            }
            finally
            {
                givenBack = UiDispatcher.Exchange(returned);
            }

            Assert.Same(before, returned);
            Assert.Same(host, onUiThread);
            Assert.Same(host, onWorker);
            Assert.Same(host, givenBack);
            Assert.Same(before, UiDispatcher.Current);
        });

    /// <summary>
    /// A <c>Send</c> from a worker ends when the host closes the queue: the one waiting then, and one made after it, throw
    /// <see cref="OperationCanceledException"/> and their callbacks never run; once the queue is opened again, a <c>Send</c> runs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dispatcher <c>host</c> that nothing drains.
    ///
    /// Steps:
    /// - Send from a worker, wait until it is queued, and close the queue. Send from a second worker. Drain.
    /// - Open the queue; send from a third worker; drain once it is queued.
    ///
    /// Expected:
    /// - The first two workers end with OperationCanceledException and their callbacks did not run; the third's ran, and its worker
    ///   ends with no exception.
    /// </remarks>
    [Fact]
    public void Send_WhenTheHostCloses_IsCanceled_AndRunsAgainOnceItIsOpen() =>
        ui.Invoke(() =>
        {
            using var woken = new AutoResetEvent(false);
            var host = new UiDispatcher(() => woken.Set());
            var ran = new List<string>();

            SendingWorker waiting = SendingWorker.Start(host, () => ran.Add("waiting"));
            Assert.True(woken.WaitOne(SendingWorker.Watchdog));
            host.Close();
            Exception? atClose = waiting.End();
            Exception? afterClose = SendingWorker.Start(host, () => ran.Add("after")).End();
            _ = host.Drain();
            host.Open();
            _ = woken.WaitOne(0);
            SendingWorker reopened = SendingWorker.Start(host, () => ran.Add("open"));
            Assert.True(woken.WaitOne(SendingWorker.Watchdog));
            _ = host.Drain();
            Exception? open = reopened.End();

            _ = Assert.IsType<OperationCanceledException>(atClose);
            _ = Assert.IsType<OperationCanceledException>(afterClose);
            Assert.Null(open);
            Assert.Equal(["open"], ran);
        });

    /// <summary>
    /// A <c>Send</c> whose wake throws gives the wake's exception to its caller, and its callback, which the caller no longer waits
    /// for, does not run later.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dispatcher whose wake throws InvalidOperationException.
    ///
    /// Steps:
    /// - Send from a worker; drain.
    ///
    /// Expected:
    /// - The worker gets the wake's exception; the callback did not run.
    /// </remarks>
    [Fact]
    public void Send_WhoseWakeThrows_DoesNotRunItsCallbackLater() =>
        ui.Invoke(() =>
        {
            var thrown = new InvalidOperationException("Thrown from the wake on purpose.");
            var host = new UiDispatcher(() => throw thrown);
            bool ran = false;

            Exception? error = SendingWorker.Start(host, () => ran = true).End();
            _ = host.Drain();

            Assert.Same(thrown, error);
            Assert.False(ran);
        });

    /// <summary>
    /// An invariant violation in the callback of a <c>Send</c> goes out of the drain on the UI thread, as any other callback's
    /// does, and is not only handed to the worker (design §0.1); the worker does not wait on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A debug build, where a violation throws. A dispatcher that nothing drains but the test.
    ///
    /// Steps:
    /// - Send from a worker a callback that fails an invariant; drain once it is queued.
    ///
    /// Expected:
    /// - The drain throws InvariantViolationException, and the worker ends with the same exception.
    /// </remarks>
    [Fact]
    public void Send_WhoseCallbackFailsAnInvariant_ThrowsOnTheUiThread()
    {
#if !DEBUG
        Assert.Skip("A violation ends the process in a release build.");
#endif
        ui.Invoke(() =>
        {
            using var woken = new AutoResetEvent(false);
            var host = new UiDispatcher(() => woken.Set());

            SendingWorker worker = SendingWorker.Start(host, static () => Invariant.Fail("Failed on purpose."));
            Assert.True(woken.WaitOne(SendingWorker.Watchdog));
            Exception? drained = Record.Exception(() => host.Drain());
            Exception? sent = worker.End();

            _ = Assert.IsType<InvariantViolationException>(drained);
            Assert.Same(drained, sent);
        });
    }

    /// <summary>
    /// An invariant violation in a callback deferred past a synchronous render is not gathered with the exceptions of the other
    /// callbacks: it goes out as itself, which the window procedure's barrier does not report and go on from (design §0.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A debug build, where a violation throws.
    ///
    /// Steps:
    /// - In a synchronous render, defer a callback that throws and one that fails an invariant; end the render.
    ///
    /// Expected:
    /// - The end throws InvariantViolationException, not an AggregateException.
    /// </remarks>
    [Fact]
    public void DeferredCallback_ThatFailsAnInvariant_IsThrownAsItself()
    {
#if !DEBUG
        Assert.Skip("A violation ends the process in a release build.");
#endif
        ui.Invoke(() =>
        {
            Exception? error = Record.Exception(static () =>
            {
                using (SynchronousRenderGuard.Enter())
                {
                    SynchronousRenderGuard.RunOrDefer(static () => throw new InvalidOperationException("Thrown on purpose."));
                    SynchronousRenderGuard.RunOrDefer(static () => Invariant.Fail("Failed on purpose."));
                }
            });

            _ = Assert.IsType<InvariantViolationException>(error);
            Assert.False(SynchronousRenderGuard.IsActive);
        });
    }

    // A thread that sends one callback to a dispatcher and keeps what the send threw. It is a background thread, so that one that
    // never returns fails its test and does not hold the process.
    private sealed class SendingWorker
    {
        public static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(30);

        private readonly Thread _thread;
        private Exception? _error;

        private SendingWorker(UiDispatcher dispatcher, Action callback) =>
            _thread = new Thread(() => _error = Record.Exception(() => dispatcher.SynchronizationContext.Send(_ => callback(), null)))
            {
                IsBackground = true,
            };

        public static SendingWorker Start(UiDispatcher dispatcher, Action callback)
        {
            var worker = new SendingWorker(dispatcher, callback);
            worker._thread.Start();
            return worker;
        }

        public Exception? End()
        {
            Assert.True(_thread.Join(Watchdog), "The worker's Send did not return.");
            return _error;
        }
    }
}
