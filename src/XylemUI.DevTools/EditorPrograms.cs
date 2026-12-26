namespace XylemUI;

/// <summary>
/// The programs of this machine. They are found and started on Windows only: an app has no window on another OS yet (rows P04 and P06).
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
    public IReadOnlyList<string> Running(string name) => OperatingSystem.IsWindows() ? WindowsPrograms.Running(name) : [];

    /// <inheritdoc/>
    public bool Exists(string path) => File.Exists(path);

    /// <inheritdoc/>
    public bool Start(string program, IReadOnlyList<string> arguments) => OperatingSystem.IsWindows() && WindowsPrograms.Start(program, arguments);
}
