using System.Globalization;

namespace XylemUI;

/// <summary>
/// The developer tools of a running app: keeps the list of its windows and opens the pipe that other programs connect to (design
/// §12.6). The UI thread makes every call.
/// </summary>
/// <param name="options">What the tools do.</param>
internal sealed class DevToolsHost(DevToolsOptions options) : IDevToolsHost
{
    private DevToolsServer? _server;
    private UiWork? _work;
    private int _lastWindow;

    // Replaced as a whole on the UI thread, so that a connection's thread reads one list or the next.
    private volatile InspectedWindow[] _windows = [];

    /// <summary>
    /// Gets the app's open windows, in the order they were opened. Any thread may read it.
    /// </summary>
    public IReadOnlyList<InspectedWindow> Windows => _windows;

    /// <summary>
    /// Gets the server of the pipe; <see langword="null"/> before the app starts, after it ends, and in an app that allows no
    /// connection.
    /// </summary>
    internal DevToolsServer? Server => _server;

    /// <summary>
    /// Returns the name of the pipe of an app.
    /// </summary>
    /// <param name="processId">The app's process number.</param>
    /// <returns>The name.</returns>
    public static string PipeName(int processId) => string.Create(CultureInfo.InvariantCulture, $"xylemui-devtools-{processId}");

    /// <inheritdoc/>
    public void RunStarted(UiDispatcher dispatcher)
    {
        if (!options.AllowConnections)
        {
            return;
        }

        var server = new DevToolsServer(PipeName(Environment.ProcessId), dispatcher, () => _windows);
        try
        {
            server.Start();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The app runs without the tools: a pipe that cannot be opened is no reason not to start it.
            ErrorReporting.Report(exception, ExceptionSource.Dispatch, "DevTools");
            return;
        }

        _server = server;
        UiWork.Current = _work = new UiWork();
        CreationPlaces.SetActive(true);
    }

    /// <inheritdoc/>
    public void WindowOpened(WindowCore core)
    {
        _windows = [.. _windows, new InspectedWindow(++_lastWindow, core.Controls.Title, core)];
        if (_work is not null)
        {
            core.Frames.Log = new FrameLog(core.Frames, _work);
            _work.Add(core.Frames.Log);
        }
    }

    /// <inheritdoc/>
    public void WindowClosed(WindowCore core)
    {
        _windows = Array.FindAll(_windows, window => window.Core != core);
        if (core.Frames.Log is { } log)
        {
            _work?.Remove(log);
        }
    }

    /// <inheritdoc/>
    public void RunEnded()
    {
        _windows = [];
        _server?.Dispose();
        _server = null;
        UiWork.Current = _work = null;
        ChangeLog.Current = null;
        CreationPlaces.SetActive(false);
        TriedStyles.SetActive(false);
    }
}
