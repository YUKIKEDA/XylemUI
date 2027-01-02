using System.Globalization;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI;
using XylemUI.WebView;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace WebViewSpike;

// The lower part of the window in the variant page: a WebView2 in visual hosting whose root visual is the layer that the window's
// renderer makes for the part (INativeView, design §5.0.6, row NV1). The slots and IIDs are those of WebView2.h of
// Microsoft.Web.WebView2 1.0.4402.50, the C "Vtbl" structs, as spike NV0 read them (benchmarks/NativeViews/WebView2.cs).
// With --report, it writes what it saw: the runtime, the times to the environment, the controller, and the page, the page's message
// and its title through a script, and two pixels of the screen, one of the page and one of XylemUI's line above it. Then it closes.
// The mode picks what goes in the layer, to tell apart why a page does not show (the first two runs on a PC with a screen read the
// window's gray where the page is):
// - page: the page, whose root visual is set when the controller is made, after the frame that gave the layer committed;
// - page-frame: the same, then the part is made one pixel lower, so that a later frame changes the layer and commits the tree;
// - control-frame: no page, but a swap chain of the spike's own, cleared to green, set as the layer's content inside the frame;
// - control-late: the same swap chain, set a second after the frame, with no frame after it.
internal sealed unsafe class WebPage : INativeView
{
    public const string Title = "WebViewSpike";

    private const nuint LookTimer = 1;
    private const nuint LimitTimer = 2;
    private const nuint LateTimer = 3;

    private const string Html =
        "<!DOCTYPE html><html><head><title>spike page</title><style>html,body{margin:0;height:100%;background:#404040;color:#fff;"
        + "font:20px sans-serif}p{margin:24px}</style></head><body><p>A page of WebView2, under XylemUI's line.</p><script>"
        + "window.chrome.webview.postMessage('loaded ' + document.readyState)</script></body></html>";

    private static readonly Guid IID_ICoreWebView2Environment3 = new("80a22ae3-be7c-4ce2-afe1-5a50056cdeeb");
    private static readonly Guid IID_ICoreWebView2Controller = new("4d00c0d1-9434-4eb6-8078-8697a560334f");
    private static readonly Guid IID_EnvironmentCompleted = new("4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d");
    private static readonly Guid IID_CompositionControllerCompleted = new("02fab84b-1428-4fb7-ad45-1b2e64736184");
    private static readonly Guid IID_WebMessageReceived = new("57213f19-00e6-49fa-8e07-898ea01ecbd2");
    private static readonly Guid IID_NavigationCompleted = new("d33a35bf-1c49-4f98-93ab-006e0533fe1c");
    private static readonly Guid IID_ExecuteScriptCompleted = new("49511172-cc67-4bca-9923-137112f4c4cc");

    private static WebPage? _current;

    private readonly string? _report;
    private readonly string _mode;
    private readonly List<string> _lines = [];
    private readonly List<ComHandler> _handlers = [];
    private readonly long _start = TimeProvider.System.GetTimestamp();
    private HWND _window;
    private void* _layer;
    private int _width;
    private int _height;
    private bool _started;
    private void* _environment;
    private void* _composition;
    private void* _controller;
    private void* _webView;
    private bool _message;
    private bool _script;
    private bool _placedAgain;
    private IDXGISwapChain1* _chain;

    public WebPage(string? report, string mode)
    {
        _report = report;
        _mode = mode;
        _current = this;
        ComHandler.Failed = message => Line("handler_exception", message);
        Line("mode", mode);
        Line("runtime", WebView2Loader.RuntimeVersion() ?? "none");
    }

    /// <summary>Gets or sets what places the part again, in a new frame (the mode page-frame).</summary>
    public Action? PlaceAgain { get; set; }

    private bool IsControl => _mode.StartsWith("control", StringComparison.Ordinal);

    public bool IsOpaque => true;

    public void Draw(DrawingContext context, Rect bounds) => context.NativeView(this, bounds.X, bounds.Y, bounds.Width, bounds.Height);

    public void Attached(nint layer, INativeViewSite site)
    {
        _layer = (void*)layer;
        Line("attached", "layer " + Elapsed());
        if (_composition != null)
        {
            Com.Check(((delegate* unmanaged<void*, void*, int>)Com.Slot(_composition, 4))(_composition, _layer), "put_RootVisualTarget");
            Line("root_visual", "in a frame " + Elapsed());
        }
        else if (!_started)
        {
            _started = true;
            Start();
        }
    }

    public void Resized(int width, int height)
    {
        (_width, _height) = (width, height);
        Line("resized", string.Create(CultureInfo.InvariantCulture, $"{width}x{height}"));
        SetBounds();
        Shown();
        if (_mode == "control-frame" && _chain == null)
        {
            Fill();
        }
    }

    public void Detached()
    {
        if (_composition != null)
        {
            _ = ((delegate* unmanaged<void*, void*, int>)Com.Slot(_composition, 4))(_composition, null);
        }

        _layer = null;
        Line("detached", "layer");
    }

    public void Refused()
    {
        Line("refused", "the window could not place the page");
        Finish();
    }

    private void Start()
    {
        fixed (char* className = "XylemUI.Window")
        {
            fixed (char* title = Title)
            {
                _window = FindWindowExW(HWND.NULL, HWND.NULL, className, title);
            }
        }

        if (_window == HWND.NULL)
        {
            Line("window", "not found");
            return;
        }

        _ = SetTimer(_window, LimitTimer, 30_000, &OnTimer);
        Line("dpi", GetDpiForWindow(_window).ToString(CultureInfo.InvariantCulture));
        if (IsControl)
        {
            if (_mode == "control-late")
            {
                _ = SetTimer(_window, LateTimer, 1_000, &OnTimer);
            }
            else
            {
                _ = SetTimer(_window, LookTimer, 2_500, &OnTimer);
            }

            return;
        }

        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Title, "WebView2");
        ComHandler made = Keep(new ComHandler(IID_EnvironmentCompleted, (hr, environment) => Environmented((int)hr, (void*)environment)));
        fixed (char* path = folder)
        {
            Com.Check(
                WebView2Loader.CreateCoreWebView2EnvironmentWithOptions(null, path, null, made.Pointer),
                "CreateCoreWebView2EnvironmentWithOptions"
            );
        }
    }

    private void Environmented(int hr, void* environment)
    {
        Line("environment", Elapsed() + (hr < 0 ? string.Create(CultureInfo.InvariantCulture, $" failed 0x{hr:X8}") : string.Empty));
        Com.Check(hr, "environment");
        _ = ((delegate* unmanaged<void*, uint>)Com.Slot(environment, 1))(environment);
        _environment = environment;
        void* environment3;
        Com.Check(Com.QueryInterface(environment, IID_ICoreWebView2Environment3, &environment3), "ICoreWebView2Environment3");
        ComHandler made = Keep(
            new ComHandler(IID_CompositionControllerCompleted, (result, controller) => Controlled((int)result, (void*)controller))
        );

        // ICoreWebView2Environment3: 9 CreateCoreWebView2CompositionController.
        int started = ((delegate* unmanaged<void*, HWND, void*, int>)Com.Slot(environment3, 9))(environment3, _window, made.Pointer);
        _ = Com.Release(environment3);
        Com.Check(started, "CreateCoreWebView2CompositionController");
    }

    private void Controlled(int hr, void* composition)
    {
        Line("controller", Elapsed() + (hr < 0 ? string.Create(CultureInfo.InvariantCulture, $" failed 0x{hr:X8}") : string.Empty));
        Com.Check(hr, "composition controller");
        _ = ((delegate* unmanaged<void*, uint>)Com.Slot(composition, 1))(composition);
        _composition = composition;
        void* controller;
        Com.Check(Com.QueryInterface(composition, IID_ICoreWebView2Controller, &controller), "ICoreWebView2Controller");
        _controller = controller;
        void* webView;

        // ICoreWebView2Controller: 25 get_CoreWebView2, 4 put_IsVisible.
        Com.Check(((delegate* unmanaged<void*, void**, int>)Com.Slot(controller, 25))(controller, &webView), "get_CoreWebView2");
        _webView = webView;
        Com.Check(((delegate* unmanaged<void*, BOOL, int>)Com.Slot(controller, 4))(controller, BOOL.TRUE), "put_IsVisible");
        if (_layer != null)
        {
            Com.Check(((delegate* unmanaged<void*, void*, int>)Com.Slot(composition, 4))(composition, _layer), "put_RootVisualTarget");
            Line("root_visual", "after the frame " + Elapsed());
        }

        SetBounds();
        ComHandler message = Keep(new ComHandler(IID_WebMessageReceived, (_, args) => Messaged((void*)args)));
        ComHandler navigated = Keep(new ComHandler(IID_NavigationCompleted, (_, _) => Navigated()));
        long token;

        // ICoreWebView2: 34 add_WebMessageReceived, 15 add_NavigationCompleted, 6 NavigateToString.
        Com.Check(((delegate* unmanaged<void*, void*, long*, int>)Com.Slot(webView, 34))(webView, message.Pointer, &token), "add_WebMessageReceived");
        Com.Check(
            ((delegate* unmanaged<void*, void*, long*, int>)Com.Slot(webView, 15))(webView, navigated.Pointer, &token),
            "add_NavigationCompleted"
        );
        fixed (char* text = Html)
        {
            Com.Check(((delegate* unmanaged<void*, char*, int>)Com.Slot(webView, 6))(webView, text), "NavigateToString");
        }
    }

    private void Messaged(void* args)
    {
        char* text;

        // ICoreWebView2WebMessageReceivedEventArgs: 5 TryGetWebMessageAsString.
        if (((delegate* unmanaged<void*, char**, int>)Com.Slot(args, 5))(args, &text) >= 0 && text != null)
        {
            Line("message", Elapsed() + " " + new string(text));
            System.Runtime.InteropServices.Marshal.FreeCoTaskMem((nint)text);
            _message = true;
            LookWhenDone();
        }
    }

    private void Navigated()
    {
        Line("navigated", Elapsed());
        ComHandler ran = Keep(new ComHandler(IID_ExecuteScriptCompleted, (hr, json) =>
            {
                Line("script", (int)hr < 0 || json == 0 ? "failed" : new string((char*)json));
                _script = true;
                LookWhenDone();
            }));
        fixed (char* script = "document.title")
        {
            // ICoreWebView2: 29 ExecuteScript.
            Com.Check(((delegate* unmanaged<void*, char*, void*, int>)Com.Slot(_webView, 29))(_webView, script, ran.Pointer), "ExecuteScript");
        }
    }

    // A second and a half after the page and the script, for the compositor to show the page.
    private void LookWhenDone()
    {
        if (!_message || !_script)
        {
            return;
        }

        if (_mode == "page-frame" && !_placedAgain)
        {
            _placedAgain = true;
            PlaceAgain?.Invoke();
            return;
        }

        _ = SetTimer(_window, LookTimer, 1_500, &OnTimer);
    }

    // After the part was made lower in page-frame: that frame changed the layer and committed the tree.
    private void Shown()
    {
        if (_placedAgain)
        {
            _ = SetTimer(_window, LookTimer, 1_500, &OnTimer);
        }
    }

    // The control: a swap chain of the spike's own device, of the part's size, cleared to green and set as the layer's content.
    private void Fill()
    {
        ID3D11Device* device;
        ID3D11DeviceContext* context;
        Com.Check(
            D3D11CreateDevice(
                null,
                D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE,
                HMODULE.NULL,
                (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                null,
                0,
                D3D11.D3D11_SDK_VERSION,
                &device,
                null,
                &context
            ),
            "D3D11CreateDevice"
        );
        IDXGIDevice* dxgi;
        IDXGIAdapter* adapter;
        IDXGIFactory2* factory;
        Com.Check(device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgi), "IDXGIDevice");
        Com.Check(dxgi->GetAdapter(&adapter), "GetAdapter");
        Com.Check(adapter->GetParent(__uuidof<IDXGIFactory2>(), (void**)&factory), "IDXGIFactory2");
        var description = new DXGI_SWAP_CHAIN_DESC1
        {
            Width = (uint)_width,
            Height = (uint)_height,
            Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            BufferUsage = DXGI.DXGI_USAGE_RENDER_TARGET_OUTPUT,
            BufferCount = 2,
            Scaling = DXGI_SCALING.DXGI_SCALING_STRETCH,
            SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
            AlphaMode = DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE,
        };
        IDXGISwapChain1* chain;
        Com.Check(factory->CreateSwapChainForComposition((IUnknown*)device, &description, null, &chain), "CreateSwapChainForComposition");
        ID3D11Texture2D* buffer;
        ID3D11RenderTargetView* view;
        Com.Check(chain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer), "GetBuffer");
        Com.Check(device->CreateRenderTargetView((ID3D11Resource*)buffer, null, &view), "CreateRenderTargetView");
        float* green = stackalloc float[4] { 0, 1, 0, 1 };
        context->ClearRenderTargetView(view, green);
        Com.Check(chain->Present(0, 0), "Present");
        Com.Check(((IDCompositionVisual*)_layer)->SetContent((IUnknown*)chain), "IDCompositionVisual::SetContent");
        _chain = chain;
        Line("control", "green in the layer " + Elapsed());
        _ = view->Release();
        _ = buffer->Release();
        _ = factory->Release();
        _ = adapter->Release();
        _ = dxgi->Release();
        _ = context->Release();
        _ = device->Release();
    }

    private void Look()
    {
        RECT client;
        _ = GetClientRect(_window, &client);
        var top = new POINT { x = client.right / 2, y = 8 };
        var page = new POINT { x = client.right / 2, y = client.bottom * 3 / 4 };
        _ = ClientToScreen(_window, &top);
        _ = ClientToScreen(_window, &page);
        HDC screen = GetDC(HWND.NULL);
        uint topColor = GetPixel(screen, top.x, top.y);
        uint pageColor = GetPixel(screen, page.x, page.y);
        _ = ReleaseDC(HWND.NULL, screen);

        // The pixels count only when the window is in front and both points are on it: another window over it reads as its own.
        bool front = GetForegroundWindow() == _window;
        bool onWindow = GetAncestor(WindowFromPoint(top), GA.GA_ROOT) == _window && GetAncestor(WindowFromPoint(page), GA.GA_ROOT) == _window;
        Line("client", string.Create(CultureInfo.InvariantCulture, $"{client.right}x{client.bottom}"));
        if (_controller != null)
        {
            BOOL visible;
            RECT bounds;

            // ICoreWebView2Controller: 3 get_IsVisible, 5 get_Bounds.
            _ = ((delegate* unmanaged<void*, BOOL*, int>)Com.Slot(_controller, 3))(_controller, &visible);
            _ = ((delegate* unmanaged<void*, RECT*, int>)Com.Slot(_controller, 5))(_controller, &bounds);
            Line("controller_visible", visible != BOOL.FALSE ? "yes" : "no");
            Line("controller_bounds", string.Create(CultureInfo.InvariantCulture, $"{bounds.left},{bounds.top},{bounds.right},{bounds.bottom}"));
        }

        Line("foreground", front ? "yes" : "no");
        Line("points_on_window", onWindow ? "yes" : "no");
        Line("pixel_line", Rgb(topColor));
        Line("pixel_page", Rgb(pageColor));
        Line("page_shown", front && onWindow && (pageColor & 0xFFFFFF) == 0x404040 && (topColor & 0xFFFFFF) != 0x404040 ? "yes" : "no");

        // COLORREF is 0x00BBGGRR: green is 0x0000FF00.
        Line("control_shown", IsControl ? (front && onWindow && (pageColor & 0xFFFFFF) == 0x00FF00 ? "yes" : "no") : "n/a");
        Finish();
    }

    private void SetBounds()
    {
        if (_controller == null || _width == 0)
        {
            return;
        }

        // ICoreWebView2Controller: 6 put_Bounds. The layer places the page; the bounds give its size.
        var bounds = new RECT
        {
            left = 0,
            top = 0,
            right = _width,
            bottom = _height,
        };
        Com.Check(((delegate* unmanaged<void*, RECT, int>)Com.Slot(_controller, 6))(_controller, bounds), "put_Bounds");
    }

    private void Finish()
    {
        if (_report is null)
        {
            return;
        }

        File.WriteAllLines(_report, _lines);
        if (_controller != null)
        {
            // ICoreWebView2Controller: 24 Close, before the window goes (design §5.0.6, decision 12).
            _ = ((delegate* unmanaged<void*, int>)Com.Slot(_controller, 24))(_controller);
        }

        _ = Com.Release(_webView);
        _ = Com.Release(_controller);
        _ = Com.Release(_composition);
        _ = Com.Release(_environment);
        if (_chain != null)
        {
            _ = _chain->Release();
            _chain = null;
        }

        _webView = _controller = _composition = _environment = null;

        _ = PostMessageW(_window, WM.WM_CLOSE, 0, 0);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnTimer(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        if (_current is not { } page)
        {
            return;
        }

        if (id == LookTimer)
        {
            page.Look();
        }
        else if (id == LateTimer)
        {
            page.Fill();
            _ = SetTimer(window, LookTimer, 1_500, &OnTimer);
        }
        else
        {
            page.Line("timeout", "30 s");
            page.Finish();
        }
    }

    private static string Rgb(uint colorref) =>
        string.Create(CultureInfo.InvariantCulture, $"#{colorref & 0xFF:X2}{(colorref >> 8) & 0xFF:X2}{(colorref >> 16) & 0xFF:X2}");

    private string Elapsed() => string.Create(CultureInfo.InvariantCulture, $"{TimeProvider.System.GetElapsedTime(_start).TotalMilliseconds:0} ms");

    private void Line(string name, string value) => _lines.Add(name + " " + value);

    private ComHandler Keep(ComHandler handler)
    {
        _handlers.Add(handler);
        return handler;
    }
}
