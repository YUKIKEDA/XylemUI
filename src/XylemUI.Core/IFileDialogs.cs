using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// Shows the OS's dialogs that pick files and folders, owned by one window (design §6.0.3, "ファイルのダイアログ"): the window that
/// provides this under <see cref="FileDialogs.Current"/> cannot be used while one of its dialogs is open.
/// </summary>
/// <remarks>
/// A dialog opens on a thread of its own, so the frames of the windows go on while it is open. One window shows one dialog at a
/// time: a dialog asked for while another of the same window is open waits until that one has closed, without stopping the UI
/// thread. Every method returns full paths. When the user closes a dialog, a method that picks one item returns
/// <see langword="null"/> and one that picks several returns an empty list; when the window closes first, they return the same.
/// When the token is cancelled, the task ends with <see cref="OperationCanceledException"/>: at once when it was cancelled before
/// the call, without opening when it is cancelled while the dialog waits for another, and by closing the dialog when it is open.
/// An item the user chose before the dialog saw the cancellation is still returned.
/// </remarks>
public interface IFileDialogs
{
    /// <summary>
    /// Shows the dialog that opens one file.
    /// </summary>
    /// <param name="options">What the dialog shows; the defaults when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Closes the dialog, or keeps it from opening.</param>
    /// <returns>The chosen file's path; <see langword="null"/> when the user or the window closed the dialog.</returns>
    /// <exception cref="ArgumentException">The options are not valid (<see cref="OpenFileOptions"/>).</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<string?> OpenFileAsync(OpenFileOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows the dialog that opens one or more files.
    /// </summary>
    /// <param name="options">What the dialog shows; the defaults when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Closes the dialog, or keeps it from opening.</param>
    /// <returns>The chosen files' paths; an empty list when the user or the window closed the dialog.</returns>
    /// <exception cref="ArgumentException">The options are not valid (<see cref="OpenFileOptions"/>).</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<IReadOnlyList<string>> OpenFilesAsync(OpenFileOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows the dialog that chooses where to save a file. It creates no file.
    /// </summary>
    /// <param name="options">What the dialog shows; the defaults when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Closes the dialog, or keeps it from opening.</param>
    /// <returns>The chosen path; <see langword="null"/> when the user or the window closed the dialog.</returns>
    /// <exception cref="ArgumentException">The options are not valid (<see cref="SaveFileOptions"/>).</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<string?> SaveFileAsync(SaveFileOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows the dialog that picks one folder.
    /// </summary>
    /// <param name="options">What the dialog shows; the defaults when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Closes the dialog, or keeps it from opening.</param>
    /// <returns>The chosen folder's path; <see langword="null"/> when the user or the window closed the dialog.</returns>
    /// <exception cref="ArgumentException">The options are not valid (<see cref="PickFolderOptions"/>).</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<string?> PickFolderAsync(PickFolderOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows the dialog that picks one or more folders.
    /// </summary>
    /// <param name="options">What the dialog shows; the defaults when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Closes the dialog, or keeps it from opening.</param>
    /// <returns>The chosen folders' paths; an empty list when the user or the window closed the dialog.</returns>
    /// <exception cref="ArgumentException">The options are not valid (<see cref="PickFolderOptions"/>).</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<IReadOnlyList<string>> PickFoldersAsync(PickFolderOptions? options = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// The key under which a window provides the file dialogs it owns (design §6.0.3, "持ち主"). A part reads it while it is made, or
/// in a handler before the handler awaits anything.
/// </summary>
public static class FileDialogs
{
    /// <summary>
    /// Gets the key. Every window provides it at its root; it has no default value, so reading it outside a window throws.
    /// </summary>
    public static Context<IFileDialogs> Current { get; } = new();
}

/// <summary>
/// The kind of a file dialog.
/// </summary>
public enum FileDialogKind : byte
{
    /// <summary>Opens one file (<see cref="IFileDialogs.OpenFileAsync"/>).</summary>
    OpenFile,

    /// <summary>Opens one or more files (<see cref="IFileDialogs.OpenFilesAsync"/>).</summary>
    OpenFiles,

    /// <summary>Chooses where to save a file (<see cref="IFileDialogs.SaveFileAsync"/>).</summary>
    SaveFile,

    /// <summary>Picks one folder (<see cref="IFileDialogs.PickFolderAsync"/>).</summary>
    PickFolder,

    /// <summary>Picks one or more folders (<see cref="IFileDialogs.PickFoldersAsync"/>).</summary>
    PickFolders,
}

/// <summary>
/// One entry of a file dialog's list of file types: a name the user reads and the patterns of the files it shows.
/// </summary>
/// <param name="Name">The name, as "Images".</param>
/// <param name="Patterns">The patterns, as <c>*.png</c> and <c>*.jpg</c>; at least one.</param>
public sealed record FileTypeChoice(string Name, IReadOnlyList<string> Patterns)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FileTypeChoice";
        }

        var text = RecordText.Begin("FileTypeChoice");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What a dialog that opens files shows (design §6.0.3, "項目"; the names are those of the Windows App SDK's pickers).
/// </summary>
/// <remarks>
/// The options are not valid when a choice, its name, or one of its patterns is <see langword="null"/>, a choice has no pattern or
/// a pattern is empty, <see cref="InitialFileTypeIndex"/> is not an index of <see cref="FileTypeChoices"/> (0 when there is none),
/// or a folder is not a fully qualified path.
/// </remarks>
public sealed record OpenFileOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "OpenFileOptions";
        }

        var text = RecordText.Begin("OpenFileOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>Gets the dialog's title; the OS's when <see langword="null"/>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the text of the button that picks; the OS's when <see langword="null"/>.</summary>
    public string? CommitButtonText { get; init; }

    /// <summary>Gets the file types the user can choose from; every file when empty.</summary>
    public IReadOnlyList<FileTypeChoice> FileTypeChoices { get; init; } = [];

    /// <summary>Gets the index in <see cref="FileTypeChoices"/> of the type chosen when the dialog opens, from 0.</summary>
    public int InitialFileTypeIndex { get; init; }

    /// <summary>Gets the folder the dialog always opens in.</summary>
    public string? SuggestedFolder { get; init; }

    /// <summary>Gets the folder the dialog opens in when it has no folder used before.</summary>
    public string? SuggestedStartFolder { get; init; }

    /// <summary>Gets the name under which the OS remembers the folder used before and the like, apart from the app's other dialogs.</summary>
    public string? SettingsIdentifier { get; init; }
}

/// <summary>
/// What a dialog that chooses where to save a file shows (design §6.0.3, "項目").
/// </summary>
/// <remarks>
/// The options are not valid in the cases of <see cref="OpenFileOptions"/>, and when <see cref="DefaultFileExtension"/> does not
/// start with a dot or is a dot alone.
/// </remarks>
public sealed record SaveFileOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SaveFileOptions";
        }

        var text = RecordText.Begin("SaveFileOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>Gets the dialog's title; the OS's when <see langword="null"/>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the text of the button that saves; the OS's when <see langword="null"/>.</summary>
    public string? CommitButtonText { get; init; }

    /// <summary>Gets the file types the user can choose from; every file when empty.</summary>
    public IReadOnlyList<FileTypeChoice> FileTypeChoices { get; init; } = [];

    /// <summary>Gets the index in <see cref="FileTypeChoices"/> of the type chosen when the dialog opens, from 0.</summary>
    public int InitialFileTypeIndex { get; init; }

    /// <summary>Gets the folder the dialog always opens in.</summary>
    public string? SuggestedFolder { get; init; }

    /// <summary>Gets the folder the dialog opens in when it has no folder used before.</summary>
    public string? SuggestedStartFolder { get; init; }

    /// <summary>Gets the name under which the OS remembers the folder used before and the like, apart from the app's other dialogs.</summary>
    public string? SettingsIdentifier { get; init; }

    /// <summary>Gets the extension, as <c>.txt</c>, added when the user types a name without one.</summary>
    public string? DefaultFileExtension { get; init; }

    /// <summary>Gets the file name the dialog shows when it opens.</summary>
    public string? SuggestedFileName { get; init; }

    /// <summary>Gets a value indicating whether the dialog asks before it picks a file that exists.</summary>
    public bool ShowOverwritePrompt { get; init; } = true;
}

/// <summary>
/// What a dialog that picks folders shows (design §6.0.3, "項目").
/// </summary>
/// <remarks>The options are not valid when a folder is not a fully qualified path.</remarks>
public sealed record PickFolderOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PickFolderOptions";
        }

        var text = RecordText.Begin("PickFolderOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>Gets the dialog's title; the OS's when <see langword="null"/>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the text of the button that picks; the OS's when <see langword="null"/>.</summary>
    public string? CommitButtonText { get; init; }

    /// <summary>Gets the folder the dialog always opens in.</summary>
    public string? SuggestedFolder { get; init; }

    /// <summary>Gets the folder the dialog opens in when it has no folder used before.</summary>
    public string? SuggestedStartFolder { get; init; }

    /// <summary>Gets the name under which the OS remembers the folder used before and the like, apart from the app's other dialogs.</summary>
    public string? SettingsIdentifier { get; init; }
}
