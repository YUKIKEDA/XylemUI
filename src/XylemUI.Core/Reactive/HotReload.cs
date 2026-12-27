using System.Reflection.Metadata;

[assembly: MetadataUpdateHandler(typeof(XylemUI.HotReload))]

namespace XylemUI;

/// <summary>
/// What a hot reload does (design §2.13, "ホットリロード", row H1b): when the runtime has applied an update, every open window is
/// built again from its root on the UI thread, and the signals made where they were made before keep their values
/// (<see cref="HotReloadKeys"/>). The effects and computed values of the old trees are disposed with them and made again from the
/// new code.
/// </summary>
/// <remarks>
/// <para>
/// The runtime calls <see cref="UpdateApplication"/> on the thread that applied the update, through the assembly's
/// <see cref="MetadataUpdateHandlerAttribute"/>; it posts the rebuild to the UI thread's queue. The queue runs it with no batch
/// and outside every computation, where disposing a scope is allowed (Issue #1757).
/// </para>
/// <para>
/// A NativeAOT publish keeps none of it: the trimmer removes the attribute when the runtime cannot apply updates, and the windows
/// are added only while <see cref="KeptSignals.IsActive"/>, which is false there.
/// </para>
/// </remarks>
internal static class HotReload
{
    // The open top-level windows, in the order they opened; the UI thread's. A window that another one owns is made again with it.
    private static readonly List<WindowCore> Windows = [];

    // The new roots the running rebuild has made, each owner before the windows it owns, and what opens windows once it has ended.
    private static readonly List<(WindowCore Window, ScopeHandle Scope, NodeHandle Content, OwnedWindow? Owned)> Made = [];
    private static readonly List<Action> Opening = [];

    // The work the UI thread's queue runs; made once.
    private static readonly SendOrPostCallback Rebuild = static _ => RebuildAll();

    // What the first new root that threw threw, and the name of its scope.
    private static (Exception Exception, string ScopeName)? _failure;

    /// <summary>
    /// Gets the number of rebuilds that ran, for the tests.
    /// </summary>
    internal static int RebuildCount { get; private set; }

    /// <summary>
    /// Adds a top-level window that mounted its root.
    /// </summary>
    /// <param name="window">The window's core.</param>
    internal static void Opened(WindowCore window) => Windows.Add(window);

    /// <summary>
    /// Removes a window that closed.
    /// </summary>
    /// <param name="window">The window's core.</param>
    internal static void Closed(WindowCore window) => _ = Windows.Remove(window);

    /// <summary>
    /// Makes the new root of a window that another one owns, for the element that declares it in its owner's new tree. It is called
    /// in an effect of that tree, whose exceptions go to the app's reports: one of the root's is kept, and fails the rebuild.
    /// </summary>
    /// <param name="window">The window's core.</param>
    /// <param name="owned">The element.</param>
    internal static void MakeOwned(WindowCore window, OwnedWindow owned)
    {
        if (_failure is null)
        {
            Make(window, owned);
        }
    }

    /// <summary>
    /// Runs what opens a window when the rebuild that asks for it has ended.
    /// </summary>
    /// <param name="open">Opens the window; does nothing when the part that asked is gone.</param>
    internal static void AfterRebuild(Action open) => Opening.Add(open);

    /// <summary>
    /// Called by the runtime before <see cref="UpdateApplication"/>: XylemUI keeps nothing by type that an update makes stale.
    /// </summary>
    /// <param name="types">The types the update changed or added; <see langword="null"/> when it does not say.</param>
    internal static void ClearCache(Type[]? types) => _ = types;

    /// <summary>
    /// Called by the runtime after it applied an update, on the thread that applied it: posts the rebuild of every open window to
    /// the UI thread. With no host running, there is no window to rebuild.
    /// </summary>
    /// <param name="types">The types the update changed or added; <see langword="null"/> when it does not say. Every window is
    /// rebuilt whatever they are (design §2.13, question 4).</param>
    internal static void UpdateApplication(Type[]? types)
    {
        _ = types;
        if (UiDispatcher.CurrentOrNull is not UiDispatcher dispatcher)
        {
            return;
        }

        dispatcher.UnbatchedSynchronizationContext.Post(Rebuild, null);
    }

    /// <summary>
    /// Builds every open window again from its root, each in a batch of its own, then lays each out, then drops the signals of the old trees that
    /// no call took. Called on the UI thread, outside every computation and batch: the queue runs it so.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    internal static void RebuildAll()
    {
        UiThread.VerifyAccess();
        if (Windows.Count == 0)
        {
            return;
        }

        // A copy: a root that closes its own window while it is made again changes the list.
        WindowCore[] open = [.. Windows];
        Made.Clear();
        _failure = null;
        HotReloadKeys.BeginRebuild();
        bool aborted = false;
        try
        {
            // Every new root first, each window in a batch of its own with its tree as the current one; the old roots stay until all are
            // made, so that one that throws keeps every window as it was (design §2.13, "作り直しで例外が出た時"). A window that another
            // one owns is made with its owner's root, for the element there that declares it.
            foreach (WindowCore window in open)
            {
                if (window.CanRebuild && _failure is null)
                {
                    Make(window, null);
                }
            }

            if (_failure is { } failure)
            {
                aborted = true;
                HotReloadKeys.AbortRebuild();
                for (int i = Made.Count - 1; i >= 0; i--)
                {
                    Made[i].Window.DropRebuiltRoot(Made[i].Scope);
                }

                ReactiveRuntime.Batch(HotReloadKeys.UndoMoves);

                Opening.Clear();
                ErrorReporting.Report(failure.Exception, ExceptionSource.Build, failure.ScopeName);
                return;
            }

            // What is no signal is read at its place before (design §2.13, "フォーカス、キャレット、スクロール"): once every root was
            // made and none threw, so that a rebuild that throws leaves the presses and the focus as they were, and before the old
            // roots go.
            var saved = new HotReloadPlaces.Saved[Made.Count];
            for (int i = 0; i < saved.Length; i++)
            {
                saved[i] = Made[i].Window.SavePlaces();
                if (!Made[i].Window.IsClosed)
                {
                    Made[i].Window.Tree.PartWatcher?.Rebuilding();
                }
            }

            foreach ((_, _, _, OwnedWindow? owned) in Made)
            {
                owned?.Take();
            }

            // A window goes before its owner, whose old root scope holds the window's old one. A window that is closed here was closed by
            // a new root.
            for (int i = Made.Count - 1; i >= 0; i--)
            {
                (WindowCore window, ScopeHandle scope, NodeHandle content, OwnedWindow? owned) = Made[i];
                if (window.IsClosed)
                {
                    window.DropRebuiltRoot(scope);
                }
                else
                {
                    window.SwapRebuiltRoot(scope, content, owned);
                }
            }

            // Laid out before the rebuild ends: a virtualized list makes its rows in the layout pass, and they take their signals
            // there (design §2.13, the table of scope keys, "VirtualFor の行").
            foreach ((WindowCore window, _, _, OwnedWindow? owned) in Made)
            {
                owned?.FollowSignals();
                if (!window.IsClosed)
                {
                    window.LayOutRebuiltRoot();
                }
            }

            for (int i = 0; i < saved.Length; i++)
            {
                if (!Made[i].Window.IsClosed)
                {
                    Made[i].Window.RestorePlaces(saved[i]);
                    Made[i].Window.Tree.PartWatcher?.Rebuilt();
                }
            }
        }
        finally
        {
            Made.Clear();
            _failure = null;
            if (!aborted)
            {
                HotReloadKeys.EndRebuild();
            }

            RebuildCount++;
        }

        OpenWaiting();
    }

    // Makes a window's new root and lists it before those of the windows it owns, which its batch makes.
    private static void Make(WindowCore window, OwnedWindow? owned)
    {
        int index = Made.Count;
        try
        {
            ScopeHandle scope = window.MakeRebuiltRoot(owned, out NodeHandle content);
            Made.Insert(index, (window, scope, content, owned));
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            _failure ??= (exception, window.ScopeName);
        }
    }

    private static void OpenWaiting()
    {
        if (Opening.Count == 0)
        {
            return;
        }

        Action[] opening = [.. Opening];
        Opening.Clear();
        foreach (Action open in opening)
        {
            open();
        }
    }

    /// <summary>
    /// Forgets the windows, for the tests.
    /// </summary>
    internal static void Clear()
    {
        Windows.Clear();
        Opening.Clear();
        RebuildCount = 0;
    }
}
