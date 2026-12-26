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
    // The open windows, in the order they opened; the UI thread's.
    private static readonly List<WindowCore> Windows = [];

    // The work the UI thread's queue runs; made once.
    private static readonly SendOrPostCallback Rebuild = static _ => RebuildAll();

    /// <summary>
    /// Gets the number of rebuilds that ran, for the tests.
    /// </summary>
    internal static int RebuildCount { get; private set; }

    /// <summary>
    /// Adds a window that mounted its root.
    /// </summary>
    /// <param name="window">The window's core.</param>
    internal static void Opened(WindowCore window) => Windows.Add(window);

    /// <summary>
    /// Removes a window that closed.
    /// </summary>
    /// <param name="window">The window's core.</param>
    internal static void Closed(WindowCore window) => _ = Windows.Remove(window);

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
        var made = new List<(WindowCore Window, ScopeHandle Scope, NodeHandle Content)>(open.Length);
        HotReloadKeys.BeginRebuild();
        bool aborted = false;
        try
        {
            // Every new root first, each window in a batch of its own with its tree as the current one; the old roots stay until all are
            // made, so that one that throws keeps every window as it was (design §2.13, "作り直しで例外が出た時").
            WindowCore? making = null;
            try
            {
                foreach (WindowCore window in open)
                {
                    if (window.CanRebuild)
                    {
                        making = window;
                        ScopeHandle scope = window.MakeRebuiltRoot(out NodeHandle content);
                        made.Add((window, scope, content));
                    }
                }
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                aborted = true;
                HotReloadKeys.AbortRebuild();
                foreach ((WindowCore window, ScopeHandle scope, _) in made)
                {
                    window.DropRebuiltRoot(scope);
                }

                ReactiveRuntime.Batch(HotReloadKeys.UndoMoves);

                ErrorReporting.Report(exception, ExceptionSource.Build, making!.ScopeName);
                return;
            }

            // What is no signal is read at its place before (design §2.13, "フォーカス、キャレット、スクロール"): once every root was
            // made and none threw, so that a rebuild that throws leaves the presses and the focus as they were, and before the old
            // roots go.
            var saved = new List<HotReloadPlaces.Saved>(made.Count);
            foreach ((WindowCore window, _, _) in made)
            {
                saved.Add(window.SavePlaces());
                window.Tree.PartWatcher?.Rebuilding();
            }

            foreach ((WindowCore window, ScopeHandle scope, NodeHandle content) in made)
            {
                window.SwapRebuiltRoot(scope, content);
            }

            // Laid out before the rebuild ends: a virtualized list makes its rows in the layout pass, and they take their signals
            // there (design §2.13, the table of scope keys, "VirtualFor の行").
            foreach ((WindowCore window, _, _) in made)
            {
                window.LayOutRebuiltRoot();
            }

            for (int i = 0; i < made.Count; i++)
            {
                made[i].Window.RestorePlaces(saved[i]);
                made[i].Window.Tree.PartWatcher?.Rebuilt();
            }
        }
        finally
        {
            if (!aborted)
            {
                HotReloadKeys.EndRebuild();
            }

            RebuildCount++;
        }
    }

    /// <summary>
    /// Forgets the windows, for the tests.
    /// </summary>
    internal static void Clear()
    {
        Windows.Clear();
        RebuildCount = 0;
    }
}
