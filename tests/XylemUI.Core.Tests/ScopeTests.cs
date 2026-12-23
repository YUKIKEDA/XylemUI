namespace XylemUI.Tests;

// The ownership tree (S9, design §2.3): disposal order, exceptions of cleanups, effects as owners, the tracker.
[Collection(UiThreadGroup.Name)]
public sealed class ScopeTests(UiThreadFixture ui)
{
    private static long _sink;

    /// <summary>
    /// Disposing a scope disposes its children first, newest first, each with what it owns, and then runs its own cleanups,
    /// newest first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root scope that registers r1, makes child A (cleanups a1, a2), registers r2, and makes child B (cleanup b1, then a
    ///   grandchild B1 with cleanup b11).
    ///
    /// Steps:
    /// - Dispose the root.
    ///
    /// Expected:
    /// - The cleanups ran in the order b11, b1, a2, a1, r2, r1, and no scope is left alive.
    /// </remarks>
    [Fact]
    public void Dispose_ChildrenLifoThenCleanupsLifo() =>
        ui.Invoke(() =>
        {
            var order = new List<string>();
            int live = Scope.LiveCount;
            ScopeHandle root = Scope.Create(() =>
            {
                Scope.OnCleanup(() => order.Add("r1"));
                _ = Scope.Create(() =>
                {
                    Scope.OnCleanup(() => order.Add("a1"));
                    Scope.OnCleanup(() => order.Add("a2"));
                });
                Scope.OnCleanup(() => order.Add("r2"));
                _ = Scope.Create(() =>
                {
                    Scope.OnCleanup(() => order.Add("b1"));
                    _ = Scope.Create(() => Scope.OnCleanup(() => order.Add("b11")));
                });
            });

            Scope.Dispose(root);

            Assert.Equal(["b11", "b1", "a2", "a1", "r2", "r1"], order);
            Assert.Equal(live, Scope.LiveCount);
            Assert.False(Scope.IsAlive(root));
        });

    /// <summary>
    /// A cleanup that throws does not stop the others: all of them run, and the exceptions come together at the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scope with cleanups c1, c2 (throws "two"), c3 (throws "three"), registered in that order.
    ///
    /// Steps:
    /// - Dispose it.
    ///
    /// Expected:
    /// - <see cref="AggregateException"/> with "three" then "two" (the order they ran); c1 ran; the scope is disposed.
    /// </remarks>
    [Fact]
    public void Dispose_CleanupThrows_RunsTheRestAndAggregates() =>
        ui.Invoke(() =>
        {
            bool c1 = false;
            ScopeHandle scope = Scope.Create(() =>
            {
                Scope.OnCleanup(() => c1 = true);
                Scope.OnCleanup(() => throw new InvalidOperationException("two"));
                Scope.OnCleanup(() => throw new InvalidOperationException("three"));
            });

            AggregateException error = Assert.Throws<AggregateException>(() => Scope.Dispose(scope));

            Assert.Equal(["three", "two"], error.InnerExceptions.Select(e => e.Message));
            Assert.True(c1);
            Assert.False(Scope.IsAlive(scope));
        });

    /// <summary>
    /// An effect owns what it makes while it runs: before it runs again, its cleanups run and its child scopes are disposed.
    /// An effect made inside a scope is disposed with the scope.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal; a scope that makes an effect, which reads the signal, makes a child scope, and registers a cleanup.
    ///
    /// Steps:
    /// - Set the signal; then dispose the scope; then set the signal again.
    ///
    /// Expected:
    /// - After the set: the first run's cleanup ran once and its child scope is disposed; the effect ran twice and has a new
    ///   child scope.
    /// - After the dispose: the second run's cleanup ran and its child is disposed; the last set does not run the effect.
    /// </remarks>
    [Fact]
    public void Effect_OwnsWhatItMakesAndIsDisposedWithItsScope() =>
        ui.Invoke(() =>
        {
            Signal<int> value = Signal.Create(0);
            var children = new List<ScopeHandle>();
            int runs = 0;
            int cleanups = 0;
            ScopeHandle scope = Scope.Create(() =>
                Effect.Create(() =>
                {
                    runs++;
                    _ = value.Get();
                    children.Add(Scope.Create(() => { }));
                    Scope.OnCleanup(() => cleanups++);
                })
            );

            value.Set(1);
            Assert.Equal((2, 1), (runs, cleanups));
            Assert.False(Scope.IsAlive(children[0]));
            Assert.True(Scope.IsAlive(children[1]));

            Scope.Dispose(scope);
            Assert.Equal(2, cleanups);
            Assert.False(Scope.IsAlive(children[1]));

            value.Set(2);
            Assert.Equal(2, runs);
            Assert.Equal(0, value.ObserverCount);
        });

    /// <summary>
    /// An effect made outside any scope belongs to nothing and is stopped by its own Dispose, which disposes what it owns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No current scope. An effect that reads a signal and registers a cleanup.
    ///
    /// Steps:
    /// - Dispose the effect; set the signal.
    ///
    /// Expected:
    /// - The cleanup ran once; the effect ran only once; the signal has no observers; no scope is left alive.
    /// </remarks>
    [Fact]
    public void Effect_OutsideAnyScope_DisposeStopsItAndRunsItsCleanups() =>
        ui.Invoke(() =>
        {
            Signal<int> value = Signal.Create(0);
            int live = Scope.LiveCount;
            int runs = 0;
            int cleanups = 0;
            Effect effect = Effect.Create(() =>
            {
                runs++;
                _ = value.Get();
                Scope.OnCleanup(() => cleanups++);
            });

            effect.Dispose();
            value.Set(1);

            Assert.Equal((1, 1), (runs, cleanups));
            Assert.Equal(0, value.ObserverCount);
            Assert.Equal(live, Scope.LiveCount);
        });

    /// <summary>
    /// When the body of Create throws, the scope is disposed with what it made so far, and the exception goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A body that registers a cleanup, makes a child scope, and throws.
    ///
    /// Steps:
    /// - Call Create with it.
    ///
    /// Expected:
    /// - The body's exception; the cleanup ran; no scope is left alive.
    /// </remarks>
    [Fact]
    public void Create_BodyThrows_DisposesTheScope() =>
        ui.Invoke(() =>
        {
            int live = Scope.LiveCount;
            bool cleaned = false;

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
                Scope.Create(() =>
                {
                    Scope.OnCleanup(() => cleaned = true);
                    _ = Scope.Create(() => { });
                    throw new InvalidOperationException("body");
                })
            );

            Assert.Equal("body", error.Message);
            Assert.True(cleaned);
            Assert.Equal(live, Scope.LiveCount);
        });

    /// <summary>
    /// When the body of Create throws and a cleanup throws too, neither exception is lost: the body's comes first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A body that registers a cleanup that throws "cleanup", then throws "body".
    ///
    /// Steps:
    /// - Call Create with it.
    ///
    /// Expected:
    /// - <see cref="AggregateException"/> with "body", then "cleanup"; no scope is left alive.
    /// </remarks>
    [Fact]
    public void Create_BodyAndCleanupThrow_KeepsTheBodyExceptionFirst() =>
        ui.Invoke(() =>
        {
            int live = Scope.LiveCount;

            AggregateException error = Assert.Throws<AggregateException>(() =>
                Scope.Create(() =>
                {
                    Scope.OnCleanup(() => throw new InvalidOperationException("cleanup"));
                    throw new InvalidOperationException("body");
                })
            );

            Assert.Equal(["body", "cleanup"], error.InnerExceptions.Select(e => e.Message));
            Assert.Equal(live, Scope.LiveCount);
        });

    /// <summary>
    /// Run makes a kept scope current again (what is made after an await belongs to it); after the scope is disposed, Run
    /// does not run the body. Current is the scope of the running Create body, and default outside any scope.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal; a scope whose body keeps Scope.Current.
    ///
    /// Steps:
    /// - Outside it (as code after an await would be), Run the kept scope with a body that makes an effect reading the signal
    ///   and registers a cleanup. Dispose the scope; set the signal; Run the kept scope again.
    ///
    /// Expected:
    /// - Current was the scope inside its body and is default outside; the first Run returns true.
    /// - The dispose ran the cleanup and stopped the effect (the set does not run it); the second Run returns false and does
    ///   not run its body.
    /// </remarks>
    [Fact]
    public void Run_MakesAKeptScopeCurrent_AndSkipsADisposedOne() =>
        ui.Invoke(() =>
        {
            Signal<int> value = Signal.Create(0);
            ScopeHandle kept = default;
            ScopeHandle scope = Scope.Create(() => kept = Scope.Current);
            int runs = 0;
            bool cleaned = false;
            bool late = false;

            Assert.Equal(scope, kept);
            Assert.True(Scope.Current.IsNone);
            Assert.True(Scope.Run(kept, () =>
                {
                    _ = Effect.Create(() =>
                    {
                        runs++;
                        _ = value.Get();
                    });
                    Scope.OnCleanup(() => cleaned = true);
                }));
            Scope.Dispose(scope);
            value.Set(1);

            Assert.True(cleaned);
            Assert.Equal(1, runs);
            Assert.False(Scope.Run(kept, () => late = true));
            Assert.False(late);
        });

    /// <summary>
    /// A scope being disposed takes no new children: what its cleanup makes while it is still the current scope belongs to
    /// nothing, and outlives it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tracker enabled. A scope whose body registers a cleanup that makes a scope (owner "late"), then disposes its own
    ///   scope, so the cleanup runs while that scope is current and being disposed.
    ///
    /// Steps:
    /// - Create it; list the tracked scopes.
    ///
    /// Expected:
    /// - The scope is disposed; the late scope is alive and listed as not owned; disposing it leaves nothing.
    /// </remarks>
    [Fact]
    public void Dispose_CleanupMakesAScope_ItBelongsToNothing() =>
        ui.Invoke(() =>
        {
            ScopeTracker.IsEnabled = true;
            try
            {
                ScopeHandle late = default;
                ScopeHandle scope = Scope.Create(() =>
                {
                    Scope.OnCleanup(() => late = Scope.Create(() => { }, owner: "late"));
                    Scope.Dispose(Scope.Current);
                });
                TrackedScope[] live = List();

                Assert.False(Scope.IsAlive(scope));
                Assert.True(Scope.IsAlive(late));
                Assert.Equal([("late", false)], live.Select(s => (s.Owner, s.IsOwned)));
                Scope.Dispose(late);
                Assert.Empty(List());
            }
            finally
            {
                ScopeTracker.IsEnabled = false;
            }
        });

    /// <summary>
    /// A cleanup that registers another with the scope being disposed is refused: <see cref="Scope.OnCleanup"/> throws, the
    /// exception joins the others of the disposal, and the scope's other cleanups still run (owner's decision, Issue #1166).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scope with two cleanups, "first" and then "late"; "late" registers "never" with the current scope. An effect whose
    ///   cleanup does the same, and which disposes itself when a signal is 1.
    ///
    /// Steps:
    /// - Dispose the scope while it is current (<see cref="Scope.Run"/>). Set the signal to 1.
    ///
    /// Expected:
    /// - The scope's disposal throws an <see cref="AggregateException"/> of one <see cref="InvalidOperationException"/>; "late"
    ///   and "first" ran, newest first, and "never" did not. The effect's cleanup was refused the same way, and the effect is
    ///   gone.
    /// </remarks>
    [Fact]
    public void Dispose_CleanupRegistersWithTheScopeBeingDisposed_IsRefused_AndTheOthersRun() =>
        ui.Invoke(() =>
        {
            var order = new List<string>();
            ScopeHandle scope = Scope.Create(() =>
            {
                Scope.OnCleanup(() => order.Add("first"));
                Scope.OnCleanup(() =>
                {
                    order.Add("late");
                    Scope.OnCleanup(() => order.Add("never"));
                });
            });

            var error = Assert.Throws<AggregateException>(() => Scope.Run(scope, () => Scope.Dispose(scope)));

            Assert.IsType<InvalidOperationException>(Assert.Single(error.InnerExceptions));
            Assert.Equal(["late", "first"], order);
            Assert.False(Scope.IsAlive(scope));

            Exception? refused = null;
            Effect? effect = null;
            Signal<int> trigger = Signal.Create(0);
            effect = Effect.Create(() =>
            {
                Scope.OnCleanup(() => refused = Record.Exception(() => Scope.OnCleanup(() => order.Add("never"))));
                if (trigger.Get() == 1)
                {
                    effect!.Dispose();
                }
            });
            trigger.Set(1);

            Assert.IsType<InvalidOperationException>(refused);
            Assert.Equal(["late", "first"], order);
            Assert.Equal(0, trigger.ObserverCount);
        });

    /// <summary>
    /// Disposing a scope, an effect, or a computed value while a computed value computes throws: a computed value has no side
    /// effects (owner's decision, Issue #1166). What was to be disposed stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A live scope, an effect that counts its runs of a signal, and a computed value of 7. One computed value for each that
    ///   disposes it.
    ///
    /// Steps:
    /// - Read each of the three computed values; set the signal; read the computed value of 7.
    ///
    /// Expected:
    /// - Each read throws <see cref="InvalidOperationException"/>. The scope is alive, the effect ran again (2 runs), and the
    ///   computed value reads 7.
    /// </remarks>
    [Fact]
    public void Dispose_WhileAComputedComputes_Throws_AndKeepsWhatItWasToDispose() =>
        ui.Invoke(() =>
        {
            ScopeHandle scope = Scope.Create(() => { });
            Signal<int> source = Signal.Create(0);
            int runs = 0;
            using Effect effect = Effect.Create(() =>
            {
                _ = source.Get();
                runs++;
            });
            Computed<int> seven = Computed.Create(() => 7);

            Assert.Throws<InvalidOperationException>(() =>
                Computed
                    .Create(() =>
                    {
                        Scope.Dispose(scope);
                        return 0;
                    })
                    .Get()
            );
            Assert.Throws<InvalidOperationException>(() =>
                Computed
                    .Create(() =>
                    {
                        effect.Dispose();
                        return 0;
                    })
                    .Get()
            );
            Assert.Throws<InvalidOperationException>(() =>
                Computed
                    .Create(() =>
                    {
                        seven.Dispose();
                        return 0;
                    })
                    .Get()
            );
            source.Set(1);

            Assert.True(Scope.IsAlive(scope));
            Assert.Equal(2, runs);
            Assert.Equal(7, seven.Get());
            Scope.Dispose(scope);
        });

    /// <summary>
    /// What the runtime disposes itself is not refused: when a computed value an effect reads changes, the effect's run before
    /// is cleared (its scope and cleanup), and a computed value that no one reads any more leaves its sources.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal s = 1; computed values a = s and b = a + 1; an effect that reads b while s is 1 and only s after, and that
    ///   makes a scope with a cleanup on each run.
    ///
    /// Steps:
    /// - Set s to 2.
    ///
    /// Expected:
    /// - No exception; the first run's cleanup ran once; b no longer reads a (a has no observers).
    /// </remarks>
    [Fact]
    public void Dispose_ThatTheRuntimeDoesWhenAComputedChanges_IsNotRefused() =>
        ui.Invoke(() =>
        {
            Signal<int> s = Signal.Create(1);
            Computed<int> a = Computed.Create(s.Get);
            Computed<int> b = Computed.Create(() => a.Get() + 1);
            int cleaned = 0;
            using Effect effect = Effect.Create(() =>
            {
                if (s.Get() == 1)
                {
                    _ = b.Get();
                }

                _ = Scope.Create(() => Scope.OnCleanup(() => cleaned++));
            });

            Exception? error = Record.Exception(() => s.Set(2));

            Assert.Null(error);
            Assert.Equal(1, cleaned);
            Assert.Equal(0, a.ObserverCount);
        });

    /// <summary>
    /// An effect that disposes itself while it runs has no current scope for the rest of that run: a cleanup is refused and
    /// an effect made then belongs to nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tracker enabled. A signal trigger = 0 and an effect that reads it; when it runs with trigger 1, it disposes itself,
    ///   then calls OnCleanup (caught) and makes an inner effect (owner "inner").
    ///
    /// Steps:
    /// - Set trigger to 1 (the second run); list the tracked scopes.
    ///
    /// Expected:
    /// - OnCleanup threw <see cref="InvalidOperationException"/>; the inner effect is live and not owned, and no live scope is
    ///   owned.
    /// </remarks>
    [Fact]
    public void Effect_DisposedWhileItRuns_HasNoCurrentScopeAfter() =>
        ui.Invoke(() =>
        {
            ScopeTracker.IsEnabled = true;
            try
            {
                Exception? refused = null;
                Effect? inner = null;
                Effect? outer = null;
                Signal<int> trigger = Signal.Create(0);
                outer = Effect.Create(() =>
                {
                    if (trigger.Get() == 0)
                    {
                        return;
                    }

                    outer!.Dispose();
                    refused = Record.Exception(() => Scope.OnCleanup(() => { }));
                    inner = Effect.Create(() => { }, owner: "inner");
                });
                trigger.Set(1);
                TrackedScope[] live = List();

                Assert.IsType<InvalidOperationException>(refused);
                Assert.Contains(live, s => s.Owner == "inner" && !s.IsOwned);
                Assert.DoesNotContain(live, s => s.IsOwned);
                inner!.Dispose();
            }
            finally
            {
                ScopeTracker.IsEnabled = false;
            }
        });

    /// <summary>
    /// A cleanup needs a current scope, and a computed value makes no scopes, effects, or cleanups (it has no side effects).
    /// Disposing a scope twice, or a stale handle, does nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No current scope.
    ///
    /// Steps:
    /// - Call OnCleanup; read computed values that call OnCleanup, Scope.Create, and Effect.Create; dispose a scope twice and
    ///   dispose default.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/> from OnCleanup and from each Get; the disposes do nothing.
    /// </remarks>
    [Fact]
    public void Misuse_Throws_AndRepeatedDisposeDoesNothing() =>
        ui.Invoke(() =>
        {
            Assert.Throws<InvalidOperationException>(() => Scope.OnCleanup(() => { }));
            Assert.Throws<InvalidOperationException>(() =>
                Computed
                    .Create(() =>
                    {
                        Scope.OnCleanup(() => { });
                        return 0;
                    })
                    .Get()
            );
            Assert.Throws<InvalidOperationException>(() => Computed.Create(() => Scope.Create(() => { }).IsNone).Get());
            Assert.Throws<InvalidOperationException>(() => Computed.Create(() => Effect.Create(() => { }).SourceCount).Get());

            ScopeHandle scope = Scope.Create(() => { });
            Scope.Dispose(scope);
            Scope.Dispose(scope);
            Scope.Dispose(default);
            Assert.False(Scope.IsAlive(scope));
        });

    /// <summary>
    /// The tracker, while enabled, lists the live scopes and effects with their owners and whether they belong to a scope; a
    /// disposed one leaves the list, and nothing is recorded while it is off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tracker enabled with stack traces.
    ///
    /// Steps:
    /// - Make an effect outside any scope, and a scope (owner "screen") that makes an effect; list; dispose both; list. Then
    ///   disable the tracker, make a scope, and list.
    ///
    /// Expected:
    /// - The first list: the effect (owner: this test's name, IsEffect, not owned), the scope ("screen", not an effect, not
    ///   owned), and its effect (IsEffect, owned), in that order, with stack traces.
    /// - The second and third lists are empty.
    /// </remarks>
    [Fact]
    public void Tracker_ListsLiveScopesAndUnownedEffects() =>
        ui.Invoke(() =>
        {
            ScopeTracker.IsEnabled = true;
            ScopeTracker.CaptureStackTrace = true;
            try
            {
                Effect loose = Effect.Create(() => { });
                ScopeHandle screen = Scope.Create(() => Effect.Create(() => { }), owner: "screen");

                TrackedScope[] live = List();
                loose.Dispose();
                Scope.Dispose(screen);
                TrackedScope[] after = List();
                ScopeTracker.IsEnabled = false;
                ScopeHandle untracked = Scope.Create(() => { });
                TrackedScope[] off = List();
                Scope.Dispose(untracked);

                Assert.Equal(
                    [
                        (nameof(Tracker_ListsLiveScopesAndUnownedEffects), true, false),
                        ("screen", false, false),
                        (nameof(Tracker_ListsLiveScopesAndUnownedEffects), true, true),
                    ],
                    live.Select(s => (s.Owner, s.IsEffect, s.IsOwned))
                );
                Assert.All(live, s => Assert.False(string.IsNullOrEmpty(s.StackTrace)));
                Assert.Empty(after);
                Assert.Empty(off);
            }
            finally
            {
                ScopeTracker.IsEnabled = false;
                ScopeTracker.CaptureStackTrace = false;
            }
        });

    /// <summary>
    /// Creating and disposing scopes in steady state allocates nothing beyond the delegates passed in: with static lambdas,
    /// nothing at all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Static lambdas only. A warm-up of 100 rounds, so that the arenas have grown.
    ///
    /// Steps:
    /// - 1,100 rounds: create a scope that registers two cleanups and makes a child scope with one cleanup, then dispose it.
    ///   Measure the bytes allocated on this thread in the last 1,000.
    ///
    /// Expected:
    /// - 0 bytes; the cleanups ran 3,300 times.
    /// </remarks>
    [Fact]
    public void SteadyState_CreateAndDispose_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                Round();
            }

            long ran = _sink;
            int runs = PerformanceAssert.DoesNotAllocate(1_000, _ => Round());

            // Three a round: the helper runs 100 unmeasured rounds before the 1,000, and a window again when a background GC
            // overlapped it.
            Assert.Equal(ran + (3 * runs), _sink);
        });

    private static void Round()
    {
        ScopeHandle scope = Scope.Create(static () =>
        {
            Scope.OnCleanup(static () => _sink++);
            _ = Scope.Create(static () => Scope.OnCleanup(static () => _sink++));
            Scope.OnCleanup(static () => _sink++);
        });
        Scope.Dispose(scope);
    }

    private static TrackedScope[] List()
    {
        var scopes = new List<TrackedScope>();
        ScopeTracker.ForEachActiveScope(scopes.Add);
        return [.. scopes];
    }
}
