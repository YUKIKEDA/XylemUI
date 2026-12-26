using System.Globalization;

namespace XylemUI;

/// <summary>
/// Opens a line of the app's code in the developer's editor (design §12.6, "作った場所を押した時"): the one that the environment variable
/// names, else one that runs.
/// </summary>
internal static class EditorLauncher
{
    // The editors looked for among the running programs, by the names of their programs.
    private static readonly string[] Known = ["devenv", "Code", "Code - Insiders", "VSCodium", "Cursor", "rider64", "rider"];

    /// <summary>
    /// Opens a file at a line.
    /// </summary>
    /// <param name="programs">The machine's programs.</param>
    /// <param name="file">The file's full path.</param>
    /// <param name="line">The line, from 1.</param>
    /// <returns><see langword="null"/> when an editor was started, else why none was, as a sentence.</returns>
    public static string? Open(IEditorPrograms programs, string file, int line)
    {
        // A build that maps its paths, as CI's do, writes one that no machine has.
        if (!programs.Exists(file))
        {
            return "The file is not on this machine.";
        }

        if (programs.Chosen is { } chosen)
        {
            // Windows runs a batch file by the shell, which would read the characters of the path as its own.
            string extension = Path.GetExtension(chosen.TrimEnd(' ', '.'));
            if (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase))
            {
                return EditorPrograms.Variable + " names a batch file; it takes the editor's .exe.";
            }

            return programs.Start(chosen, Arguments(chosen, file, line)) ? null : "The editor \"" + chosen + "\" did not start.";
        }

        foreach (string name in Known)
        {
            foreach (string path in programs.Running(name))
            {
                if (programs.Start(path, Arguments(path, file, line)))
                {
                    return null;
                }
            }
        }

        return "No editor is running.";
    }

    /// <summary>
    /// Returns what a program takes to open a file at a line; the file alone for a program whose way is not known.
    /// </summary>
    /// <param name="program">The program's name or path.</param>
    /// <param name="file">The file's path.</param>
    /// <param name="line">The line, from 1.</param>
    /// <returns>The arguments.</returns>
    internal static IReadOnlyList<string> Arguments(string program, string file, int line)
    {
        string number = line.ToString(CultureInfo.InvariantCulture);
        return Path.GetFileNameWithoutExtension(program).ToUpperInvariant() switch
        {
            "DEVENV" => ["/Edit", file, "/Command", "Edit.GoTo " + number],
            "CODE" or "CODE - INSIDERS" or "VSCODIUM" or "CURSOR" => ["-r", "-g", file + ":" + number],
            "RIDER" or "RIDER64" => ["--line", number, file],
            _ => [file],
        };
    }
}
