using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;

namespace NativeViews;

/// <summary>
/// The WebView2 calls of the spike, by vtable slot. The slots and IIDs are read from WebView2.h of the SDK
/// Microsoft.Web.WebView2 1.0.3912.50 (build/native/include/WebView2.h, the C "Vtbl" structs). The loader is the
/// WebView2Loader.dll whose path run.ps1 passes (--loader); the spike does not ship it.
/// </summary>
internal static unsafe class WebView2
{
    // Interfaces the spike asks for (MIDL_INTERFACE of WebView2.h).
    public static readonly Guid IID_ICoreWebView2Environment3 = new("80a22ae3-be7c-4ce2-afe1-5a50056cdeeb");
    public static readonly Guid IID_ICoreWebView2Environment4 = new("20944379-6dcf-41d6-a0a0-abc0fc50de0d");
    public static readonly Guid IID_ICoreWebView2Controller = new("4d00c0d1-9434-4eb6-8078-8697a560334f");
    public static readonly Guid IID_ICoreWebView2CompositionController2 = new("0b6a3d24-49cb-4806-ba20-b5e0734a7b26");

    // Handlers the spike implements.
    public static readonly Guid IID_EnvironmentCompleted = new("4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d");
    public static readonly Guid IID_CompositionControllerCompleted = new("02fab84b-1428-4fb7-ad45-1b2e64736184");
    public static readonly Guid IID_WebMessageReceived = new("57213f19-00e6-49fa-8e07-898ea01ecbd2");
    public static readonly Guid IID_AcceleratorKeyPressed = new("b29c7e28-fa79-41a8-8e44-65811c76dcb2");
    public static readonly Guid IID_NavigationCompleted = new("d33a35bf-1c49-4f98-93ab-006e0533fe1c");
    public static readonly Guid IID_ExecuteScriptCompleted = new("49511172-cc67-4bca-9923-137112f4c4cc");
    public static readonly Guid IID_MoveFocusRequested = new("69035451-6dc7-4cb8-9bce-b2bd70ad289f");

    private static delegate* unmanaged<char*, char*, void*, void*, int> s_create;

    /// <summary>Loads the loader from a path and finds CreateCoreWebView2EnvironmentWithOptions (WebView2.h line 2766).</summary>
    public static void Load(string loaderPath)
    {
        nint library = NativeLibrary.Load(loaderPath);
        s_create = (delegate* unmanaged<char*, char*, void*, void*, int>)NativeLibrary.GetExport(library, "CreateCoreWebView2EnvironmentWithOptions");
    }

    /// <summary>The installed runtime's version (GetAvailableCoreWebView2BrowserVersionString), or null.</summary>
    public static string? RuntimeVersion(string loaderPath)
    {
        nint library = NativeLibrary.Load(loaderPath);
        var get = (delegate* unmanaged<char*, char**, int>)NativeLibrary.GetExport(library, "GetAvailableCoreWebView2BrowserVersionString");
        char* version;
        if (get(null, &version) < 0 || version == null)
        {
            return null;
        }

        string text = new(version);
        Marshal.FreeCoTaskMem((nint)version);
        return text;
    }

    /// <summary>
    /// Makes a WebView2 in visual hosting on <paramref name="window"/>: the environment, then a composition controller
    /// (ICoreWebView2Environment3::CreateCoreWebView2CompositionController, slot 9). Pumps the window until both are made.
    /// </summary>
    public static View Create(Window window, string userDataFolder)
    {
        // Lambdas cannot capture pointers: the results are kept as nint.
        nint environmentAddress = 0;
        int environmentResult = 1;
        using var onEnvironment = new Handler(IID_EnvironmentCompleted, (a, b) =>
        {
            environmentResult = (int)a;
            environmentAddress = b;
            if (b != 0)
            {
                ((delegate* unmanaged<void*, uint>)Native.Slot((void*)b, 1))((void*)b);
            }
        });
        fixed (char* folder = userDataFolder)
        {
            Native.Check(s_create(null, folder, null, onEnvironment.Pointer), "CreateCoreWebView2EnvironmentWithOptions");
        }

        if (!window.PumpUntil(() => environmentResult != 1, TimeSpan.FromSeconds(20)))
        {
            throw new TimeoutException("The WebView2 environment was not made in 20 s.");
        }

        Native.Check(environmentResult, "environment");
        void* environment = (void*)environmentAddress;
        void* environment3;
        if (System.Environment.GetEnvironmentVariable("NV0_HOSTING") == "windowed")
        {
            // The control of part uia: windowed hosting (ICoreWebView2Environment 3 CreateCoreWebView2Controller).
            nint windowedAddress = 0;
            int windowedResult = 1;
            using var onWindowed = new Handler(new Guid("6c4819f3-c9b7-4260-8127-c9f5bde7f68c"), (a, b) =>
            {
                windowedResult = (int)a;
                windowedAddress = b;
                if (b != 0)
                {
                    ((delegate* unmanaged<void*, uint>)Native.Slot((void*)b, 1))((void*)b);
                }
            });
            Native.Check(
                ((delegate* unmanaged<void*, HWND, void*, int>)Native.Slot(environment, 3))(environment, window.Handle, onWindowed.Pointer),
                "CreateCoreWebView2Controller"
            );
            if (!window.PumpUntil(() => windowedResult != 1, TimeSpan.FromSeconds(20)))
            {
                throw new TimeoutException("The WebView2 controller was not made in 20 s.");
            }

            Native.Check(windowedResult, "controller");
            return new View(window, environment, null, (void*)windowedAddress);
        }

        Native.Check(Native.QueryInterface(environment, IID_ICoreWebView2Environment3, &environment3), "ICoreWebView2Environment3");

        nint compositionAddress = 0;
        int compositionResult = 1;
        using var onController = new Handler(IID_CompositionControllerCompleted, (a, b) =>
        {
            compositionResult = (int)a;
            compositionAddress = b;
            if (b != 0)
            {
                ((delegate* unmanaged<void*, uint>)Native.Slot((void*)b, 1))((void*)b);
            }
        });
        Native.Check(
            ((delegate* unmanaged<void*, HWND, void*, int>)Native.Slot(environment3, 9))(environment3, window.Handle, onController.Pointer),
            "CreateCoreWebView2CompositionController"
        );
        if (!window.PumpUntil(() => compositionResult != 1, TimeSpan.FromSeconds(20)))
        {
            throw new TimeoutException("The WebView2 composition controller was not made in 20 s.");
        }

        Native.Check(compositionResult, "composition controller");
        Native.Release(environment3);
        return new View(window, environment, (void*)compositionAddress);
    }

    /// <summary>A WebView2 in visual hosting.</summary>
    internal sealed class View : IDisposable
    {
        private readonly Window _window;
        private readonly List<Handler> _handlers = [];
        private void* _environment;
        private void* _composition;
        private void* _controller;
        private void* _webView;

        public View(Window window, void* environment, void* composition, void* windowed = null)
        {
            _window = window;
            _environment = environment;
            _composition = composition;
            void* controller = windowed;
            if (composition != null)
            {
                Native.Check(Native.QueryInterface(composition, IID_ICoreWebView2Controller, &controller), "ICoreWebView2Controller");
            }

            _controller = controller;
            void* webView;
            // ICoreWebView2Controller: 25 get_CoreWebView2.
            Native.Check(((delegate* unmanaged<void*, void**, int>)Native.Slot(controller, 25))(controller, &webView), "get_CoreWebView2");
            _webView = webView;
        }

        public void* Environment => _environment;

        public void* CompositionController => _composition;

        /// <summary>ICoreWebView2CompositionController: 4 put_RootVisualTarget.</summary>
        public void SetRootVisualTarget(void* visual)
        {
            if (_composition == null)
            {
                return;
            }

            Native.Check(((delegate* unmanaged<void*, void*, int>)Native.Slot(_composition, 4))(_composition, visual), "put_RootVisualTarget");
        }

        /// <summary>ICoreWebView2Controller: 6 put_Bounds, relative to the parent window's client.</summary>
        public void SetBounds(int left, int top, int right, int bottom) =>
            Native.Check(
                ((delegate* unmanaged<void*, RECT, int>)Native.Slot(_controller, 6))(
                    _controller,
                    new RECT
                    {
                        left = left,
                        top = top,
                        right = right,
                        bottom = bottom,
                    }
                ),
                "put_Bounds"
            );

        /// <summary>ICoreWebView2Controller: 4 put_IsVisible.</summary>
        public void SetVisible(bool visible) =>
            Native.Check(
                ((delegate* unmanaged<void*, BOOL, int>)Native.Slot(_controller, 4))(_controller, visible ? BOOL.TRUE : BOOL.FALSE),
                "put_IsVisible"
            );

        /// <summary>ICoreWebView2Controller: 3 get_IsVisible, 5 get_Bounds, 21 get_ParentWindow (part uia).</summary>
        public string State()
        {
            BOOL visible;
            _ = ((delegate* unmanaged<void*, BOOL*, int>)Native.Slot(_controller, 3))(_controller, &visible);
            RECT bounds;
            _ = ((delegate* unmanaged<void*, RECT*, int>)Native.Slot(_controller, 5))(_controller, &bounds);
            HWND parent;
            _ = ((delegate* unmanaged<void*, HWND*, int>)Native.Slot(_controller, 21))(_controller, &parent);
            return $"visible={visible != BOOL.FALSE} bounds={bounds.left},{bounds.top},{bounds.right},{bounds.bottom} parent={(nint)parent} window={(nint)_window.Handle}";
        }

        /// <summary>ICoreWebView2Controller: 12 MoveFocus (0 programmatic, 1 next, 2 previous).</summary>
        public void MoveFocus(int reason) =>
            Native.Check(((delegate* unmanaged<void*, int, int>)Native.Slot(_controller, 12))(_controller, reason), "MoveFocus");

        /// <summary>ICoreWebView2: 6 NavigateToString; pumps until NavigationCompleted (15 add_NavigationCompleted).</summary>
        public bool Navigate(string html, TimeSpan limit)
        {
            bool done = false;
            var handler = Keep(new Handler(IID_NavigationCompleted, (_, _) => done = true));
            long token;
            Native.Check(
                ((delegate* unmanaged<void*, void*, long*, int>)Native.Slot(_webView, 15))(_webView, handler.Pointer, &token),
                "add_NavigationCompleted"
            );
            fixed (char* text = html)
            {
                Native.Check(((delegate* unmanaged<void*, char*, int>)Native.Slot(_webView, 6))(_webView, text), "NavigateToString");
            }

            return _window.PumpUntil(() => done, limit);
        }

        /// <summary>ICoreWebView2: 34 add_WebMessageReceived; the page's chrome.webview.postMessage(text).</summary>
        public void OnMessage(Action<string> received)
        {
            var handler = Keep(new Handler(IID_WebMessageReceived, (_, args) =>
                {
                    char* text;
                    // ICoreWebView2WebMessageReceivedEventArgs: 5 TryGetWebMessageAsString.
                    if (((delegate* unmanaged<void*, char**, int>)Native.Slot((void*)args, 5))((void*)args, &text) >= 0 && text != null)
                    {
                        received(new string(text));
                        Marshal.FreeCoTaskMem((nint)text);
                    }
                }));
            long token;
            Native.Check(
                ((delegate* unmanaged<void*, void*, long*, int>)Native.Slot(_webView, 34))(_webView, handler.Pointer, &token),
                "add_WebMessageReceived"
            );
        }

        /// <summary>
        /// ICoreWebView2Controller: 19 add_AcceleratorKeyPressed. The callback gets the event kind and the virtual key and
        /// returns whether to mark it handled (args: 3 get_KeyEventKind, 4 get_VirtualKey, 8 put_Handled).
        /// </summary>
        public void OnAcceleratorKey(Func<int, uint, bool> pressed)
        {
            var handler = Keep(new Handler(IID_AcceleratorKeyPressed, (_, args) =>
                {
                    void* a = (void*)args;
                    int kind;
                    uint key;
                    _ = ((delegate* unmanaged<void*, int*, int>)Native.Slot(a, 3))(a, &kind);
                    _ = ((delegate* unmanaged<void*, uint*, int>)Native.Slot(a, 4))(a, &key);
                    if (pressed(kind, key))
                    {
                        _ = ((delegate* unmanaged<void*, BOOL, int>)Native.Slot(a, 8))(a, BOOL.TRUE);
                    }
                }));
            long token;
            Native.Check(
                ((delegate* unmanaged<void*, void*, long*, int>)Native.Slot(_controller, 19))(_controller, handler.Pointer, &token),
                "add_AcceleratorKeyPressed"
            );
        }

        /// <summary>
        /// ICoreWebView2Controller: 13 add_MoveFocusRequested. The callback gets the reason; the spike marks it handled, as
        /// WinUI does (microsoft-ui-xaml@316f5db7 controls/dev/WebView2/WebView2.cpp line 694). Args: 3 get_Reason, 5 put_Handled.
        /// </summary>
        public void OnMoveFocusRequested(Action<int> requested)
        {
            var handler = Keep(new Handler(IID_MoveFocusRequested, (_, args) =>
                {
                    void* a = (void*)args;
                    int reason;
                    _ = ((delegate* unmanaged<void*, int*, int>)Native.Slot(a, 3))(a, &reason);
                    requested(reason);
                    _ = ((delegate* unmanaged<void*, BOOL, int>)Native.Slot(a, 5))(a, BOOL.TRUE);
                }));
            long token;
            Native.Check(
                ((delegate* unmanaged<void*, void*, long*, int>)Native.Slot(_controller, 13))(_controller, handler.Pointer, &token),
                "add_MoveFocusRequested"
            );
        }

        /// <summary>ICoreWebView2: 37 get_BrowserProcessId.</summary>
        public uint BrowserProcessId()
        {
            uint id;
            Native.Check(((delegate* unmanaged<void*, uint*, int>)Native.Slot(_webView, 37))(_webView, &id), "get_BrowserProcessId");
            return id;
        }

        /// <summary>
        /// ICoreWebView2CompositionController2: 11 get_AutomationProvider, the UIA provider WebView2 gives a host that
        /// places its own automation tree (design §5.0.6), and walks it (ProviderWalk). Returns the HRESULT and whether a provider came back.
        /// </summary>
        public (int Result, bool Provider) AutomationProvider()
        {
            if (_composition == null)
            {
                return (Native.E_NOINTERFACE, false);
            }

            void* controller2;
            int hr = Native.QueryInterface(_composition, IID_ICoreWebView2CompositionController2, &controller2);
            if (hr < 0)
            {
                return (hr, false);
            }

            void* provider = null;
            hr = ((delegate* unmanaged<void*, void**, int>)Native.Slot(controller2, 11))(controller2, &provider);
            bool got = provider != null;
            if (got)
            {
                int elements = ProviderWalk.Walk(provider, 12, 200);
                Report.Line("uia_provider_tree", ("elements", elements));
            }

            Native.Release(provider);
            Native.Release(controller2);
            return (hr, got);
        }

        /// <summary>WebView2's UIA provider as IRawElementProviderSimple, AddRef'd; null if none (part uia, NV0_HOST=override).</summary>
        public void* ProviderSimple()
        {
            if (_composition == null)
            {
                return null;
            }

            void* controller2;
            if (Native.QueryInterface(_composition, IID_ICoreWebView2CompositionController2, &controller2) < 0)
            {
                return null;
            }

            void* provider = null;
            _ = ((delegate* unmanaged<void*, void**, int>)Native.Slot(controller2, 11))(controller2, &provider);
            Native.Release(controller2);
            if (provider == null)
            {
                return null;
            }

            void* simple = null;
            Guid iid = new("d6dd68d1-86fd-4332-8666-9abedea2d24c");
            _ = Native.QueryInterface(provider, iid, &simple);
            Native.Release(provider);
            return simple;
        }

        /// <summary>ICoreWebView2: 29 ExecuteScript; pumps until the result (JSON) comes.</summary>
        public string? Run(string script, TimeSpan limit)
        {
            string? result = null;
            bool done = false;
            using var handler = new Handler(IID_ExecuteScriptCompleted, (hr, json) =>
            {
                result = (int)hr >= 0 && json != 0 ? new string((char*)json) : null;
                done = true;
            });
            fixed (char* text = script)
            {
                Native.Check(
                    ((delegate* unmanaged<void*, char*, void*, int>)Native.Slot(_webView, 29))(_webView, text, handler.Pointer),
                    "ExecuteScript"
                );
            }

            _ = _window.PumpUntil(() => done, limit);
            return result;
        }

        public void Dispose()
        {
            if (_controller != null)
            {
                // ICoreWebView2Controller: 24 Close.
                _ = ((delegate* unmanaged<void*, int>)Native.Slot(_controller, 24))(_controller);
            }

            Native.Release(_webView);
            Native.Release(_controller);
            Native.Release(_composition);
            Native.Release(_environment);
            _webView = _controller = _composition = _environment = null;
            foreach (Handler handler in _handlers)
            {
                handler.Dispose();
            }

            _handlers.Clear();
        }

        private Handler Keep(Handler handler)
        {
            _handlers.Add(handler);
            return handler;
        }
    }

    /// <summary>
    /// A COM handler object with one Invoke of two pointer-sized arguments, which every WebView2 handler the spike uses
    /// has (HRESULT and a pointer, or a sender and its event's arguments). The memory lives until Dispose; WebView2's
    /// references after that are not followed, since the spike's process ends with the part.
    /// </summary>
    internal sealed class Handler : IDisposable
    {
        private static readonly void** s_vtable = MakeVtable();
        private readonly GCHandle _self;
        private Body* _body;

        public Handler(Guid iid, Action<nint, nint> invoke)
        {
            Invoke = invoke;
            _self = GCHandle.Alloc(this);
            _body = (Body*)NativeMemory.AllocZeroed((nuint)sizeof(Body));
            _body->Vtable = s_vtable;
            _body->References = 1;
            _body->Iid = iid;
            _body->Self = GCHandle.ToIntPtr(_self);
        }

        public void* Pointer => _body;

        private Action<nint, nint> Invoke { get; }

        public void Dispose()
        {
            if (_body == null)
            {
                return;
            }

            // The body is kept (WebView2 may still hold it); only the managed side is let go.
            _body->Self = 0;
            _body = null;
            _self.Free();
        }

        private static void** MakeVtable()
        {
            var vtable = (void**)NativeMemory.Alloc((nuint)(4 * sizeof(void*)));
            vtable[0] = (delegate* unmanaged<Body*, Guid*, void**, int>)&QueryInterface;
            vtable[1] = (delegate* unmanaged<Body*, uint>)&AddRef;
            vtable[2] = (delegate* unmanaged<Body*, uint>)&Release;
            vtable[3] = (delegate* unmanaged<Body*, nint, nint, int>)&InvokeEntry;
            return vtable;
        }

        [UnmanagedCallersOnly]
        private static int QueryInterface(Body* self, Guid* iid, void** result)
        {
            if (*iid == Native.IID_IUnknown || *iid == self->Iid)
            {
                self->References++;
                *result = self;
                return Native.S_OK;
            }

            *result = null;
            return Native.E_NOINTERFACE;
        }

        [UnmanagedCallersOnly]
        private static uint AddRef(Body* self) => (uint)++self->References;

        [UnmanagedCallersOnly]
        private static uint Release(Body* self) => (uint)Math.Max(0, --self->References);

        [UnmanagedCallersOnly]
        private static int InvokeEntry(Body* self, nint a, nint b)
        {
            try
            {
                if (self->Self != 0 && GCHandle.FromIntPtr(self->Self).Target is Handler handler)
                {
                    handler.Invoke(a, b);
                }
            }
            catch (Exception exception)
            {
                Report.Line("handler_exception", ("message", exception.Message));
            }

            return Native.S_OK;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Body
        {
            public void** Vtable;
            public int References;
            public Guid Iid;
            public nint Self;
        }
    }
}
