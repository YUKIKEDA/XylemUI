namespace XylemUI;

/// <summary>
/// The data of one scope in the ownership tree (design §2.3, §2.5). It is opaque: code holds a <see cref="Handle{T}"/> to it,
/// returned by <see cref="Scope.Create"/>, and passes it back to <see cref="Scope.Dispose"/>.
/// </summary>
/// <remarks>
/// The children and the cleanups are lists linked through the arenas, newest first, so that walking them from the head is the
/// LIFO order of the disposal contract and creating a scope in steady state allocates nothing (the arena slots are reused).
/// </remarks>
internal struct ScopeData
{
    /// <summary>The owner; <see langword="default"/> for a scope created outside any scope.</summary>
    internal ScopeRef Parent;

    /// <summary>The newest child, the first to be disposed.</summary>
    internal ScopeRef LastChild;

    /// <summary>The next older sibling in the parent's list.</summary>
    internal ScopeRef OlderSibling;

    /// <summary>The next newer sibling in the parent's list, kept so that a child is unlinked in O(1).</summary>
    internal ScopeRef NewerSibling;

    /// <summary>The newest cleanup, the first to run.</summary>
    internal Handle<CleanupEntry> LastCleanup;

    /// <summary>The effect this scope belongs to, disposed with it; <see langword="null"/> for a scope made by <see cref="Scope.Create"/>.</summary>
    internal Effect? Effect;

    /// <summary>
    /// The name given when the scope was made, which <see cref="ScopeTracker"/> shows and an <see cref="ErrorReport"/> carries.
    /// </summary>
    internal string Owner;

    /// <summary>The id in <see cref="ScopeTracker"/>; 0 when the tracker was off when the scope was made.</summary>
    internal int TrackerId;

    /// <summary>
    /// The newest value of a context provided on this scope or above it, as an index into the scopes' list of provided values;
    /// 0 for none. A scope copies its parent's and puts its own values in front (design §2.13).
    /// </summary>
    internal int Contexts;

    /// <summary>Set while the scope disposes its children and cleanups, so that a nested dispose of it does nothing.</summary>
    internal bool Disposing;

    /// <summary>
    /// Whether the scope is paused: the effects under it are held, not run, until it resumes (design §2.7, a <c>Show</c>'s
    /// exit).
    /// </summary>
    internal bool Paused;

    /// <summary>
    /// Whether the scope is that of a <see cref="MovableContent"/> (design §2.7, "移せる中身"): it has no parent, and a pause reaches
    /// it from the place that shows it (<see cref="Scope.SetPlace"/>).
    /// </summary>
    internal bool Moves;

    /// <summary>
    /// Whether the scope belongs to nothing, or hangs under one that does: an effect made with no current scope, or what was
    /// made under a disposed parent. A lookup of a context that finds no value throws there (design §2.13).
    /// </summary>
    internal bool Unowned;
}
