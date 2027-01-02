namespace XylemUI.Primitives.Tests;

/// <summary>
/// The lines of <c>DefaultKeyRows.txt</c>, the default rows without the groups (main's commit f7dc0c88, and the rows added since
/// at their places). The fixture
/// XylemUI.Fixtures.PartGroups links this file.
/// </summary>
internal static class DefaultKeyRows
{
    /// <summary>
    /// Reads the lines from the output folder, with <c>secondary</c> as the key it is on this system: the command key on macOS,
    /// which a keystroke writes as <c>win</c>, and Control elsewhere. The code field's Control+M is Control+Shift+M on macOS, and the
    /// rich text field's Control and the arrows, which move by paragraphs, are Option and the arrows there.
    /// </summary>
    /// <returns>The lines, in the file's order.</returns>
    public static string[] Read()
    {
        string secondary = OperatingSystem.IsMacOS() ? "win-" : "ctrl-";
        return
        [
            .. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "DefaultKeyRows.txt"))
                .Select(row => row.Replace("secondary-", secondary, StringComparison.Ordinal))
                .Select(static row =>
                    OperatingSystem.IsMacOS()
                        ? row.Replace("ctrl-m | TextField && CodeField", "ctrl-shift-m | TextField && CodeField", StringComparison.Ordinal)
                        : row
                )
                .Select(static row =>
                    OperatingSystem.IsMacOS()
                    && row.StartsWith("ctrl-", StringComparison.Ordinal)
                    && row.Contains("Paragraph", StringComparison.Ordinal)
                        ? "alt-" + row["ctrl-".Length..]
                        : row
                ),
        ];
    }
}
