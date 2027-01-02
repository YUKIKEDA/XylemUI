using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// One cleanup of a scope (design §2.3), in a list linked newest first.
/// </summary>
/// <param name="Run">The cleanup, or <see langword="null"/> when it is <see cref="RunOn"/> on a node.</param>
/// <param name="Older">The cleanup registered before this one in the same scope.</param>
internal readonly record struct CleanupEntry(Action? Run, Handle<CleanupEntry> Older)
{
    /// <summary>
    /// Gets the cleanup of a node, a <see langword="static"/> function given the node's tree and the node, so that an element's
    /// node is let go of with no closure made for it (row Q32, Issue #1384); <see langword="null"/> when the entry has <see cref="Run"/>.
    /// </summary>
    public Action<UiTree, NodeHandle>? RunOn { get; init; }

    /// <summary>
    /// Gets the tree of the node of <see cref="RunOn"/>.
    /// </summary>
    public UiTree? Tree { get; init; }

    /// <summary>
    /// Gets the node of <see cref="RunOn"/>.
    /// </summary>
    public NodeHandle Node { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CleanupEntry";
        }

        var text = RecordText.Begin("CleanupEntry");
        return RecordText.End(text, PrintMembers(text));
    }
}
