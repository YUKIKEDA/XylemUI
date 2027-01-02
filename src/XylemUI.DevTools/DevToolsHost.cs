using System.Globalization;

namespace XylemUI;

/// <summary>
/// The developer tools of a running app: keeps the list of its windows and opens the pipe that other programs connect to (design
/// §12.6). The UI thread makes every call.
/// </summary>
/// <param name="options">What the tools do.</param>
internal sealed class DevToolsHost(DevToolsOptions options) : IDevToolsHost
{
    // Picks a part in the app's windows, as in Chrome; the app cannot change it.
    private static readonly Keystroke PickKey = new(Key.C, KeyModifiers.Control | KeyModifiers.Shift);

    private DevToolsServer? _server;
    private UiDispatcher? _dispatcher;
    private UiWork? _work;
    private int _lastWindow;
    private ToolScreen? _screen;
    private TriedParts? _tried;

    // The key that opened or closed the window is still down: its repeats and its release are the tools' too.
    private Key _held;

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
    /// Gets the folder the place of the tools' window is kept in, one for all apps of the user (design §12.6, "画面").
    /// </summary>
    internal string Folder { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XylemUI", "DevTools");

    /// <summary>
    /// Gets the values that are tried on the app, from the tools' window and by the commands.
    /// </summary>
    internal TriedParts Tried => _tried ??= new TriedParts(() => _windows);

    /// <summary>
    /// Gets what starts the editor; the tests give their own.
    /// </summary>
    internal IEditorPrograms Editors { get; init; } = new EditorPrograms();

    /// <summary>
    /// Gets the clock that times the app's frames and its code; the tests give their own.
    /// </summary>
    internal TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the tools' window; <see langword="null"/> while it is closed.
    /// </summary>
    internal ToolScreen? Screen => _screen;

    /// <summary>
    /// Returns the name of the pipe of an app.
    /// </summary>
    /// <param name="processId">The app's process number.</param>
    /// <returns>The name.</returns>
    public static string PipeName(int processId) => string.Create(CultureInfo.InvariantCulture, $"xylemui-devtools-{processId}");

    /// <inheritdoc/>
    public void RunStarted(UiDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        if (options.AllowConnections)
        {
            StartServer(dispatcher);
        }

        if (_server is not null || options.OpenKey is not null)
        {
            UiWork.Current = _work = new UiWork(Time);
            CreationPlaces.SetActive(true);
        }
    }

    private void StartServer(UiDispatcher dispatcher)
    {
        var server = new DevToolsServer(PipeName(Environment.ProcessId), dispatcher, () => _windows, tried: Tried);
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

        _screen?.WindowsChanged();
    }

    /// <inheritdoc/>
    public void WindowClosed(WindowCore core)
    {
        _windows = Array.FindAll(_windows, window => window.Core != core);
        if (core.Frames.Log is { } log)
        {
            _work?.Remove(log);
        }

        _screen?.WindowsChanged();
    }

    /// <inheritdoc/>
    public bool TakesKey(UiWindow window, in KeyInput input)
    {
        if (_dispatcher is null)
        {
            return false;
        }

        if (input.Kind == KeyEventKind.Up)
        {
            bool held = _held != Key.None && input.Key == _held;
            _held = held ? Key.None : _held;
            return held;
        }

        Action? told =
            options.OpenKey is { } key && key.Matches(input.Key, input.BindingChar, input.Modifiers) ? () => Toggle(window)
            : _screen is not { } screen ? null
            : PickKey.Matches(input.Key, input.BindingChar, input.Modifiers) ? () => screen.Pick(!screen.Picker.IsPicking)
            : input.Key == Key.Escape && screen.Picker.IsPicking ? () => screen.Pick(false)
            : null;
        if (told is null)
        {
            // The key that ended the picking and is still down.
            return input.IsRepeat && input.Key == _held && _held != Key.None;
        }

        _held = input.Key;
        if (!input.IsRepeat)
        {
            // Not in the key's own work, which is the app's time.
            _dispatcher.PostCallback(static state => ((Action)state!)(), told, batched: false, fromTools: true);
        }

        return true;
    }

    // Opens the window for the window that got the key, or closes it.
    private void Toggle(UiWindow from)
    {
        if (_screen is { } open)
        {
            open.Close();
            return;
        }

        if (AppCore.Current is null || Array.Find(_windows, window => window.Core.UiWindow == from) is not { } pressed)
        {
            return;
        }

        var screen = new ToolScreen(() => _windows, _dispatcher!, Editors, Folder, Tried, Time);
        _screen = screen;
        screen.Closed += () => _screen = null;
        try
        {
            screen.Open(pressed);
        }
        catch
        {
            _screen = null;
            throw;
        }
    }

    /// <inheritdoc/>
    public void RunEnded()
    {
        _windows = [];
        _dispatcher = null;
        _held = Key.None;
        _server?.Dispose();
        _server = null;
        UiWork.Current = _work = null;
        ChangeLog.Current = null;
        CreationPlaces.SetActive(false);
        TriedStyles.SetActive(false);
    }
}
