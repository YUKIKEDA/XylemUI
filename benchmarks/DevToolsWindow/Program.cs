using System.Diagnostics;
using System.Globalization;
using XylemUI;
using XylemUI.Testing;
using static XylemUI.Elements;

// The median and the longest of 101 readings of an app of 10,000 parts by the developer tools' window (row DT4a), one line of JSON for
// each case: what changed in the app (a color, a width, or a part that comes and goes), and whether the tree shows the window's 100
// rows or, with each of them open, all 10,000. "read" is the reading, "frame" the frame of the tools' window after it.
// It draws nothing and opens no window of the OS. Options: --readings N.
// --frames N measures the app's own frames instead, with the tools' window not there (design §12.6, the table of figures): without the
// tools, with the tools and their window never opened, and with their window opened and closed again before the first frame.
const int Columns = 100;
const int Boxes = 99;

int at = Array.IndexOf(args, "--readings");
int framesAt = Array.IndexOf(args, "--frames");
int frames = framesAt < 0 ? 0 : int.Parse(args[framesAt + 1], CultureInfo.InvariantCulture);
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

    foreach (bool open in (bool[])[false, true])
    {
        foreach (string change in (string[])["color", "width", "part"])
        {
            await Measure(change, open, readings);
        }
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
    for (int i = -10; i < readings; i++)
    {
        step.Set(step.Peek() + 1);
        app.Pump(TimeSpan.FromMilliseconds(16));
        int before = screen.Readings;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        screen.ReadAgain();
        TimeSpan reading = Stopwatch.GetElapsedTime(start);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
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
        }
    }

    Array.Sort(read);
    Array.Sort(frame);
    Console.WriteLine(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"change\":\"{change}\",\"open\":{(open ? "true" : "false")},\"parts\":{parts},\"readings\":{readings},\"read_ms_p50\":{read[readings / 2]:F3},\"read_ms_max\":{read[^1]:F3},\"read_bytes\":{bytes / readings},\"frame_ms_p50\":{frame[readings / 2]:F3},\"frame_ms_max\":{frame[^1]:F3}}}"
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

static int Count(PartRow row) => 1 + row.Rows.Sum(Count);

static Element Root(string change, Signal<int> step)
{
    var columns = new Element[Columns];
    for (int i = 0; i < Columns; i++)
    {
        var boxes = new Element[Boxes];
        for (int j = 0; j < Boxes; j++)
        {
            boxes[j] = Box().Height(1).Width(5).Background(Color.FromRgb(0x808080));
        }

        columns[i] = Column(boxes);
    }

    Element first = Box().Height(1).Width(5);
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
