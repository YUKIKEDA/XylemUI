using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// The ownership tree (design §2.3): effects, child scopes, and cleanups made while a scope is current belong to it, and are
/// disposed with it, children first in LIFO order, then its own cleanups in LIFO order.
/// </summary>
/// <remarks>
/// <para>
/// The current scope is implicit: <see cref="Create"/> makes the new scope current while its body runs, and an effect is the
/// current scope while it runs (an effect owns what it makes and disposes it before each new run and when it is disposed).
/// Code outside any scope has no current scope; an effect made there belongs to nothing and is stopped by its own
/// <see cref="Effect.Dispose"/>.
/// </para>
/// <para>
/// A cleanup that throws does not stop the others: every cleanup runs, and the exceptions are thrown together as one
/// <see cref="AggregateException"/> at the end. Scopes live in an arena (design §2.5), so creating and disposing them in steady
/// state allocates nothing beyond the delegates passed in. All members belong to the UI thread.
/// </para>
/// </remarks>
public static class Scope
{
    private static readonly Arena<ScopeData> Scopes = new();

    // The effects held under each paused scope, in the order they were queued (Pause, Resume).
    private static readonly Dictionary<ScopeRef, List<Effect>> Held = [];

    // The scope each placed MovableContent's scope is shown in (SetPlace), and the ones whose effects a pause above their place holds.
    private static readonly Dictionary<ScopeRef, ScopeRef> Places = [];
    private static readonly List<ScopeRef> HeldByPlace = [];
    private static readonly Arena<CleanupEntry> Cleanups = new();

    // The provided values of every scope, linked by index; slot 0 is never used, so that 0 is "none". An index needs no
    // generation: an entry is freed when the scope that provided it is disposed, which is after every scope under it.
    private static ContextEntry[] _contexts = new ContextEntry[16];
    private static int _contextCount = 1;
    private static int _freeContext;

    /// <summary>
    /// Gets the number of paused scopes: 0 keeps the effects' run free of the walk up their scopes.
    /// </summary>
    internal static int PausedCount { get; private set; }

    /// <summary>
    /// Gets the number of live scopes, effects' scopes included.
    /// </summary>
    internal static int LiveCount => Scopes.Count;

    /// <summary>
    /// Gets how many times each of the process's two arenas of scopes has grown (they never shrink), for a measurement that tells
    /// their growth apart from what a window keeps (<c>docs/benchmarks/locale-wrap.md</c>).
    /// </summary>
    internal static (int Scopes, int Cleanups) ArenaGrowths => (Scopes.GrowthCount, Cleanups.GrowthCount);

    /// <summary>
    /// Gets the scope that owns what is made now: the scope whose <see cref="Create"/> body runs, or the running effect's;
    /// <see langword="default"/> outside any scope. It does not flow across an <c>await</c>: keep it before the
    /// <c>await</c> and pass it to <see cref="Run"/> after.
    /// </summary>
    public static ScopeHandle Current => new(CurrentRef);

    /// <summary>
    /// Gets or sets the current scope's handle in the arena (<see cref="Current"/>).
    /// </summary>
    internal static ScopeRef CurrentRef { get; set; }

    /// <summary>
    /// Creates a scope owned by the current one and runs <paramref name="body"/> with it as the current scope. If
    /// <paramref name="body"/> throws, the scope is disposed and the exception goes on; if cleanups also throw, an
    /// <see cref="AggregateException"/> carries the body's exception first, then theirs.
    /// </summary>
    /// <param name="body">The code whose effects, scopes, and cleanups belong to the new scope.</param>
    /// <param name="owner">The name <see cref="ScopeTracker"/> shows for the scope; the caller's name by default.</param>
    /// <returns>The scope. Pass it to <see cref="Dispose"/> to dispose what it owns.</returns>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a computed value is computing (a computed value has no side effects).
    /// </exception>
    [UiThreadOnly]
    public static ScopeHandle Create(Action body, [CallerMemberName] string owner = "")
    {
        ArgumentNullException.ThrowIfNull(body);
        UiThread.VerifyAccess();
        return CreateUnder(CurrentRef, body, owner);
    }

    /// <summary>
    /// Runs <paramref name="body"/> in a new scope under <paramref name="parent"/>, not under the current scope: an app's root,
    /// which has none, and a window's, which belongs to the app wherever the window was opened from (design §6.0.1).
    /// </summary>
    /// <param name="parent">The parent's handle in the arena; none for a scope with no parent.</param>
    /// <param name="body">The code whose effects, scopes, and cleanups belong to the new scope.</param>
    /// <param name="owner">The name <see cref="ScopeTracker"/> shows for the scope.</param>
    /// <returns>The scope.</returns>
    /// <exception cref="InvalidOperationException">A computed value is computing.</exception>
    internal static ScopeHandle CreateUnder(ScopeRef parent, Action body, string owner)
    {
        VerifyNotInComputed();
        ScopeRef scope = Allocate(parent, null, owner);
        ScopeRef previous = CurrentRef;
        CurrentRef = scope;
        try
        {
            body();
        }
        catch (Exception bodyError) when (bodyError is not InvariantViolationException)
        {
            CurrentRef = previous;
            DisposeAfterBodyThrew(scope, bodyError);
            throw;
        }
        finally
        {
            CurrentRef = previous;
        }

        return new ScopeHandle(scope);
    }

    /// <summary>
    /// Runs <paramref name="body"/> with <paramref name="scope"/> as the current scope, so that what it makes belongs to that
    /// scope (SolidJS <c>runWithOwner</c>). A scope disposed meanwhile is normal after an <c>await</c> (the part of the screen
    /// went away): then <paramref name="body"/> does not run.
    /// </summary>
    /// <param name="scope">The scope, from <see cref="Current"/> or <see cref="Create"/>.</param>
    /// <param name="body">The code whose effects, scopes, and cleanups belong to <paramref name="scope"/>.</param>
    /// <returns><see langword="false"/> when <paramref name="scope"/> was disposed and <paramref name="body"/> did not run.</returns>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a computed value is computing (a computed value has no side effects).
    /// </exception>
    [UiThreadOnly]
    public static bool Run(ScopeHandle scope, Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (!TryEnter(scope.Value, out ScopeRef previous))
        {
            return false;
        }

        try
        {
            body();
        }
        finally
        {
            Exit(previous);
        }

        return true;
    }

    /// <summary>
    /// Runs <paramref name="body"/> with no current scope and no running effect: what it makes belongs to nothing here, and what it
    /// reads is tracked by nothing. For an app's callback that no scope owns, and for a window opened inside another one's code
    /// (design §6.0.1).
    /// </summary>
    /// <param name="body">The code.</param>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a computed value is computing.
    /// </exception>
    internal static void RunOutside(Action body)
    {
        UiThread.VerifyAccess();
        VerifyNotInComputed();
        ScopeRef previous = CurrentRef;
        Computation? running = ReactiveRuntime.Current;
        CurrentRef = default;
        ReactiveRuntime.Current = null;
        try
        {
            body();
        }
        finally
        {
            ReactiveRuntime.Current = running;
            CurrentRef = previous;
        }
    }

    /// <summary>
    /// Makes <paramref name="scope"/> the current scope, as <see cref="Run"/> does around its body, for a caller on the frame path
    /// that calls a delegate with arguments a lambda could not capture (an input handler's <c>in</c> event, design §2.13). Pair it
    /// with <see cref="Exit"/> in a <c>finally</c>.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="previous">The scope that was current, for <see cref="Exit"/>.</param>
    /// <returns><see langword="false"/> when <paramref name="scope"/> was disposed; the current scope is then unchanged.</returns>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a computed value is computing.
    /// </exception>
    internal static bool TryEnter(ScopeRef scope, out ScopeRef previous)
    {
        UiThread.VerifyAccess();
        VerifyNotInComputed();
        previous = CurrentRef;
        if (!Scopes.IsAlive(scope) || Scopes.GetRef(scope).Disposing)
        {
            return false;
        }

        CurrentRef = scope;
        return true;
    }

    /// <summary>
    /// Makes <paramref name="previous"/> current again after <see cref="TryEnter"/>.
    /// </summary>
    /// <param name="previous">The scope <see cref="TryEnter"/> gave.</param>
    internal static void Exit(ScopeRef previous) => CurrentRef = previous;

    /// <summary>
    /// Registers a cleanup with the current scope, or with the running effect. It runs when that scope is disposed, or before
    /// the effect runs again.
    /// </summary>
    /// <param name="cleanup">The cleanup. A <see langword="static"/> lambda allocates nothing.</param>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, there is no current scope (also after the running effect disposed itself), the
    /// current scope is being disposed (a cleanup of that scope registers another), or a computed value is computing.
    /// </exception>
    [UiThreadOnly]
    public static void OnCleanup(Action cleanup)
    {
        ArgumentNullException.ThrowIfNull(cleanup);
        Register(new CleanupEntry(cleanup, default));
    }

    /// <summary>
    /// Registers the cleanup of a node with the current scope, or with the running effect, as <see cref="OnCleanup(Action)"/> does:
    /// the function is given the tree and the node, so that a <see langword="static"/> function allocates nothing for the node.
    /// </summary>
    /// <param name="cleanup">The cleanup, a <see langword="static"/> function.</param>
    /// <param name="tree">The node's tree.</param>
    /// <param name="node">The node.</param>
    /// <exception cref="InvalidOperationException">As <see cref="OnCleanup(Action)"/>.</exception>
    internal static void OnCleanup(Action<UiTree, NodeHandle> cleanup, UiTree tree, NodeHandle node) =>
        Register(
            new CleanupEntry(null, default)
            {
                RunOn = cleanup,
                Tree = tree,
                Node = node,
            }
        );

    private static void Register(CleanupEntry cleanup)
    {
        UiThread.VerifyAccess();
        VerifyNotInComputed();
        ScopeRef scope = CurrentRef;
        if (!Scopes.IsAlive(scope))
        {
            ThrowHelper.ThrowNoCurrentScope();
        }

        // Its cleanups are running: one registered now would run in the same pass, and one that registers itself would never end
        // (owner's decision, Issue #1166).
        if (Scopes.GetRef(scope).Disposing)
        {
            ThrowHelper.ThrowCleanupWhileDisposing();
        }

        Handle<CleanupEntry> older = Scopes.GetRef(scope).LastCleanup;
        Handle<CleanupEntry> entry = Cleanups.Allocate(cleanup with { Older = older });
        Scopes.GetRef(scope).LastCleanup = entry;
    }

    /// <summary>
    /// Disposes a scope: its children in LIFO order (each with what it owns), then its cleanups in LIFO order. A scope that
    /// was already disposed is left alone. The disposal is one batch (<see cref="ReactiveRuntime.Batch(Action)"/>): the effects of a
    /// signal that a cleanup sets run after it, and those of the scope never.
    /// </summary>
    /// <param name="scope">The scope, from <see cref="Create"/>.</param>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a computed value is computing (a computed value has no side effects).
    /// </exception>
    /// <exception cref="AggregateException">One or more cleanups threw; every cleanup still ran.</exception>
    [UiThreadOnly]
    public static void Dispose(ScopeHandle scope) => DisposeRef(scope.Value);

    /// <summary>
    /// Disposes the scope with this handle in the arena (<see cref="Dispose(ScopeHandle)"/>).
    /// </summary>
    /// <param name="scope">The scope's handle in the arena.</param>
    internal static void DisposeRef(ScopeRef scope)
    {
        UiThread.VerifyAccess();
        VerifyDisposeNotInComputed();
        if (Scopes.IsAlive(scope))
        {
            DisposeAndThrow(scope);
        }
    }

    /// <summary>
    /// Makes the scope of a new effect, owned by the current scope.
    /// </summary>
    /// <param name="effect">The effect.</param>
    /// <param name="owner">The name <see cref="ScopeTracker"/> shows for the scope.</param>
    /// <returns>The new scope's handle in the arena.</returns>
    internal static ScopeRef AllocateForEffect(Effect effect, string owner) => Allocate(CurrentRef, effect, owner);

    /// <summary>
    /// Disposes what an effect's scope owns, keeping the scope, before the effect runs again.
    /// </summary>
    /// <param name="scope">The effect's scope.</param>
    /// <returns>The exceptions of its cleanups together, or <see langword="null"/> when none threw.</returns>
    internal static AggregateException? ClearForRerun(ScopeRef scope)
    {
        List<Exception>? errors = null;
        ref ScopeData data = ref Scopes.GetRef(scope);
        data.Disposing = true;
        DisposeContents(scope, ref errors);
        Scopes.GetRef(scope).Disposing = false;
        return errors is null ? null : new AggregateException(errors);
    }

    /// <summary>
    /// Disposes an effect's scope when the effect is disposed; the exceptions of its cleanups are thrown together.
    /// </summary>
    /// <param name="scope">The effect's scope.</param>
    internal static void DisposeForEffect(ScopeRef scope)
    {
        if (Scopes.IsAlive(scope))
        {
            DisposeAndThrow(scope);
        }
    }

    /// <summary>
    /// Returns whether a handle points to a live scope.
    /// </summary>
    /// <param name="scope">The scope's handle in the arena.</param>
    /// <returns>Whether the scope is alive.</returns>
    internal static bool IsAlive(ScopeRef scope) => Scopes.IsAlive(scope);

    /// <summary>
    /// Returns the name a live scope was given when it was made, for an <see cref="ErrorReport"/>.
    /// </summary>
    /// <param name="scope">The scope's handle in the arena.</param>
    /// <returns>The name, or <see langword="null"/> when the handle is none or the scope was disposed.</returns>
    internal static string? NameOf(ScopeRef scope) => Scopes.IsAlive(scope) ? Scopes.GetRef(scope).Owner : null;

    /// <summary>
    /// Pauses a scope (design §2.7, a <c>Show</c>'s exit): the effects under it that their sources mark are held, not run, so the
    /// subtree computes nothing while it leaves. Its nodes and their look stay as they are.
    /// </summary>
    /// <param name="scope">The scope.</param>
    internal static void Pause(ScopeHandle scope)
    {
        UiThread.VerifyAccess();
        ref ScopeData data = ref Scopes.GetRef(scope.Value);
        if (!data.Paused)
        {
            data.Paused = true;
            PausedCount++;
        }
    }

    /// <summary>
    /// Resumes a paused scope: the effects held under it run, those whose sources changed while it was paused (design §2.7, "Show
    /// revival semantics").
    /// </summary>
    /// <param name="scope">The scope.</param>
    internal static void Resume(ScopeHandle scope)
    {
        UiThread.VerifyAccess();
        ref ScopeData data = ref Scopes.GetRef(scope.Value);
        if (!data.Paused)
        {
            return;
        }

        data.Paused = false;
        PausedCount--;
        if (Held.Remove(scope.Value, out List<Effect>? held))
        {
            ReactiveRuntime.EnterBatch();
            try
            {
                foreach (Effect effect in held)
                {
                    effect.Release();
                }
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }

        ReleaseHeldByPlace();
    }

    /// <summary>
    /// Takes a scope out of its parent's children, for a <see cref="MovableContent"/> (design §2.7, "移せる中身"): no other scope's
    /// disposal disposes it. It keeps copies of the values it saw provided, and a pause reaches it from its place alone.
    /// </summary>
    /// <param name="scope">A live scope made under the one that made the content, with nothing provided on it.</param>
    internal static void MakeMovable(ScopeHandle scope)
    {
        UiThread.VerifyAccess();
        ScopeRef moved = scope.Value;
        ScopeData data = Scopes.GetRef(moved);
        Unlink(moved, data);
        ref ScopeData made = ref Scopes.GetRef(moved);
        made.Parent = default;
        made.OlderSibling = default;
        made.NewerSibling = default;
        made.Moves = true;
        made.Contexts = 0;

        // The nearest value of each context, the nearest first as in the list: a farther one of the same context is never read.
        var seen = new List<(IContextStore Key, int Slot)>();
        for (int index = data.Contexts; index != 0; index = _contexts[index].Older)
        {
            IContextStore key = _contexts[index].Key;
            if (!seen.Exists(entry => ReferenceEquals(entry.Key, key)))
            {
                seen.Add((key, _contexts[index].Slot));
            }
        }

        for (int i = seen.Count - 1; i >= 0; i--)
        {
            PutContext(moved, seen[i].Key, seen[i].Key.Copy(seen[i].Slot));
        }
    }

    /// <summary>
    /// Says in which scope a movable content's scope is shown now: a pause of that one or of one above it holds the content's effects.
    /// The effects its last place held run, unless the new one holds them too.
    /// </summary>
    /// <param name="scope">The content's scope (<see cref="MakeMovable"/>).</param>
    /// <param name="place">The scope that placed it, or none while it is placed nowhere.</param>
    internal static void SetPlace(ScopeHandle scope, ScopeRef place)
    {
        UiThread.VerifyAccess();
        if (place.IsNone)
        {
            _ = Places.Remove(scope.Value);
        }
        else
        {
            Places[scope.Value] = place;
        }

        ReleaseHeldByPlace();
    }

    /// <summary>
    /// Returns whether a scope is another or under it, through the places of the movable contents on the way.
    /// </summary>
    /// <param name="scope">The scope, or none.</param>
    /// <param name="above">The other.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsWithin(ScopeRef scope, ScopeRef above)
    {
        for (ScopeRef at = scope; !at.IsNone && Scopes.IsAlive(at); at = Above(at))
        {
            if (at == above)
            {
                return true;
            }
        }

        return false;
    }

    // The scope a pause comes from: the parent, or for a movable content the scope that shows it.
    private static ScopeRef Above(ScopeRef scope)
    {
        ref readonly ScopeData data = ref Scopes.GetRef(scope);
        return data.Moves ? Places.GetValueOrDefault(scope) : data.Parent;
    }

    // Queues again what was held under the movable contents for a pause above their places: one that still pauses holds it once more.
    private static void ReleaseHeldByPlace()
    {
        if (HeldByPlace.Count == 0)
        {
            return;
        }

        ScopeRef[] contents = [.. HeldByPlace];
        HeldByPlace.Clear();
        ReactiveRuntime.EnterBatch();
        try
        {
            foreach (ScopeRef content in contents)
            {
                if (Held.Remove(content, out List<Effect>? held))
                {
                    foreach (Effect effect in held)
                    {
                        effect.Release();
                    }
                }
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Holds a queued effect when a scope above it is paused.
    /// </summary>
    /// <param name="scope">The effect's own scope.</param>
    /// <param name="effect">The effect.</param>
    /// <returns><see langword="true"/> when it is held, and is not to run now.</returns>
    internal static bool TryHold(ScopeRef scope, Effect effect)
    {
        // Under a movable content, the content keeps the effect and not the scope that pauses: the content may be placed elsewhere, or
        // that scope disposed, before it resumes (design §2.7, "移せる中身").
        ScopeRef content = default;
        for (ScopeRef at = scope; !at.IsNone && Scopes.IsAlive(at); at = Above(at))
        {
            if (Scopes.GetRef(at).Paused)
            {
                ScopeRef keeper = content.IsNone ? at : content;
                if (!Held.TryGetValue(keeper, out List<Effect>? held))
                {
                    held = [];
                    Held[keeper] = held;
                }

                if (!content.IsNone && !HeldByPlace.Contains(content))
                {
                    HeldByPlace.Add(content);
                }

                held.Add(effect);
                return true;
            }

            if (content.IsNone && Scopes.GetRef(at).Moves)
            {
                content = at;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether a scope is still alive (not disposed).
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>Whether the scope is alive.</returns>
    internal static bool IsAlive(ScopeHandle scope) => Scopes.IsAlive(scope.Value);

    /// <summary>
    /// Returns a copy of a live scope's data, for <see cref="ScopeTracker"/> and tests.
    /// </summary>
    /// <param name="scope">The scope's handle in the arena; the scope is alive.</param>
    /// <returns>The copy.</returns>
    internal static ScopeData Get(ScopeRef scope) => Scopes.GetRef(scope);

    /// <summary>
    /// Makes a scope owned by the current one, without running anything in it.
    /// </summary>
    /// <param name="owner">The name <see cref="ScopeTracker"/> shows for the scope.</param>
    /// <returns>The new scope's handle in the arena.</returns>
    internal static ScopeRef AllocateOwned(string owner)
    {
        UiThread.VerifyAccess();
        VerifyNotInComputed();
        return Allocate(CurrentRef, null, owner);
    }

    /// <summary>
    /// Puts a value of a context key on a scope, in front of the values it reads from above.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <param name="slot">The slot of the value in the key's store.</param>
    internal static void PutContext(ScopeRef scope, IContextStore key, int slot)
    {
        int index = _freeContext;
        if (index != 0)
        {
            _freeContext = _contexts[index].Older;
        }
        else
        {
            if (_contextCount == _contexts.Length)
            {
                Array.Resize(ref _contexts, _contextCount * 2);
            }

            index = _contextCount++;
        }

        ref ScopeData data = ref Scopes.GetRef(scope);
        _contexts[index] = new ContextEntry
        {
            Key = key,
            Slot = slot,
            Older = data.Contexts,
        };
        data.Contexts = index;
    }

    /// <summary>
    /// Finds the nearest value of a context key from the current scope.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="slot">The slot of the value in the key's store.</param>
    /// <param name="absentMeansOutside">
    /// Whether no value means "outside" for this key, a key of the framework's own (a menu's context node): then a lookup in what
    /// belongs to nothing finds no value instead of throwing, since no ancestor's value can be missed.
    /// </param>
    /// <returns>Whether a value is provided.</returns>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread; a computed value is computing; or there is no current scope, also inside an
    /// effect that was made with no current scope.
    /// </exception>
    internal static bool FindContext(IContextStore key, out int slot, bool absentMeansOutside = false)
    {
        UiThread.VerifyAccess();
        if (ReactiveRuntime.Current is { } running && running is not Effect)
        {
            ThrowHelper.ThrowContextInsideComputed();
        }

        ScopeRef scope = CurrentRef;
        if (!Scopes.IsAlive(scope))
        {
            ThrowHelper.ThrowContextWithNoScope();
        }

        ref ScopeData data = ref Scopes.GetRef(scope);
        ContextEntry[] contexts = _contexts;
        for (int index = data.Contexts; index != 0; index = contexts[index].Older)
        {
            if (ReferenceEquals(contexts[index].Key, key))
            {
                slot = contexts[index].Slot;
                return true;
            }
        }

        // A value provided inside what belongs to nothing was found above. Without one, a default would hide a value that an
        // ancestor provided, as it would with no current scope.
        if (data.Unowned && !absentMeansOutside)
        {
            ThrowHelper.ThrowContextWithNoScope();
        }

        slot = 0;
        return false;
    }

    // Frees the values the scope itself provided: the entries in front of the parent's list.
    private static void ReleaseContexts(in ScopeData data)
    {
        int end = Scopes.IsAlive(data.Parent) ? Scopes.GetRef(data.Parent).Contexts : 0;
        int index = data.Contexts;
        while (index != end)
        {
            if (index == 0)
            {
                Invariant.Fail("A scope's provided values do not end at its parent's.");
            }

            ContextEntry released = _contexts[index];
            _contexts[index] = new ContextEntry { Older = _freeContext };
            _freeContext = index;
            released.Key.Release(released.Slot);
            index = released.Older;
        }
    }

    /// <summary>
    /// Disposes a scope whose body threw. If its cleanups throw too, an <see cref="AggregateException"/> carries the body's
    /// exception first, then theirs; otherwise it returns and the caller rethrows.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="bodyError">The exception of the body.</param>
    internal static void DisposeAfterBodyThrew(ScopeRef scope, Exception bodyError)
    {
        List<Exception>? errors = null;
        DisposeInBatch(scope, ref errors);
        if (errors is not null)
        {
            errors.Insert(0, bodyError);
            throw new AggregateException(errors);
        }
    }

    /// <summary>
    /// Throws when a computed value is computing: an app's call to dispose a scope, an effect, or a computed value is a side effect
    /// (owner's decision, Issue #1166). What the runtime disposes itself, before an effect runs again, does not come here.
    /// </summary>
    /// <exception cref="InvalidOperationException">A computed value is computing.</exception>
    internal static void VerifyDisposeNotInComputed()
    {
        if (ReactiveRuntime.Current is { } running && running is not Effect)
        {
            ThrowHelper.ThrowDisposeInsideComputed();
        }
    }

    private static void VerifyNotInComputed()
    {
        if (ReactiveRuntime.Current is { } running && running is not Effect)
        {
            ThrowHelper.ThrowScopeInsideComputed();
        }
    }

    private static ScopeRef Allocate(ScopeRef parent, Effect? effect, string owner)
    {
        // A parent that is gone (an effect that disposed itself while it runs) or being disposed takes no new children: what is
        // made then belongs to nothing. So does an effect made with no current scope. A scope made with no parent is a root (an
        // app's, or that of a window with no app, in a test), which belongs to itself.
        bool unowned = parent.IsNone && effect is not null;
        if (!parent.IsNone && (!Scopes.IsAlive(parent) || Scopes.GetRef(parent).Disposing))
        {
            parent = default;
            unowned = true;
        }

        ScopeRef scope = Scopes.Allocate(
            new ScopeData
            {
                Parent = parent,
                Effect = effect,
                Owner = owner,
                Unowned = unowned,
            }
        );
        if (!parent.IsNone)
        {
            ref readonly ScopeData above = ref Scopes.GetRef(parent);
            ref ScopeData made = ref Scopes.GetRef(scope);
            made.Contexts = above.Contexts;
            made.Unowned = above.Unowned;
            ScopeRef older = Scopes.GetRef(parent).LastChild;
            Scopes.GetRef(scope).OlderSibling = older;
            if (!older.IsNone)
            {
                Scopes.GetRef(older).NewerSibling = scope;
            }

            Scopes.GetRef(parent).LastChild = scope;
        }

        if (ScopeTracker.IsEnabled)
        {
            Scopes.GetRef(scope).TrackerId = ScopeTracker.Add(owner, effect is not null, !parent.IsNone);
        }

        // The key a hot reload finds the scope's signals by (design §2.13); an effect's scope has none. A NativeAOT publish leaves
        // this out (KeptSignals.IsActive is false there).
        if (KeptSignals.IsActive && effect is null)
        {
            HotReloadKeys.Made(scope, parent, owner);
        }

        return scope;
    }

    private static void DisposeAndThrow(ScopeRef scope)
    {
        List<Exception>? errors = null;
        DisposeInBatch(scope, ref errors);
        if (errors is not null)
        {
            throw new AggregateException(errors);
        }
    }

    // As one batch (Issue #2116): a signal that a cleanup sets would otherwise run, at once, an effect of the scope that is not
    // disposed yet, over nodes that are gone.
    private static void DisposeInBatch(ScopeRef scope, ref List<Exception>? errors)
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            DisposeScope(scope, ref errors);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // Children, LIFO; then cleanups, LIFO; then the effect, the link from the parent, and the slot. A cleanup can make scopes and
    // grow the arena, so no ref into it is held across a call out.
    private static void DisposeScope(ScopeRef scope, ref List<Exception>? errors)
    {
        ref ScopeData data = ref Scopes.GetRef(scope);
        if (data.Disposing)
        {
            return;
        }

        data.Disposing = true;
        DisposeContents(scope, ref errors);
        ScopeData final = Scopes.GetRef(scope);
        final.Effect?.StopForDispose();
        ReleaseContexts(final);
        Unlink(scope, final);
        if (final.Paused)
        {
            PausedCount--;
            _ = Held.Remove(scope);
        }

        if (final.Moves)
        {
            _ = Places.Remove(scope);
            _ = Held.Remove(scope);
            _ = HeldByPlace.Remove(scope);
        }

        if (final.TrackerId != 0)
        {
            ScopeTracker.Remove(final.TrackerId);
        }

        if (KeptSignals.IsActive)
        {
            HotReloadKeys.Freed(scope);
        }

        Scopes.Free(scope);
    }

    private static void DisposeContents(ScopeRef scope, ref List<Exception>? errors)
    {
        while (true)
        {
            ScopeRef child = Scopes.GetRef(scope).LastChild;
            if (child.IsNone)
            {
                break;
            }

            DisposeScope(child, ref errors);
        }

        while (true)
        {
            Handle<CleanupEntry> handle = Scopes.GetRef(scope).LastCleanup;
            if (handle.IsNone)
            {
                break;
            }

            CleanupEntry entry = Cleanups.GetRef(handle);
            Scopes.GetRef(scope).LastCleanup = entry.Older;
            Cleanups.Free(handle);
            try
            {
                if (entry.Run is { } run)
                {
                    run();
                }
                else
                {
                    entry.RunOn!(entry.Tree!, entry.Node);
                }
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                (errors ??= []).Add(exception);
            }
        }
    }

    private static void Unlink(ScopeRef scope, in ScopeData data)
    {
        if (!data.OlderSibling.IsNone)
        {
            Scopes.GetRef(data.OlderSibling).NewerSibling = data.NewerSibling;
        }

        if (!data.NewerSibling.IsNone)
        {
            Scopes.GetRef(data.NewerSibling).OlderSibling = data.OlderSibling;
        }
        else if (Scopes.IsAlive(data.Parent) && Scopes.GetRef(data.Parent).LastChild == scope)
        {
            Scopes.GetRef(data.Parent).LastChild = data.OlderSibling;
        }
    }
}
