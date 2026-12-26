using System.Text;
using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// Writes the replies about tried values as text for a terminal (design §12.6, "動いているアプリの値を変えて試す").
/// </summary>
internal static class StylesFormat
{
    // What stands for a value the app does not give.
    private const string None = "none";

    /// <summary>
    /// Returns the text of the values of a node, one a line, with the tried one after the app's.
    /// </summary>
    /// <param name="result">The result of the command <c>styles</c>.</param>
    /// <returns>The text.</returns>
    public static string Styles(JsonElement result) =>
        string.Join(
            Environment.NewLine,
            result
                .GetProperty("values")
                .EnumerateArray()
                .Select(value =>
                    value.GetProperty("name").GetString()
                    + ": "
                    + AppValue(value)
                    + (value.TryGetProperty("tried", out JsonElement tried) ? " -> " + tried.GetString() : string.Empty)
                )
        );

    /// <summary>
    /// Returns the text of what a tried value changed.
    /// </summary>
    /// <param name="result">The result of the command <c>set_style</c>.</param>
    /// <returns>The text.</returns>
    public static string Set(JsonElement result) => AppValue(result) + " -> " + result.GetProperty("tried").GetString() + ".";

    /// <summary>
    /// Returns the text of what was taken away.
    /// </summary>
    /// <param name="result">The result of the command <c>unset_style</c>.</param>
    /// <returns>The text.</returns>
    public static string Unset(JsonElement result) =>
        result.GetProperty("values").GetInt32() switch
        {
            0 => "No such value was tried.",
            1 => "1 value was taken away.",
            int count => count + " values were taken away.",
        };

    /// <summary>
    /// Returns the text of the values that are tried now: a line for each node, with where the code made it, and below it one for each
    /// value, with the call that writes it.
    /// </summary>
    /// <param name="result">The result of the command <c>style_changes</c>.</param>
    /// <param name="folder">The folder that the paths of the files are written from.</param>
    /// <returns>The text.</returns>
    public static string Changes(JsonElement result, string folder)
    {
        var text = new StringBuilder();
        foreach (JsonElement change in result.GetProperty("changes").EnumerateArray())
        {
            if (change.TryGetProperty("madeAt", out JsonElement place))
            {
                text.Append(InvalidationsFormat.PlaceOf(place, folder)).Append("  ");
            }

            text.Append(change.GetProperty("id").GetString());
            if (change.TryGetProperty("testId", out JsonElement testId))
            {
                text.Append(" #").Append(TextFormat.OneLine(testId.GetString()!));
            }

            text.AppendLine();
            foreach (JsonElement value in change.GetProperty("values").EnumerateArray())
            {
                text.Append("  ").Append(value.TryGetProperty("state", out JsonElement state) ? state.GetString() + " " : string.Empty);
                text.Append(value.GetProperty("name").GetString()).Append("  ").Append(AppValue(value));
                text.Append(" -> ").Append(value.GetProperty("tried").GetString()).Append("   ").AppendLine(value.GetProperty("code").GetString());
            }
        }

        return text.Length == 0 ? "No value is tried." : text.ToString().TrimEnd();
    }

    private static string AppValue(JsonElement value) => value.GetProperty("app").GetString() ?? None;
}
