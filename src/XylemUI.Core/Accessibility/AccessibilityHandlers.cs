using System.Numerics;

namespace XylemUI;

/// <summary>
/// The handlers of the actions of assistive technology other than a click that a node has (design §4.4.1, "Actions other than a
/// click"): kept for the nodes that have one only, apart from <see cref="UiNode"/>.
/// </summary>
internal sealed class AccessibilityHandlers
{
    /// <summary>
    /// Gets or sets the handler of Increment (<see cref="ElementExtensions.OnIncrement"/>).
    /// </summary>
    public Action? Increment { get; set; }

    /// <summary>
    /// Gets or sets the handler of Decrement (<see cref="ElementExtensions.OnDecrement"/>).
    /// </summary>
    public Action? Decrement { get; set; }

    /// <summary>
    /// Gets or sets the handler of a number set (<see cref="ElementExtensions.OnSetRangeValue"/>).
    /// </summary>
    public Action<double>? SetRangeValue { get; set; }

    /// <summary>
    /// Gets or sets the handler of Expand (<see cref="ElementExtensions.OnExpand"/>).
    /// </summary>
    public Action? Expand { get; set; }

    /// <summary>
    /// Gets or sets the handler of Collapse (<see cref="ElementExtensions.OnCollapse"/>).
    /// </summary>
    public Action? Collapse { get; set; }

    /// <summary>
    /// Gets or sets the handler of ScrollUp (<see cref="ElementExtensions.OnScrollUp"/>).
    /// </summary>
    public Action<SemanticsScrollUnit>? ScrollUp { get; set; }

    /// <summary>
    /// Gets or sets the handler of ScrollDown (<see cref="ElementExtensions.OnScrollDown"/>).
    /// </summary>
    public Action<SemanticsScrollUnit>? ScrollDown { get; set; }

    /// <summary>
    /// Gets or sets the handler of ScrollLeft (<see cref="ElementExtensions.OnScrollLeft"/>).
    /// </summary>
    public Action<SemanticsScrollUnit>? ScrollLeft { get; set; }

    /// <summary>
    /// Gets or sets the handler of ScrollRight (<see cref="ElementExtensions.OnScrollRight"/>).
    /// </summary>
    public Action<SemanticsScrollUnit>? ScrollRight { get; set; }

    /// <summary>
    /// Gets or sets the handler of SetScrollOffset (<see cref="ElementExtensions.OnSetScrollOffset"/>).
    /// </summary>
    public Action<Vector2>? SetScrollOffset { get; set; }

    /// <summary>
    /// Gets a value indicating whether no handler is left.
    /// </summary>
    public bool IsEmpty =>
        Increment is null
        && Decrement is null
        && SetRangeValue is null
        && Expand is null
        && Collapse is null
        && ScrollUp is null
        && ScrollDown is null
        && ScrollLeft is null
        && ScrollRight is null
        && SetScrollOffset is null;

    /// <summary>
    /// Returns the states the handlers give the node's node.
    /// </summary>
    /// <returns>The states.</returns>
    public AccessibilityStates States() =>
        (Increment is null ? AccessibilityStates.None : AccessibilityStates.Increments)
        | (Decrement is null ? AccessibilityStates.None : AccessibilityStates.Decrements)
        | (SetRangeValue is null ? AccessibilityStates.None : AccessibilityStates.SetsRangeValue)
        | (Expand is null && Collapse is null ? AccessibilityStates.None : AccessibilityStates.ExpandsByHandler)
        | (ScrollUp is null ? AccessibilityStates.None : AccessibilityStates.ScrollsUp)
        | (ScrollDown is null ? AccessibilityStates.None : AccessibilityStates.ScrollsDown)
        | (ScrollLeft is null ? AccessibilityStates.None : AccessibilityStates.ScrollsLeft)
        | (ScrollRight is null ? AccessibilityStates.None : AccessibilityStates.ScrollsRight)
        | (SetScrollOffset is null ? AccessibilityStates.None : AccessibilityStates.SetsScrollOffset);
}
