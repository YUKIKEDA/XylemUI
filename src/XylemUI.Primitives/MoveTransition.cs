using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How the rows of a list box or the tiles of a grid view slide while a drag moves rows (design §13.1, "Reordering", and the owner's
/// decision 12 in Issue #1095): the duration and the curve of the shifts the list writes on them (<see cref="ListBoxOptions{T, TKey}.MoveTransition"/>).
/// </summary>
/// <param name="Duration">The duration of a slide, more than 0.</param>
/// <param name="Curve">The curve of a slide.</param>
public readonly record struct MoveTransition(TimeSpan Duration, Curve Curve)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MoveTransition";
        }

        var text = RecordText.Begin("MoveTransition");
        return RecordText.End(text, PrintMembers(text));
    }
}
