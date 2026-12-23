using System.Text.Json;
using XylemUI.Platform.Windows;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The developer tools (design §12.6) where they need a shaped text or a window: the search by text, and what XylemApp tells the tools. The
// rest is tested in XylemUI.DevTools.Tests.
[Collection(UiThreadGroup.Name)]
public sealed class DevToolsTests(UiThreadFixture ui)
{
    /// <summary>
    /// The command find_all finds a text by what it shows, and the node carries the text as it is, a lone surrogate replaced, and Japanese
    /// not escaped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the texts "保存" and one that ends with a lone surrogate.
    ///
    /// Steps:
    /// - Run find_all with "保存"; run tree.
    ///
    /// Expected:
    /// - One node with the text "保存", whose bytes are in the JSON as they are. The tree is valid JSON, and the other text ends with
    ///   U+FFFD.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FindAll_FindsAText()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Text(() => "保存"), Text(() => "x\uD83D")));
        InspectedWindow[] windows = [new InspectedWindow(1, "Headless", app.Core)];
        var commands = new DevToolsCommands(() => windows);

        string found = Run(commands, """{"id":1,"command":"find_all","key":"保存"}""");
        string tree = Run(commands, """{"id":2,"command":"tree"}""");

        Assert.Contains("\"text\":\"保存\"", found, StringComparison.Ordinal);
        using var foundJson = JsonDocument.Parse(found);
        Assert.Single(foundJson.RootElement.GetProperty("nodes").EnumerateArray());
        using var treeJson = JsonDocument.Parse(tree);
        Assert.Contains(treeJson.RootElement.GetProperty("nodes").EnumerateArray(), node =>
            node.TryGetProperty("text", out JsonElement text) && text.GetString() == "x\uFFFD"
        );
    }

    /// <summary>
    /// A screenshot of the real renderer is the harness's picture of the same window, and a click finds a button by the text in it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of 60 by 40 on WARP: a blue button with the text "OK" that counts its clicks.
    ///
    /// Steps:
    /// - Take the picture in a frame as the command screenshot does, and read the frame back with the harness; click the text "OK".
    ///
    /// Expected:
    /// - The same pixels, some of them blue; one click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScreenshotAndClick_OnTheRealRenderer()
    {
        int clicks = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Box(Text(() => "OK")).Background(Color.FromRgb(0x0000FF)).OnClick(() => clicks++),
            new HeadlessOptions
            {
                Width = 60,
                Height = 40,
                Renderer = () => new WarpRenderer(),
            }
        );
        Color[]? taken = null;
        app.Core.Frames.CaptureNextFrame((pixels, _, _) => taken = pixels);
        _ = app.PumpAndSettle();

        Assert.Equal(app.Capture(out _, out _), taken);
        Assert.Contains(Color.FromRgb(0x0000FF), taken!);

        var request = new DevToolsRequest();
        request.Read("""{"id":1,"command":"click","key":"OK"}"""u8);
        _ = DevToolsInput.Run(new InspectedWindow(1, "Headless", app.Core), request);
        Assert.Equal(1, clicks);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// <c>XylemApp.Run</c> tells the tools that it starts, before the root function runs, which window it opened, that the window closed,
    /// and that it ended, also when the root wrapper throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tools that record what they are told. The message loop's iteration hook asks the window to close, and quits after 5 s.
    ///
    /// Steps:
    /// - Run the app with a root function that notes itself; run it again with a root wrapper that throws.
    ///
    /// Expected:
    /// - "started", "root", "opened", "closed", "ended"; then "started", "ended", and the wrapper's exception.
    /// </remarks>
    [Fact]
    public void Run_TellsTheTools() =>
        ui.Invoke(() =>
        {
            using var watchdog = new LoopWatchdog();
            var host = new RecordingHost();
            IDevToolsHost? before = DevToolsSupport.Host;
            DevToolsSupport.Host = host;
            string[] first;
            try
            {
                Win32MessageLoop.IterationHook = () =>
                {
                    if (watchdog.Expired)
                    {
                        Win32MessageLoop.Quit(1);
                        return;
                    }

                    host.Core?.Controls.Close();
                };
                _ = XylemApp.Run(
                    () =>
                    {
                        host.Log.Add("root");
                        return Box();
                    },
                    new WindowOptions("Developer tools test", 100, 80)
                );
                first = [.. host.Log];
                host.Log.Clear();
                TestRootWrapper.Inner = static _ => throw new InvalidOperationException("The wrapper fails.");
                Assert.Throws<InvalidOperationException>(() => XylemApp.Run(Box, new WindowOptions("Developer tools test", 100, 80)));
            }
            finally
            {
                TestRootWrapper.Inner = null;
                Win32MessageLoop.IterationHook = null;
                DevToolsSupport.Host = before;
            }

            Assert.False(watchdog.Expired);
            Assert.Equal(["started", "root", "opened", "closed", "ended"], first);
            Assert.Equal(["started", "ended"], host.Log);
        });

    private static string Run(DevToolsCommands commands, string line)
    {
        var request = new DevToolsRequest();
        request.Read(System.Text.Encoding.UTF8.GetBytes(line));
        using var bytes = new MemoryStream();
        using (
            var json = new Utf8JsonWriter(
                bytes,
                new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }
            )
        )
        {
            commands.Run(request, json);
        }

        return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
    }

    private sealed class RecordingHost : IDevToolsHost
    {
        public List<string> Log { get; } = [];

        public WindowCore? Core { get; private set; }

        public void RunStarted(UiDispatcher dispatcher) => Log.Add("started");

        public void WindowOpened(WindowCore core)
        {
            Core = core;
            Log.Add("opened");
        }

        public void WindowClosed(WindowCore core)
        {
            Core = null;
            Log.Add("closed");
        }

        public void RunEnded() => Log.Add("ended");
    }
}
