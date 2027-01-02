namespace XylemUI.DevToolsScreenTests;

// A headless app that enabled the tools, as XylemApp.Run tells them of its windows, with a folder of its own for the place of the tools'
// window and editors that only write down what they are asked.
internal sealed class ScreenApp : IAsyncDisposable
{
    private readonly IDevToolsHost? _before = DevToolsSupport.Host;
    private readonly bool _keepsFolder;

    private ScreenApp(DevToolsOptions options, string? folder)
    {
        _keepsFolder = folder is not null;
        Folder = folder ?? Path.Combine(Path.GetTempPath(), "xylemui-test-" + Guid.NewGuid().ToString("N")[..12]);
        Host = new DevToolsHost(options)
        {
            Folder = Folder,
            Editors = Editors,
            Time = Clock,
        };
        DevToolsSupport.Host = Host;
        Host.RunStarted(HeadlessSession.Dispatcher);
    }

    public DevToolsHost Host { get; }

    public string Folder { get; }

    public FakeEditors Editors { get; } = new();

    // What times the frames, whose bars are the same in every run: it moves only when a test moves it.
    public ManualClock Clock { get; } = new();

    public HeadlessApp App { get; private set; } = null!;

    // The tools' window, which is open.
    public HeadlessWindow Window => Assert.Single(App.ToolWindows);

    public ToolScreen Screen => Host.Screen!;

    public static async Task<ScreenApp> StartAsync(
        Func<Element> root,
        DevToolsOptions? tools = null,
        HeadlessOptions? options = null,
        string? folder = null
    )
    {
        var app = new ScreenApp(tools ?? new DevToolsOptions { AllowConnections = false }, folder);
        try
        {
            app.App = await HeadlessApp.StartAsync(root, options);
            app.Tell(app.App.Windows[0]);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return app;
    }

    public HeadlessWindow OpenWindow(Func<Element> root, string title)
    {
        HeadlessWindow window = App.OpenWindow(root, new WindowOptions(title));
        Tell(window);
        return window;
    }

    // XylemApp's host tells the tools of a window however it opened; the headless one tells nobody.
    public void Tell(HeadlessWindow window)
    {
        Host.WindowOpened(window.Core);
        window.Core.Closed += (_, _) => Host.WindowClosed(window.Core);
    }

    // Begins the records of the first window's frames again. A test that compares a picture does so once the tools' text was drawn: the
    // window's first text can make the app draw a frame of its own, in the first test of a run only.
    public void ForgetFrames()
    {
        WindowFrames frames = App.Windows[0].Core.Frames;
        UiWork work = UiWork.Current!;
        work.Remove(frames.Log!);
        frames.Log = new FrameLog(frames, work);
        work.Add(frames.Log);
    }

    // Opens the tools' window and closes it, and begins the records again: a test that counts the app's frames does so before it draws
    // them, for the reason above.
    public void DrawToolsFirst()
    {
        Toggle();
        Toggle();
        ForgetFrames();
    }

    // Takes the picture of the tools' window with no frame in its graph.
    public Color[] CaptureWithoutFrames(out int width, out int height)
    {
        _ = Window.Capture(out _, out _);
        ForgetFrames();
        Screen.Graph.Read(Host.Windows[0]);
        _ = App.PumpAndSettle();
        return Window.Capture(out width, out height);
    }

    // Presses the key in the app's first window, and runs what it leads to.
    public void Toggle()
    {
        _ = App.Keyboard.Press(Key.F12);
        _ = App.PumpAndSettle();
    }

    // What the tree of the tools' window shows: the texts of the rows that are open, each a level in from its parent's.
    public string[] Rows()
    {
        var rows = new List<string>();
        Add(Screen.Parts.Windows, 0, rows);
        return [.. rows];
    }

    public PartRow RowOf(HeadlessWindow window, Element part) =>
        Screen.Parts.Nearest(Host.Windows.Single(open => open.Core == window.Core), part.Node)!;

    public async ValueTask DisposeAsync()
    {
        if (App is { } app)
        {
            await app.DisposeAsync();
        }

        Host.RunEnded();
        DevToolsSupport.Host = _before;
        if (!_keepsFolder && Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }

    private void Add(IReadOnlyList<PartRow> parts, int level, List<string> rows)
    {
        foreach (PartRow part in parts)
        {
            rows.Add(new string(' ', level * 2) + PartValues.LabelOf(part));
            if (Screen.Parts.Expanded.Peek().Contains(part))
            {
                Add(part.Rows, level + 1, rows);
            }
        }
    }

    // A clock whose timers fall due only as a test moves it, and on the test's thread.
    internal sealed class ManualClock : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];
        private long _now;

        public override long TimestampFrequency => 1_000_000;

        public override long GetTimestamp() => _now;

        public void Advance(double milliseconds)
        {
            long end = _now + (long)(milliseconds * 1000);

            // With no allocation: a frame of a test moves the clock, and the frames count what they allocate.
            while (Next(end) is { } next)
            {
                _now = Math.Max(_now, next.Due);
                next.Fire();
            }

            _now = end;
        }

        private ManualTimer? Next(long end)
        {
            ManualTimer? next = null;
            foreach (ManualTimer timer in _timers)
            {
                if (timer.Due <= end && (next is null || timer.Due < next.Due))
                {
                    next = timer;
                }
            }

            return next;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            _ = timer.Change(dueTime, period);
            return timer;
        }

        private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
        {
            private long _period;

            public long Due { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _ = clock._timers.Remove(this);
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    Due = clock._now + (long)(dueTime.TotalMilliseconds * 1000);
                    _period = period == Timeout.InfiniteTimeSpan ? 0 : (long)(period.TotalMilliseconds * 1000);
                    clock._timers.Add(this);
                }

                return true;
            }

            public void Fire()
            {
                _ = clock._timers.Remove(this);
                if (_period > 0)
                {
                    Due += _period;
                    clock._timers.Add(this);
                }

                callback(state);
            }

            public void Dispose() => clock._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    internal sealed class FakeEditors : IEditorPrograms
    {
        public string? Chosen { get; set; }

        public Dictionary<string, string> Programs { get; } = [];

        public List<(string Program, IReadOnlyList<string> Arguments)> Started { get; } = [];

        public bool HasFiles { get; set; } = true;

        public bool Starts { get; set; } = true;

        public IReadOnlyList<string> Running(string name) => Programs.TryGetValue(name, out string? path) ? [path] : [];

        public bool Exists(string path) => HasFiles;

        public bool Start(string program, IReadOnlyList<string> arguments)
        {
            Started.Add((program, arguments));
            return Starts;
        }
    }
}
