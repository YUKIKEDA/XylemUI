using System.IO.Pipes;
using System.Text;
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
            IReadOnlyList<AppInfo> apps = await Step.EndsAsync("the list of the two apps", ListAsync(pipes: 3));

            Assert.Equal([(30, "Counter"), (200, "Todo")], apps.Select(app => (app.Process, app.Name)));
            Assert.Equal(new AppWindow(1, "Main"), Assert.Single(apps[0].Windows));
        }

        Assert.Empty(await Step.EndsAsync("the list without the apps", ListAsync(pipes: 1)));

        // A wait begins after a first attempt to connect, for each pipe at its own time; the silent one can have two, one after the other.
        async Task<IReadOnlyList<AppInfo>> ListAsync(int pipes)
        {
            CancellationToken stop = TestContext.Current.CancellationToken;
            int begun = clock.Begun;
            Task<IReadOnlyList<AppInfo>> list = finder.ListAsync(stop);
            while (!list.IsCompleted)
            {
                if (clock.Begun - begun >= pipes && clock.Waiting <= 1)
                {
                    clock.Pass();
                }

                await Task.Delay(1, stop);
            }

            return await list;
        }
    }

    /// <summary>
    /// An app given by its process number is connected to without a connection to any other app, so an app that hangs does not hold the
    /// command up.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The apps "Todo" 200 and "Counter" 30, and a pipe of process 5 whose app never answers. A clock that never passes.
    ///
    /// Steps:
    /// - Connect to "200"; read how many waits for the silent pipe are left and whether it has a connection.
    ///
    /// Expected:
    /// - Todo, with no wait left and no connection to the silent pipe.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Connect_ByNumber_ConnectsToThatAppAlone()
    {
        CancellationToken stop = TestContext.Current.CancellationToken;
        string prefix = FakeApp.NewPrefix();
        var clock = new HeldClock();
        await using NamedPipeServerStream silent = FakeApp.OpenPipe(prefix + "5");
        Task reached = silent.WaitForConnectionAsync(stop);
        await using var counter = new FakeApp(prefix, 30, "Counter");
        await using var todo = new FakeApp(prefix, 200, "Todo");

        await using AppConnection connection = await Step.EndsAsync("the connection", FakeApp.Finder(prefix, clock).ConnectAsync("200", stop), todo);

        Assert.Equal((200, "Todo"), (connection.Info.Process, connection.Info.Name));
        Assert.Equal(0, clock.Waiting);
        Assert.False(reached.IsCompleted);
    }

    /// <summary>
    /// A process number that no app answers for stops the tool with the apps that do answer, whether its pipe is there or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The app "Counter" 30, and a pipe of process 5 whose app never answers, on a clock that the test lets pass.
    ///
    /// Steps:
    /// - Connect to "5" and to "7".
    ///
    /// Expected:
    /// - "no_app" with Counter, twice.
    /// </remarks>
    /// <param name="wanted">The process number.</param>
    /// <param name="alone">How many waits the pipe of that number has before the other apps are asked.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [Theory]
    [InlineData("5", 1)]
    [InlineData("7", 0)]
    public async Task Connect_ByANumberWithNoAnswer_ListsTheAppsThatAnswer(string wanted, int alone)
    {
        CancellationToken stop = TestContext.Current.CancellationToken;
        string prefix = FakeApp.NewPrefix();
        var clock = new HeldClock();
        await using NamedPipeServerStream silent = FakeApp.OpenPipe(prefix + "5");
        await using var counter = new FakeApp(prefix, 30, "Counter");

        Task<AppConnection> connect = FakeApp.Finder(prefix, clock).ConnectAsync(wanted, stop);
        while (!connect.IsCompleted)
        {
            // The wait for the one app asked for; then, once Counter's wait has ended too, the silent pipe's.
            int begun = clock.Begun;
            if (clock.Waiting == 1 && (begun == alone || begun >= alone + 2))
            {
                clock.Pass();
            }

            await Task.Delay(1, stop);
        }

        ToolException error = await Assert.ThrowsAsync<ToolException>(() => connect);
        Assert.Equal("no_app", error.Error.GetProperty("code").GetString());
        Assert.Equal(30, Assert.Single(error.Apps!).Process);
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

        // The wait begins after a first attempt.
        while (clock.Waiting == 0 && !open.IsCompleted)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, clock.Waiting);
        clock.Pass();
        Assert.Null(await Step.EndsAsync("the connection", open));
        Assert.Equal(0, clock.Waiting);
    }

    /// <summary>
    /// An app that takes connections is found also when the time to wait is over before the tool gets to connect, as on a crowded machine.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pipe that takes a connection and greets. A clock on which a wait that begins before the connection is over at once.
    ///
    /// Steps:
    /// - Connect.
    ///
    /// Expected:
    /// - A connection, with what the app says of itself.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Open_TriesOnceHoweverLateItIs()
    {
        string name = FakeApp.NewPrefix() + "10";
        await using NamedPipeServerStream pipe = FakeApp.OpenPipe(name);
        Task connected = pipe.WaitForConnectionAsync(TestContext.Current.CancellationToken);

        Task<AppConnection?> open = Task.Run(() => AppConnection.TryOpenAsync(name, new LateClock(connected), TestContext.Current.CancellationToken));
        await Step.EndsAsync("the tool connects", Task.WhenAny(connected, open));
        Assert.True(connected.IsCompletedSuccessfully, "The tool gave up without a connection.");
        await GreetAsync(pipe);

        await using AppConnection? connection = await Step.EndsAsync("the connection", open);
        Assert.Equal("Notes", connection?.Info.Name);
    }

    /// <summary>
    /// An app whose pipe is there but takes no connection now, because each of its instances has one, is waited for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows, where such a pipe is busy; a pipe whose one instance has a connection. A clock that never passes.
    ///
    /// Steps:
    /// - Connect; once the tool waits, open a second instance, and greet on it.
    ///
    /// Expected:
    /// - One wait on the clock while the pipe is busy; then a connection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Open_WaitsForAPipeThatIsBusy()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Elsewhere a connection waits in the socket's queue.");
        CancellationToken stop = TestContext.Current.CancellationToken;
        string name = FakeApp.NewPrefix() + "10";
        await using NamedPipeServerStream taken = FakeApp.OpenPipe(name);
        await using var other = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await other.ConnectAsync(stop);
        await taken.WaitForConnectionAsync(stop);
        var clock = new HeldClock();

        Task<AppConnection?> open = AppConnection.TryOpenAsync(name, clock, stop);
        while (clock.Waiting == 0 && !open.IsCompleted)
        {
            await Task.Delay(1, stop);
        }

        Assert.Equal(1, clock.Waiting);
        await using NamedPipeServerStream free = FakeApp.OpenPipe(name);
        await free.WaitForConnectionAsync(stop);
        await GreetAsync(free);

        await using AppConnection? connection = await Step.EndsAsync("the connection", open);
        Assert.Equal("Notes", connection?.Info.Name);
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

    private static async Task GreetAsync(NamedPipeServerStream pipe) =>
        await pipe.WriteAsync(
            Encoding.UTF8.GetBytes("""{"protocol":1,"version":"1.2.3","app":"Notes","process":10,"windows":[],"commands":[]}""" + "\n"),
            TestContext.Current.CancellationToken
        );

    // A clock on which a wait that begins before the connection is there is over at once, and one that begins after it never ends. The
    // pipe learns of the connection a little after the tool, so a wait gives it a few seconds.
    private sealed class LateClock(Task connected) : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime != Timeout.InfiniteTimeSpan && !connected.Wait(TimeSpan.FromSeconds(5)))
            {
                callback(state);
            }

            return base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, period);
        }
    }
}
