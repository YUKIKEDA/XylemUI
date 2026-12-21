using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a progress gives its look (design §13.1, "The status and notification group", "Progress"): the look reads the signals in an
/// effect that has its element drawn again, by a new draw function, to draw a bar or a ring, so that a change makes no element and
/// runs no layout. A signal read inside a draw function is not followed: the element would not be drawn again.
/// </summary>
/// <param name="Value">The value shown, from 0 to 1: the app's, brought to the ends of the range, and 0 for NaN;
/// <see langword="null"/> while the progress is indeterminate.</param>
/// <param name="Phase">Where the indeterminate motion is, from 0 to 1 and again from 0, one round in 3 seconds. It is 0 while there
/// is a value; while the OS asks for less motion it stays where it is: at 0 when the progress became indeterminate then, else where
/// the setting stopped it.</param>
/// <param name="State">The state.</param>
/// <param name="ReduceMotion">Whether the OS asks for less motion, for a look that draws another form of its indeterminate motion then,
/// as Fluent v9's bar and spinner do; the phase stays where it is meanwhile.</param>
public readonly record struct ProgressView(
    IReadOnlySignal<double?> Value,
    IReadOnlySignal<double> Phase,
    IReadOnlySignal<ProgressState> State,
    IReadOnlySignal<bool> ReduceMotion
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ProgressView";
        }

        var text = RecordText.Begin("ProgressView");
        return RecordText.End(text, PrintMembers(text));
    }
}
