namespace XylemUI.Tests;

// The reactive runtime and the UI thread (S6a, design §2.2.1, §2.12): the implicit batch around queued work, and the rejection
// of other threads.
[Collection(UiThreadGroup.Name)]
public sealed class ReactiveThreadTests(UiThreadFixture ui)
{
    /// <summary>
    /// A continuation or a message drained from the UI thread's queue is one batch, with every receiver of the message: however
    /// many signals it sets, an effect that reads them runs once, after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An effect that reads two signals and counts its runs. A dispatcher whose wake does nothing.
    ///
    /// Steps:
    /// - Post a continuation through the dispatcher's synchronization context that sets both signals and records the runs.
    /// - Post a message with two receivers, the first setting one signal and the second the other.
    /// - Drain.
    ///
    /// Expected:
    /// - Inside the continuation the effect had not run again.
    /// - The effect ran once per item, the message's two receivers together: two more runs in all.
    /// </remarks>
    [Fact]
    public void DrainedWork_SettingSeveralSignals_RunsTheEffectOncePerItem() =>
        ui.Invoke(() =>
        {
            Signal<int> first = Signal.Create(0);
            Signal<int> second = Signal.Create(0);
            int runs = 0;
            using Effect effect = Effect.Create(() =>
            {
                _ = first.Get() + second.Get();
                runs++;
            });
            var dispatcher = new UiDispatcher(() => { });
            ScopeHandle receivers = Scope.Create(() =>
            {
                UiMessage.On<Ping>(_ => first.Set(10));
                UiMessage.On<Ping>(_ => second.Set(20));
            });
            int runsInsideContinuation = -1;
            int drained;
            try
            {
                dispatcher.SynchronizationContext.Post(
                    _ =>
                    {
                        first.Set(1);
                        second.Set(2);
                        runsInsideContinuation = runs;
                    },
                    null
                );
                dispatcher.Post(new Ping());
                drained = dispatcher.Drain(exception => throw exception);
            }
            finally
            {
                Scope.Dispose(receivers);
            }

            Assert.Equal(2, drained);
            Assert.Equal(1, runsInsideContinuation);
            Assert.Equal(3, runs);
        });

    /// <summary>
    /// The reactive API rejects every thread but the UI thread.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal and a computed value that reads it, created on the UI thread, and a computed value that reads no signal and counts
    ///   its runs, never read.
    ///
    /// Steps:
    /// - On the test thread: Get and Set the signal, Get the two computed values, create a signal, an effect, a computed value, and
    ///   run a batch.
    ///
    /// Expected:
    /// - Each throws <see cref="InvalidOperationException"/>, the signal kept its value, and the computed value that reads no signal
    ///   never ran: Get checks the thread itself, before it computes (the override's function of a message dictionary relies on it,
    ///   design §4.11, "オブジェクトの持ち方").
    /// </remarks>
    [Fact]
    public void ReactiveApi_OffTheUiThread_Throws()
    {
        Signal<int> signal = null!;
        Computed<int> computed = null!;
        Computed<int> constant = null!;
        int runs = 0;
        ui.Invoke(() =>
        {
            signal = Signal.Create(1);
            computed = Computed.Create(() => signal.Get() + 1);
            constant = Computed.Create(() => ++runs);
        });

        Assert.Throws<InvalidOperationException>(() => signal.Get());
        Assert.Throws<InvalidOperationException>(() => signal.Set(2));
        Assert.Throws<InvalidOperationException>(() => computed.Get());
        Assert.Throws<InvalidOperationException>(() => constant.Get());
        Assert.Equal(0, runs);
        Assert.Throws<InvalidOperationException>(() => Signal.Create(0));
        Assert.Throws<InvalidOperationException>(() => Computed.Create(() => 0));
        Assert.Throws<InvalidOperationException>(() => Effect.Create(() => { }));
        Assert.Throws<InvalidOperationException>(() => ReactiveRuntime.Batch(() => { }));

        int value = 0;
        ui.Invoke(() => value = signal.Get());
        Assert.Equal(1, value);
    }

    private sealed record Ping : UiMessage;
}
