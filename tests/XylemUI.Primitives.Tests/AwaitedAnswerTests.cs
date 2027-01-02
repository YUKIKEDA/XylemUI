namespace XylemUI.Primitives.Tests;

// The wait on an answer an app gives later (design §13.1, "絞り込みの形", the owner's decision on Issue #1822's comment 8302238371),
// on a UI thread whose context keeps what is posted to it until the test runs it.
public sealed class AwaitedAnswerTests
{
    /// <summary>
    /// The code that takes an answer may ask again: the ask that answered is no longer under way, and the new ask is not cancelled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An awaited answer made on the UI thread.
    ///
    /// Steps:
    /// - Ask with a task that waits; in what takes its answer, read Pending and ask again with a task that waits. Answer the first
    ///   with 1 and run what was posted; read the answers, Pending, and whether the second ask's token is cancelled. Answer the
    ///   second with 2 and run what was posted; read the answers.
    ///
    /// Expected:
    /// - 1, not pending inside it; pending, not cancelled; then 1, 2.
    /// </remarks>
    [Fact]
    public void Answered_MayAskAgain()
    {
        var ui = new QueueContext();
        var first = new TaskCompletionSource<int>();
        var second = new TaskCompletionSource<int>();
        var answers = new List<int>();
        var pendingInside = new List<bool>();
        CancellationToken secondToken = default;
        AwaitedAnswer<int> awaited = null!;
        ui.Run(() =>
        {
            awaited = new AwaitedAnswer<int>();
            _ = awaited.Ask(_ => first.Task, Answered, static _ => { }, out _);
        });
        void Answered(int answer)
        {
            answers.Add(answer);
            pendingInside.Add(awaited.Pending);
            if (answer == 1)
            {
                _ = awaited.Ask(
                    token =>
                    {
                        secondToken = token;
                        return second.Task;
                    },
                    Answered,
                    static _ => { },
                    out _
                );
            }
        }

        first.SetResult(1);
        ui.Run(ui.Drain);
        (int[] Answers, bool Pending, bool Cancelled) after = ([.. answers], awaited.Pending, secondToken.IsCancellationRequested);
        second.SetResult(2);
        ui.Run(ui.Drain);

        Assert.Equal([1], after.Answers);
        Assert.Equal([false, false], pendingInside);
        Assert.True(after.Pending);
        Assert.False(after.Cancelled);
        Assert.Equal([1, 2], answers);
    }

    /// <summary>
    /// The code that takes a failure may ask again, after the failure is reported, and the new ask is not cancelled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An awaited answer made on the UI thread; a handler of ErrorReporting that keeps the reports of this test's exception.
    ///
    /// Steps:
    /// - Ask with a task that waits; in what takes its failure, read Pending and the reports, and ask again with a task that waits.
    ///   Fail the first and run what was posted; read Pending and whether the second ask's token is cancelled.
    ///
    /// Expected:
    /// - Not pending inside it, and the exception reported from Dispatch; then pending, not cancelled.
    /// </remarks>
    [Fact]
    public void Failed_MayAskAgain()
    {
        // Tests that run beside this one report to the same handler: it keeps only this test's exception, and passes the others on.
        var reports = new List<ErrorReport>();
        var thrown = new InvalidOperationException("The database is gone.");
        Action<ErrorReport> handler = ErrorReporting.Handler;
        ErrorReporting.Handler = report =>
        {
            if (!ReferenceEquals(report.Exception, thrown))
            {
                handler(report);
                return;
            }

            lock (reports)
            {
                reports.Add(report);
            }
        };
        try
        {
            var ui = new QueueContext();
            var first = new TaskCompletionSource<int>();
            (bool Pending, int Reports)? inside = null;
            CancellationToken secondToken = default;
            AwaitedAnswer<int> awaited = null!;
            ui.Run(() =>
            {
                awaited = new AwaitedAnswer<int>();
                _ = awaited.Ask(_ => first.Task, static _ => { }, Failed, out _);
            });
            void Failed(Exception exception)
            {
                inside = (awaited.Pending, reports.Count);
                _ = awaited.Ask(
                    token =>
                    {
                        secondToken = token;
                        return new TaskCompletionSource<int>().Task;
                    },
                    static _ => { },
                    static _ => { },
                    out _
                );
            }

            first.SetException(thrown);
            ui.Run(ui.Drain);

            Assert.Equal((false, 1), inside);
            Assert.Equal([(thrown, ExceptionSource.Dispatch)], reports.Select(r => (r.Exception, r.Source)));
            Assert.True(awaited.Pending);
            Assert.False(secondToken.IsCancellationRequested);
        }
        finally
        {
            ErrorReporting.Handler = handler;
        }
    }

    // A UI thread's context that keeps what is posted to it until Drain runs it.
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posts = new();

        public override void Post(SendOrPostCallback d, object? state) => _posts.Enqueue((d, state));

        public void Drain()
        {
            while (_posts.TryDequeue(out (SendOrPostCallback Callback, object? State) post))
            {
                post.Callback(post.State);
            }
        }

        // Runs with this as the current context.
        public void Run(Action body)
        {
            SynchronizationContext? before = Current;
            SetSynchronizationContext(this);
            try
            {
                body();
            }
            finally
            {
                SetSynchronizationContext(before);
            }
        }
    }
}
