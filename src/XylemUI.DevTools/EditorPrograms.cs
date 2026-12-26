using System.ComponentModel;
using System.Diagnostics;

namespace XylemUI;

/// <summary>
/// The programs of this machine.
/// </summary>
internal sealed class EditorPrograms : IEditorPrograms
{
    /// <summary>
    /// The environment variable that names the editor.
    /// </summary>
    internal const string Variable = "XYLEMUI_DEVTOOLS_EDITOR";

    /// <inheritdoc/>
    public string? Chosen => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } name ? name : null;

    /// <inheritdoc/>
    public IReadOnlyList<string> Running(string name)
    {
        var paths = new List<string>();
        foreach (Process process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { } path)
                    {
                        paths.Add(path);
                    }
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
                {
                    // It runs with more rights than the app, or has just ended.
                }
            }
        }

        return paths;
    }

    /// <inheritdoc/>
    public bool Exists(string path) => File.Exists(path);

    /// <inheritdoc/>
    public bool Start(string program, IReadOnlyList<string> arguments)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false });
            return process is not null;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
