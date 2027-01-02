using System.Diagnostics;
using System.Globalization;

namespace XylemUI.E2E;

// The trace of `app --texts --trace <file>` and `app --buttons --trace <file>` (row M1b, Issue #1769): where the time from a key to
// the screen goes in the window itself. In the place of the developer tools (DevToolsSupport.Host), it gives the window a frame log
// (row DT2) and, at each key the window's handler takes, appends to the file the key's time and the frames written since the key
// before: their start, their time, and the time of each stage. All times are QPC ticks (Stopwatch), the clock `input-latency`
// writes its keys' send and screen times in, so that the two files line up. The frames of the last key are not written: the
// harness ends the app. It needs a publish with -p:XylemUIDevToolsSupport=true; without it the host is never called, and the
// file holds only the keys.
//   key <qpc>
//   frame <start qpc> <end qpc> <layout> <after layout> <accessibility> <display list> <glyphs> <submit> <present>  (ms)
internal sealed class WidgetTrace : IDevToolsHost, IDisposable
{
    private readonly StreamWriter _file;
    private UiWork? _work;
    private long _zero;
    private FrameLog? _log;
    private int _written;

    private WidgetTrace(string path)
    {
        _file = new StreamWriter(path, append: false) { AutoFlush = true };
        _file.WriteLine(string.Create(CultureInfo.InvariantCulture, $"qpc_frequency {Stopwatch.Frequency}"));
    }

    // The trace of this process, once Start has made it.
    public static WidgetTrace? Current { get; private set; }

    public static void Start(string path) => DevToolsSupport.Host = Current = new WidgetTrace(path);

    // Called by the windows' key handler before it switches the marker.
    public void KeyTaken()
    {
        long now = Stopwatch.GetTimestamp();
        if (_log is { } log)
        {
            int from = Math.Max(_written, log.Written - log.Count);
            for (int n = from; n < log.Written; n++)
            {
                FrameRecord frame = log[n - (log.Written - log.Count)];
                long start = _zero + (long)(frame.Start * Stopwatch.Frequency / 1000);
                long end = start + (long)(frame.Total * Stopwatch.Frequency / 1000);
                var line = new System.Text.StringBuilder();
                _ = line.Append(CultureInfo.InvariantCulture, $"frame {start} {end}");
                for (int s = 0; s < StageTimes.Count; s++)
                {
                    _ = line.Append(CultureInfo.InvariantCulture, $" {frame.Stages[s]:0.####}");
                }

                _file.WriteLine(line.ToString());
            }

            _written = log.Written;
        }

        _file.WriteLine(string.Create(CultureInfo.InvariantCulture, $"key {now}"));
    }

    void IDevToolsHost.RunStarted(UiDispatcher dispatcher)
    {
        UiWork.Current = _work = new UiWork();
        _zero = Stopwatch.GetTimestamp();
    }

    // It has no window of its own to open.
    bool IDevToolsHost.TakesKey(UiWindow window, in KeyInput input) => false;

    void IDevToolsHost.WindowOpened(WindowCore core)
    {
        if (_work is not null)
        {
            core.Frames.Log = _log = new FrameLog(core.Frames, _work);
            _work.Add(_log);
        }
    }

    void IDevToolsHost.WindowClosed(WindowCore core) { }

    void IDevToolsHost.RunEnded() => Dispose();

    public void Dispose() => _file.Dispose();
}
