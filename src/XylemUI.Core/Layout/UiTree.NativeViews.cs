using System.Runtime.CompilerServices;

namespace XylemUI;

/// <content>
/// The native views that take the keyboard for their nodes (row NV1, design §5.0.6, "フォーカスとキー"). They are few, and most windows have none:
/// they are kept beside the nodes, which stay as small as they were.
/// </content>
internal sealed partial class UiTree
{
    // Made with the first view. A node that is gone stays until the next change.
    private List<(NodeHandle Node, INativeView View)>? _nativeViews;

    /// <summary>
    /// Gets a value indicating whether a node has a native view that takes the keyboard (<see cref="SetNativeView"/>).
    /// </summary>
    internal bool HasNativeViews
    {
        // Each move of the focus reads it; NativeAOT made it a call.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _nativeViews is { Count: > 0 };
    }

    /// <summary>
    /// Gives a node the native view that takes the keyboard while the node has the focus, or takes it away. The node's draw function shows
    /// the view (<see cref="DrawingContext.NativeView"/>). What made the view takes it away as the node goes.
    /// </summary>
    /// <param name="node">The node, which may be gone when <paramref name="view"/> is <see langword="null"/>.</param>
    /// <param name="view">The view; <see langword="null"/> for none.</param>
    internal void SetNativeView(NodeHandle node, INativeView? view)
    {
        _ = _nativeViews?.RemoveAll(entry => entry.Node == node || !Nodes.IsAlive(entry.Node));
        if (view is not null)
        {
            (_nativeViews ??= []).Add((node, view));
        }

        if (Nodes.IsAlive(node))
        {
            WindowOf(node).Focus.SyncNativeView();
        }
    }

    /// <summary>
    /// Returns the native view a node gives the keyboard to; a disabled node has none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The view; <see langword="null"/> for none.</returns>
    internal INativeView? NativeViewOf(NodeHandle node)
    {
        if (_nativeViews is null || !Nodes.IsAlive(node) || (Nodes.GetRef(node).Pseudo & PseudoState.Disabled) != 0)
        {
            return null;
        }

        foreach ((NodeHandle owner, INativeView view) in _nativeViews)
        {
            if (owner == node)
            {
                return view;
            }
        }

        return null;
    }

    /// <summary>
    /// Tells the native views of a window that the OS's window is about to be destroyed (<see cref="INativeView.WindowClosing"/>, design §5.0.6,
    /// decision 12), and lets them go, so that each is told once. One that throws does not keep it from the others.
    /// </summary>
    /// <param name="window">The window.</param>
    internal void CloseNativeViews(UiWindow window)
    {
        for (int i = 0; i < _nativeViews?.Count; )
        {
            (NodeHandle node, INativeView view) = _nativeViews[i];
            if (!Nodes.IsAlive(node) || WindowOf(node) != window)
            {
                i++;
                continue;
            }

            // From the start again after it: a view that is told may take others away.
            _nativeViews.RemoveAt(i);
            i = 0;
            try
            {
                view.WindowClosing();
            }
            catch (Exception exception)
            {
                ErrorReporting.Report(exception, ExceptionSource.Window);
            }
        }
    }
}
