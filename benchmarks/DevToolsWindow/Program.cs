using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text;
using System.Text.Json;
using XylemUI;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using static XylemUI.Elements;

// The median and the longest of 101 readings of an app of 10,000 parts by the developer tools' window (row DT4a), one line of JSON for
// each case: what changed in the app (a color, a width, or a part that comes and goes), and whether the tree shows the window's 100
// rows or, with each of them open, all 10,000. "read" is the reading, "frame" the frame of the tools' window after it.
// One more line gives the frame of the app that changes a part's width, before the window was ever open and after it was closed:
// "before" and "closed". And two lines give the command "find" of a program that is connected, on the parts as they are and with a role
// and a name on each: "kept" with the accessibility tree there already, and "none" with none, as in an app nobody reads.
// Of the longest reading it also gives which one it was, and how much of it the garbage collector and the JIT compiler took.
// It draws nothing and opens no window of the OS. Options: --readings N.
// --frames N measures the app's own frames instead, with the tools' window not there (design §12.6, the table of figures): without the
// tools, with the tools and their window never opened, and with their window opened and closed again before the first frame.
// --graph N gives the median time of each stage of N frames (600 at most) without the graph of the frames over the window, with it, and
// without it again, and then of the graph in the tools' window: reading the frames, and the frame of that window after it (--readings
// times). For the longest of these frames: which it was, how long a collection stopped it, and the cycles of CycleTimes in it, beside the
// median of the thread's.
// --stages N measures the stages of N frames of the app that draw a change, with the tools' window open and the frame of the selected part
// shown or not (design §12.6, "アプリの窓に重ねる物"), each half of the frames in turns of 50: first with nothing that
// draws them, then with WARP.
const int Columns = 100;
const int Boxes = 99;

int at = Array.IndexOf(args, "--readings");
int framesAt = Array.IndexOf(args, "--frames");
int frames = framesAt < 0 ? 0 : int.Parse(args[framesAt + 1], CultureInfo.InvariantCulture);
int stagesAt = Array.IndexOf(args, "--stages");
int stages = stagesAt < 0 ? 0 : int.Parse(args[stagesAt + 1], CultureInfo.InvariantCulture);
int graphAt = Array.IndexOf(args, "--graph");
int graph = graphAt < 0 ? 0 : int.Parse(args[graphAt + 1], CultureInfo.InvariantCulture);
int readings = at < 0 ? 101 : int.Parse(args[at + 1], CultureInfo.InvariantCulture);
await HeadlessSession.Run(async () =>
{
    if (frames > 0)
    {
        foreach (string tools in (string[])["none", "never opened", "closed"])
        {
            foreach (string change in (string[])["color", "width"])
            {
                await MeasureFrames(tools, change, frames);
            }
        }

        return;
    }

    if (graph > 0)
    {
        await MeasureGraph(Math.Min(graph, FrameLog.Kept), readings);
        return;
    }

    if (stages > 0)
    {
        foreach (bool draws in (bool[])[false, true])
        {
            await MeasureStages("color", stages, draws);
            await MeasureStages("width", stages, draws);
        }

        return;
    }

    foreach (bool open in (bool[])[false, true])
    {
        foreach (string change in (string[])["color", "width", "part"])
        {
            await Measure(change, open, readings);
        }
    }

    await MeasureClosed(readings);
    foreach (bool named in (bool[])[false, true])
    {
        await MeasureFind(named, readings);
    }
});
return 0;

static async Task Measure(string change, bool open, int readings)
{
    string folder = Path.Combine(Path.GetTempPath(), "xylemui-bench-" + Guid.NewGuid().ToString("N")[..12]);
    var host = new DevToolsHost(new DevToolsOptions { AllowConnections = false }) { Folder = folder };
    DevToolsSupport.Host = host;
    host.RunStarted(HeadlessSession.Dispatcher);
    Signal<int> step = Signal.Create(0);
    HeadlessApp app = await HeadlessApp.StartAsync(() => Root(change, step));
    host.WindowOpened(app.Windows[0].Core);
    _ = app.Keyboard.Press(Key.F12);
    _ = app.PumpAndSettle();
    ToolScreen screen = host.Screen!;
    PartRow window = screen.Parts.Windows[0];
    if (open)
    {
        screen.Parts.Expanded.Set(new HashSet<PartRow>([window, .. window.Rows, .. window.Rows.SelectMany(static row => row.Rows)]));
        _ = app.PumpAndSettle();
    }

    int parts = Count(window);
    var read = new double[readings];
    var frame = new double[readings];
    long bytes = 0;
    (double Took, int At, double Collecting, double Compiling) longest = default;
    for (int i = -10; i < readings; i++)
    {
        step.Set(step.Peek() + 1);
        app.Pump(TimeSpan.FromMilliseconds(16));
        int before = screen.Readings;
        TimeSpan collected = GC.GetTotalPauseDuration();
        TimeSpan compiled = JitInfo.GetCompilationTime(currentThread: true);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        screen.ReadAgain();
        TimeSpan reading = Stopwatch.GetElapsedTime(start);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        collected = GC.GetTotalPauseDuration() - collected;
        compiled = JitInfo.GetCompilationTime(currentThread: true) - compiled;
        start = Stopwatch.GetTimestamp();
        app.Pump(TimeSpan.Zero);
        TimeSpan drawing = Stopwatch.GetElapsedTime(start);

        // A frame that only draws leaves the tree as it is, and the values alone are read.
        if (screen.Readings - before != (change == "color" ? 0 : 1))
        {
            throw new InvalidOperationException($"{change}: the tools read the app {screen.Readings - before} times.");
        }

        if (i >= 0)
        {
            read[i] = reading.TotalMilliseconds;
            frame[i] = drawing.TotalMilliseconds;
            bytes += allocated;
            if (read[i] > longest.Took)
            {
                longest = (read[i], i, collected.TotalMilliseconds, compiled.TotalMilliseconds);
            }
        }
    }

    Array.Sort(read);
    Array.Sort(frame);
    Console.WriteLine(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"change\":\"{change}\",\"open\":{(open ? "true" : "false")},\"parts\":{parts},\"readings\":{readings},\"read_ms_p50\":{read[readings / 2]:F3},\"read_ms_max\":{read[^1]:F3},\"max_at\":{longest.At},\"max_gc_ms\":{longest.Collecting:F3},\"max_jit_ms\":{longest.Compiling:F3},\"read_bytes\":{bytes / readings},\"frame_ms_p50\":{frame[readings / 2]:F3},\"frame_ms_max\":{frame[^1]:F3}}}"
        )
    );
    _ = app.PumpAndSettle();
    await app.DisposeAsync();
    host.RunEnded();
    DevToolsSupport.Host = null;
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }
}

static async Task MeasureFrames(string tools, string change, int frames)
{
    DevToolsHost? host = null;
    string folder = Path.Combine(Path.GetTempPath(), "xylemui-bench-" + Guid.NewGuid().ToString("N")[..12]);
    if (tools != "none")
    {
        host = new DevToolsHost(new DevToolsOptions { AllowConnections = false }) { Folder = folder };
        DevToolsSupport.Host = host;
        host.RunStarted(HeadlessSession.Dispatcher);
    }

    Signal<int> step = Signal.Create(0);
    HeadlessApp app = await HeadlessApp.StartAsync(() => Root(change, step));
    host?.WindowOpened(app.Windows[0].Core);
    _ = app.PumpAndSettle();
    if (tools == "closed")
    {
        for (int i = 0; i < 2; i++)
        {
            _ = app.Keyboard.Press(Key.F12);
            _ = app.PumpAndSettle();
            if (host!.Screen is null != (i == 1))
            {
                throw new InvalidOperationException("F12 did not open and close the tools' window.");
            }
        }
    }

    var time = new double[frames];
    long bytes = 0;
    for (int i = -200; i < frames; i++)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        step.Set(step.Peek() + 1);
        app.Pump(TimeSpan.FromMilliseconds(16));
        TimeSpan frame = Stopwatch.GetElapsedTime(start);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        if (i >= 0)
        {
            time[i] = frame.TotalMicroseconds;
            bytes += allocated;
        }
    }

    Array.Sort(time);
    Console.WriteLine(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"tools\":\"{tools}\",\"change\":\"{change}\",\"frames\":{frames},\"frame_us_p50\":{time[frames / 2]:F2},\"frame_us_p99\":{time[frames * 99 / 100]:F2},\"bytes\":{bytes}}}"
        )
    );
    await app.DisposeAsync();
    if (host is not null)
    {
        host.RunEnded();
        DevToolsSupport.Host = null;
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

static async Task MeasureGraph(int frames, int readings)
{
    string folder = Path.Combine(Path.GetTempPath(), "xylemui-bench-" + Guid.NewGuid().ToString("N")[..12]);
    var host = new DevToolsHost(new DevToolsOptions { AllowConnections = false }) { Folder = folder };
    DevToolsSupport.Host = host;
    host.RunStarted(HeadlessSession.Dispatcher);
    Signal<int> step = Signal.Create(0);
    HeadlessApp app = await HeadlessApp.StartAsync(() => Root("color", step));
    WindowCore core = app.Windows[0].Core;
    host.WindowOpened(core);
    FrameLog log = core.Frames.Log!;
    _ = Frames(app, step, FrameLog.Kept);
    foreach (string graph in (string[])["off", "on", "off"])
    {
        core.Frames.SetGraph(graph == "on" ? new FrameOverlay(host.Windows[0]) : null);
        _ = Frames(app, step, FrameLog.Kept);
        _ = Frames(app, step, frames);
        FrameRecord[] records = [.. Enumerable.Range(log.Count - frames, frames).Select(index => log[index])];
        IEnumerable<string> stages = Enumerable
            .Range(0, StageTimes.Count)
            .Select(stage => string.Create(CultureInfo.InvariantCulture, $",\"{(FrameStage)stage}_us\":{Median(frame => frame.Stages[stage]):F2}"));
        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{{\"graph\":\"{graph}\",\"frames\":{frames},\"total_us\":{Median(static frame => frame.Total):F2}{string.Concat(stages)},\"bytes\":{records.Sum(static frame => frame.Allocated)}}}"
            )
        );

        double Median(Func<FrameRecord, float> time)
        {
            float[] times = [.. records.Select(time)];
            Array.Sort(times);
            return times[frames / 2] * 1000d;
        }
    }

    core.Frames.SetGraph(null);
    _ = app.Keyboard.Press(Key.F12);
    _ = app.PumpAndSettle();
    var read = new double[readings];
    var drawn = new double[read.Length];
    var cycles = new ulong[read.Length];
    (int At, double Collecting, CycleTimes Cycles) longest = default;
    double most = 0;
    for (int i = -200; i < read.Length; i++)
    {
        step.Set(step.Peek() + 1);
        app.Pump(TimeSpan.Zero);
        long start = Stopwatch.GetTimestamp();
        host.Screen!.Graph.Read(host.Windows[0]);
        TimeSpan reading = Stopwatch.GetElapsedTime(start);
        TimeSpan collected = GC.GetTotalPauseDuration();
        int processor = Thread.GetCurrentProcessorId();
        CycleTimes before = CycleTimes.Read(processor);
        start = Stopwatch.GetTimestamp();
        app.Pump(TimeSpan.Zero);
        TimeSpan drawing = Stopwatch.GetElapsedTime(start);
        CycleTimes took = CycleTimes.Read(processor) - before;
        collected = GC.GetTotalPauseDuration() - collected;
        if (i >= 0)
        {
            (read[i], drawn[i], cycles[i]) = (reading.TotalMicroseconds, drawing.TotalMicroseconds, took.Thread);
            if (drawn[i] > most)
            {
                most = drawn[i];
                longest = (i, collected.TotalMicroseconds, took);
            }
        }
    }

    Array.Sort(read);
    Array.Sort(drawn);
    Array.Sort(cycles);
    Console.WriteLine(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"graph\":\"window\",\"readings\":{read.Length},\"read_us_p50\":{read[read.Length / 2]:F2},\"frame_us_p50\":{drawn[read.Length / 2]:F2},\"frame_us_max\":{drawn[^1]:F2},\"max_at\":{longest.At},\"max_gc_us\":{longest.Collecting:F2},\"max_kcycles\":{longest.Cycles.Thread / 1000},\"max_process_kcycles\":{longest.Cycles.Process / 1000},\"max_idle_kcycles\":{longest.Cycles.Idle / 1000},\"frame_kcycles_p50\":{cycles[read.Length / 2] / 1000}}}"
        )
    );
    _ = app.PumpAndSettle();
    await app.DisposeAsync();
    host.RunEnded();
    DevToolsSupport.Host = null;
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }
}

static async Task MeasureStages(string change, int frames, bool draws)
{
    const int Turn = 50;
    string folder = Path.Combine(Path.GetTempPath(), "xylemui-bench-" + Guid.NewGuid().ToString("N")[..12]);
    var host = new DevToolsHost(new DevToolsOptions { AllowConnections = false }) { Folder = folder };
    DevToolsSupport.Host = host;
    host.RunStarted(HeadlessSession.Dispatcher);
    Signal<int> step = Signal.Create(0);
    HeadlessApp app = await HeadlessApp.StartAsync(
        () => Root(change, step, spaced: true),
        new HeadlessOptions { Renderer = draws ? () => new WarpRenderer() : null }
    );
    WindowCore core = app.Windows[0].Core;
    host.WindowOpened(core);
    _ = app.PumpAndSettle();
    _ = app.Keyboard.Press(Key.F12);
    _ = app.PumpAndSettle();
    HeadlessWindow window = app.ToolWindows[0];
    window.Focus(window.FindByRole(SemanticsRole.SearchBox)[0]);
    _ = window.Keyboard.Type("first");
    _ = window.Keyboard.Press(Key.Enter);
    _ = app.PumpAndSettle();
    IWindowOverlay overlay = core.Frames.Overlay ?? throw new InvalidOperationException("No part has a frame.");

    // By stage, then the whole frame, then the bytes; one list without the frame and one with it.
    var took = new List<double>[2, StageTimes.Count + 2];
    for (int i = 0; i < took.Length; i++)
    {
        took[i / (StageTimes.Count + 2), i % (StageTimes.Count + 2)] = [];
    }

    FrameLog log = core.Frames.Log!;
    for (int i = -400; i < frames; i++)
    {
        int turn = (i + 400) % Turn;
        int shown = ((i + 400) / Turn) % 2;
        if (turn == 0)
        {
            core.Frames.SetOverlay(shown == 1 ? overlay : null);
        }

        // As on a screen, one frame every refresh. With no pause the thread waits in Submit until WARP has drawn the frame before, and about
        // 1 to 2 ms longer when the frame has a second list, a popup's too, with no more CPU time.
        Thread.Sleep(16);
        int written = log.Written;
        step.Set(step.Peek() + 1);
        app.Pump(TimeSpan.FromMilliseconds(16));
        if (log.Written != written + 1 || core.Frames.Overlay is null != (shown == 0))
        {
            throw new InvalidOperationException("The app did not run one frame, or the tools changed what is over it.");
        }

        // The first frame of a turn also adds the frame or takes it away.
        if (i >= 0 && turn > 0)
        {
            FrameRecord frame = log[log.Count - 1];
            for (int stage = 0; stage < StageTimes.Count; stage++)
            {
                took[shown, stage].Add(frame.Stages[stage] * 1000);
            }

            took[shown, StageTimes.Count].Add(frame.Total * 1000);
            took[shown, StageTimes.Count + 1].Add(frame.Allocated);
        }
    }

    for (int shown = 0; shown < 2; shown++)
    {
        var line = new StringBuilder();
        _ = line.Append(
            CultureInfo.InvariantCulture,
            $"{{\"warp\":{(draws ? "true" : "false")},\"change\":\"{change}\",\"frame_shown\":{(shown == 1 ? "true" : "false")},\"frames\":{took[shown, 0].Count}"
        );
        for (int stage = 0; stage < StageTimes.Count + 2; stage++)
        {
            string name =
                stage < StageTimes.Count ? ((FrameStage)stage).ToString() + "_us"
                : stage == StageTimes.Count ? "Total_us"
                : "Allocated";
            took[shown, stage].Sort();
            _ = line.Append(CultureInfo.InvariantCulture, $",\"{name}\":{took[shown, stage][took[shown, stage].Count / 2]:F2}");
        }

        Console.WriteLine(line.Append('}'));
    }

    core.Frames.SetOverlay(overlay);
    _ = app.PumpAndSettle();
    await app.DisposeAsync();
    host.RunEnded();
    DevToolsSupport.Host = null;
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }
}

static async Task MeasureClosed(int readings)
{
    string folder = Path.Combine(Path.GetTempPath(), "xylemui-bench-" + Guid.NewGuid().ToString("N")[..12]);
    var host = new DevToolsHost(new DevToolsOptions { AllowConnections = false }) { Folder = folder };
    DevToolsSupport.Host = host;
    host.RunStarted(HeadlessSession.Dispatcher);
    Signal<int> step = Signal.Create(0);
    HeadlessApp app = await HeadlessApp.StartAsync(() => Root("width", step));
    host.WindowOpened(app.Windows[0].Core);

    // The JIT compiler has its fast code of the frame before the first reading that counts.
    _ = Frames(app, step, 500);
    double before = Frames(app, step, readings);
    for (int i = 0; i < 2; i++)
    {
        _ = app.Keyboard.Press(Key.F12);
        _ = app.PumpAndSettle();
    }

    if (host.Screen is not null)
    {
        throw new InvalidOperationException("The tools' window is still open.");
    }

    _ = Frames(app, step, 10);
    double closed = Frames(app, step, readings);
    Console.WriteLine(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"change\":\"width\",\"readings\":{readings},\"before_ms_p50\":{before:F3},\"closed_ms_p50\":{closed:F3}}}"
        )
    );
    _ = app.PumpAndSettle();
    await app.DisposeAsync();
    host.RunEnded();
    DevToolsSupport.Host = null;
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }
}

static async Task MeasureFind(bool named, int readings)
{
    HeadlessApp app = await HeadlessApp.StartAsync(() => Root(named ? "named" : "none", Signal.Create(0)));
    WindowCore core = app.Windows[0].Core;
    InspectedWindow[] windows = [new InspectedWindow(1, "Bench", core)];
    var commands = new DevToolsCommands(() => windows);
    var request = new DevToolsRequest();
    request.Read("{\"id\":1,\"command\":\"find\",\"key\":\"first\"}"u8);
    _ = Find(commands, request, readings, drops: true);
    double none = Find(commands, request, readings, drops: true);
    _ = Find(commands, request, readings, drops: false);
    double kept = Find(commands, request, readings, drops: false);
    commands.Accessibility.Stop();
    Console.WriteLine(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"command\":\"find\",\"named\":{(named ? "true" : "false")},\"readings\":{readings},\"none_ms_p50\":{none:F3},\"kept_ms_p50\":{kept:F3}}}"
        )
    );
    _ = app.PumpAndSettle();
    await app.DisposeAsync();
}

// The median time of a command; when it drops, the accessibility tree goes before each, untimed.
static double Find(DevToolsCommands commands, DevToolsRequest request, int count, bool drops)
{
    var took = new double[count];
    var buffer = new ArrayBufferWriter<byte>();
    for (int i = 0; i < count; i++)
    {
        buffer.Clear();
        using var json = new Utf8JsonWriter(buffer);
        if (drops)
        {
            commands.Accessibility.Stop();
        }

        long start = Stopwatch.GetTimestamp();
        commands.Run(request, json);
        took[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    Array.Sort(took);
    return took[count / 2];
}

// The median time of frames that each follow a change.
static double Frames(HeadlessApp app, Signal<int> step, int count)
{
    var took = new double[count];
    for (int i = 0; i < count; i++)
    {
        step.Set(step.Peek() + 1);
        long start = Stopwatch.GetTimestamp();
        app.Pump(TimeSpan.FromMilliseconds(16));
        took[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    Array.Sort(took);
    return took[count / 2];
}

static int Count(PartRow row) => 1 + row.Rows.Sum(Count);

static Element Root(string change, Signal<int> step, bool spaced = false)
{
    var columns = new Element[Columns];
    for (int i = 0; i < Columns; i++)
    {
        var boxes = new Element[Boxes];
        for (int j = 0; j < Boxes; j++)
        {
            boxes[j] = Box().Height(1).Width(5).Background(Color.FromRgb(0x808080));
            if (change == "named")
            {
                _ = boxes[j].Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Part" });
            }
        }

        columns[i] = Column(boxes);
    }

    Element first = Box().Height(1).Width(5).TestId("first");
    if (spaced)
    {
        _ = first.Margin(2).Padding(2);
    }

    if (change == "color")
    {
        _ = first.Background(Computed.Create(() => new Paint(Color.FromRgb(step.Get() % 2 == 0 ? 0x808080u : 0x909090u))));
    }
    else if (change == "width")
    {
        _ = Effect.Create(() => first.Width(5 + (step.Get() % 2)));
    }

    // The part that comes and goes is there in every second reading.
    Element second = change == "part" ? Show(Computed.Create(() => step.Get() % 2 == 0), () => Box().Width(5)) : Box().Width(5);
    return Row([first, second, .. columns]);
}
