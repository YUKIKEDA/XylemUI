namespace XylemUI;

/// <summary>
/// What a part learns of its node that no event tells it (design §13.1, "The selection group", "Slider"): that a layout pass ran,
/// and that the node's disabled state may have changed. A node has one watcher at most (<see cref="UiTree.SetNodeWatcher"/>).
/// </summary>
internal interface INodeWatcher
{
    /// <summary>
    /// Called after a frame's layout pass, before the frame's request is cleared and before the draw stage
    /// (<see cref="UiTree.TellWatchersAfterLayout(UiWindow)"/>), so that a transform written from the new boxes is drawn in the same frame and
    /// asks for no frame after it. It writes paint alone: a layout it marks waits for the next frame something else asks for.
    /// </summary>
    void AfterLayout();

    /// <summary>
    /// Called after a node of the tree was disabled or enabled (<see cref="UiTree.SetDisabled"/>), once the states of its subtree
    /// are written: the watcher reads its own node's state.
    /// </summary>
    void DisabledChanged();
}
