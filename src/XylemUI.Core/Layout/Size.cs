namespace XylemUI;

/// <summary>
/// A width and a height in logical pixels.
/// </summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct Size(float Width, float Height)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!global::XylemUI.RecordTextSwitches.Core.RecordText.IsEnabled)
        {
            return "Size";
        }

        var text = global::XylemUI.RecordTextSwitches.Core.RecordText.Begin("Size");
        return global::XylemUI.RecordTextSwitches.Core.RecordText.End(text, PrintMembers(text));
    }
}
