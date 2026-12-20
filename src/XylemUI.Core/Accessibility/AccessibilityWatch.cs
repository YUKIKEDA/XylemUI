namespace XylemUI;

/// <summary>
/// Reads signals for the accessibility tree and marks a node when one of them changes (design §4.4.1, "Relations" and "The nodes of a
/// draw function"): the active descendant's signal, the signals a draw function of nodes reads, and the signal of a node's owner
/// (<see cref="ElementExtensions.AccessibleOwner"/>). It runs only in the accessibility stage, so it reads nothing, and no signal
/// knows of it, while no assistive technology reads the window.
/// </summary>
/// <param name="tree">The tree of the node.</param>
/// <param name="node">The node it marks.</param>
/// <param name="body">What it runs, whose reads it records.</param>
/// <param name="changed">What a change of a signal it reads calls, with the node, in place of the mark of the node's own node;
/// <see langword="null"/> for that mark.</param>
internal sealed class AccessibilityWatch(UiTree tree, NodeHandle node, Action body, Action<NodeHandle>? changed = null) : Computation
{
    /// <inheritdoc />
    private protected override bool IsLive => !IsDisposed;

    /// <summary>
    /// Runs the body and records the signals it reads, in place of those it read before.
    /// </summary>
    internal void Track() => Run();

    /// <summary>
    /// Stops it: it no longer reads its signals, and a change of them marks nothing.
    /// </summary>
    internal void Stop()
    {
        DisposeSources();
        ErrorReporting.Forget(this);
    }

    /// <inheritdoc />
    internal override void MarkDirty()
    {
        if (IsDisposed)
        {
            return;
        }

        if (changed is not null)
        {
            changed(node);
        }
        else
        {
            tree.MarkAccessibilitySelf(node);
        }
    }

    /// <inheritdoc />
    private protected override void Execute()
    {
        body();
        ErrorReporting.Succeeded(ExceptionSource.Paint, this);
    }

    /// <inheritdoc />
    /// <remarks>The body is a draw function's reads (design §4.4.1), so its exception is a paint's.</remarks>
    private protected override void OnException(Exception exception) => ErrorReporting.Report(exception, ExceptionSource.Paint, null, this);
}
