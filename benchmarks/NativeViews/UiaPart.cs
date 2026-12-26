using System.Diagnostics;

namespace NativeViews;

/// <summary>
/// Part uia (question 5 of row NV0): the UIA tree as it is today, for a window whose own tree comes from AccessKit (a
/// button and a node where the WebView sits) and that holds a WebView2 in visual hosting. Windows PowerShell's
/// System.Windows.Automation walks the raw view from the window (uia-dump.ps1) while this process pumps its messages, so
/// that it answers WM_GETOBJECT. Also reports whether WebView2 gives the host its automation provider
/// (ICoreWebView2CompositionController2::get_AutomationProvider), the one the AccessKit change would place (decision 8).
/// </summary>
internal static unsafe class UiaPart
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
            if (int.TryParse(Environment.GetEnvironmentVariable("NV0_HOLD"), out int hold))
            {
                // For an NVDA run: the page has the focus and the window stays for hold seconds; the keys come from outside.
                _ = host.Window.Activate();
                host.View.MoveFocus(0);
                Console.WriteLine("hold_ready " + host.View.State());
                _ = host.Window.PumpUntil(static () => false, TimeSpan.FromSeconds(hold));
                return;
            }

            Console.WriteLine("controller_state " + host.View.State());
            bool tabIn = Environment.GetEnvironmentVariable("NV0_TABIN") == "1";
            if (tabIn)
            {
                // XylemUI's button has the focus (AccessKit's tree says so); Tab is its step out, as XylemUI would make it:
                // the host moves the focus into the page with MoveFocus(next), and WebView2 puts it on the page's first element.
                bool foreground = host.Window.Activate();
                host.Window.OnTab = () =>
                {
                    host.View.MoveFocus(1);
                    Console.WriteLine("tabin_move_focus next");
                };
                if (foreground)
                {
                    SendTab();
                }

                _ = host.Window.PumpUntil(static () => false, TimeSpan.FromSeconds(1));
                host.Window.OnTab = null;
                Console.WriteLine($"tabin foreground={foreground} sent={foreground}");

                // The page's own focus, which UIA does not show (WinUI 3's UIA focus stays on its bridge too): the element that has
                // it, its text, and whether the page's document has the focus. A second Tab goes on inside the page.
                ReportActive(host, "tabin_active");

                if (foreground && host.Window.Activate())
                {
                    SendTab();
                    _ = host.Window.PumpUntil(static () => false, TimeSpan.FromSeconds(1));
                    ReportActive(host, "tabin_active_second");
                }
            }
            else if (Environment.GetEnvironmentVariable("NV0_FOCUS") == "1")
            {
                host.View.MoveFocus(0);
                _ = host.Window.PumpUntil(static () => false, TimeSpan.FromSeconds(1));
                Console.WriteLine("controller_focus moved");
            }

            (int result, bool provider) = host.View.AutomationProvider();
            Report.Line("uia_webview_provider", ("hr", $"0x{result:X8}"), ("provider", provider));

            // Chromium builds its accessibility tree only after the first request, and on its own thread: walk again after 3 s.
            _ = host.Window.PumpUntil(static () => false, TimeSpan.FromSeconds(3));
            (result, provider) = host.View.AutomationProvider();
            Report.Line("uia_webview_provider_again", ("hr", $"0x{result:X8}"), ("provider", provider));

            ChildWindows.Report(host.Window.Handle);
            AllWindows.Report();
            if (Environment.GetEnvironmentVariable("NV0_HOST") == "none")
            {
                // No provider of the window's own: UIA's HWND proxy, which lists the child windows.
                AccessKitTree.Detach(host.Window);
                Report.Line("uia_host", ("kind", "none"));
            }

            bool overrideHost = Environment.GetEnvironmentVariable("NV0_HOST") == "override";
            if (overrideHost)
            {
                AccessKitTree.Detach(host.Window);
                OverrideHost.Attach(host.Window, host.View.ProviderSimple(), ProviderWalk.HostWindow);
                Report.Line("uia_host", ("kind", "override"));
            }
            Dump(host, dumpScript, (nint)host.Window.Handle, until, "uia_tree ");

            // What a UIA client such as Narrator starts from: the element with the focus (and its parents up to the desktop),
            // and the desktop root, walked into the windows of our process and of the WebView2 processes only.
            Dump(host, dumpScript, 0, until, "uia_focus ", "-Mode", "focus");
            Dump(host, dumpScript, 0, until, "uia_root ", "-Mode", "root");
            if (AllWindows.BrowserWindow != 0)
            {
                // The browser process's own top-level window over the WebView: the page's tree as UIA sees it there.
                Dump(host, dumpScript, AllWindows.BrowserWindow, until, "uia_browser_tree ");
            }
            if (ProviderWalk.HostWindow != 0)
            {
                // The page's tree as a UIA client reaches it from the input window the provider names (WinUI's way).
                Dump(host, dumpScript, ProviderWalk.HostWindow, until, "uia_input_tree ");

                // Chromium answers the first request at once and fills its tree later: both again after 8 s.
                _ = host.Window.PumpUntil(static () => false, TimeSpan.FromSeconds(8));
                Dump(host, dumpScript, ProviderWalk.HostWindow, until, "uia_input_tree_later ");
                Dump(host, dumpScript, (nint)host.Window.Handle, until, "uia_tree_later ");
            }
        }
        finally
        {
            OverrideHost.Detach(host.Window);
            AccessKitTree.Detach(host.Window);
        }
    }

    private const string ActiveScript =
        "(() => { const e = document.activeElement; return (e ? e.tagName + '|' + (e.getAttribute('aria-label') || e.textContent || '') : 'none') + '|hasFocus=' + document.hasFocus(); })()";

    private static void ReportActive(WebViewHost host, string name)
    {
        string? active = host.View.Run(ActiveScript, TimeSpan.FromSeconds(5));
        Console.WriteLine($"{name} {active ?? "null"}");
    }

    private static void SendTab()
    {
        TerraFX.Interop.Windows.INPUT* input = stackalloc TerraFX.Interop.Windows.INPUT[2];
        input[0] = new TerraFX.Interop.Windows.INPUT { type = (uint)TerraFX.Interop.Windows.INPUT.INPUT_KEYBOARD };
        input[0].ki.wVk = 0x09;
        input[1] = input[0];
        input[1].ki.dwFlags = (uint)TerraFX.Interop.Windows.Windows.KEYEVENTF_KEYUP;
        _ = TerraFX.Interop.Windows.Windows.SendInput(2, input, sizeof(TerraFX.Interop.Windows.INPUT));
    }

    private static void Dump(WebViewHost host, string dumpScript, nint window, TimeSpan until, string prefix, params string[] extra)
    {
        var start = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            ArgumentList = { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", dumpScript, "-Hwnd", window.ToString() },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in extra)
        {
            start.ArgumentList.Add(argument);
        }

        // Every walk reads only the elements of our process and of the WebView2 processes (AllWindows' last report).
        start.ArgumentList.Add("-Pids");
        start.ArgumentList.Add(AllWindows.Processes);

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
                Console.WriteLine(prefix + line);
            }
        }

        Report.Line(prefix.Trim() + "_dump", ("ended", ended), ("exit", ended ? dump.ExitCode : -1));
    }
}
