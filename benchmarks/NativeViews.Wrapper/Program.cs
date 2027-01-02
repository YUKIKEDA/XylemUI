using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace NativeViews.Wrapper;

/// <summary>
/// Makes a WebView2 environment, a controller on a message-only window (HWND_MESSAGE: nothing is shown; the window's
/// a11y is not what this part looks at), loads a page and runs a script, all through the managed wrapper. Each step
/// prints one line; a step that throws prints the exception, which is what NativeAOT's COM support decides.
/// </summary>
internal static partial class Program
{
    private static readonly nint HwndMessage = -3;

    [STAThread]
    private static int Main()
    {
        var watchdog = new Thread(() =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(60));
            Console.WriteLine("wrapper_watchdog");
            Environment.Exit(3);
        })
        {
            IsBackground = true,
        };
        watchdog.Start();
        Console.WriteLine($"wrapper_start aot={!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
        try
        {
            Console.WriteLine("wrapper_version " + CoreWebView2Environment.GetAvailableBrowserVersionString());
            SynchronizationContext.SetSynchronizationContext(new PumpContext());
            CoreWebView2Environment environment = Wait(
                CoreWebView2Environment.CreateAsync(null, Path.Combine(Path.GetTempPath(), "XylemUI.NV0.Wrapper"))
            );
            Console.WriteLine("wrapper_environment " + environment.BrowserVersionString);
            nint window = CreateWindowExW(0, "STATIC", "NV0 wrapper", 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
            CoreWebView2Controller controller = Wait(environment.CreateCoreWebView2ControllerAsync(window));
            Console.WriteLine("wrapper_controller ok");
            var navigated = new TaskCompletionSource<bool>();
            controller.CoreWebView2.NavigationCompleted += (_, e) => navigated.TrySetResult(e.IsSuccess);
            controller.CoreWebView2.NavigateToString("<!doctype html><title>NV0</title><p>wrapper</p>");
            Console.WriteLine("wrapper_navigated " + Wait(navigated.Task));
            Console.WriteLine("wrapper_script " + Wait(controller.CoreWebView2.ExecuteScriptAsync("1 + 1")));
            controller.Close();
            _ = DestroyWindow(window);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"wrapper_failed {exception.GetType().FullName}: {exception.Message}");
            return 1;
        }

        Console.WriteLine("wrapper_end");
        return 0;
    }

    /// <summary>Pumps this thread's messages until the task ends (WebView2 calls back on the thread that asked).</summary>
    private static T Wait<T>(Task<T> task)
    {
        long end = Environment.TickCount64 + 30_000;
        while (!task.IsCompleted && Environment.TickCount64 < end)
        {
            Pump();
            Thread.Sleep(5);
        }

        return task.IsCompleted ? task.GetAwaiter().GetResult() : throw new TimeoutException("No answer in 30 s.");
    }

    private static void Pump()
    {
        while (PeekMessageW(out Msg message, 0, 0, 0, 1))
        {
            _ = TranslateMessage(in message);
            _ = DispatchMessageW(in message);
        }

        PumpContext.RunQueued();
    }

    /// <summary>Runs the continuations of the wrapper's tasks on this thread, between the messages.</summary>
    private sealed class PumpContext : SynchronizationContext
    {
        private static readonly Queue<(SendOrPostCallback, object?)> s_queue = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (s_queue)
            {
                s_queue.Enqueue((d, state));
            }
        }

        public static void RunQueued()
        {
            while (true)
            {
                (SendOrPostCallback, object?) item;
                lock (s_queue)
                {
                    if (!s_queue.TryDequeue(out item))
                    {
                        return;
                    }
                }

                item.Item1(item.Item2);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(
        uint exStyle,
        string className,
        string name,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter
    );

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Msg message, nint window, uint first, uint last, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TranslateMessage(in Msg message);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(in Msg message);
}
