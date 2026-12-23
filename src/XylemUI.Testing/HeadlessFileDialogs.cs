namespace XylemUI.Testing;

/// <summary>
/// The file dialogs of the headless app's window (design §6.0.3, "ヘッドレス"): a dialog the app opens through
/// <see cref="FileDialogs.Current"/> is recorded in <see cref="Requests"/>, and its task does not complete until the test answers it
/// with <see cref="HeadlessFileDialogRequest.Choose"/> or <see cref="HeadlessFileDialogRequest.Cancel"/>.
/// </summary>
/// <remarks>
/// The window's queue keeps the rules of the real dialogs: a second dialog of the window is not recorded until the first was
/// answered, and a dialog the app cancels or the window closes leaves <see cref="Requests"/>. A request still unanswered when the app
/// is disposed fails the test (design §12.2, "終わりの検査").
/// </remarks>
public sealed class HeadlessFileDialogs : IFileDialogHost
{
    private readonly List<HeadlessFileDialogRequest> _requests = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessFileDialogs"/> class, for the headless app.
    /// </summary>
    internal HeadlessFileDialogs() { }

    /// <summary>
    /// Gets the dialogs open now, in the order they opened; the window shows one at a time, so there is at most one.
    /// </summary>
    public IReadOnlyList<HeadlessFileDialogRequest> Requests => _requests;

    /// <inheritdoc/>
    Task<string[]?> IFileDialogHost.ShowAsync(FileDialogRequest request, CancellationToken close)
    {
        var open = new HeadlessFileDialogRequest(this, request);
        _requests.Add(open);
        if (close.CanBeCanceled)
        {
            open.Registration = close.Register(static state => ((HeadlessFileDialogRequest)state!).Close(), open);
        }

        return open.Task;
    }

    /// <summary>
    /// Takes an answered or closed dialog out of <see cref="Requests"/>.
    /// </summary>
    /// <param name="request">The dialog.</param>
    internal void Remove(HeadlessFileDialogRequest request) => _requests.Remove(request);
}

/// <summary>
/// A file dialog the app opened in the headless app (<see cref="HeadlessFileDialogs"/>).
/// </summary>
public sealed class HeadlessFileDialogRequest
{
    private readonly HeadlessFileDialogs _owner;
    private readonly TaskCompletionSource<string[]?> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessFileDialogRequest"/> class.
    /// </summary>
    /// <param name="owner">The recorder whose list holds the dialog.</param>
    /// <param name="request">What the window's queue asked for.</param>
    internal HeadlessFileDialogRequest(HeadlessFileDialogs owner, FileDialogRequest request)
    {
        _owner = owner;
        Kind = request.Kind;
        Options = request.Options;
    }

    /// <summary>
    /// Gets the kind of the dialog.
    /// </summary>
    public FileDialogKind Kind { get; }

    /// <summary>
    /// Gets the options the app passed: an <see cref="OpenFileOptions"/>, a <see cref="SaveFileOptions"/>, or a
    /// <see cref="PickFolderOptions"/>, with the defaults when it passed none.
    /// </summary>
    public object Options { get; }

    /// <summary>Gets the task the window's queue awaits: the chosen paths, or <see langword="null"/>.</summary>
    internal Task<string[]?> Task => _done.Task;

    /// <summary>Gets or sets the registration of the token that closes the dialog.</summary>
    internal CancellationTokenRegistration Registration { get; set; }

    /// <summary>
    /// Answers the dialog as the user's choice of <paramref name="paths"/>.
    /// </summary>
    /// <param name="paths">The chosen paths, fully qualified: one for a dialog that picks one item, one or more for the others.</param>
    /// <exception cref="ArgumentException">A path is not fully qualified, or their number does not fit the kind.</exception>
    /// <exception cref="InvalidOperationException">The dialog was answered or closed before.</exception>
    public void Choose(params string[] paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        bool multiple = Kind is FileDialogKind.OpenFiles or FileDialogKind.PickFolders;
        if (paths.Length == 0 || (!multiple && paths.Length != 1))
        {
            throw new ArgumentException("A dialog that picks one item takes one path, and the others one or more.", nameof(paths));
        }

        foreach (string path in paths)
        {
            if (path is null || !Path.IsPathFullyQualified(path))
            {
                throw new ArgumentException("A chosen path is fully qualified.", nameof(paths));
            }
        }

        Answer([.. paths]);
    }

    /// <summary>
    /// Answers the dialog as the user's cancel.
    /// </summary>
    /// <exception cref="InvalidOperationException">The dialog was answered or closed before.</exception>
    public void Cancel() => Answer(null);

    /// <summary>
    /// Closes the dialog without a choice, when the app's token or the window closed it; nothing when it was answered before.
    /// </summary>
    internal void Close()
    {
        if (!_done.Task.IsCompleted)
        {
            Finish(null);
        }
    }

    private void Answer(string[]? paths)
    {
        if (_done.Task.IsCompleted)
        {
            throw new InvalidOperationException("The dialog was answered or closed before.");
        }

        Finish(paths);
    }

    private void Finish(string[]? paths)
    {
        Registration.Dispose();
        _owner.Remove(this);
        _done.SetResult(paths);
    }
}
