using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// One dialog a window's queue gives its host to show: the kind and the options, checked, with the defaults filled in.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Options">The options the app passed, or the defaults of the kind's options type when it passed none.</param>
internal sealed record FileDialogRequest(FileDialogKind Kind, object Options)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FileDialogRequest";
        }

        var text = RecordText.Begin("FileDialogRequest");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>Gets the dialog's title.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the text of the button that picks or saves.</summary>
    public string? CommitButtonText { get; init; }

    /// <summary>Gets the file types; empty for the folders' dialogs.</summary>
    public IReadOnlyList<FileTypeChoice> FileTypeChoices { get; init; } = [];

    /// <summary>Gets the index of the type chosen when the dialog opens.</summary>
    public int InitialFileTypeIndex { get; init; }

    /// <summary>Gets the folder the dialog always opens in.</summary>
    public string? SuggestedFolder { get; init; }

    /// <summary>Gets the folder the dialog opens in when it has no folder used before.</summary>
    public string? SuggestedStartFolder { get; init; }

    /// <summary>Gets the name under which the OS remembers the dialog's state.</summary>
    public string? SettingsIdentifier { get; init; }

    /// <summary>Gets the save dialog's default extension, with its dot.</summary>
    public string? DefaultFileExtension { get; init; }

    /// <summary>Gets the save dialog's file name.</summary>
    public string? SuggestedFileName { get; init; }

    /// <summary>Gets a value indicating whether the save dialog asks before it picks a file that exists.</summary>
    public bool ShowOverwritePrompt { get; init; }

    /// <summary>Gets a value indicating whether the user can pick more than one item.</summary>
    public bool Multiple => Kind is FileDialogKind.OpenFiles or FileDialogKind.PickFolders;
}

/// <summary>
/// Shows one window's file dialogs through its host (design §6.0.3, "ファイルのダイアログ").
/// </summary>
internal interface IFileDialogHost
{
    /// <summary>
    /// Shows one dialog; the queue calls it only when no other dialog of the window is open.
    /// </summary>
    /// <param name="request">The dialog.</param>
    /// <param name="close">Asks the open dialog to close, as the user's cancel does.</param>
    /// <returns>
    /// A task that completes on the UI thread with the chosen paths, or <see langword="null"/> when the dialog was closed without
    /// a choice; it faults with the OS's error when the dialog failed.
    /// </returns>
    [UiThreadOnly]
    Task<string[]?> ShowAsync(FileDialogRequest request, CancellationToken close);
}

/// <summary>
/// A window's file dialogs (design §6.0.3, "ファイルのダイアログ"): it checks the options, shows one dialog at a time and keeps the
/// rest waiting in the order they were asked for, ends a cancelled call with <see cref="OperationCanceledException"/>, and closes
/// the open dialog when the window closes. The window core provides it under <see cref="FileDialogs.Current"/>.
/// </summary>
/// <param name="host">What shows a dialog: the Win32 window's, or the headless app's recorder.</param>
/// <param name="opening">Called before each dialog opens; <see langword="null"/> for nothing.</param>
/// <param name="closed">Called on the UI thread after each dialog closed, or failed; <see langword="null"/> for nothing.</param>
internal sealed class FileDialogQueue(IFileDialogHost host, Action? opening = null, Action? closed = null) : IFileDialogs, IDisposable
{
    private readonly CancellationTokenSource _windowClosed = new();
    private bool _closed;

    // Completes when the last dialog asked for has closed, or has given up its turn after the one before it closed.
    private Task _last = Task.CompletedTask;

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<string?> OpenFileAsync(OpenFileOptions? options = null, CancellationToken cancellationToken = default)
    {
        UiThread.VerifyAccess();
        return One(RunAsync(Request(FileDialogKind.OpenFile, options), cancellationToken));
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<IReadOnlyList<string>> OpenFilesAsync(OpenFileOptions? options = null, CancellationToken cancellationToken = default)
    {
        UiThread.VerifyAccess();
        return Several(RunAsync(Request(FileDialogKind.OpenFiles, options), cancellationToken));
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<string?> SaveFileAsync(SaveFileOptions? options = null, CancellationToken cancellationToken = default)
    {
        UiThread.VerifyAccess();
        return One(RunAsync(Request(options), cancellationToken));
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<string?> PickFolderAsync(PickFolderOptions? options = null, CancellationToken cancellationToken = default)
    {
        UiThread.VerifyAccess();
        return One(RunAsync(Request(FileDialogKind.PickFolder, options), cancellationToken));
    }

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<IReadOnlyList<string>> PickFoldersAsync(PickFolderOptions? options = null, CancellationToken cancellationToken = default)
    {
        UiThread.VerifyAccess();
        return Several(RunAsync(Request(FileDialogKind.PickFolders, options), cancellationToken));
    }

    /// <summary>
    /// Closes the open dialog and keeps the waiting ones from opening, when the window closes: their calls return what a user's
    /// cancel returns (design §6.0.3, "持ち主の窓が閉じる時"). A second call does nothing.
    /// </summary>
    public void WindowClosed()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _windowClosed.Cancel();
        _windowClosed.Dispose();
    }

    /// <summary>
    /// Does what <see cref="WindowClosed"/> does.
    /// </summary>
    public void Dispose() => WindowClosed();

    // The request of a dialog that opens files or picks folders, with the options checked.
    private static FileDialogRequest Request(FileDialogKind kind, OpenFileOptions? options)
    {
        options ??= new OpenFileOptions();
        Check(ChoicesError(options.FileTypeChoices, options.InitialFileTypeIndex), nameof(options));
        Check(FolderError(options.SuggestedFolder) ?? FolderError(options.SuggestedStartFolder), nameof(options));
        return new FileDialogRequest(kind, options)
        {
            Title = options.Title,
            CommitButtonText = options.CommitButtonText,
            FileTypeChoices = options.FileTypeChoices,
            InitialFileTypeIndex = options.InitialFileTypeIndex,
            SuggestedFolder = options.SuggestedFolder,
            SuggestedStartFolder = options.SuggestedStartFolder,
            SettingsIdentifier = options.SettingsIdentifier,
        };
    }

    private static FileDialogRequest Request(SaveFileOptions? options)
    {
        options ??= new SaveFileOptions();
        Check(ChoicesError(options.FileTypeChoices, options.InitialFileTypeIndex), nameof(options));
        Check(FolderError(options.SuggestedFolder) ?? FolderError(options.SuggestedStartFolder), nameof(options));
        if (options.DefaultFileExtension is { } extension && (extension.Length < 2 || extension[0] != '.'))
        {
            throw new ArgumentException("The default file extension starts with a dot and has a character after it.", nameof(options));
        }

        return new FileDialogRequest(FileDialogKind.SaveFile, options)
        {
            Title = options.Title,
            CommitButtonText = options.CommitButtonText,
            FileTypeChoices = options.FileTypeChoices,
            InitialFileTypeIndex = options.InitialFileTypeIndex,
            SuggestedFolder = options.SuggestedFolder,
            SuggestedStartFolder = options.SuggestedStartFolder,
            SettingsIdentifier = options.SettingsIdentifier,
            DefaultFileExtension = options.DefaultFileExtension,
            SuggestedFileName = options.SuggestedFileName,
            ShowOverwritePrompt = options.ShowOverwritePrompt,
        };
    }

    private static FileDialogRequest Request(FileDialogKind kind, PickFolderOptions? options)
    {
        options ??= new PickFolderOptions();
        Check(FolderError(options.SuggestedFolder) ?? FolderError(options.SuggestedStartFolder), nameof(options));
        return new FileDialogRequest(kind, options)
        {
            Title = options.Title,
            CommitButtonText = options.CommitButtonText,
            SuggestedFolder = options.SuggestedFolder,
            SuggestedStartFolder = options.SuggestedStartFolder,
            SettingsIdentifier = options.SettingsIdentifier,
        };
    }

    private static void Check(string? error, string paramName)
    {
        if (error is not null)
        {
            throw new ArgumentException(error, paramName);
        }
    }

    private static string? ChoicesError(IReadOnlyList<FileTypeChoice>? choices, int initial)
    {
        if (choices is null)
        {
            return "The file type choices are a list, empty for every file.";
        }

        foreach (FileTypeChoice? choice in choices)
        {
            if (choice?.Name is null || choice.Patterns is null || choice.Patterns.Count == 0)
            {
                return "Every file type choice has a name and at least one pattern.";
            }

            foreach (string? pattern in choice.Patterns)
            {
                if (string.IsNullOrEmpty(pattern))
                {
                    return "A file type choice's pattern is neither null nor empty.";
                }
            }
        }

        return initial < 0 || initial >= Math.Max(choices.Count, 1)
            ? "The initial file type index is an index of the choices, or 0 when there is none."
            : null;
    }

    private static string? FolderError(string? folder) =>
        folder is not null && (!Path.IsPathFullyQualified(folder) || folder.Contains('\0', StringComparison.Ordinal))
            ? "A suggested folder is a fully qualified path."
            : null;

    // Waits for the window's dialog before it, unless the token is cancelled first, then shows this one (design §6.0.3, "2 つ目" and
    // "取り消し"). A call that gives up its turn hands it on only after the dialog before it closed, so that two never overlap.
    private async Task<string[]?> RunAsync(FileDialogRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task before = _last;
        var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _last = turn.Task;
        bool shown = false;
        try
        {
            if (!before.IsCompleted)
            {
                await before.WaitAsync(cancellationToken);
            }

            if (_closed)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            shown = true;
            using var close = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _windowClosed.Token);
            opening?.Invoke();
            string[]? paths;
            try
            {
                paths = await host.ShowAsync(request, close.Token);
            }
            finally
            {
                closed?.Invoke();
            }

            // A dialog closed by the token ends the call as cancelled; one closed by the window, or chosen from before the dialog saw
            // the token, does not.
            if (paths is null && cancellationToken.IsCancellationRequested && !_closed)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            return paths;
        }
        finally
        {
            if (shown)
            {
                turn.SetResult();
            }
            else
            {
                _ = HandOnAfter(before, turn);
            }
        }
    }

    private static async Task<string?> One(Task<string[]?> dialog) => await dialog is { Length: > 0 } paths ? paths[0] : null;

    private static async Task<IReadOnlyList<string>> Several(Task<string[]?> dialog) => await dialog ?? [];

    private static async Task HandOnAfter(Task before, TaskCompletionSource turn)
    {
        await before;
        turn.SetResult();
    }
}
