using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// One change of a <see cref="Document"/> (design §13.1, "文書を変える口"): the blocks at the top in <see cref="Index"/> to
/// <see cref="OldEnd"/> before it are the blocks in <see cref="Index"/> to <see cref="NewEnd"/> after it, and the blocks around them
/// are the same.
/// </summary>
/// <param name="Index">The index of the first block at the top that the change replaced.</param>
/// <param name="OldCount">The number of blocks at the top taken out.</param>
/// <param name="NewCount">The number of blocks at the top put in.</param>
public readonly record struct DocumentChange(int Index, int OldCount, int NewCount)
{
    /// <summary>
    /// Gets the end of the blocks taken out, an index in the blocks before the change.
    /// </summary>
    public int OldEnd => Index + OldCount;

    /// <summary>
    /// Gets the end of the blocks put in, an index in the blocks after the change.
    /// </summary>
    public int NewEnd => Index + NewCount;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DocumentChange";
        }

        var text = RecordText.Begin("DocumentChange");
        return RecordText.End(text, PrintMembers(text));
    }
}
