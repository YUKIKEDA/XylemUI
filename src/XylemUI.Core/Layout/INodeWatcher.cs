namespace XylemUI;

/// <summary>
/// What a part learns of its node that no event tells it (design §13.1, "The selection group", "Slider"): that a layout pass ran,
/// and that the node's disabled state may have changed.
/// </summary>
internal interface INodeWatcher
{
    /// <summary>
    /// Called after each layout pass, in the batch that writes the scroll ranges and before the draw stage, so that a transform
    /// written from the new boxes is drawn in the same frame.
    /// </summary>
    void AfterLayout();

    /// <summary>
    /// Called after a node of the tree was disabled or enabled (<see cref="UiTree.SetDisabled"/>), once the states of its subtree
    /// are written: the watcher reads its own node's state.
    /// </summary>
    void DisabledChanged();
}
