using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The launcher the app gives each window it opens (design §6.0, "URI を開く口", question 6, and "ファイルを開く口と選んで示す口"): a
// wrapper of the host, which each method calls with what it was given. The tests' host records what it is asked to open, and
// opens nothing.
[Collection(UiThreadGroup.Name)]
public sealed class PlatformLauncherTests(UiThreadFixture ui)
{
    /// <summary>
    /// The root of a window the app opens reads a launcher that is not the host, and each of its three methods calls the host's
    /// method of the same name with what it was given, returning the host's task.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A real window, hidden, on WARP, through the app's order of creation, whose host records what it is asked to open; its root
    ///   reads <see cref="Launcher.Current"/>.
    ///
    /// Steps:
    /// - Through what the root read, launch "https://example.com/docs", open "C:\x\report.txt", and reveal "C:\x\notes.txt".
    ///
    /// Expected:
    /// - What the root read is not the host.
    /// - The three tasks have completed with true when the calls return.
    /// - The host has the URI alone, the opened file alone, and the revealed path alone, each in its own list.
    /// </remarks>
    [Fact]
    public void EachMethod_CallsTheHostsMethodOfTheSameName() =>
        ui.Invoke(() =>
        {
            var docs = new Uri("https://example.com/docs");
            ILauncher? launcher = null;
            using var window = new TestWindow(
                () =>
                {
                    launcher = Launcher.Current.Use();
                    return Box();
                },
                new WindowOptions("Launcher test", 200, 100),
                useWarp: true
            );

            Task<bool>[] tasks =
            [
                launcher!.LaunchUriAsync(docs),
                launcher.LaunchFileAsync(@"C:\x\report.txt"),
                launcher.RevealPathAsync(@"C:\x\notes.txt"),
            ];

            Assert.NotSame(window.Host, launcher);
            Assert.All(tasks, task => Assert.True(task.IsCompletedSuccessfully && task.Result));
            Assert.Equal([docs], window.Host.Launched);
            Assert.Equal([@"C:\x\report.txt"], window.Host.LaunchedFiles);
            Assert.Equal([@"C:\x\notes.txt"], window.Host.RevealedPaths);
        });
}
