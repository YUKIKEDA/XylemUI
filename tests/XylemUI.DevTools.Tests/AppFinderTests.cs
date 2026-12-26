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
    /// An app that refused is told when it may be the one that is meant: with nothing else to choose, by its process number, and by a name
    /// that no other app has.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app "Todo" 10, and an app of process 40 that refused.
    ///
    /// Steps:
    /// - Choose with no app, with "40", and with "Editor"; then with "Todo", with nothing, and with "50".
    ///
    /// Expected:
    /// - "refused" with 40 in the message, three times; then Todo, Todo, and "no_app".
    /// </remarks>
    [Fact]
    public void Choose_TellsOfAnAppThatRefused()
    {
        AssertRefused([], null);
        AssertRefused([Todo], "40");
        AssertRefused([Todo], "Editor");
        Assert.Same(Todo, AppFinder.Choose([Todo], "Todo", ["40"]));
        Assert.Same(Todo, AppFinder.Choose([Todo], null, ["40"]));
        ToolException other = Assert.Throws<ToolException>(() => AppFinder.Choose([Todo], "50", ["40"]));
        Assert.Equal("no_app", other.Error.GetProperty("code").GetString());

        static void AssertRefused(AppInfo[] apps, string? wanted)
        {
            ToolException error = Assert.Throws<ToolException>(() => AppFinder.Choose(apps, wanted, ["40"]));
            Assert.Equal((ExitCode.NoApp, "refused"), (error.Exit, error.Error.GetProperty("code").GetString()));
            Assert.Contains("process 40 refused", error.Message, StringComparison.Ordinal);
            Assert.Equal(apps, error.Apps);
        }
    }

    /// <summary>
    /// The list has the apps that answer, by process number; a pipe where nobody answers, as with an app that hangs or one that is no app,
    /// is left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two apps, and a pipe of the same prefix that is never accepted, on a clock that the test holds.
    ///
    /// Steps:
    /// - List the apps, and let the clock pass when only the wait for the silent pipe is left; end them and list again.
    ///
    /// Expected:
    /// - The two, with their names and windows; then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task List_HasTheAppsThatAnswer()
    {
        string prefix = FakeApp.NewPrefix();
        var clock = new HeldClock();
        AppFinder finder = FakeApp.Finder(prefix, clock);
        await using var silent = FakeApp.OpenPipe(prefix + "5");
        await using (new FakeApp(prefix, 200, "Todo"))
        await using (new FakeApp(prefix, 30, "Counter"))
        {
            IReadOnlyList<AppInfo> apps = await Step.EndsAsync("the list of the two apps", ListAsync());

            Assert.Equal([(30, "Counter"), (200, "Todo")], apps.Select(app => (app.Process, app.Name)));
            Assert.Equal(new AppWindow(1, "Main"), Assert.Single(apps[0].Windows));
        }

        Assert.Empty(await Step.EndsAsync("the list without the apps", ListAsync()));

        async Task<IReadOnlyList<AppInfo>> ListAsync()
        {
            CancellationToken stop = TestContext.Current.CancellationToken;
            Task<IReadOnlyList<AppInfo>> list = finder.ListAsync(stop);
            while (clock.Waiting > 1)
            {
                await Task.Delay(1, stop);
            }

            clock.Pass();
            return await list;
        }
    }

    /// <summary>
    /// The wait for a pipe that takes no connection is as long as the clock given to it says, not the machine's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No pipe of the name; a clock that the test holds.
    ///
    /// Steps:
    /// - Connect; let the clock pass.
    ///
    /// Expected:
    /// - One wait on the clock; then no connection, and no wait left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Open_WaitsByTheClockItIsGiven()
    {
        var clock = new HeldClock();
        Task<AppConnection?> open = AppConnection.TryOpenAsync(FakeApp.NewPrefix() + "10", clock, TestContext.Current.CancellationToken);

        Assert.Equal(1, clock.Waiting);
        clock.Pass();
        Assert.Null(await Step.EndsAsync("the connection", open));
        Assert.Equal(0, clock.Waiting);
    }

    /// <summary>
    /// A pipe that belongs to another user is no app of this one, although its name fits and it lets this one in: the tool leaves
    /// without a request.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows; an app whose pipe belongs to the user of the test. The clock never passes, so only the owner can refuse.
    ///
    /// Steps:
    /// - Connect as the tool of LocalSystem, whose app it is not; connect as the user's own tool.
    ///
    /// Expected:
    /// - No connection and no request; then a connection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Pipe_OfAnotherUser_GetsNoRequest()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Elsewhere .NET's own mark, CurrentUserOnly, checks the owner.");
        const string LocalSystem = "S-1-5-18";
        string prefix = FakeApp.NewPrefix();
        await using var app = new FakeApp(prefix, 10, "Todo");
        CancellationToken stop = TestContext.Current.CancellationToken;
        var clock = new HeldClock();

        Assert.Null(await Step.EndsAsync("the other user's connection", AppConnection.TryOpenAsync(prefix + "10", clock, stop, LocalSystem), app));
        Assert.Empty(app.Requests);
        await using AppConnection? own = await Step.EndsAsync("the user's connection", AppConnection.TryOpenAsync(prefix + "10", clock, stop), app);
        Assert.NotNull(own);
    }
}
