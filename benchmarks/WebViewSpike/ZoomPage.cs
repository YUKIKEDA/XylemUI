using System.Diagnostics;
using System.Globalization;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI;
using XylemUI.WebView;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace WebViewSpike;

// The variant zoom (row WV1, design §5.0.6 "拡大"): whether a WebView2 page in a zoomed layer can be drawn again at the zoomed size
// without a wrong frame. The page is placed like WebPage's, in a box at the window's top left. The spike sets the layer's scale itself,
// the way XylemUI's transform would, and then draws the page again at that scale and takes the scale back to 1, the way a counter-scale
// would. How the page is drawn again is the method:
// - raster: put_Bounds at the scaled size, then put_RasterizationScale, in one turn with the layer's scale back to 1;
// - mode: BoundsMode UseRasterizationScale from the start, so that put_RasterizationScale alone scales the bounds too;
// - zoomfactor: SetBoundsAndZoomFactor with the scaled size and the scale as the zoom, in one call;
// - raf: as raster, but the layer's scale goes back to 1 only when the page says it drew a frame at the new scale (two animation
//   frames after its resolution changed).
// A thread reads every frame of the screen through DXGI's desktop duplication around each change, and finds the page's red square
// in it: its size tells the scale the frame shows, and the pixels at its edges that are neither red nor the ground tell a stretched
// page from a sharp one. The report has every frame after a change, the layout the page's script reads before and after, and the
// phases that run.ps1 reads the GPU memory of the page's processes in. It writes a PNG of the stretched and the redrawn page side by
// side.
internal sealed unsafe partial class ZoomPage : INativeView
{
    public const string Title = "WebViewSpike";

    private const nuint StepTimer = 1;
    private const nuint LimitTimer = 2;
    private const int Square = 16;
    private const int CropWidth = 400;
    private const int CropHeight = 300;

    private static readonly Guid IID_ICoreWebView2Environment3 = new("80a22ae3-be7c-4ce2-afe1-5a50056cdeeb");
    private static readonly Guid IID_ICoreWebView2Controller = new("4d00c0d1-9434-4eb6-8078-8697a560334f");
    private static readonly Guid IID_ICoreWebView2Controller3 = new("f9614724-5d2b-41dc-aef7-73d62b51543b");
    private static readonly Guid IID_EnvironmentCompleted = new("4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d");
    private static readonly Guid IID_CompositionControllerCompleted = new("02fab84b-1428-4fb7-ad45-1b2e64736184");
    private static readonly Guid IID_WebMessageReceived = new("57213f19-00e6-49fa-8e07-898ea01ecbd2");
    private static readonly Guid IID_NavigationCompleted = new("d33a35bf-1c49-4f98-93ab-006e0533fe1c");
    private static readonly Guid IID_ExecuteScriptCompleted = new("49511172-cc67-4bca-9923-137112f4c4cc");

    private static ZoomPage? _current;

    private readonly string _report;
    private readonly string _method;
    private readonly bool _heavy;
    private readonly List<string> _lines = [];
    private readonly List<ComHandler> _handlers = [];
    private readonly long _start = Stopwatch.GetTimestamp();
    private readonly Capture _capture = new();
    private HWND _window;
    private void* _layer;
    private INativeViewSite? _site;
    private int _width;
    private int _height;
    private float _dpiScale = 1;
    private bool _started;
    private void* _environment;
    private void* _composition;
    private void* _controller;
    private void* _controller3;
    private void* _webView;
    private bool _loaded;
    private int _step;
    private float _target = 1;
    private long _changedAt;
    private bool _waitingFrame;
    private byte[]? _stretched;

    public ZoomPage(string? report, string method, bool heavy, int repeat)
    {
        _repeat = repeat;
        _report = report ?? Path.Combine(Path.GetTempPath(), "webviewspike-zoom.txt");
        _method = method;
        _heavy = heavy;
        _current = this;
        ComHandler.Failed = message => Line("handler_exception", message);
        Line("method", method + (heavy ? " heavy" : " plain"));
        Line("runtime", WebView2Loader.RuntimeVersion() ?? "none");
    }

    // The box of the page, in logical pixels.
    public static float Width { get; set; } = 240;

    public static float Height { get; set; } = 150;

    // `--moving`: a green bar that a CSS animation moves, 60 logical pixels in 1,000 ms and again, so that a frame's picture tells its time.
    public bool Moving { get; init; }

    // `--cap N`: the page is drawn again with no more than N million pixels, and the layer stretches the rest; 0 for no limit.
    public float MostPixels { get; init; }

    private float Largest => MostPixels > 0 ? MathF.Min(4, MathF.Sqrt(MostPixels / ((float)_width * _height))) : 4;

    public bool IsOpaque => true;

    // The spans' hues are from 90 to 270 only: a red or an orange one counted as the square in the first run on a PC with a screen.
    private string Html =>
        "<!DOCTYPE html><html><head><title>zoom page</title><style>html,body{margin:0;background:#404040;color:#fff;font:14px sans-serif;overflow:hidden}"
        + "@keyframes m{from{transform:translateX(0)}to{transform:translateX(60px)}}"
        + "#m{position:absolute;left:16px;top:38px;width:4px;height:8px;background:#0f0;animation:m 1s linear infinite}"
        + "#sq{position:absolute;left:16px;top:16px;width:16px;height:16px;background:#f00}"
        + "#t{position:absolute;left:48px;top:10px;width:180px}.l{position:absolute;left:16px;height:1px;background:#fff}"
        + "#heavy span{display:inline-block;margin:1px;padding:1px;border-radius:3px;box-shadow:0 1px 3px #000}</style></head><body>"
        + "<div id=sq></div><p id=t>The quick brown fox jumps over the lazy dog. 永い字の線も見る。</p>"
        + "<div class=l style='top:48px;width:200px'></div><div class=l style='top:52px;width:200px;opacity:.5'></div>"
        + "<div class=l style='top:56px;left:16px;width:1px;height:60px'></div>"
        + (Moving ? "<div id=m></div>" : string.Empty)
        + MenuTargetHtml
        + (_heavy ? "<div id=heavy style='position:absolute;top:64px;left:24px;width:200px'></div>" : string.Empty)
        + "<script>"
        + (
            _heavy
                ? "var h=document.getElementById('heavy');for(var i=0;i<6000;i++){var s=document.createElement('span');"
                    + "s.textContent='w'+i;s.style.background='hsl('+(90+i*37%180)+',60%,40%)';h.appendChild(s)}"
                : string.Empty
        )
        + "function layout(){var r=document.getElementById('t').getBoundingClientRect(),q=document.getElementById('sq').getBoundingClientRect();"
        + "return [innerWidth,innerHeight,devicePixelRatio,r.left,r.top,r.width,r.height,q.width,"
        + "matchMedia('(min-resolution: 2dppx)').matches?1:0].join(' ')}"
        + "function watch(){var m=matchMedia('(resolution: '+devicePixelRatio+'dppx)');m.addEventListener('change',function(){"
        + "chrome.webview.postMessage('event '+devicePixelRatio);"
        + "requestAnimationFrame(function(){chrome.webview.postMessage('raf1 '+devicePixelRatio);requestAnimationFrame(function(){chrome.webview.postMessage('frame '+devicePixelRatio)})});"
        + "watch()},{once:true})}watch();"
        + "chrome.webview.postMessage('loaded')</script></body></html>";

    public void Draw(DrawingContext context, Rect bounds)
    {
        context.NativeView(this, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        if (_repeat > 0)
        {
            context.NativeView(_cover, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
    }

    public void Attached(nint layer, INativeViewSite site)
    {
        _layer = (void*)layer;
        _site = site;
        if (_composition != null)
        {
            Com.Check(((delegate* unmanaged<void*, void*, int>)Com.Slot(_composition, 4))(_composition, _layer), "put_RootVisualTarget");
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
    }

    public void Detached()
    {
        if (_composition != null)
        {
            _ = ((delegate* unmanaged<void*, void*, int>)Com.Slot(_composition, 4))(_composition, null);
        }

        _layer = null;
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

        _dpiScale = GetDpiForWindow(_window) / 96f;
        Line("dpi_scale", _dpiScale.ToString(CultureInfo.InvariantCulture));
        _ = SetTimer(_window, LimitTimer, _repeat > 0 ? 200_000u : 90_000u, &OnTimer);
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
        Com.Check(hr, "composition controller");
        _ = ((delegate* unmanaged<void*, uint>)Com.Slot(composition, 1))(composition);
        _composition = composition;
        void* controller;
        void* controller3;
        Com.Check(Com.QueryInterface(composition, IID_ICoreWebView2Controller, &controller), "ICoreWebView2Controller");
        Com.Check(Com.QueryInterface(composition, IID_ICoreWebView2Controller3, &controller3), "ICoreWebView2Controller3");
        _controller = controller;
        _controller3 = controller3;
        void* webView;

        // ICoreWebView2Controller: 25 get_CoreWebView2, 4 put_IsVisible. ICoreWebView2Controller3: 31
        // put_ShouldDetectMonitorScaleChanges, 35 put_BoundsMode.
        Com.Check(((delegate* unmanaged<void*, void**, int>)Com.Slot(controller, 25))(controller, &webView), "get_CoreWebView2");
        _webView = webView;
        Com.Check(((delegate* unmanaged<void*, BOOL, int>)Com.Slot(controller3, 31))(controller3, BOOL.FALSE), "put_ShouldDetectMonitorScaleChanges");
        if (UsesMode)
        {
            Com.Check(((delegate* unmanaged<void*, int, int>)Com.Slot(controller3, 35))(controller3, 1), "put_BoundsMode");
        }

        SetRaster(_dpiScale);
        SetBounds(1);
        Com.Check(((delegate* unmanaged<void*, BOOL, int>)Com.Slot(controller, 4))(controller, BOOL.TRUE), "put_IsVisible");
        if (_layer != null)
        {
            Com.Check(((delegate* unmanaged<void*, void*, int>)Com.Slot(composition, 4))(composition, _layer), "put_RootVisualTarget");
            _site?.ContentChanged();
        }

        ComHandler message = Keep(new ComHandler(IID_WebMessageReceived, (_, args) => Messaged((void*)args)));
        ComHandler navigated = Keep(new ComHandler(IID_NavigationCompleted, (_, _) => Line("navigated", Elapsed())));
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
        if (((delegate* unmanaged<void*, char**, int>)Com.Slot(args, 5))(args, &text) < 0 || text == null)
        {
            return;
        }

        string message = new(text);
        System.Runtime.InteropServices.Marshal.FreeCoTaskMem((nint)text);
        if (message == "loaded" && !_loaded)
        {
            _loaded = true;
            if (MenuScale > 0)
            {
                Line("loaded", Elapsed());
                ListenToMenu();
                Next(1);
                return;
            }

            if (_repeat > 0)
            {
                Line("loaded", Elapsed());
                StartSwitches();
                return;
            }

            Line("loaded", Elapsed());
            Next(1500);
        }
        else if (MenuScale > 0)
        {
            Line("page", message);
        }
        else if (_repeat > 0)
        {
            SwitchMessage(message);
        }
        else if (message.StartsWith("frame", StringComparison.Ordinal))
        {
            Line("page_frame", Since() + " " + message);
            if (_waitingFrame)
            {
                _waitingFrame = false;
                SetScale(1);
                Line("layer_scale_1", Since());
            }
        }
    }

    // The steps, each a timer's length after the one before.
    private void Step()
    {
        _step++;
        switch (_step)
        {
            case 1:
                Phase("1x");
                Layout("1x");
                _capture.Start(_window, this);
                Next(2500);
                break;
            case 2:
                SetScale(2);
                Phase("2x-stretched");
                Next(1500);
                break;
            case 3:
                _stretched = _capture.Snapshot();
                Layout("stretched");
                _capture.Record();
                Next(300);
                break;
            case 4:
                Change(2);
                Phase("2x-redrawn");
                Next(2500);
                break;
            case 5:
                Report(2, "2x");
                Layout("redrawn");
                WritePair(_stretched, _capture.Snapshot(), "2x");
                Next(2500);
                break;
            case 6:
                SetScale(2);
                Phase("4x-stretched");
                Next(1500);
                break;
            case 7:
                _capture.Record();
                Next(300);
                break;
            case 8:
                Change(Largest, 4);
                Phase("4x-redrawn");
                Next(2500);
                break;
            case 9:
                Report(4, "4x");
                Layout("4x");
                Next(2500);
                break;
            case 10:
                Change(1);
                Phase("1x-again");
                Next(2500);
                break;
            case 11:
                // The picture of 4x: the page drawn at 1x stretched to 4x, as a layer's scale alone shows it, then drawn again at 4x.
                SetScale(4);
                Next(1500);
                break;
            case 12:
                _stretched = _capture.Snapshot();
                Change(Largest, 4);
                Next(2500);
                break;
            case 13:
                WritePair(_stretched, _capture.Snapshot(), "4x");
                Next(500);
                break;
            default:
                Phase("end");
                Finish();
                break;
        }
    }

    // Draws the page again at the scale, and puts the layer's scale back to 1 (at once, or after the page's frame for raf).
    private void Change(float scale) => Change(scale, scale);

    // `shown` is the scale the page has on the screen; what is over the drawn one is the layer's.
    private void Change(float scale, float shown)
    {
        _target = scale;
        _changedAt = Stopwatch.GetTimestamp();
        switch (_method)
        {
            case "mode":
                SetRaster(_dpiScale * scale);
                break;
            case "zoomfactor":
                // ICoreWebView2Controller: 11 SetBoundsAndZoomFactor.
                Com.Check(
                    ((delegate* unmanaged<void*, RECT, double, int>)Com.Slot(_controller, 11))(_controller, Bounds(scale), scale),
                    "SetBoundsAndZoomFactor"
                );
                break;
            default:
                SetBounds(scale);
                SetRaster(_dpiScale * scale);
                break;
        }

        if (_method == "raf" && scale != 1)
        {
            _waitingFrame = true;
        }
        else
        {
            SetScale(shown / scale);
        }

        Line("change", string.Create(CultureInfo.InvariantCulture, $"to {scale} at {Elapsed()}"));
    }

    private RECT Bounds(float scale) =>
        new()
        {
            left = 0,
            top = 0,
            right = (int)MathF.Round(_width * scale),
            bottom = (int)MathF.Round(_height * scale),
        };

    private void SetBounds(float scale)
    {
        RECT bounds = Bounds(scale);
        if (UsesMode)
        {
            // In UseRasterizationScale, the bounds are in the units the scale multiplies.
            bounds.right = (int)MathF.Round(_width / _dpiScale);
            bounds.bottom = (int)MathF.Round(_height / _dpiScale);
        }

        // ICoreWebView2Controller: 6 put_Bounds.
        Com.Check(((delegate* unmanaged<void*, RECT, int>)Com.Slot(_controller, 6))(_controller, bounds), "put_Bounds");
    }

    // ICoreWebView2Controller3: 29 put_RasterizationScale.
    private void SetRaster(float scale) =>
        Com.Check(((delegate* unmanaged<void*, double, int>)Com.Slot(_controller3, 29))(_controller3, scale), "put_RasterizationScale");

    // The layer's scale about its top left, at the window's top left, as XylemUI's transform would set it.
    private void SetScale(float scale)
    {
        var matrix = new D2D_MATRIX_3X2_F { _11 = scale, _22 = scale };
        Com.Check(((IDCompositionVisual*)_layer)->SetTransform(&matrix), "IDCompositionVisual::SetTransform");
        _site?.ContentChanged();
    }

    private void Layout(string name)
    {
        ComHandler ran = Keep(
            new ComHandler(IID_ExecuteScriptCompleted, (hr, json) =>
                Line("layout_" + name, (int)hr < 0 || json == 0 ? "failed" : new string((char*)json))
            )
        );
        fixed (char* script = "layout()")
        {
            // ICoreWebView2: 29 ExecuteScript.
            Com.Check(((delegate* unmanaged<void*, char*, void*, int>)Com.Slot(_webView, 29))(_webView, script, ran.Pointer), "ExecuteScript");
        }
    }

    // Writes the frames read since the change: the time from the change, the square's size, the edge pixels, and what it shows.
    private void Report(float scale, string name)
    {
        List<Capture.Frame> frames = _capture.Stop();
        int expected = (int)MathF.Round(Square * _dpiScale * scale);
        double? sharpFrom = null;
        int wrong = 0;
        var text = new System.Text.StringBuilder();
        foreach (Capture.Frame frame in frames)
        {
            double ms = Stopwatch.GetElapsedTime(_changedAt, frame.Time).TotalMilliseconds;
            string kind =
                frame.Size == 0 ? "blank"
                : frame.Size > expected + 2 ? "too_large"
                : frame.Size < expected - 2 ? "too_small"
                : frame.Edge <= 2 ? "sharp"
                : "stretched";
            if (ms >= 0 && kind is "blank" or "too_large" or "too_small")
            {
                wrong++;
            }

            if (kind == "sharp")
            {
                sharpFrom ??= ms;
            }
            else
            {
                sharpFrom = null;
            }

            _ = text.Append(CultureInfo.InvariantCulture, $" {ms:0.0}:{frame.Size}/{frame.Edge}/{kind}");
        }

        Line(
            "frames_" + name,
            frames.Count.ToString(CultureInfo.InvariantCulture) + " expected " + expected.ToString(CultureInfo.InvariantCulture) + text
        );
        Line("wrong_frames_" + name, wrong.ToString(CultureInfo.InvariantCulture));
        Line("sharp_after_" + name, sharpFrom is { } at ? at.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : "never");
    }

    private void WritePair(byte[]? stretched, byte[]? redrawn, string scale)
    {
        if (stretched is null || redrawn is null)
        {
            Line("png", "no crop");
            return;
        }

        const int gap = 8;
        int width = (CropWidth * 2) + gap;
        byte[] rgb = new byte[width * CropHeight * 3];
        Array.Fill(rgb, (byte)0xFF);
        for (int y = 0; y < CropHeight; y++)
        {
            for (int x = 0; x < CropWidth; x++)
            {
                for (int c = 0; c < 3; c++)
                {
                    // The crops are BGRA; the PNG is RGB.
                    rgb[(((y * width) + x) * 3) + c] = stretched[(((y * CropWidth) + x) * 4) + 2 - c];
                    rgb[(((y * width) + x + CropWidth + gap) * 3) + c] = redrawn[(((y * CropWidth) + x) * 4) + 2 - c];
                }
            }
        }

        string path = Path.ChangeExtension(_report, null) + "-" + _method + (_heavy ? "-heavy" : "-plain") + "-" + scale + ".png";
        Png.Write(path, width, CropHeight, rgb);
        Line("png", Path.GetFileName(path));
    }

    private void Phase(string name)
    {
        File.WriteAllText(_report + ".phase", name);
        Line("phase", name + " " + Elapsed());
    }

    private void Finish()
    {
        _ = _capture.Stop();
        _capture.Close();
        File.WriteAllLines(_report, _lines);
        if (_controller != null)
        {
            // ICoreWebView2Controller: 24 Close, before the window goes (design §5.0.6, decision 12).
            _ = ((delegate* unmanaged<void*, int>)Com.Slot(_controller, 24))(_controller);
        }

        _ = Com.Release(_webView);
        _ = Com.Release(_controller3);
        _ = Com.Release(_controller);
        _ = Com.Release(_composition);
        _ = Com.Release(_environment);
        _webView = _controller = _controller3 = _composition = _environment = null;
        _ = PostMessageW(_window, WM.WM_CLOSE, 0, 0);
    }

    private void Next(uint milliseconds) => _ = SetTimer(_window, StepTimer, milliseconds, &OnTimer);

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnTimer(HWND window, uint message, nuint id, uint time)
    {
        _ = KillTimer(window, id);
        if (_current is not { } page)
        {
            return;
        }

        try
        {
            if (id == HoldTimer)
            {
                page.EndCover();
            }
            else if (id == DeferTimer)
            {
                page.ShowDeferred();
            }
            else if (id == StepTimer && page.MenuScale > 0)
            {
                page.MenuStep();
            }
            else if (id == StepTimer && page._repeat > 0)
            {
                page.SwitchStep();
            }
            else if (id == StepTimer)
            {
                page.Step();
            }
            else
            {
                page.Line("timeout", "the limit");
                page.Finish();
            }
        }
        catch (Exception exception)
        {
            page.Line("failed", exception.Message);
            page.Finish();
        }
    }

    private string Elapsed() => string.Create(CultureInfo.InvariantCulture, $"{Stopwatch.GetElapsedTime(_start).TotalMilliseconds:0} ms");

    private string Since() => string.Create(CultureInfo.InvariantCulture, $"{Stopwatch.GetElapsedTime(_changedAt).TotalMilliseconds:0.0} ms");

    private void Line(string name, string value)
    {
        lock (_lines)
        {
            _lines.Add(name + " " + value);
        }
    }

    private ComHandler Keep(ComHandler handler)
    {
        _handlers.Add(handler);
        return handler;
    }

    // The screen's frames through desktop duplication, on a thread of its own, cropped to the page's top left.
    private sealed class Capture
    {
        private readonly object _gate = new();
        private readonly List<Frame> _frames = [];
        private Thread? _thread;
        private volatile bool _stop;
        private bool _recording;
        private byte[]? _last;
        private int _left;
        private int _top;
        private ZoomPage? _page;

        public void Start(HWND window, ZoomPage page)
        {
            _page = page;
            var origin = new POINT { x = 0, y = 0 };
            _ = ClientToScreen(window, &origin);
            (_left, _top) = (origin.x, origin.y);
            _thread = new Thread(Run) { IsBackground = true, Name = "duplication" };
            _thread.Start();
        }

        public void Record()
        {
            lock (_gate)
            {
                _frames.Clear();
                _recording = true;
            }
        }

        public List<Frame> Stop()
        {
            lock (_gate)
            {
                _recording = false;
                return [.. _frames];
            }
        }

        public byte[]? Snapshot()
        {
            lock (_gate)
            {
                return _last is null ? null : (byte[])_last.Clone();
            }
        }

        public void Close()
        {
            _stop = true;
            _ = _thread?.Join(2000);
        }

        private void Run()
        {
            try
            {
                Loop();
            }
            catch (Exception exception)
            {
                _page?.Line("capture_failed", exception.Message);
            }
        }

        private void Loop()
        {
            IDXGIFactory1* factory;
            Com.Check(CreateDXGIFactory1(__uuidof<IDXGIFactory1>(), (void**)&factory), "CreateDXGIFactory1");
            IDXGIAdapter1* adapter = null;
            IDXGIOutput* found = null;
            int originX = 0;
            int originY = 0;
            for (uint a = 0; found == null && factory->EnumAdapters1(a, &adapter) >= 0; a++)
            {
                IDXGIOutput* output;
                for (uint o = 0; adapter->EnumOutputs(o, &output) >= 0; o++)
                {
                    DXGI_OUTPUT_DESC description;
                    _ = output->GetDesc(&description);
                    RECT r = description.DesktopCoordinates;
                    if (_left >= r.left && _left < r.right && _top >= r.top && _top < r.bottom)
                    {
                        found = output;
                        (originX, originY) = (r.left, r.top);
                        break;
                    }

                    _ = output->Release();
                }

                if (found == null)
                {
                    _ = adapter->Release();
                }
            }

            if (found == null)
            {
                throw new InvalidOperationException("no output holds the window");
            }

            ID3D11Device* device;
            ID3D11DeviceContext* context;
            Com.Check(
                D3D11CreateDevice(
                    (IDXGIAdapter*)adapter,
                    D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN,
                    HMODULE.NULL,
                    0,
                    null,
                    0,
                    D3D11.D3D11_SDK_VERSION,
                    &device,
                    null,
                    &context
                ),
                "D3D11CreateDevice"
            );
            IDXGIOutput1* output1;
            Com.Check(found->QueryInterface(__uuidof<IDXGIOutput1>(), (void**)&output1), "IDXGIOutput1");
            IDXGIOutputDuplication* duplication;
            Com.Check(output1->DuplicateOutput((IUnknown*)device, &duplication), "DuplicateOutput");
            var stagingDescription = new D3D11_TEXTURE2D_DESC
            {
                Width = CropWidth,
                Height = CropHeight,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                Usage = D3D11_USAGE.D3D11_USAGE_STAGING,
                CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ,
            };
            ID3D11Texture2D* staging;
            Com.Check(device->CreateTexture2D(&stagingDescription, null, &staging), "CreateTexture2D");
            byte[] crop = new byte[CropWidth * CropHeight * 4];
            var box = new D3D11_BOX
            {
                left = (uint)(_left - originX),
                top = (uint)(_top - originY),
                front = 0,
                right = (uint)(_left - originX + CropWidth),
                bottom = (uint)(_top - originY + CropHeight),
                back = 1,
            };
            while (!_stop)
            {
                DXGI_OUTDUPL_FRAME_INFO info;
                IDXGIResource* resource;
                HRESULT hr = duplication->AcquireNextFrame(100, &info, &resource);
                if (hr == DXGI.DXGI_ERROR_WAIT_TIMEOUT)
                {
                    continue;
                }

                Com.Check(hr, "AcquireNextFrame");
                if (info.LastPresentTime.QuadPart != 0)
                {
                    ID3D11Texture2D* texture;
                    Com.Check(resource->QueryInterface(__uuidof<ID3D11Texture2D>(), (void**)&texture), "ID3D11Texture2D");
                    context->CopySubresourceRegion((ID3D11Resource*)staging, 0, 0, 0, 0, (ID3D11Resource*)texture, 0, &box);
                    _ = texture->Release();
                    D3D11_MAPPED_SUBRESOURCE mapped;
                    Com.Check(context->Map((ID3D11Resource*)staging, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped), "Map");
                    for (int y = 0; y < CropHeight; y++)
                    {
                        new ReadOnlySpan<byte>((byte*)mapped.pData + (y * mapped.RowPitch), CropWidth * 4).CopyTo(crop.AsSpan(y * CropWidth * 4));
                    }

                    context->Unmap((ID3D11Resource*)staging, 0);
                    (int size, int edge, int moving) = Measure(crop);
                    lock (_gate)
                    {
                        _last ??= new byte[crop.Length];
                        crop.CopyTo(_last, 0);
                        if (_recording)
                        {
                            _frames.Add(new Frame(info.LastPresentTime.QuadPart, size, edge, moving));
                        }
                    }
                }

                _ = resource->Release();
                _ = duplication->ReleaseFrame();
            }

            _ = staging->Release();
            _ = duplication->Release();
            _ = output1->Release();
            _ = found->Release();
            _ = context->Release();
            _ = device->Release();
            _ = adapter->Release();
            _ = factory->Release();
        }

        // The red square's width in pixels (0 when there is none), the pixels around it that are neither red nor the ground, and the
        // moving bar's left edge from the square's (-1 when there is none).
        private static (int Size, int Edge, int Moving) Measure(byte[] crop)
        {
            int minX = int.MaxValue;
            int maxX = -1;
            int minY = int.MaxValue;
            int maxY = -1;
            int bar = int.MaxValue;
            for (int y = 0; y < CropHeight; y++)
            {
                for (int x = 0; x < CropWidth; x++)
                {
                    int i = ((y * CropWidth) + x) * 4;
                    if (IsRed(crop[i + 2], crop[i + 1], crop[i]))
                    {
                        (minX, maxX, minY, maxY) = (Math.Min(minX, x), Math.Max(maxX, x), Math.Min(minY, y), Math.Max(maxY, y));
                    }
                    else if (crop[i + 1] > 200 && crop[i + 2] < 90 && crop[i] < 90)
                    {
                        bar = Math.Min(bar, x);
                    }
                }
            }

            if (maxX < 0)
            {
                return (0, 0, -1);
            }

            int edge = 0;
            for (int y = Math.Max(0, minY - 3); y <= Math.Min(CropHeight - 1, maxY + 3); y++)
            {
                for (int x = Math.Max(0, minX - 3); x <= Math.Min(CropWidth - 1, maxX + 3); x++)
                {
                    int i = ((y * CropWidth) + x) * 4;
                    byte r = crop[i + 2];
                    byte g = crop[i + 1];
                    byte b = crop[i];
                    bool ground = Math.Abs(r - 0x40) < 20 && Math.Abs(g - 0x40) < 20 && Math.Abs(b - 0x40) < 20;
                    if (!ground && !IsRed(r, g, b))
                    {
                        edge++;
                    }
                }
            }

            return (maxX - minX + 1, edge, bar == int.MaxValue ? -1 : bar - minX);
        }

        private static bool IsRed(byte r, byte g, byte b) => r > 200 && g < 60 && b < 60;

        public readonly record struct Frame(long Time, int Size, int Edge, int Moving);
    }
}

// An RGB PNG without compression beyond zlib's.
internal static class Png
{
    private static readonly uint[] Table = MakeTable();

    public static void Write(string path, int width, int height, byte[] rgb)
    {
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 2;
        Chunk(file, "IHDR", header);
        using var raw = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(raw, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
            {
                zlib.WriteByte(0);
                zlib.Write(rgb, y * width * 3, width * 3);
            }
        }

        Chunk(file, "IDAT", raw.ToArray());
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream file, string type, byte[] data)
    {
        byte[] length = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        file.Write(length);
        byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        file.Write(body);
        uint crc = 0xFFFFFFFF;
        foreach (byte b in body)
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(length, crc ^ 0xFFFFFFFF);
        file.Write(length);
    }

    private static uint[] MakeTable()
    {
        uint[] table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
