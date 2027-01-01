using System.Globalization;
using System.Text;
using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// Writes the result of the command <c>frames</c> for a person to read (design §12.6), every time in milliseconds.
/// </summary>
internal static class FramesFormat
{
    // The stages as the app names them, and their columns.
    private static readonly (string Name, string Column)[] Stages =
    [
        ("layout", "LAYOUT"),
        ("afterLayout", "AFTER"),
        ("accessibility", "A11Y"),
        ("displayList", "LIST"),
        ("glyphs", "GLYPHS"),
        ("tools", "TOOLS"),
        ("submit", "SUBMIT"),
        ("present", "PRESENT"),
    ];

    private static readonly string[] Marks = ["slow", "notDrawn", "captured", "detailed", "toolsOnly"];

    /// <summary>
    /// Returns the result as text.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The lines.</returns>
    public static string Of(JsonElement result)
    {
        var text = new StringBuilder();
        JsonElement summary = result.GetProperty("summary");
        string interval = result.TryGetProperty("interval", out JsonElement value) ? " (over " + Time(value) + " ms)" : string.Empty;
        text.Append(Count(summary, "frames")).Append(" frames, ").Append(Count(summary, "slow")).Append(" slow").Append(interval);
        text.Append("; not counted: ").Append(Count(summary, "notDrawn")).Append(" drew nothing, ");
        text.Append(Count(summary, "captured")).Append(" with a screenshot, ").Append(Count(summary, "detailed")).Append(" with details, ");
        text.Append(Count(summary, "toolsOnly")).AppendLine(" of the tools alone");
        if (summary.TryGetProperty("total", out _))
        {
            string[] names = ["total", .. Stages.Select(stage => stage.Name), "outside"];
            Table(
                [
                    ["MS", "P50", "P95", "MAX"],
                    .. names.Select(name =>
                    {
                        JsonElement spread = summary.GetProperty(name);
                        return new[] { name, Time(spread.GetProperty("p50")), Time(spread.GetProperty("p95")), Time(spread.GetProperty("max")) };
                    }),
                ],
                text
            );
            text.Append("At most ").Append(Count(summary, "allocated")).AppendLine(" bytes allocated in a frame.");
        }

        List(
            "Frames",
            result.GetProperty("frames"),
            ["FRAME", "START", "TOTAL", .. Stages.Select(stage => stage.Column), "OUTSIDE", "GPU", "BYTES", string.Empty],
            Frame,
            text
        );
        List("Long runs of the app's code outside a frame", result.GetProperty("work"), ["START", "KIND", "MS"], Work, text);
        if (result.TryGetProperty("nodes", out JsonElement nodes))
        {
            List("Nodes", nodes, ["NODE", "SELF", "TOTAL", "COUNT", "MAX", "SHARE", "TEST ID"], Node, text);
        }

        return text.ToString().TrimEnd();
    }

    private static string[] Frame(JsonElement frame) =>
        [
            frame.GetProperty("number").GetRawText(),
            Time(frame.GetProperty("start")),
            Time(frame.GetProperty("total")),
            .. Stages.Select(stage => Time(frame.GetProperty(stage.Name))),
            frame.TryGetProperty("outside", out JsonElement outside)
                ? Time(outside.GetProperty("longest")) + " " + outside.GetProperty("kind").GetString()
                : "-",
            frame.TryGetProperty("gpu", out JsonElement gpu) ? Time(gpu) : "-",
            frame.GetProperty("allocated").GetRawText(),
            string.Join(' ', Marks.Where(mark => frame.TryGetProperty(mark, out _))),
        ];

    private static string[] Work(JsonElement work) =>
        [Time(work.GetProperty("start")), work.GetProperty("kind").GetString()!, Time(work.GetProperty("duration"))];

    private static string[] Node(JsonElement node) =>
        [
            node.GetProperty("id").GetString()!,
            Time(node.GetProperty("self")),
            Time(node.GetProperty("total")),
            node.GetProperty("count").GetRawText(),
            Time(node.GetProperty("max")),
            (node.GetProperty("share").GetDouble() * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%",
            node.TryGetProperty("testId", out JsonElement testId) ? TextFormat.OneLine(testId.GetString()!) : string.Empty,
        ];

    private static void List(string title, JsonElement items, string[] columns, Func<JsonElement, string[]> row, StringBuilder text)
    {
        if (items.GetArrayLength() > 0)
        {
            text.AppendLine().AppendLine(title);
            Table([columns, .. items.EnumerateArray().Select(row)], text);
        }
    }

    // The first and the last column start at the left, the numbers between them end at the right.
    private static void Table(string[][] rows, StringBuilder text)
    {
        int columns = rows[0].Length;
        int[] widths = [.. Enumerable.Range(0, columns).Select(column => rows.Max(row => row[column].Length))];
        foreach (string[] row in rows)
        {
            IEnumerable<string> cells = row.Select(
                (cell, column) => column == 0 || column == columns - 1 ? cell.PadRight(widths[column]) : cell.PadLeft(widths[column])
            );
            text.AppendLine(string.Join("  ", cells).TrimEnd());
        }
    }

    private static string Count(JsonElement summary, string name) => summary.GetProperty(name).GetRawText();

    private static string Time(JsonElement value) => value.GetDouble().ToString("0.00", CultureInfo.InvariantCulture);
}
