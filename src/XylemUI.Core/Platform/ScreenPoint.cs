using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A point of the virtual screen, which holds every monitor, in physical pixels (design §6.0.1, "位置の単位"). A place is not given
/// in logical pixels: beside monitors of different scales, one logical place would stand for several.
/// </summary>
/// <param name="X">The column; negative on a monitor to the left of the primary one.</param>
/// <param name="Y">The row; negative on a monitor above the primary one.</param>
public readonly record struct ScreenPoint(int X, int Y)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScreenPoint";
        }

        var text = RecordText.Begin("ScreenPoint");
        return RecordText.End(text, PrintMembers(text));
    }
}
