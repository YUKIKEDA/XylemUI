using System.IO.Pipes;
using XylemUI.DevToolsCli;

namespace XylemUI.DevToolsTests;

// How the tool finds the running apps and chooses one (design §12.6, "相手のアプリ").
public sealed class AppFinderTests
{
    private static readonly AppInfo Todo = new(1, "1.2.3", "Todo", 10, []);
    private static readonly AppInfo Counter = new(1, "1.2.3", "Counter", 20, []);
    private static readonly AppInfo SecondCounter = new(1, "1.2.3", "Counter", 30, []);

    /// <summary>
    /// One app is chosen without a name; among several, one by its process number or its name, whatever its case.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The apps "Todo" 10, "Counter" 20, and "Counter" 30.
    ///
    /// Steps:
    /// - Choose with one app and no name, then with the three by a number and by a name.
    ///
    /// Expected:
    /// - The app that fits.
    /// </remarks>
    [Fact]
    public void Choose_TakesTheOneThatFits()
    {
        Assert.Same(Todo, AppFinder.Choose([Todo], null));
        Assert.Same(Todo, AppFinder.Choose([Todo], string.Empty));
        Assert.Same(SecondCounter, AppFinder.Choose([Todo, Counter, SecondCounter], "30"));
        Assert.Same(Todo, AppFinder.Choose([Todo, Counter, SecondCounter], "todo"));
    }

    /// <summary>
    /// With no app, with several and no name, with a name that none has, and with one that two have, the tool stops with the exit code 3
    /// and lists what there is to choose from.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The apps "Todo" 10, "Counter" 20, and "Counter" 30.
    ///
    /// Steps:
    /// - Choose in each case.
    ///
    /// Expected:
    /// - "no_app" without a list; "many_apps" with the three; "no_app" with the three, also for the start of a number; "many_apps" with
    ///   the two counters.
    /// </remarks>
    [Fact]
    public void Choose_StopsWhenNotOneFits()
    {
        AppInfo[] three = [Todo, Counter, SecondCounter];

        AssertStops([], null, "no_app", []);
        AssertStops([], "Todo", "no_app", []);
        AssertStops(three, null, "many_apps", three);
        AssertStops(three, "Editor", "no_app", three);
        AssertStops(three, "3", "no_app", three);
        AssertStops(three, "Counter", "many_apps", [Counter, SecondCounter]);

        static void AssertStops(AppInfo[] apps, string? wanted, string code, AppInfo[] listed)
        {
            ToolException error = Assert.Throws<ToolException>(() => AppFinder.Choose(apps, wanted));
            Assert.Equal(ExitCode.NoApp, error.Exit);
            Assert.Equal(code, error.Error.GetProperty("code").GetString());
            Assert.Equal(listed, error.Apps);
        }
    }

    /// <summary>
    /// The list has the apps that answer, by process number; a pipe where nobody answers, as with an app that hangs or one that is no app,
    /// is left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two apps, and a pipe of the same prefix that is never accepted.
    ///
    /// Steps:
    /// - List the apps; end them and list again.
    ///
    /// Expected:
    /// - The two, with their names and windows; then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task List_HasTheAppsThatAnswer()
    {
        string prefix = FakeApp.NewPrefix();
        AppFinder finder = FakeApp.Finder(prefix);
        await using var silent = new NamedPipeServerStream(
            prefix + "5",
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
        );
        await using (new FakeApp(prefix, 200, "Todo"))
        await using (new FakeApp(prefix, 30, "Counter"))
        {
            IReadOnlyList<AppInfo> apps = await finder.ListAsync(TestContext.Current.CancellationToken);

            Assert.Equal([(30, "Counter"), (200, "Todo")], apps.Select(app => (app.Process, app.Name)));
            Assert.Equal(new AppWindow(1, "Main"), Assert.Single(apps[0].Windows));
        }

        Assert.Empty(await finder.ListAsync(TestContext.Current.CancellationToken));
    }
}
