using System.Globalization;
using System.Text;
using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// Writes results for a person to read (design §12.6). The form may change; a script reads <c>--json</c>.
/// </summary>
internal static class TextFormat
{
    /// <summary>
    /// Returns the list of the apps as a table.
    /// </summary>
    /// <param name="apps">The apps.</param>
    /// <returns>The lines.</returns>
    public static string Of(IReadOnlyList<AppInfo> apps)
    {
        if (apps.Count == 0)
        {
            return "No app takes a connection.";
        }

        string[][] rows =
        [
            ["PROCESS", "APP", "XYLEMUI", "WINDOWS"],
            .. apps.Select(app =>
                new[]
                {
                    app.Process.ToString(CultureInfo.InvariantCulture),
                    OneLine(app.Name),
                    app.Version,
                    string.Join(
                        ", ",
                        app.Windows.Select(window => string.Create(CultureInfo.InvariantCulture, $"{window.Id}: {OneLine(window.Title)}"))
                    ),
                }
            ),
        ];
        int[] widths = [.. Enumerable.Range(0, 3).Select(column => rows.Max(row => row[column].Length))];
        return string.Join(
            Environment.NewLine,
            rows.Select(row => string.Concat(widths.Select((width, column) => row[column].PadRight(width + 2))) + row[3])
        );
    }

    /// <summary>
    /// Returns a command's result as text.
    /// </summary>
    /// <param name="command">The command's name.</param>
    /// <param name="result">Its result, with the picture's file.</param>
    /// <param name="folder">The folder that the paths of the code start from.</param>
    /// <returns>The lines.</returns>
    public static string Of(string command, JsonElement result, string folder) =>
        command switch
        {
            "tree" => Tree(result.GetProperty("nodes"), folder) + StylesFormat.Count(result),
            "find" => Node(result.GetProperty("node"), folder),
            "find_all" or "find_by_role" => List(result.GetProperty("nodes"), folder),
            "click" => Click(result) + Rest(result),
            "press" or "type" => (result.GetProperty("handled").GetBoolean() ? "The app took it." : "Nothing in the app took it.") + Rest(result),
            "screenshot" => result.GetProperty("file").GetString()
                + " ("
                + result.GetProperty("width").GetRawText()
                + " x "
                + result.GetProperty("height").GetRawText()
                + ")"
                + StylesFormat.Count(result),
            "frames" => FramesFormat.Of(result),
            "invalidations" => InvalidationsFormat.Of(result, folder),
            "styles" => StylesFormat.Styles(result),
            "set_style" => StylesFormat.Set(result) + Rest(result),
            "unset_style" => StylesFormat.Unset(result) + Rest(result),
            "style_changes" => StylesFormat.Changes(result, folder),
            _ => result.GetRawText(),
        };

    // Each node one level in from its parent. The first node of the window's tree and of each popup's has no parent in the list.
    private static string Tree(JsonElement nodes, string folder)
    {
        var levels = new Dictionary<string, int>();
        var text = new StringBuilder();
        foreach (JsonElement node in nodes.EnumerateArray())
        {
            int level =
                node.TryGetProperty("parent", out JsonElement parent) && levels.TryGetValue(parent.GetString()!, out int above) ? above + 1 : 0;
            levels[node.GetProperty("id").GetString()!] = level;
            text.Append(' ', level * 2).Append(Node(node, folder)).AppendLine();
            foreach (string group in (ReadOnlySpan<string>)["layout", "look"])
            {
                if (node.TryGetProperty(group, out JsonElement values))
                {
                    text.Append(' ', (level * 2) + 4).Append(group).AppendLine();
                    Values(values, (level * 2) + 6, text);
                }
            }
        }

        return text.ToString().TrimEnd();
    }

    private static string List(JsonElement nodes, string folder) =>
        nodes.GetArrayLength() == 0 ? "No node." : string.Join(Environment.NewLine, nodes.EnumerateArray().Select(node => Node(node, folder)));

    // 42.7 Button "Save" #save text "Save" at 10,20 80 x 32 from Views\Editor.cs:41 Editor.Toolbar
    private static string Node(JsonElement node, string folder)
    {
        var text = new StringBuilder(node.GetProperty("id").GetString());
        if (node.TryGetProperty("role", out JsonElement role))
        {
            text.Append(' ').Append(role.GetString());
        }

        if (node.TryGetProperty("name", out JsonElement name))
        {
            text.Append(" \"").Append(OneLine(name.GetString()!)).Append('"');
        }

        if (node.TryGetProperty("testId", out JsonElement testId))
        {
            text.Append(" #").Append(OneLine(testId.GetString()!));
        }

        if (node.TryGetProperty("text", out JsonElement own))
        {
            text.Append(" text \"").Append(OneLine(own.GetString()!)).Append('"');
        }

        JsonElement box = node.GetProperty("box");
        text.Append(" at ").Append(Number(box.GetProperty("x"))).Append(',').Append(Number(box.GetProperty("y")));
        text.Append(' ').Append(Number(box.GetProperty("width"))).Append(" x ").Append(Number(box.GetProperty("height")));
        text.Append(node.TryGetProperty("hidden", out _) ? " hidden" : string.Empty);
        return text.Append(
                node.TryGetProperty("madeAt", out JsonElement place) ? " from " + InvalidationsFormat.PlaceOf(place, folder) : string.Empty
            )
            .ToString();
    }

    private static string Click(JsonElement result) =>
        (result.TryGetProperty("scrolled", out _) ? "Scrolled, then pressed " : "Pressed ")
        + Number(result.GetProperty("x"))
        + ","
        + Number(result.GetProperty("y"))
        + (result.TryGetProperty("hit", out JsonElement hit) ? ", node " + hit.GetString() : ", where nothing takes the pointer")
        + (result.TryGetProperty("disabled", out _) ? ", which is disabled" : string.Empty)
        + ".";

    private static string Rest(JsonElement result) =>
        result.GetProperty("settled").GetBoolean() ? string.Empty : " The window still draws after 1 second.";

    private static string Number(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number ? value.GetDouble().ToString("0.##", CultureInfo.InvariantCulture) : "?";

    /// <summary>
    /// Returns a text of the app with its line breaks written out: a line of the output is one node, whatever its text holds.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text on one line.</returns>
    public static string OneLine(string value) =>
        value
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\e", "\\e", StringComparison.Ordinal);

    private static void Values(JsonElement group, int indent, StringBuilder text)
    {
        foreach (JsonProperty value in group.EnumerateObject())
        {
            text.Append(' ', indent).Append(value.Name);
            if (value.Value.ValueKind == JsonValueKind.Object)
            {
                text.AppendLine();
                Values(value.Value, indent + 2, text);
            }
            else
            {
                text.Append(": ").Append(OneLine(value.Value.ToString())).AppendLine();
            }
        }
    }
}
