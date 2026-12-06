using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What opens a file and selects an item in a headless app (row PL3, design §6.0, "ファイルを開く口と選んで示す口"): the launcher
// the window provides at its root, and the headless launcher, which records each method's paths in a list of its own and opens
// nothing.
public sealed class FileLaunchTests
{
    private const string Report = @"C:\Users\me\Documents\report.txt";
    private const string Folder = @"\\server\share\docs";

    /// <summary>
    /// The app reads the window's launcher from the tree and calls it: the headless launcher records the path given to
    /// <see cref="ILauncher.LaunchFileAsync"/> and the one given to <see cref="ILauncher.RevealPathAsync"/>, each in its own list
    /// (design §6.0, "ファイルを開く口と選んで示す口", the layer 5 test).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose root reads <see cref="Launcher.Current"/>.
    ///
    /// Steps:
    /// - Through what the root read, open <see cref="Report"/> and reveal <see cref="Folder"/>.
    ///
    /// Expected:
    /// - What the root read is the app's launcher.
    /// - Both tasks have completed with true when the calls return.
    /// - The files opened are <see cref="Report"/> alone, the paths revealed <see cref="Folder"/> alone, and no URI was launched.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LauncherFromTheTree_RecordsTheFileOpened_AndThePathRevealed()
    {
        ILauncher? launcher = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            launcher = Launcher.Current.Use();
            return Box();
        });

        Task<bool> opened = launcher!.LaunchFileAsync(Report);
        Task<bool> revealed = launcher.RevealPathAsync(Folder);

        Assert.Same(app.Launcher, launcher);
        Assert.True(opened.IsCompletedSuccessfully && opened.Result);
        Assert.True(revealed.IsCompletedSuccessfully && revealed.Result);
        Assert.Equal([Report], app.Launcher.LaunchedFiles);
        Assert.Equal([Folder], app.Launcher.RevealedPaths);
        Assert.Empty(app.Launcher.Launched);
    }

    /// <summary>
    /// The headless launcher refuses a path that is not fully qualified with <see langword="false"/> in both methods, recording
    /// nothing, and returns <see cref="HeadlessLauncher.Result"/>, which the three methods share, for a path it takes; a null path
    /// and a call off the UI thread throw (design §6.0, "ファイルを開く口と選んで示す口", "ヘッドレス" and "結果").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app; its launcher's result is true.
    ///
    /// Steps:
    /// - Open and reveal each of "docs\report.txt", "C:foo", "", "https://example.com", and "shell:Downloads".
    /// - Set the result to false; launch "https://example.com/docs", open <see cref="Report"/>, and reveal <see cref="Folder"/>.
    /// - Open and reveal null; open and reveal <see cref="Report"/> from a worker thread.
    ///
    /// Expected:
    /// - Each task has completed with false when its call returns.
    /// - The files opened are <see cref="Report"/> alone, the paths revealed <see cref="Folder"/> alone, and the URIs the one URI.
    /// - Null throws <see cref="ArgumentNullException"/>; each of the worker's calls throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeadlessLauncher_RefusesPathsNotFullyQualified_AndSharesTheResult()
    {
        string[] refusedPaths = [@"docs\report.txt", "C:foo", string.Empty, "https://example.com", "shell:Downloads"];
        var docs = new Uri("https://example.com/docs");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessLauncher launcher = app.Launcher;

        var tasks = new List<Task<bool>>();
        foreach (string path in refusedPaths)
        {
            tasks.Add(launcher.LaunchFileAsync(path));
            tasks.Add(launcher.RevealPathAsync(path));
        }

        launcher.Result = false;
        tasks.Add(launcher.LaunchUriAsync(docs));
        tasks.Add(launcher.LaunchFileAsync(Report));
        tasks.Add(launcher.RevealPathAsync(Folder));
        Exception? openOffThread = null;
        Exception? revealOffThread = null;
        var worker = new Thread(() =>
        {
            openOffThread = Record.Exception(() =>
            {
                _ = launcher.LaunchFileAsync(Report);
            });
            revealOffThread = Record.Exception(() =>
            {
                _ = launcher.RevealPathAsync(Report);
            });
        });
        worker.Start();
        worker.Join();

        Assert.All(tasks, task => Assert.False(!task.IsCompletedSuccessfully || task.Result));
        Assert.Equal([Report], launcher.LaunchedFiles);
        Assert.Equal([Folder], launcher.RevealedPaths);
        Assert.Equal([docs], launcher.Launched);
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            _ = launcher.LaunchFileAsync(null!);
        });
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            _ = launcher.RevealPathAsync(null!);
        });
        _ = Assert.IsType<InvalidOperationException>(openOffThread);
        _ = Assert.IsType<InvalidOperationException>(revealOffThread);
    }
}
