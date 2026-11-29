using System.Globalization;

namespace TitleBarSpike;

// The command line (docs/benchmarks/tb1-title-bar.md lists the runs).
internal sealed class Options
{
    public const string Usage = """
        TitleBarSpike [options]
          (no option)        window A: WS_OVERLAPPEDWINDOW, the top edge removed by WM_NCCALCSIZE, a GDI title strip
          --no-caption       window B: as A without WS_CAPTION (GPUI's style: WS_SYSMENU|WS_THICKFRAME|WS_MINIMIZEBOX|WS_MAXIMIZEBOX)
          --system           window S: the OS's own title bar; nothing is overridden, the messages are only counted
          --mica             DWMWA_SYSTEMBACKDROP_TYPE = 2 (DWMSBT_MAINWINDOW), DwmExtendFrameIntoClientArea(-1), client painted black
          --backdrop N       as --mica with another DWM_SYSTEMBACKDROP_TYPE (3 transient, 4 tabbed)
          --dark             DWMWA_USE_IMMERSIVE_DARK_MODE = TRUE
          --post-mousemove   on WM_NCLBUTTONDOWN at HTCAPTION, post WM_MOUSEMOVE first (Flutter's fix of the 500 ms stall)
          --eat-ncmousemove  return 0 from WM_NCMOUSEMOVE instead of passing it to DefWindowProc
          --autohide-fix     when maximized, leave 2 px at the edge of an auto-hide taskbar (Windows Terminal's form)
          --entries N        entries of the fake hit list (default 10101)
          --no-bench         skip the hit-list loop before the window opens
          --seconds N        close the window after N seconds
          --pin              run on logical processor 2 at high priority (bench.mdc)
          --log PATH         the log file (default: titlebar-<mode>-<time>.jsonl in the current directory)
        """;

    public bool NoCaption { get; private set; }

    public bool SystemTitleBar { get; private set; }

    public int Backdrop { get; private set; }

    public bool Dark { get; private set; }

    public bool PostMouseMove { get; private set; }

    public bool EatNcMouseMove { get; private set; }

    public bool AutoHideFix { get; private set; }

    public int Entries { get; private set; } = 10_101;

    public bool NoBench { get; private set; }

    public int Seconds { get; private set; }

    public bool Pin { get; private set; }

    public string? LogPath { get; private set; }

    public bool Custom => !SystemTitleBar;

    public bool Mica => Backdrop != 0;

    public string Mode
    {
        get
        {
            string mode = SystemTitleBar ? "system" : NoCaption ? "nocaption" : "custom";
            return Mica ? mode + "-backdrop" + Backdrop.ToString(CultureInfo.InvariantCulture) : mode;
        }
    }

    public static Options? Parse(string[] args, out string? error)
    {
        var options = new Options();
        error = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--no-caption":
                    options.NoCaption = true;
                    break;
                case "--system":
                    options.SystemTitleBar = true;
                    break;
                case "--mica":
                    options.Backdrop = 2;
                    break;
                case "--backdrop":
                    options.Backdrop = Int(args, ref i, ref error);
                    break;
                case "--dark":
                    options.Dark = true;
                    break;
                case "--post-mousemove":
                    options.PostMouseMove = true;
                    break;
                case "--eat-ncmousemove":
                    options.EatNcMouseMove = true;
                    break;
                case "--autohide-fix":
                    options.AutoHideFix = true;
                    break;
                case "--entries":
                    options.Entries = Int(args, ref i, ref error);
                    break;
                case "--no-bench":
                    options.NoBench = true;
                    break;
                case "--seconds":
                    options.Seconds = Int(args, ref i, ref error);
                    break;
                case "--pin":
                    options.Pin = true;
                    break;
                case "--log":
                    if (i + 1 < args.Length)
                    {
                        options.LogPath = args[++i];
                    }
                    else
                    {
                        error = "--log needs a path";
                    }

                    break;
                default:
                    error = "unknown option " + args[i];
                    break;
            }

            if (error is not null)
            {
                return null;
            }
        }

        if (options.SystemTitleBar && options.NoCaption)
        {
            error = "--system and --no-caption exclude each other";
            return null;
        }

        if (options.Entries < 6)
        {
            error = "--entries needs at least 6";
            return null;
        }

        return options;
    }

    private static int Int(string[] args, ref int i, ref string? error)
    {
        if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            i++;
            return value;
        }

        error = args[i] + " needs a number";
        return 0;
    }
}
