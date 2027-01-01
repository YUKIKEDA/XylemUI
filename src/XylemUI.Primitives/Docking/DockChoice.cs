using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The panel a method of <see cref="DockLayout"/> put or selected last, with a number that grows with each choice: a dock tells a new
/// choice of the same panel from the one it has seen.
/// </summary>
/// <param name="Id">The panel.</param>
/// <param name="Number">The number of the choice.</param>
internal readonly record struct DockChoice(string Id, long Number)
{
    private static long _last;

    /// <summary>
    /// Makes a new choice.
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <returns>The choice.</returns>
    public static DockChoice Of(string id) => new(id, Interlocked.Increment(ref _last));

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockChoice";
        }

        var text = RecordText.Begin("DockChoice");
        return RecordText.End(text, PrintMembers(text));
    }
}
