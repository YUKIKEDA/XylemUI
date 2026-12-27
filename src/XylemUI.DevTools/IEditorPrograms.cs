namespace XylemUI;

/// <summary>
/// The machine's programs, as far as opening a line of code in an editor needs them (design §12.6, "作った場所を押した時"); the tests have
/// their own.
/// </summary>
internal interface IEditorPrograms
{
    /// <summary>
    /// Gets the editor the developer chose, the environment variable <c>XYLEMUI_DEVTOOLS_EDITOR</c>; <see langword="null"/> when it is
    /// not set.
    /// </summary>
    string? Chosen { get; }

    /// <summary>
    /// Returns the full paths of the running programs that have a name.
    /// </summary>
    /// <param name="name">The name, without its folder and its extension.</param>
    /// <returns>The paths.</returns>
    IReadOnlyList<string> Running(string name);

    /// <summary>
    /// Returns whether a file is there.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>Whether it is.</returns>
    bool Exists(string path);

    /// <summary>
    /// Starts a program, with no shell between.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="arguments">The arguments, each as the program is to get it.</param>
    /// <returns>Whether it started.</returns>
    bool Start(string program, IReadOnlyList<string> arguments);
}
