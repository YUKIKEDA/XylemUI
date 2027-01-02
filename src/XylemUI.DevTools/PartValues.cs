using System.Buffers;
using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The texts the tools' window shows of a part. Its values are the answer of the command <c>tree</c> for the part's number, read back
/// from it, so that the window and the terminal cannot tell different things.
/// </summary>
internal static class PartValues
{
    /// <summary>
    /// Returns the values of a part, one a line, each with the names it is under, how deep it is, its name, and its text; the text of
    /// one that holds others is empty. The line of code that made the part is left out: the window has it at another place.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="node">The part's node, which is alive.</param>
    /// <returns>The lines.</returns>
    public static List<(string Path, int Level, string Name, string Text)> Of(UiWindow window, NodeHandle node)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            new NodeWriter(window, json).Write(node, details: true);
        }

        using var read = JsonDocument.Parse(buffer.WrittenMemory);
        var lines = new List<(string Path, int Level, string Name, string Text)>();
        foreach (JsonProperty value in read.RootElement.EnumerateObject())
        {
            if (value.Name != "madeAt")
            {
                Add(value, string.Empty, 0, lines);
            }
        }

        return lines;
    }

    /// <summary>
    /// Returns the text of a part's row: what it is, its name to assistive technology or its text, and its test ID.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>The text; empty when the node is gone.</returns>
    public static string LabelOf(PartRow row)
    {
        if (!row.IsAlive)
        {
            return string.Empty;
        }

        return row.Parent is null ? LabelOf(row.Window) : LabelOf(row.Window, row.Node);
    }

    /// <summary>
    /// Returns the text of a part that the tree may not show.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="node">The part's node, which is alive.</param>
    /// <returns>The text, as its row would have it.</returns>
    public static string LabelOf(InspectedWindow window, NodeHandle node)
    {
        UiTree tree = window.Core.Tree;
        if (node == window.Core.RootNode)
        {
            return LabelOf(window);
        }

        ref UiNode n = ref tree.Nodes.GetRef(node);
        AccessibilityTree accessibility = window.Core.UiWindow.Accessibility;
        AccessibilityNode? accessible = accessibility.IsActive ? accessibility.Find(node) : null;
        if (accessible is not null && accessibility.IsHidden(accessible))
        {
            accessible = null;
        }

        string kind = accessible is { Role: not (SemanticsRole.None or SemanticsRole.Group) } ? accessible.Role.ToString() : KindOf(n);
        string? name = n.Text is { } leaf ? leaf.Text.ToString() : accessible?.Name;
        string label = n.Parent.IsNone ? "Popup " + kind : kind;
        if (!string.IsNullOrEmpty(name))
        {
            label += " \"" + OneLine(name) + "\"";
        }

        return tree.TestIdOf(node) is { } testId ? label + " #" + OneLine(testId) : label;
    }

    private static string LabelOf(InspectedWindow window) => "Window \"" + OneLine(window.Title) + "\"";

    private static string KindOf(in UiNode node) =>
        node.Text is not null
            ? "Text"
            : node.Layout.Style.Algorithm switch
            {
                LayoutAlgorithm.Flex { Props.Direction: FlexDirection.Column or FlexDirection.ColumnReverse } => "Column",
                LayoutAlgorithm.Flex => "Row",
                LayoutAlgorithm.Grid => "Grid",
                LayoutAlgorithm.Virtual => "Virtual",
                LayoutAlgorithm.Cells => "Cells",
                LayoutAlgorithm.Viewbox => "Viewbox",
                _ => "Box",
            };

    // A row of the tree is one line, whatever the part's text holds; a long text is cut here, since the row shows its start.
    private static string OneLine(string text)
    {
        const int Longest = 200;
        string cut = text.Length > Longest ? string.Concat(text.AsSpan(0, Longest), "…") : text;
        return cut.ReplaceLineEndings(" ");
    }

    private static void Add(JsonProperty value, string above, int level, List<(string Path, int Level, string Name, string Text)> lines)
    {
        string path = above + "/" + value.Name;
        switch (value.Value.ValueKind)
        {
            case JsonValueKind.Object:
                lines.Add((path, level, value.Name, string.Empty));
                foreach (JsonProperty inner in value.Value.EnumerateObject())
                {
                    Add(inner, path, level + 1, lines);
                }

                break;
            case JsonValueKind.Array:
                lines.Add((path, level, value.Name, string.Join(", ", value.Value.EnumerateArray().Select(static item => item.ToString()))));
                break;
            case JsonValueKind.Null:
                lines.Add((path, level, value.Name, "?"));
                break;
            default:
                lines.Add((path, level, value.Name, value.Value.ToString()));
                break;
        }
    }
}
