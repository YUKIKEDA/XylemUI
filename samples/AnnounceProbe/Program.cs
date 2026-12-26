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
    private static int Main() => Hook.Install() + XylemApp.Run(Root, new WindowOptions("AnnounceProbe", 800, 760));

    private static Element Root()
    {
        var live = Signal.Create("");
        var one = Signal.Create("");
        var polite = Signal.Create<IReadOnlyList<Note>>([]);
        var assertive = Signal.Create<IReadOnlyList<Note>>([]);
        void Say(string text) => polite.Set([.. polite.Get(), new Note(++_last, text)]);
        void Shout(string text) => assertive.Set([.. assertive.Get(), new Note(++_last, text)]);
        const string Long = "Tiger long one two three four five six seven eight nine ten eleven twelve";

        return Row(
            Region(polite, SemanticsLive.Polite),
            Region(assertive, SemanticsLive.Assertive),
            Column(
                Button("L", () => live.Set("Zebra live")),
                Button("F1", () => Raise("Otter host", 1)),
                Button("F2", () => Raise("Otter own", 2)),
                Button("F3", () => Raise("Otter own hosted", 3)),
                Button("D1", () => Raise("Otter child shown", 4)),
                Button("D2", () => Raise("Otter child hidden", 5)),
                Button("D3", () => Raise("Otter child fragment shown", 6)),
                Button("F4", () => Raise("Otter own fragment", 7)),
                Button("A1", () => Hook.Raise("Otter node")),
                Button("A2 two", () =>
                {
                    Hook.Raise("Otter node first");
                    Hook.Raise("Otter node second");
                }),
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
                Button("G7 brief", () => Brief(polite, () => Say("Tiger brief"))),
                Button("E1", () => one.Set("Panda saved")),
                Button("E2 same", () => one.Set("Panda saved")),
                Button("E3 two", () =>
                {
                    one.Set("Panda first");
                    one.Set("Panda second");
                }),
                Text(() => live.Get()).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Live = SemanticsLive.Polite }),
                Box(Text(() => one.Get()).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Live = SemanticsLive.Polite }))
                    .Width(1)
                    .Height(1)
                    .Overflow(Overflow.Hidden, Overflow.Hidden)
            )
        );
    }

    private static async void Brief(Signal<IReadOnlyList<Note>> notes, Action say)
    {
        say();
        await Task.Delay(100);
        notes.Set([]);
    }

    private static Element Region(IReadOnlySignal<IReadOnlyList<Note>> notes, SemanticsLive live) =>
        Column()
            .For(
                notes,
                static note => note.Id,
                static note => Text(() => note.Get().Text).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text })
            )
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Log, Live = live });

    private static async void Later(Action now, Action then)
    {
        now();
        await Task.Delay(300);
        then();
    }

    private static readonly Dictionary<int, Native.IRawElementProviderSimple> Children = [];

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
            case 7:
                provider = new FragmentProvider(text, hwnd);
                break;
            default:
                if (!Children.TryGetValue(form, out Native.IRawElementProviderSimple? child))
                {
                    nint made = Native.MakeChild(hwnd, form != 5);
                    Children[form] = child = form == 6 ? new FragmentProvider("", made) : new OwnProvider("", made);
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

// The root of a tree of one element, as a window with a tree of its own answers.
[ComVisible(true)]
internal sealed class FragmentProvider(string name, nint host)
    : Native.IRawElementProviderSimple,
        Native.IRawElementProviderFragment,
        Native.IRawElementProviderFragmentRoot
{
    private readonly OwnProvider _simple = new(name, host);

    public int ProviderOptions => _simple.ProviderOptions;

    public Native.IRawElementProviderSimple? HostRawElementProvider => _simple.HostRawElementProvider;

    public int GetPatternProvider(int patternId, out object? provider) => _simple.GetPatternProvider(patternId, out provider);

    public int GetPropertyValue(int propertyId, out object? value) => _simple.GetPropertyValue(propertyId, out value);

    public int Navigate(int direction, out Native.IRawElementProviderFragment? to)
    {
        to = null;
        return 0;
    }

    public int GetRuntimeId(out nint id)
    {
        id = 0;
        return 0;
    }

    public int GetBoundingRectangle(out Native.UiaRect rect)
    {
        rect = default;
        return 0;
    }

    public int GetEmbeddedFragmentRoots(out nint roots)
    {
        roots = 0;
        return 0;
    }

    public int SetFocus() => 0;

    public int GetFragmentRoot(out Native.IRawElementProviderFragmentRoot? root)
    {
        root = this;
        return 0;
    }

    public int ElementProviderFromPoint(double x, double y, out Native.IRawElementProviderFragment? provider)
    {
        provider = this;
        return 0;
    }

    public int GetFocus(out Native.IRawElementProviderFragment? provider)
    {
        provider = null;
        return 0;
    }
}

// Takes the provider of the node AccessKit raised its last event from, by its import of UiaRaiseAutomationEvent: only a probe does
// this, to see what a change of AccessKit would give.
internal static unsafe class Hook
{
    private static delegate* unmanaged<nint, int, int> _original;
    private static nint _provider;

    internal static int Install()
    {
        nint module = NativeLibrary.Load("accesskit", typeof(XylemApp).Assembly, null);
        byte* image = (byte*)module;
        byte* optional = image + *(int*)(image + 0x3C) + 24;
        for (int* import = (int*)(image + *(int*)(optional + 120)); import[3] != 0; import += 5)
        {
            nint* names = (nint*)(image + import[0]);
            nint* slots = (nint*)(image + import[4]);
            for (; *names != 0; names++, slots++)
            {
                if (*names > 0 && Marshal.PtrToStringAnsi((nint)(image + *names + 2)) == "UiaRaiseAutomationEvent")
                {
                    _original = (delegate* unmanaged<nint, int, int>)*slots;
                    VirtualProtect((nint)slots, 8, 4, out uint old);
                    *slots = (nint)(delegate* unmanaged<nint, int, int>)&Taken;
                    VirtualProtect((nint)slots, 8, old, out _);
                }
            }
        }

        Log("hook " + (_original != null));
        return 0;
    }

    internal static void Raise(string text) =>
        Log($"{text}: 0x{(_provider == 0 ? -1 : UiaRaiseNotificationEvent(_provider, 2, 2, text, "probe")):X8}");

    private static void Log(string line) => File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "probe.log"), line + "\n");

    [UnmanagedCallersOnly]
    private static int Taken(nint provider, int id)
    {
        _ = Marshal.AddRef(provider);
        _provider = provider;
        return _original(provider, id);
    }

    [DllImport("kernel32.dll")]
    private static extern int VirtualProtect(nint address, nint size, uint protection, out uint old);

    [DllImport("uiautomationcore.dll")]
    private static extern int UiaRaiseNotificationEvent(
        nint provider,
        int kind,
        int processing,
        [MarshalAs(UnmanagedType.BStr)] string text,
        [MarshalAs(UnmanagedType.BStr)] string activity
    );
}

internal static class Native
{
    internal static readonly Dictionary<nint, IRawElementProviderSimple> Providers = [];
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

    [ComImport, Guid("f7063da8-8359-439c-9297-bbc5299a7d87"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IRawElementProviderFragment
    {
        [PreserveSig]
        int Navigate(int direction, out IRawElementProviderFragment? to);

        [PreserveSig]
        int GetRuntimeId(out nint id);

        [PreserveSig]
        int GetBoundingRectangle(out UiaRect rect);

        [PreserveSig]
        int GetEmbeddedFragmentRoots(out nint roots);

        [PreserveSig]
        int SetFocus();

        [PreserveSig]
        int GetFragmentRoot(out IRawElementProviderFragmentRoot? root);
    }

    [ComImport, Guid("620ce2a5-ab8f-40a9-86cb-de3c75599b58"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IRawElementProviderFragmentRoot
    {
        [PreserveSig]
        int ElementProviderFromPoint(double x, double y, out IRawElementProviderFragment? provider);

        [PreserveSig]
        int GetFocus(out IRawElementProviderFragment? provider);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct UiaRect
    {
        public double Left;
        public double Top;
        public double Width;
        public double Height;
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
        message == 0x003D && (int)lParam == -25 && Providers.TryGetValue(hwnd, out IRawElementProviderSimple? provider)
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
