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

    // The windows the running rebuild has made again, those that others own among them.
    private static readonly List<WindowCore> Remade = [];

    // The work the UI thread's queue runs; made once.
    private static readonly SendOrPostCallback Rebuild = static _ => RebuildAll();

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
    /// Notes a window whose root was made again, to lay it out before the rebuild ends.
    /// </summary>
    /// <param name="window">The window's core.</param>
    internal static void Rebuilt(WindowCore window) => Remade.Add(window);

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
        Remade.Clear();
        var saved = new Dictionary<WindowCore, HotReloadPlaces.Saved>(open.Length);
        HotReloadKeys.BeginRebuild();
        try
        {
            // Each window in a batch of its own, with its tree as the current one (WindowCore.RebuildRoot).
            foreach (WindowCore window in open)
            {
                // What is no signal is read at its place before (design §2.13, "フォーカス、キャレット、スクロール"); a window's own windows
                // are made again within it, so theirs is read first too.
                SavePlaces(window, saved);
                _ = window.RebuildRoot();
            }

            // Laid out before the rebuild ends: a virtualized list makes its rows in the layout pass, and they take their signals
            // there (design §2.13, the table of scope keys, "VirtualFor の行").
            WindowCore[] remade = [.. Remade];
            foreach (WindowCore window in remade)
            {
                window.LayOutRebuiltRoot();
            }

            foreach (WindowCore window in remade)
            {
                // A window that opened during the rebuild has no place to take back, and one that closed takes none.
                if (!window.IsClosed && saved.TryGetValue(window, out HotReloadPlaces.Saved? places))
                {
                    window.RestorePlaces(places);
                }
            }
        }
        finally
        {
            Remade.Clear();
            HotReloadKeys.EndRebuild();
            RebuildCount++;
        }
    }

    // Reads what a window and the windows it owns, at any depth, take back after the rebuild.
    private static void SavePlaces(WindowCore window, Dictionary<WindowCore, HotReloadPlaces.Saved> saved)
    {
        saved[window] = window.SavePlaces();
        if (window.Handle is { } handle)
        {
            foreach (WindowHandle owned in handle.Owns)
            {
                SavePlaces(owned.Core, saved);
            }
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
