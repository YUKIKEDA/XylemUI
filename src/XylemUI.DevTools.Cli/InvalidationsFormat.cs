using System.Globalization;
using System.Text;
using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// Writes the result of the command <c>invalidations</c> for a person to read (design §12.6).
/// </summary>
internal static class InvalidationsFormat
{
    /// <summary>
    /// Returns the result as text: for each line of the app's code, how much it had drawn again, and a few of the nodes under it.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="folder">The folder that the paths start from.</param>
    /// <returns>The lines.</returns>
    public static string Of(JsonElement result, string folder)
    {
        var text = new StringBuilder();
        foreach (JsonElement reason in result.GetProperty("reasons").EnumerateArray())
        {
            text.Append(reason.TryGetProperty("source", out JsonElement source) ? "(" + source.GetString() + ")" : PlaceOf(reason, folder));
            text.Append(": ").Append(Count(reason, "writes", "write")).Append(", ").Append(Count(reason, "nodes", "node")).Append(" in ");
            text.Append(Count(reason, "frames", "frame")).Append(" (");
            text.AppendJoin(", ", reason.GetProperty("changes").EnumerateObject().Select(change => change.Name + " " + change.Value.GetRawText()));
            text.AppendLine(")");
            foreach (JsonElement node in reason.GetProperty("examples").EnumerateArray())
            {
                text.Append("  ").AppendLine(Example(node));
            }
        }

        if (text.Length == 0)
        {
            text.AppendLine("Nothing was drawn again.");
        }

        if (result.GetProperty("dropped").GetInt64() is > 0 and long dropped)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Only the last changes are here; {dropped} before them were dropped.");
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Returns a line of the app's code: its file from the folder, or with its full path when it is outside, the line, and the method.
    /// </summary>
    /// <param name="place">An object with <c>method</c>, and with <c>file</c> and <c>line</c> when the app has its symbols.</param>
    /// <param name="folder">The folder.</param>
    /// <returns>The text.</returns>
    public static string PlaceOf(JsonElement place, string folder)
    {
        string method = place.GetProperty("method").GetString()!;
        if (!place.TryGetProperty("file", out JsonElement file))
        {
            return method;
        }

        string path = file.GetString()!;
        string relative = Path.GetRelativePath(folder, path);
        bool isInside = relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        return (isInside ? relative : path) + ":" + place.GetProperty("line").GetRawText() + " " + method;
    }

    private static string Count(JsonElement reason, string name, string one)
    {
        string count = reason.GetProperty(name).GetRawText();
        return count + " " + (count == "1" ? one : name);
    }

    // 42.7 #save "Save"
    private static string Example(JsonElement node) =>
        node.GetProperty("id").GetString()
        + (node.TryGetProperty("testId", out JsonElement testId) ? " #" + TextFormat.OneLine(testId.GetString()!) : string.Empty)
        + (node.TryGetProperty("text", out JsonElement text) ? " \"" + TextFormat.OneLine(text.GetString()!) + "\"" : string.Empty);
}
