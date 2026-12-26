using System.Runtime.InteropServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A run of the app's code outside a frame that took longer than the refresh interval.
/// </summary>
/// <param name="Start">When it started, in milliseconds from the start of the records.</param>
/// <param name="Duration">How long it took, in milliseconds.</param>
/// <param name="Kind">What it was.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct WorkRecord(double Start, float Duration, WorkKind Kind)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WorkRecord";
        }

        var text = RecordText.Begin("WorkRecord");
        return RecordText.End(text, PrintMembers(text));
    }
}
