using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The state of a stepper's step, which its look shows and assistive technology reads as its description (design §13.1, "The
/// container group", "Stepper"). A step that cannot be chosen is told by <see cref="StepperOptions{T}.IsEnabled"/>, not by a state.
/// </summary>
public enum StepState : byte
{
    /// <summary>
    /// Neither done nor in error.
    /// </summary>
    None,

    /// <summary>
    /// Done.
    /// </summary>
    Completed,

    /// <summary>
    /// In error.
    /// </summary>
    Error,
}

/// <summary>
/// Which way a stepper runs, the state of each step, which steps can be chosen, and whether the steps are taken in order (design
/// §13.1, "The container group", "Stepper").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record StepperOptions<T>
{
    /// <summary>
    /// Gets which way the steps run: <see cref="SemanticsOrientation.Horizontal"/>, the default, moves with the left and the right
    /// arrows and puts the content below the steps; <see cref="SemanticsOrientation.Vertical"/> moves with the up and the down arrows
    /// and puts the content beside them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="SemanticsOrientation.None"/> or no orientation.</exception>
    public SemanticsOrientation Orientation
    {
        get;
        init =>
            field = value is SemanticsOrientation.Vertical or SemanticsOrientation.Horizontal
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "A stepper runs vertically or horizontally.");
    } = SemanticsOrientation.Horizontal;

    /// <summary>
    /// Gets the state of an item's step; <see langword="null"/>, the default, gives every step <see cref="StepState.None"/>.
    /// </summary>
    public Func<T, StepState>? State { get; init; }

    /// <summary>
    /// Gets whether an item's step can be chosen; <see langword="null"/>, the default, lets every step be chosen. A step that cannot
    /// is disabled, and the keys pass over it.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets a value indicating whether the steps are taken in order: <see langword="true"/>, the default, lets the user choose only
    /// the selected step, the steps before it, the step after it, and the steps that are <see cref="StepState.Completed"/>; the
    /// others are disabled until then. It limits what the user chooses, not the key the app writes.
    /// </summary>
    public bool IsLinear { get; init; } = true;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "StepperOptions";
        }

        var text = RecordText.Begin("StepperOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What the function that makes a step's look sees of it (design §13.1, "The container group", "Stepper"; the owner's decision of
/// question 4 on Issue #1089): the item, its place, its state, whether it is selected, and whether it can be chosen. The look is
/// made once for each step, and the signals change it. A selected step also has the pseudo-state <c>Selected</c>.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item, written again when the item of the step's key changes.</param>
/// <param name="Index">The step's place among the steps, from 0; a look that shows a number shows it plus 1.</param>
/// <param name="State">The step's state (<see cref="StepperOptions{T}.State"/>).</param>
/// <param name="IsSelected">Whether the step is selected.</param>
/// <param name="IsEnabled">Whether the step can be chosen: by <see cref="StepperOptions{T}.IsEnabled"/>, and, in a stepper whose
/// steps are taken in order, by whether it can be reached from the selected step.</param>
public readonly record struct StepLook<T>(
    IReadOnlySignal<T> Item,
    IReadOnlySignal<int> Index,
    IReadOnlySignal<StepState> State,
    IReadOnlySignal<bool> IsSelected,
    IReadOnlySignal<bool> IsEnabled
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "StepLook";
        }

        var text = RecordText.Begin("StepLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
