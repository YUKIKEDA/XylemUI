using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.DevToolsTests;

// How an app puts the developer tools in (design §12.6, "入れ方"): DevTools.Enable, once and before the app starts, and nothing of them when
// the switch is off. Each test puts back the process's state, which the UI thread alone touches.
public sealed class DevToolsTests : IDisposable
{
    private readonly IDevToolsHost? _host = DevToolsSupport.Host;
    private readonly bool _hasRun = DevToolsSupport.HasRun;

    public DevToolsTests()
    {
        DevToolsSupport.Host = null;
        DevToolsSupport.HasRun = false;
    }

    public void Dispose()
    {
        DevToolsSupport.Host?.RunEnded();
        DevToolsSupport.Host = _host;
        DevToolsSupport.HasRun = _hasRun;
    }

    /// <summary>
    /// The second call of Enable throws, and the first one's tools stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that has not started.
    ///
    /// Steps:
    /// - Enable the tools; enable them again.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>, and the tools of the first call.
    /// </remarks>
    [UiFact]
    public void Enable_Twice_Throws()
    {
        XylemUI.DevTools.Enable();
        IDevToolsHost? first = DevToolsSupport.Host;

        Assert.NotNull(first);
        Assert.Throws<InvalidOperationException>(() => XylemUI.DevTools.Enable());
        Assert.Same(first, DevToolsSupport.Host);
    }

    /// <summary>
    /// Enable throws after an app has started.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app started without the tools.
    ///
    /// Steps:
    /// - Enable the tools.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>, and no tools.
    /// </remarks>
    [UiFact]
    public void Enable_AfterTheAppStarted_Throws()
    {
        DevToolsSupport.RunStarted(HeadlessSession.Dispatcher);

        Assert.Throws<InvalidOperationException>(() => XylemUI.DevTools.Enable());
        Assert.Null(DevToolsSupport.Host);
    }

    /// <summary>
    /// With the switch off, as a publish has it, Enable does nothing, however often it is called.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The switch <c>XylemUI.DevTools.IsSupported</c> off.
    ///
    /// Steps:
    /// - Enable the tools twice.
    ///
    /// Expected:
    /// - No exception and no tools.
    /// </remarks>
    [UiFact]
    public void Enable_WithTheSwitchOff_DoesNothing()
    {
        AppContext.SetSwitch(DevToolsSupport.SwitchName, false);
        try
        {
            XylemUI.DevTools.Enable();
            XylemUI.DevTools.Enable();
            Assert.Null(DevToolsSupport.Host);
        }
        finally
        {
            AppContext.SetSwitch(DevToolsSupport.SwitchName, true);
        }
    }

    /// <summary>
    /// The tools open the pipe named after the process when the app starts, list a window while it is open, and close the pipe when the
    /// app ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools enabled with the defaults.
    ///
    /// Steps:
    /// - Start the app; open a window; connect to <c>xylemui-devtools-</c> and the process's number; close the window; end the app.
    ///
    /// Expected:
    /// - The app's first line lists the window; after the close the tools have none; after the end there is no server, and the program
    ///   sees the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ARun_OpensThePipeOfTheProcess()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        XylemUI.DevTools.Enable();
        var host = Assert.IsType<DevToolsHost>(DevToolsSupport.Host);

        DevToolsSupport.RunStarted(HeadlessSession.Dispatcher);
        host.WindowOpened(app.Core);
        await using PipeClient client = await PipeClient.ConnectAsync("xylemui-devtools-" + Environment.ProcessId);
        Assert.Single((await client.ReadAsync()).GetProperty("windows").EnumerateArray());

        host.WindowClosed(app.Core);
        Assert.Empty(host.Windows);
        host.RunEnded();
        Assert.Null(host.Server);
        Assert.Null(await client.ReadLineAsync());
    }

    /// <summary>
    /// An app that allows no connection opens no pipe.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tools enabled with <see cref="DevToolsOptions.AllowConnections"/> false.
    ///
    /// Steps:
    /// - Start the app; try to open a pipe of the process's name as its first instance, which fails while another is open.
    ///
    /// Expected:
    /// - No server, and the pipe opens.
    /// </remarks>
    [UiFact]
    public void AllowConnections_False_OpensNoPipe()
    {
        XylemUI.DevTools.Enable(new DevToolsOptions { AllowConnections = false });
        var host = Assert.IsType<DevToolsHost>(DevToolsSupport.Host);

        DevToolsSupport.RunStarted(HeadlessSession.Dispatcher);

        Assert.Null(host.Server);
        using var pipe = new System.IO.Pipes.NamedPipeServerStream(
            DevToolsHost.PipeName(Environment.ProcessId),
            System.IO.Pipes.PipeDirection.InOut,
            1,
            System.IO.Pipes.PipeTransmissionMode.Byte,
            System.IO.Pipes.PipeOptions.FirstPipeInstance
        );
    }
}
