using System.Globalization;
using XylemUI.RecordTextSwitches.DevTools;

namespace XylemUI;

/// <summary>
/// A line of the list "Changes" in the tools' window (design §12.6, "画面で値を試す"): a part, a value tried on it, or one that the tools took
/// away by themselves.
/// </summary>
/// <param name="Key">What tells it from the others while the list changes.</param>
/// <param name="Value">The value; for a part, the first one tried on it.</param>
/// <param name="IsPart">Whether it is the line of a part, over those of its values.</param>
/// <param name="Text">What it says.</param>
/// <param name="Code">The code that a value is in the app; empty for a part and for a value that was taken away.</param>
/// <param name="Node">The part, or none when it is not in the tree now.</param>
internal sealed record ToolChange(string Key, TriedValue Value, bool IsPart, string Text, string Code, NodeHandle Node)
{
    /// <summary>
    /// Returns the lines of what is tried now and of what was taken away, in the order of the command <c>style_changes</c>.
    /// </summary>
    /// <param name="tried">The values.</param>
    /// <returns>The lines.</returns>
    public static List<ToolChange> Of(TriedParts tried)
    {
        var lines = new List<ToolChange>();
        foreach (IReadOnlyList<TriedValue> part in tried.ByPart())
        {
            TriedValue first = part[0];
            string key = string.Create(CultureInfo.InvariantCulture, $"{first.Window.Id}/{first.Id}/{(first.ForAll ? "all" : "one")}");
            NodeHandle node = first.Nodes.FirstOrDefault();
            lines.Add(new ToolChange(key, first, IsPart: true, PartOf(first, node), string.Empty, node));
            foreach (TriedValue value in part)
            {
                string name = NameOf(value);
                lines.Add(
                    new ToolChange(
                        key + "/" + name,
                        value,
                        IsPart: false,
                        name + "  " + (value.AppValue() ?? "?") + " → " + value.Text,
                        value.Value.CodeOf(value.Text),
                        node
                    )
                );
            }
        }

        for (int i = 0; i < tried.Dropped.Count; i++)
        {
            DroppedValue dropped = tried.Dropped[i];
            string text = NamedOf(dropped.Value) + ": " + NameOf(dropped.Value) + "  " + dropped.Value.Text + ", taken away: " + ReasonOf(dropped);
            lines.Add(new ToolChange("dropped/" + text, dropped.Value, IsPart: false, text, string.Empty, default));
        }

        // Two that say the same are one line.
        return [.. lines.DistinctBy(static line => line.Key)];
    }

    /// <summary>
    /// Returns the code of what is tried, each part under a comment that tells where it was made.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <returns>The text for the clipboard.</returns>
    public static string CodeOf(IReadOnlyList<ToolChange> lines) =>
        string.Join(
            Environment.NewLine,
            lines
                .Where(static line => line.IsPart || line.Code.Length > 0)
                .Select(static line => line.IsPart ? "// " + (PlaceOf(line.Value) is { } place ? place + "  " : string.Empty) + line.Text : line.Code)
        );

    /// <summary>
    /// Returns the file and the line that made a value's part.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The file without its folders, and the line; <see langword="null"/> when they are not known.</returns>
    public static string? PlaceOf(TriedValue value) =>
        value.Place is { File: { } file } place ? string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(file)}:{place.Line}") : null;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ToolChange";
        }

        var text = RecordText.Begin("ToolChange");
        return RecordText.End(text, PrintMembers(text));
    }

    private static string PartOf(TriedValue value, NodeHandle node)
    {
        string label = !node.IsNone ? PartValues.LabelOf(value.Window, node) : NamedOf(value);
        return !value.ForAll ? label + (node.IsNone ? " (not shown now)" : string.Empty)
            : value.Nodes.Count == 1 ? label + " (all: 1 part)"
            : string.Create(CultureInfo.InvariantCulture, $"{label} (all: {value.Nodes.Count} parts)");
    }

    // A part that is not in the tree, by what is known of it.
    private static string NamedOf(TriedValue value) => value.TestId is { } testId ? "Part #" + testId : "Part " + (PlaceOf(value) ?? value.Id);

    private static string NameOf(TriedValue value) => value.State == PseudoState.None ? value.Value.Name : value.State + " " + value.Value.Name;

    private static string ReasonOf(DroppedValue dropped) =>
        dropped.Reason switch
        {
            DroppedValue.CodeChanged => "the app's code gives another value",
            DroppedValue.ItemGone => "its item is not in the list",
            _ => "the part was not found again",
        };
}
