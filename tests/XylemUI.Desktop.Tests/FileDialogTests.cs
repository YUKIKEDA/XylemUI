using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The file dialogs of a headless app (row D6, design §6.0.3, "ファイルのダイアログ"): the window's queue, which shows one dialog at a
// time and ends a cancelled call with OperationCanceledException, in front of the headless recorder, which the test answers.
public sealed class FileDialogTests
{
    private const string Report = @"C:\Users\me\Documents\report.txt";
    private const string Notes = @"C:\Users\me\Documents\notes.txt";

    /// <summary>
    /// The app reads the window's dialogs from the tree and opens a file: the dialog is recorded with its kind and the options the
    /// app passed, its task waits for the test's answer, and the answer is what the task returns (design §6.0.3, "持ち主",
    /// "結果", and "ヘッドレス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose root reads <see cref="FileDialogs.Current"/>.
    ///
    /// Steps:
    /// - Open a file with options that have a title; then choose <see cref="Report"/> and pump.
    /// - Pick folders with no options; then choose two paths and pump.
    ///
    /// Expected:
    /// - Before the answer, one request is recorded, of the kind <see cref="FileDialogKind.OpenFile"/> with the same options, and the
    ///   task has not completed.
    /// - The first task returns <see cref="Report"/>; the second the two paths, its request had default options; no request is left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DialogFromTheTree_WaitsForTheAnswer_AndReturnsIt()
    {
        IFileDialogs? dialogs = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            dialogs = FileDialogs.Current.Use();
            return Box();
        });

        var options = new OpenFileOptions { Title = "Open" };
        Task<string?> opened = dialogs!.OpenFileAsync(options);
        HeadlessFileDialogRequest request = Assert.Single(app.FileDialogs.Requests);
        Assert.Equal(FileDialogKind.OpenFile, request.Kind);
        Assert.Same(options, request.Options);
        Assert.False(opened.IsCompleted);
        request.Choose(Report);
        _ = app.PumpAndSettle();
        Assert.Equal(Report, await opened);

        Task<IReadOnlyList<string>> folders = dialogs.PickFoldersAsync();
        request = Assert.Single(app.FileDialogs.Requests);
        Assert.Equal(FileDialogKind.PickFolders, request.Kind);
        Assert.Equal(new PickFolderOptions(), request.Options);
        request.Choose(@"C:\a", @"C:\b");
        _ = app.PumpAndSettle();
        Assert.Equal([@"C:\a", @"C:\b"], await folders);
        Assert.Empty(app.FileDialogs.Requests);
    }

    /// <summary>
    /// A dialog the user closes returns <see langword="null"/> from a method that picks one item and an empty list from one that
    /// picks several (design §6.0.3, "結果", decided in question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Save a file, open files, and pick a folder, cancelling each dialog in turn and pumping.
    ///
    /// Expected:
    /// - The save and the folder return null; the files an empty list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DialogTheUserCloses_ReturnsNullOrAnEmptyList()
    {
        IFileDialogs? dialogs = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            dialogs = FileDialogs.Current.Use();
            return Box();
        });

        Task<string?> saved = dialogs!.SaveFileAsync();
        Assert.Single(app.FileDialogs.Requests).Cancel();
        _ = app.PumpAndSettle();
        Task<IReadOnlyList<string>> files = dialogs.OpenFilesAsync();
        Assert.Single(app.FileDialogs.Requests).Cancel();
        _ = app.PumpAndSettle();
        Task<string?> folder = dialogs.PickFolderAsync();
        Assert.Single(app.FileDialogs.Requests).Cancel();
        _ = app.PumpAndSettle();

        Assert.Null(await saved);
        Assert.Empty(await files);
        Assert.Null(await folder);
    }

    /// <summary>
    /// A second dialog of the window waits until the first has closed, then opens (design §6.0.3, "2 つ目", decided in question 10).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Open a file, then save one; choose <see cref="Report"/> in the first and pump; choose <see cref="Notes"/> in the second and
    ///   pump.
    ///
    /// Expected:
    /// - Before the first answer only the open dialog is recorded and neither task has completed.
    /// - After it, the save dialog is the one recorded, and each task returns its own path.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SecondDialog_WaitsUntilTheFirstHasClosed()
    {
        IFileDialogs? dialogs = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            dialogs = FileDialogs.Current.Use();
            return Box();
        });

        Task<string?> opened = dialogs!.OpenFileAsync();
        Task<string?> saved = dialogs.SaveFileAsync();
        _ = app.PumpAndSettle();
        Assert.Equal(FileDialogKind.OpenFile, Assert.Single(app.FileDialogs.Requests).Kind);
        Assert.False(opened.IsCompleted || saved.IsCompleted);

        app.FileDialogs.Requests[0].Choose(Report);
        _ = app.PumpAndSettle();
        HeadlessFileDialogRequest second = Assert.Single(app.FileDialogs.Requests);
        Assert.Equal(FileDialogKind.SaveFile, second.Kind);
        second.Choose(Notes);
        _ = app.PumpAndSettle();

        Assert.Equal(Report, await opened);
        Assert.Equal(Notes, await saved);
    }

    /// <summary>
    /// Two windows open their dialogs at the same time, each in its own queue: neither waits for the other's, each request names the
    /// window it opened over, and a window that closes closes its own dialog and leaves the other's open (design §6.0.3, "2 つ目",
    /// decided in question 10, "ヘッドレス", and "持ち主の窓が閉じる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with a second window; both roots read <see cref="FileDialogs.Current"/>.
    ///
    /// Steps:
    /// - Open a file in the first window and save one in the second, and pump.
    /// - Close the second window; choose <see cref="Report"/> in the request left, and pump.
    ///
    /// Expected:
    /// - Both requests are recorded before either is answered, the open one and then the save one; the open one's
    ///   <see cref="HeadlessFileDialogRequest.Window"/> is the first window and the save one's is the second.
    /// - Closing the second window ends its task with null and leaves only the first window's request; the first task returns
    ///   <see cref="Report"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DialogsOfTwoWindows_OpenTogether_AndAClosedWindowClosesOnlyItsOwn()
    {
        IFileDialogs? first = null;
        IFileDialogs? second = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            first = FileDialogs.Current.Use();
            return Box();
        });
        HeadlessWindow window = app.OpenWindow(() =>
        {
            second = FileDialogs.Current.Use();
            return Box();
        });
        _ = app.PumpAndSettle();

        Task<string?> opened = first!.OpenFileAsync();
        Task<string?> saved = second!.SaveFileAsync();
        _ = app.PumpAndSettle();
        FileDialogKind[] kinds = [.. app.FileDialogs.Requests.Select(request => request.Kind)];
        HeadlessWindow[] owners = [.. app.FileDialogs.Requests.Select(request => request.Window)];
        HeadlessWindow main = app.Windows[0];
        window.Close();
        _ = app.PumpAndSettle();
        bool closedEnded = saved.IsCompleted;
        string? fromClosed = closedEnded ? await saved : Report;
        HeadlessFileDialogRequest left = Assert.Single(app.FileDialogs.Requests);
        left.Choose(Report);
        _ = app.PumpAndSettle();

        Assert.Equal([FileDialogKind.OpenFile, FileDialogKind.SaveFile], kinds);
        Assert.Equal([main, window], owners);
        Assert.True(closedEnded);
        Assert.Null(fromClosed);
        Assert.Equal(FileDialogKind.OpenFile, left.Kind);
        Assert.Equal(Report, await opened);
    }

    /// <summary>
    /// The app's token ends the call with <see cref="OperationCanceledException"/>: a token cancelled before the call opens nothing,
    /// one cancelled while the dialog waits for another keeps it from opening, and one cancelled while it is open closes it; the
    /// dialog it waited for is not touched (design §6.0.3, "取り消し", decided in questions 6 and 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Open a file with a cancelled token.
    /// - Open a file; save one with a second token, cancel that token, and pump; choose <see cref="Report"/> in the first and pump.
    /// - Pick a folder with a third token, cancel it, and pump.
    ///
    /// Expected:
    /// - The first call's task is cancelled at once and nothing is recorded.
    /// - The save is cancelled without being recorded; the open returns <see cref="Report"/>, and no request is left after it.
    /// - The folder's request leaves the list and its task is cancelled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CancelledToken_EndsTheCall_BeforeWhileWaitingAndWhileOpen()
    {
        IFileDialogs? dialogs = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            dialogs = FileDialogs.Current.Use();
            return Box();
        });

        Task<string?> before = dialogs!.OpenFileAsync(null, new CancellationToken(canceled: true));
        Assert.True(before.IsCanceled);
        Assert.Empty(app.FileDialogs.Requests);

        Task<string?> opened = dialogs.OpenFileAsync();
        using var waiting = new CancellationTokenSource();
        Task<string?> saved = dialogs.SaveFileAsync(null, waiting.Token);
        await waiting.CancelAsync();
        _ = app.PumpAndSettle();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saved);
        Assert.Equal(FileDialogKind.OpenFile, Assert.Single(app.FileDialogs.Requests).Kind);
        app.FileDialogs.Requests[0].Choose(Report);
        _ = app.PumpAndSettle();
        Assert.Equal(Report, await opened);
        Assert.Empty(app.FileDialogs.Requests);

        using var open = new CancellationTokenSource();
        Task<string?> folder = dialogs.PickFolderAsync(null, open.Token);
        Assert.Single(app.FileDialogs.Requests);
        await open.CancelAsync();
        _ = app.PumpAndSettle();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => folder);
        Assert.Empty(app.FileDialogs.Requests);
    }

    /// <summary>
    /// Options that are not valid throw <see cref="ArgumentException"/> before anything is recorded, and a call off the UI thread
    /// throws <see cref="InvalidOperationException"/> (design §6.0.3, "項目"; §2.12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Open a file with an initial type index of 1 and no choices, with a choice without a pattern, and with a relative folder.
    /// - Save a file with the default extension "txt".
    /// - Open a file from a worker thread.
    ///
    /// Expected:
    /// - Each of the four throws <see cref="ArgumentException"/>; the worker's call throws <see cref="InvalidOperationException"/>.
    /// - No request is recorded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InvalidOptions_AndCallsOffTheUiThread_Throw()
    {
        IFileDialogs? dialogs = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            dialogs = FileDialogs.Current.Use();
            return Box();
        });

        IFileDialogs found = dialogs!;
        var invalid = new Action[]
        {
            () => _ = found.OpenFileAsync(new OpenFileOptions { InitialFileTypeIndex = 1 }),
            () => _ = found.OpenFileAsync(new OpenFileOptions { FileTypeChoices = [new FileTypeChoice("Text", [])] }),
            () => _ = found.OpenFileAsync(new OpenFileOptions { SuggestedFolder = "docs" }),
            () => _ = found.SaveFileAsync(new SaveFileOptions { DefaultFileExtension = "txt" }),
        };
        foreach (Action call in invalid)
        {
            _ = Assert.Throws<ArgumentException>(call);
        }

        Exception? offThread = null;
        var worker = new Thread(() =>
        {
            offThread = Record.Exception(() =>
            {
                _ = found.OpenFileAsync();
            });
        });
        worker.Start();
        worker.Join();
        _ = Assert.IsType<InvalidOperationException>(offThread);
        Assert.Empty(app.FileDialogs.Requests);
    }

    /// <summary>
    /// A dialog still open when the window closes returns what a user's cancel returns, and the headless app's check at the end
    /// fails the test that left it unanswered (design §6.0.3, "持ち主の窓が閉じる時" and "ヘッドレス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Open a file and dispose the app without answering.
    ///
    /// Expected:
    /// - Disposing throws <see cref="InvalidOperationException"/>; the task returns null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowThatCloses_ClosesItsDialog_AndTheCheckAtTheEndFails()
    {
        IFileDialogs? dialogs = null;
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            dialogs = FileDialogs.Current.Use();
            return Box();
        });

        Task<string?> opened = dialogs!.OpenFileAsync();
        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await app.DisposeAsync());
        Assert.Null(await opened);
    }
}
