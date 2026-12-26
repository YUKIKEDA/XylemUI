// Row AX5's probe (Issue #1768), not to be merged. One XylemUI window, whose AccessKit adapter answers WM_GETOBJECT. Each button makes
// one kind of announcement, whose words no other button uses:
//   L            a live region that is seen, known to be read
//   F1, F2, F3   UiaRaiseNotificationEvent from the window's host provider, an own provider, an own provider with that host
//   D1, D2       the same from the provider of a child window of 1 pixel, shown and hidden
//   G...         a hidden live region (role Log, 1 pixel): each announcement adds a node
//   E...         a hidden live region of one node, whose words change
using System.Runtime.InteropServices;
using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace AnnounceProbe;

internal sealed record Note(int Id, string Text);

internal static class Program
{
    private static int _last;

    [STAThread]
    private static int Main() => XylemApp.Run(Root, new WindowOptions("AnnounceProbe", 460, 700));

    private static Element Root()
    {
        var live = Signal.Create("");
        var one = Signal.Create("");
        var polite = Signal.Create<IReadOnlyList<Note>>([]);
        var assertive = Signal.Create<IReadOnlyList<Note>>([]);
        void Say(string text) => polite.Set([.. polite.Get(), new Note(++_last, text)]);
        void Shout(string text) => assertive.Set([.. assertive.Get(), new Note(++_last, text)]);
        const string Long = "Tiger long one two three four five six seven eight nine ten eleven twelve";

        return Column(
            Button("L", () => live.Set("Zebra live")),
            Button("F1", () => Raise("Otter host", 1)),
            Button("F2", () => Raise("Otter own", 2)),
            Button("F3", () => Raise("Otter own hosted", 3)),
            Button("D1", () => Raise("Otter child shown", 4)),
            Button("D2", () => Raise("Otter child hidden", 5)),
            Button("G1", () => Say("Tiger saved")),
            Button("G2 same", () => Say("Tiger saved")),
            Button("G3 two", () =>
            {
                Say("Tiger first");
                Say("Tiger second");
            }),
            Button("G4 while", () => Later(() => Say(Long), () => Say("Tiger late"))),
            Button("G5 important", () => Shout("Tiger urgent")),
            Button("G6 important while", () =>
                Later(() => Say("Tiger slow one two three four five six seven eight nine ten"), () => Shout("Tiger breaks in"))
            ),
            Button("E1", () => one.Set("Panda saved")),
            Button("E2 same", () => one.Set("Panda saved")),
            Button("E3 two", () =>
            {
                one.Set("Panda first");
                one.Set("Panda second");
            }),
            Text(() => live.Get()).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Live = SemanticsLive.Polite }),
            Region(polite, SemanticsLive.Polite),
            Region(assertive, SemanticsLive.Assertive),
            Box(Text(() => one.Get()).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Live = SemanticsLive.Polite }))
                .Width(1)
                .Height(1)
                .Overflow(Overflow.Hidden, Overflow.Hidden)
        );
    }

    private static Element Region(IReadOnlySignal<IReadOnlyList<Note>> notes, SemanticsLive live) =>
        Column()
            .For(
                notes,
                static note => note.Id,
                static note => Text(() => note.Get().Text).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text })
            )
            .Width(1)
            .Height(1)
            .Overflow(Overflow.Hidden, Overflow.Hidden)
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Log, Live = live });

    private static async void Later(Action now, Action then)
    {
        now();
        await Task.Delay(300);
        then();
    }

    private static readonly Dictionary<int, OwnProvider> Children = [];

    private static void Raise(string text, int form)
    {
        nint hwnd = Native.OwnWindow();
        Native.IRawElementProviderSimple? provider;
        switch (form)
        {
            case 1:
                Marshal.ThrowExceptionForHR(Native.UiaHostProviderFromHwnd(hwnd, out provider));
                break;
            case 2:
                provider = new OwnProvider(text, 0);
                break;
            case 3:
                provider = new OwnProvider(text, hwnd);
                break;
            default:
                if (!Children.TryGetValue(form, out OwnProvider? child))
                {
                    nint made = Native.MakeChild(hwnd, form == 4);
                    Children[form] = child = new OwnProvider("", made);
                    Native.Providers[made] = child;
                    // A client asks a window for its provider when it first meets it; the event comes after that.
                    Native.NotifyWinEvent(0x8002, made, 0, 0);
                }

                provider = child;
                break;
        }

        int hr = Native.UiaRaiseNotificationEvent(provider!, 2, 2, text, "probe");
        File.AppendAllText(
            Path.Combine(AppContext.BaseDirectory, "probe.log"),
            $"{DateTime.Now:HH:mm:ss.fff} {text}: 0x{hr:X8} listening {Native.UiaClientsAreListening()}\n"
        );
    }
}

[ComVisible(true)]
internal sealed class OwnProvider(string name, nint host) : Native.IRawElementProviderSimple
{
    public int ProviderOptions => 0x1 | 0x20;

    public int GetPatternProvider(int patternId, out object? provider)
    {
        provider = null;
        return 0;
    }

    public int GetPropertyValue(int propertyId, out object? value)
    {
        value = propertyId switch
        {
            30003 => 50020,
            30005 => name,
            30024 => "XylemUI",
            _ => null,
        };
        return 0;
    }

    public Native.IRawElementProviderSimple? HostRawElementProvider =>
        host != 0 && Native.UiaHostProviderFromHwnd(host, out Native.IRawElementProviderSimple? p) == 0 ? p : null;
}

internal static class Native
{
    internal static readonly Dictionary<nint, OwnProvider> Providers = [];
    private static readonly WndProc Proc = Handle;
    private static bool _registered;

    [ComImport, Guid("d6dd68d1-86fd-4332-8666-9abedea2d24c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IRawElementProviderSimple
    {
        int ProviderOptions { get; }

        [PreserveSig]
        int GetPatternProvider(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? provider);

        [PreserveSig]
        int GetPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? value);

        IRawElementProviderSimple? HostRawElementProvider { get; }
    }

    private delegate nint WndProc(nint hwnd, uint message, nint wParam, nint lParam);

    private delegate bool EnumProc(nint hwnd, nint lParam);

    internal static nint MakeChild(nint parent, bool shown)
    {
        if (!_registered)
        {
            var type = new WndClass { Proc = Marshal.GetFunctionPointerForDelegate(Proc), ClassName = "XylemUI.AnnounceProbe" };
            if (RegisterClassW(ref type) == 0)
            {
                throw new System.ComponentModel.Win32Exception();
            }

            _registered = true;
        }

        nint made = CreateWindowExW(0, "XylemUI.AnnounceProbe", "", 0x40000000u | (shown ? 0x10000000u : 0u), 0, 0, 1, 1, parent, 0, 0, 0);
        return made != 0 ? made : throw new System.ComponentModel.Win32Exception();
    }

    internal static nint OwnWindow()
    {
        nint found = 0;
        EnumWindows(
            (h, _) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != (uint)Environment.ProcessId || !IsWindowVisible(h))
                {
                    return true;
                }

                found = h;
                return false;
            },
            0
        );
        return found;
    }

    private static nint Handle(nint hwnd, uint message, nint wParam, nint lParam) =>
        message == 0x003D && (int)lParam == -25 && Providers.TryGetValue(hwnd, out OwnProvider? provider)
            ? UiaReturnRawElementProvider(hwnd, wParam, lParam, provider)
            : DefWindowProcW(hwnd, message, wParam, lParam);

    [DllImport("uiautomationcore.dll")]
    internal static extern int UiaHostProviderFromHwnd(nint hwnd, out IRawElementProviderSimple? provider);

    [DllImport("uiautomationcore.dll")]
    internal static extern int UiaRaiseNotificationEvent(
        IRawElementProviderSimple provider,
        int kind,
        int processing,
        [MarshalAs(UnmanagedType.BStr)] string text,
        [MarshalAs(UnmanagedType.BStr)] string activity
    );

    [DllImport("uiautomationcore.dll")]
    private static extern nint UiaReturnRawElementProvider(nint hwnd, nint wParam, nint lParam, IRawElementProviderSimple provider);

    [DllImport("uiautomationcore.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UiaClientsAreListening();

    [DllImport("user32.dll")]
    internal static extern void NotifyWinEvent(uint what, nint hwnd, int id, int child);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassW(ref WndClass type);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(
        uint extended,
        string type,
        string name,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint data
    );

    [DllImport("user32.dll")]
    private static extern nint DefWindowProcW(nint hwnd, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc proc, nint lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClass
    {
        public uint Style;
        public nint Proc;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public string? MenuName;
        public string ClassName;
    }
}
