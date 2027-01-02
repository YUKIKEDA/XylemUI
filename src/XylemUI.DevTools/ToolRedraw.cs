using System.Globalization;
using XylemUI.RecordTextSwitches.DevTools;

namespace XylemUI;

/// <summary>
/// An entry of the list "Redraws" in the tools' window (design §12.6, "描き直した理由"): a line of the app's code, or what of XylemUI made the
/// change without one, and the parts it had drawn again.
/// </summary>
/// <param name="Key">What tells it from the others, also from those of an earlier recording.</param>
/// <param name="Place">The line of the app's code; <see langword="null"/> for a change that XylemUI made without one.</param>
/// <param name="Title">The method of the line, or what of XylemUI made the change.</param>
/// <param name="Counts">The numbers of the writes, the parts, the frames, and the changes of each kind.</param>
/// <param name="Examples">Up to three of the parts.</param>
internal sealed record ToolRedraw(string Key, ChangePlace? Place, string Title, string Counts, IReadOnlyList<ToolRedrawExample> Examples)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ToolRedraw";
        }

        var text = RecordText.Begin("ToolRedraw");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns the entries of a recording that ended, in the order of the command <c>invalidations_stop</c>.
    /// </summary>
    /// <param name="recording">The recording.</param>
    /// <param name="serial">The number of the recording.</param>
    /// <returns>The entries.</returns>
    public static List<ToolRedraw> Of(ChangeRecording recording, int serial)
    {
        InspectedWindow window = recording.Window;
        var entries = new List<ToolRedraw>();
        foreach (DevToolsInvalidations.Reason reason in DevToolsInvalidations.ReasonsOf(recording))
        {
            string title = reason.Place is { } place ? place.Method : "From XylemUI: " + reason.Source;
            ToolRedrawExample[] examples =
            [
                .. reason
                    .Examples(window.Core.Tree)
                    .Select(node => new ToolRedrawExample(window, node, PartValues.LabelOf(window, node), Signal.Create(false))),
            ];
            string key = string.Create(CultureInfo.InvariantCulture, $"{serial}/{entries.Count}");
            entries.Add(new ToolRedraw(key, reason.Place, title, CountsOf(reason), examples));
        }

        return entries;
    }

    /// <summary>
    /// Returns the second line of an entry, as <c>12 writes, 30 parts, 8 frames: layout 20, paint 10</c>.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The line.</returns>
    internal static string CountsOf(DevToolsInvalidations.Reason reason)
    {
        string changes = string.Join(
            ", ",
            reason.Changes.Select(static change => string.Create(CultureInfo.InvariantCulture, $"{change.Key} {change.Value}"))
        );
        return Counted(reason.Writes, "write") + ", " + Counted(reason.Nodes.Count, "part") + ", " + Counted(reason.Frames, "frame") + ": " + changes;
    }

    private static string Counted(int count, string name) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {name}{(count == 1 ? string.Empty : "s")}");
}

/// <summary>
/// A part that an entry of the list "Redraws" had drawn again.
/// </summary>
/// <param name="Window">The window of the part.</param>
/// <param name="Node">The part.</param>
/// <param name="Label">Its text, as its row in the tree had it when the recording ended.</param>
/// <param name="IsGone">Whether a press found it gone from the tree.</param>
internal sealed record ToolRedrawExample(InspectedWindow Window, NodeHandle Node, string Label, Signal<bool> IsGone)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ToolRedrawExample";
        }

        var text = RecordText.Begin("ToolRedrawExample");
        return RecordText.End(text, PrintMembers(text));
    }
}
