using System.Diagnostics;

namespace NativeViews;

/// <summary>
/// Part uia (question 5 of row NV0): the UIA tree as it is today, for a window whose own tree comes from AccessKit (a
/// button and a node where the WebView sits) and that holds a WebView2 in visual hosting. Windows PowerShell's
/// System.Windows.Automation walks the raw view from the window (uia-dump.ps1) while this process pumps its messages, so
/// that it answers WM_GETOBJECT. Also reports whether WebView2 gives the host its automation provider
/// (ICoreWebView2CompositionController2::get_AutomationProvider), the one the AccessKit change would place (decision 8).
/// </summary>
internal static class UiaPart
{
    private const string Page =
        "<!doctype html><html><body><h1>NV0 page</h1><button>Page button</button><input aria-label='Page field'></body></html>";

    public static void Run(TimeSpan until, string loader, string dumpScript)
    {
        using var host = new WebViewHost("NV0 uia", loader, Page);
        AccessKitTree.Attach(
            host.Window,
            new AccessKitTree.Rect(16, 340, 176, 380),
            new AccessKitTree.Rect(WebViewHost.ViewLeft, WebViewHost.ViewTop, WebViewHost.ViewRight, WebViewHost.ViewBottom)
        );
        try
        {
            (int result, bool provider) = host.View.AutomationProvider();
            Report.Line("uia_webview_provider", ("hr", $"0x{result:X8}"), ("provider", provider));

            var start = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                ArgumentList = { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", dumpScript, "-Hwnd", ((nint)host.Window.Handle).ToString() },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var dump = Process.Start(start)!;
            var lines = new List<string>();
            dump.OutputDataReceived += (_, e) =>
            {
                if (e.Data != null)
                {
                    lock (lines)
                    {
                        lines.Add(e.Data);
                    }
                }
            };
            dump.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null)
                {
                    lock (lines)
                    {
                        lines.Add("stderr: " + e.Data);
                    }
                }
            };
            dump.BeginOutputReadLine();
            dump.BeginErrorReadLine();
            bool ended = host.Window.PumpUntil(() => dump.HasExited, until);
            if (!ended)
            {
                dump.Kill();
            }

            dump.WaitForExit();
            lock (lines)
            {
                foreach (string line in lines)
                {
                    Console.WriteLine("uia_tree " + line);
                }
            }

            Report.Line("uia_dump", ("ended", ended), ("exit", ended ? dump.ExitCode : -1));
        }
        finally
        {
            AccessKitTree.Detach(host.Window);
        }
    }
}
