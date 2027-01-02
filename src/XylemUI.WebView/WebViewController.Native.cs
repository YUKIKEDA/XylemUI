using System.Runtime.InteropServices;
using XylemUI.WebView.Native;

namespace XylemUI.WebView;

// The browser in the window: the start of WebView2 when the window gives the part its layer (design §5.0.6, row NV1), and WebView2's
// events turned into the controller's signals and events.
public sealed unsafe partial class WebViewController
{
    private string _language = string.Empty;
    private Color _background = Color.FromRgb(0xFFFFFF);
    private void* _layer;
    private INativeViewSite? _site;
    private IBrowserPlacement? _placement;
    private nint _parent;
    private int _attachments;
    private int _width;
    private int _height;

    /// <summary>
    /// What places the browser in a window: WebView2's composition controller, or a test's fake (<see cref="UsePlacement"/>).
    /// </summary>
    internal interface IBrowserPlacement
    {
        /// <summary>Makes the window the browser's parent, to which its input and its windows belong (<c>put_ParentWindow</c>).</summary>
        /// <param name="window">The window's handle.</param>
        void SetParent(nint window);

        /// <summary>Puts the browser's visual in a layer, or takes it out with 0 (<c>put_RootVisualTarget</c>).</summary>
        /// <param name="layer">The layer's <c>IDCompositionVisual</c>.</param>
        void SetTarget(nint layer);

        /// <summary>Shows or hides the browser (<c>put_IsVisible</c>).</summary>
        /// <param name="visible">Whether it shows.</param>
        void SetVisible(bool visible);

        /// <summary>Sets the page's size (<c>put_Bounds</c>).</summary>
        /// <param name="width">The width in logical pixels.</param>
        /// <param name="height">The height in logical pixels.</param>
        void SetBounds(int width, int height);

        /// <summary>Draws the page at a scale (<c>put_RasterizationScale</c>): its picture has this many pixels for a logical pixel.</summary>
        /// <param name="scale">The scale.</param>
        void SetScale(double scale);
    }

    /// <summary>
    /// Places the browser through a test's fake, as if WebView2's controller had been made in <paramref name="window"/>: the
    /// controller is Ready, with no page.
    /// </summary>
    /// <param name="placement">The fake.</param>
    /// <param name="window">The window the browser was made in.</param>
    internal void UsePlacement(IBrowserPlacement placement, nint window)
    {
        _started = true;
        _parent = window;
        Placed(placement);
    }

    /// <summary>
    /// Gives the controller what the element reads from its tree, for the start of the browser: the app's language and the color of
    /// the window's theme (design §5.0.6, 20 and 26). The settings come first when they have their own.
    /// </summary>
    /// <param name="language">The app's language, as <c>ja-JP</c>.</param>
    /// <param name="background">The color behind the window's tree.</param>
    /// <param name="clock">Gives the clock of the window the page shows in.</param>
    internal void UseDefaults(string language, Color background, Func<TimeProvider> clock) =>
        (_language, _background, _clock) = (language, background, clock);

    private void Attach(void* layer, INativeViewSite site)
    {
        _attachments++;
        _isNewLayer = true;
        Show(layer, site);
    }

    private void Show(void* layer, INativeViewSite site)
    {
        _layer = layer;
        _site = site;
        if (_placement is { } placement)
        {
            // A part that moved to another window takes the browser along: its input, its focus, and the windows it opens belong to
            // the parent, which is the window the browser was made in until it is told otherwise (design §5.0.6, "作りの細部").
            if (site.Window != _parent)
            {
                _parent = site.Window;
                placement.SetParent(site.Window);
            }

            placement.SetTarget((nint)layer);
            placement.SetVisible(true);

            // The browser's visual is in the layer; the window shows it with the frame under way, or at once between frames (Issue
            // #2436: the first run on a PC with a screen showed no page when the controller came after the frame).
            site.ContentChanged();
        }
        else if (!_started && !_disposed && _state.Peek() == WebViewState.Starting)
        {
            _started = true;
            _parent = site.Window;
            StartEnvironment(site.Window);
        }
    }

    // A part that moves from one window to another can be given the new window's layer before the old window lets it go: the browser
    // is then in the new layer already, and the old window's detach leaves it there.
    private void Detach()
    {
        if (--_attachments > 0)
        {
            return;
        }

        _layer = null;
        _site = null;
        StopSettling();

        // The window that held the part tells its pointers' leave first (design §5.0.6, "ポインタ"); none is over a hidden page.
        _entered.Clear();
        _cursor = 0;
        _dragged = false;
        if (_placement is { } placement)
        {
            placement.SetVisible(false);
            placement.SetTarget(0);
        }
    }

    private void Resize(int width, int height, float scale)
    {
        (_width, _height) = (width, height);
        if (_pixelScale != scale)
        {
            _pixelScale = scale;
            _placement?.SetScale((double)scale * _contentScale);
        }

        SetBounds();
    }

    private void Fail()
    {
        Close();
        _pending = null;
        _isLoading.Set(false);
        _state.Set(WebViewState.Failed);
    }

    /// <summary>
    /// Gets the name of the app's folder under <c>%LOCALAPPDATA%</c> (design §5.0.6, 15 and 29): the app's ID when it has one, else the
    /// executable's name without its extension. A character a file name cannot hold becomes <c>_</c>, as do the dots and spaces at
    /// its end, which Windows drops; a name Windows keeps for a device (<c>CON</c>, <c>COM1</c>) gets a <c>_</c> before it.
    /// </summary>
    /// <param name="appId">The app's ID (<see cref="AppOptions.AppId"/>); <see langword="null"/> when it has none.</param>
    /// <param name="processPath">The executable's path; <see langword="null"/> when it is not known.</param>
    /// <returns>The folder's name.</returns>
    internal static string AppFolder(string? appId, string? processPath)
    {
        string name = !string.IsNullOrWhiteSpace(appId) ? appId : Path.GetFileNameWithoutExtension(processPath) ?? string.Empty;
        char[] invalid = Path.GetInvalidFileNameChars();
        Span<char> safe = name.Length <= 256 ? stackalloc char[name.Length] : new char[name.Length];
        for (int i = 0; i < name.Length; i++)
        {
            safe[i] = Array.IndexOf(invalid, name[i]) >= 0 ? '_' : name[i];
        }

        for (int i = safe.Length - 1; i >= 0 && safe[i] is '.' or ' '; i--)
        {
            safe[i] = '_';
        }

        string folder = safe.ToString();
        if (folder.Length == 0)
        {
            return "XylemUI";
        }

        string stem = folder.Split('.')[0].TrimEnd();
        bool device =
            stem.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
            || (
                stem.Length == 4
                && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
                && stem[3] is >= '0' and <= '9'
            );
        return device ? "_" + folder : folder;
    }

    /// <summary>Gets the name of the running app's folder under <c>%LOCALAPPDATA%</c>.</summary>
    /// <returns>The folder's name, from the ID of the app that runs on the UI thread or the executable's name.</returns>
    internal static string AppFolder() => AppFolder(AppCore.Current?.AppId, Environment.ProcessPath);

    private void StartEnvironment(nint window)
    {
        string folder = _settings.DataFolder
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolder(), "WebView2");
        void* options = EnvironmentOptions.Create(_settings.Language ?? _language);
        void* completed = ComHandler.Create(WebView2.Handlers.EnvironmentCompleted, (hr, environment) =>
            Environmented((int)hr, (void*)environment, window)
        );
        int started;
        fixed (char* path = folder)
        {
            started = WebView2Loader.CreateCoreWebView2EnvironmentWithOptions(null, path, options, completed);
        }

        Com.Release(options);
        Com.Release(completed);
        if (started < 0)
        {
            Fail();
        }
    }

    private void Environmented(int hr, void* environment, nint window)
    {
        if (_disposed)
        {
            return;
        }

        void* environment3 = hr >= 0 && environment != null ? Com.Query(environment, WebView2.Environment3.Iid) : null;
        if (environment3 == null)
        {
            Fail();
            return;
        }

        Com.AddRef(environment);
        _environment = environment;
        void* completed = ComHandler.Create(WebView2.Handlers.CompositionControllerCompleted, (result, composition) =>
            Controlled((int)result, (void*)composition)
        );
        int started = (
            (delegate* unmanaged<void*, nint, void*, int>)Com.Slot(environment3, WebView2.Environment3.CreateCoreWebView2CompositionController)
        )(environment3, window, completed);
        Com.Release(environment3);
        Com.Release(completed);
        if (started < 0)
        {
            Fail();
        }
    }

    private void Controlled(int hr, void* composition)
    {
        if (_disposed)
        {
            return;
        }

        // ICoreWebView2Controller3, for the scale the page is drawn at, has the slots of the interfaces before it.
        void* controller = hr >= 0 && composition != null ? Com.Query(composition, WebView2.Controller.Iid3) : null;
        void* webView = null;
        if (
            controller == null
            || ((delegate* unmanaged<void*, void**, int>)Com.Slot(controller, WebView2.Controller.GetCoreWebView2))(controller, &webView) < 0
        )
        {
            Com.Release(controller);
            Fail();
            return;
        }

        Com.AddRef(composition);
        _composition = composition;
        _controller = controller;
        _webView = webView;
        Configure();
        Listen();
        Placed(ComPlacement.Create(composition, controller, _environment));
    }

    // The browser is made: it goes in the layer the window gave meanwhile, and the navigation that waited starts.
    private void Placed(IBrowserPlacement placement)
    {
        _placement = placement;
        placement.SetScale((double)_pixelScale * _contentScale);
        SetBounds();
        if (_layer != null && _site != null)
        {
            Show(_layer, _site);
        }

        _state.Set(WebViewState.Ready);
        Action? pending = _pending;
        _pending = null;
        pending?.Invoke();
    }

    // The settings of design §5.0.6: the developer tools (14), no host objects (19), the messages on, the background (20), and the
    // app's zoom. The menus, the status bar, the zoom, and the dialogs keep WebView2's defaults (23), as does its error page (22).
    private void Configure()
    {
        void* settings;
        if (((delegate* unmanaged<void*, void**, int>)Com.Slot(_webView, WebView2.WebView.GetSettings))(_webView, &settings) >= 0)
        {
            _ = Com.PutBool(settings, WebView2.Settings.PutAreDevToolsEnabled, _settings.DevToolsEnabled);
            _ = Com.PutBool(settings, WebView2.Settings.PutAreHostObjectsAllowed, false);
            _ = Com.PutBool(settings, WebView2.Settings.PutIsWebMessageEnabled, true);
            Com.Release(settings);
        }

        Color color = _settings.Background ?? _background;
        var argb = new Argb(color.A == 0 ? (byte)0 : (byte)255, color.R, color.G, color.B);
        _ = ((delegate* unmanaged<void*, Argb, int>)Com.Slot(_controller, WebView2.Controller.PutDefaultBackgroundColor))(_controller, argb);

        double zoom = ZoomFactor.Peek();
        if (zoom != 1)
        {
            SetZoom(zoom);
        }
    }

    private void Listen()
    {
        void* webView = _webView;
        Add(webView, WebView2.WebView.AddNavigationStarting, WebView2.Handlers.NavigationStarting, OnNavigationStarting, "add_NavigationStarting");
        Add(
            webView,
            WebView2.WebView.AddNavigationCompleted,
            WebView2.Handlers.NavigationCompleted,
            OnNavigationCompleted,
            "add_NavigationCompleted"
        );
        Add(webView, WebView2.WebView.AddSourceChanged, WebView2.Handlers.SourceChanged, _ => ReadSource(), "add_SourceChanged");
        Add(webView, WebView2.WebView.AddHistoryChanged, WebView2.Handlers.HistoryChanged, _ => ReadHistory(), "add_HistoryChanged");
        Add(webView, WebView2.WebView.AddDocumentTitleChanged, WebView2.Handlers.DocumentTitleChanged, _ => ReadTitle(), "add_DocumentTitleChanged");
        Add(webView, WebView2.WebView.AddWebMessageReceived, WebView2.Handlers.WebMessageReceived, OnMessage, "add_WebMessageReceived");
        Add(webView, WebView2.WebView.AddNewWindowRequested, WebView2.Handlers.NewWindowRequested, OnNewWindow, "add_NewWindowRequested");
        Add(webView, WebView2.WebView.AddPermissionRequested, WebView2.Handlers.PermissionRequested, OnPermission, "add_PermissionRequested");
        Add(webView, WebView2.WebView.AddProcessFailed, WebView2.Handlers.ProcessFailed, OnProcessFailed, "add_ProcessFailed");
        Add(_controller, WebView2.Controller.AddZoomFactorChanged, WebView2.Handlers.ZoomFactorChanged, _ => ReadZoom(), "add_ZoomFactorChanged");
        Add(
            _composition,
            WebView2.CompositionController.AddCursorChanged,
            WebView2.Handlers.CursorChanged,
            _ => CursorChangedByPage(),
            "add_CursorChanged"
        );
        void* webView4 = Com.Query(webView, WebView2.WebView4.Iid);
        if (webView4 != null)
        {
            Add(webView4, WebView2.WebView4.AddDownloadStarting, WebView2.Handlers.DownloadStarting, OnDownload, "add_DownloadStarting");
            Com.Release(webView4);
        }
    }

    private void Add(void* self, int slot, in Guid iid, Action<nint> handle, string what)
    {
        void* handler = ComHandler.Create(iid, (_, args) =>
        {
            if (!_disposed && _webView != null)
            {
                handle(args);
            }
        });
        Com.AddHandler(self, slot, handler, what);
    }

    private void OnNavigationStarting(nint args)
    {
        _isLoading.Set(true);
        var starting = new WebNavigationStarting((void*)args);
        try
        {
            NavigationStarting?.Invoke(starting);
        }
        finally
        {
            starting.Answer.HandlersReturned();
        }
    }

    private void OnNavigationCompleted(nint args)
    {
        void* native = (void*)args;
        bool success = Com.GetBool(native, WebView2.Args.NavigationCompletedIsSuccess);
        var error = (WebError)Com.GetInt(native, WebView2.Args.NavigationCompletedWebErrorStatus);
        int status = 0;
        void* args2 = Com.Query(native, WebView2.Args.NavigationCompleted2);
        if (args2 != null)
        {
            status = Com.GetInt(args2, WebView2.Args.NavigationCompletedHttpStatusCode);
            Com.Release(args2);
        }

        _isLoading.Set(false);
        ReadHistory();
        NavigationCompleted?.Invoke(new WebNavigationCompleted(success, success ? WebError.Unknown : error, status));
    }

    private void OnMessage(nint args)
    {
        void* native = (void*)args;
        string origin = Com.GetString(native, WebView2.Args.MessageSource) ?? string.Empty;
        string json = Com.GetString(native, WebView2.Args.MessageAsJson) ?? "null";
        string? text = Com.GetString(native, WebView2.Args.MessageTryGetAsString);
        MessageReceived?.Invoke(new WebMessage(origin, text, json));
    }

    // Handled with no new window: window.open returns null, and the app is told (design §5.0.6, 13).
    private void OnNewWindow(nint args)
    {
        void* native = (void*)args;
        _ = Com.PutBool(native, WebView2.Args.NewWindowPutHandled, true);
        string uri = Com.GetString(native, WebView2.Args.NewWindowUri) ?? string.Empty;
        bool user = Com.GetBool(native, WebView2.Args.NewWindowIsUserInitiated);
        NewWindowRequested?.Invoke(new WebNewWindowRequest(uri, user));
    }

    private void OnPermission(nint args)
    {
        var request = new WebPermissionRequest((void*)args);
        try
        {
            PermissionRequested?.Invoke(request);
        }
        finally
        {
            request.Answer.HandlersReturned();
        }
    }

    private void OnDownload(nint args)
    {
        var download = new WebDownload((void*)args);
        try
        {
            DownloadStarting?.Invoke(download);
        }
        finally
        {
            download.Answer.HandlersReturned();
        }
    }

    // The browser's own process takes the others with it: the controller cannot go on (WebView2's documentation of
    // COREWEBVIEW2_PROCESS_FAILED_KIND_BROWSER_PROCESS_EXITED asks for a new environment).
    private void OnProcessFailed(nint args)
    {
        var kind = (WebProcessFailureKind)Com.GetInt((void*)args, WebView2.Args.ProcessFailedKind);
        if (kind == WebProcessFailureKind.BrowserProcessExited)
        {
            Fail();
        }

        ProcessFailed?.Invoke(new WebProcessFailure(kind));
    }

    private void ReadSource()
    {
        string? text = Com.GetString(_webView, WebView2.WebView.GetSource);
        _source.Set(text is not null && Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ? uri : null);
    }

    private void ReadHistory()
    {
        _canGoBack.Set(Com.GetBool(_webView, WebView2.WebView.GetCanGoBack));
        _canGoForward.Set(Com.GetBool(_webView, WebView2.WebView.GetCanGoForward));
    }

    private void ReadTitle() => _title.Set(Com.GetString(_webView, WebView2.WebView.GetDocumentTitle) ?? string.Empty);

    private void ReadZoom()
    {
        double zoom;
        if (((delegate* unmanaged<void*, double*, int>)Com.Slot(_controller, WebView2.Controller.GetZoomFactor))(_controller, &zoom) >= 0)
        {
            ZoomFactor.Set(zoom);
        }
    }

    /// <summary>Gives the browser the zoom the app set (<see cref="ZoomFactor"/>), which the element's effect reads.</summary>
    /// <param name="zoom">The zoom, 1 for 100 %.</param>
    internal void SetZoom(double zoom)
    {
        if (_controller != null && zoom > 0 && double.IsFinite(zoom))
        {
            _ = ((delegate* unmanaged<void*, double, int>)Com.Slot(_controller, WebView2.Controller.PutZoomFactor))(_controller, zoom);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Bounds(int left, int top, int right, int bottom)
    {
        public readonly int Left = left;
        public readonly int Top = top;
        public readonly int Right = right;
        public readonly int Bottom = bottom;
    }

    // Win32's POINT.
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Point(int x, int y)
    {
        public readonly int X = x;
        public readonly int Y = y;
    }

    // COREWEBVIEW2_COLOR (WebView2.h line 3000): A, R, G, B, in that order.
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Argb(byte a, byte r, byte g, byte b)
    {
        public readonly byte A = a;
        public readonly byte R = r;
        public readonly byte G = g;
        public readonly byte B = b;
    }

    // WebView2's composition controller, which the controller holds a reference of until Close, as it does the environment that
    // makes the pointer's descriptions.
    internal sealed class ComPlacement : IBrowserPlacement, IBrowserInput
    {
        private readonly void* _composition;
        private readonly void* _controller;
        private readonly void* _environment;

        private ComPlacement(void* composition, void* controller, void* environment) =>
            (_composition, _controller, _environment) = (composition, controller, environment);

        /// <summary>
        /// Takes the page's scale from WebView2: the window knows its own and the zoom around the page, so WebView2 follows no monitor,
        /// and the page's size is in logical pixels, so that a scale alone draws it again without laying it out anew
        /// (<c>COREWEBVIEW2_BOUNDS_MODE_USE_RASTERIZATION_SCALE</c>).
        /// </summary>
        /// <param name="composition">The <c>ICoreWebView2CompositionController</c>.</param>
        /// <param name="controller">The <c>ICoreWebView2Controller3</c> of the same browser.</param>
        /// <param name="environment">The environment it was made in.</param>
        /// <returns>What places the browser.</returns>
        public static ComPlacement Create(void* composition, void* controller, void* environment)
        {
            _ = Com.PutBool(controller, WebView2.Controller.PutShouldDetectMonitorScaleChanges, false);
            _ = Com.PutInt(controller, WebView2.Controller.PutBoundsMode, 1);
            return new ComPlacement(composition, controller, environment);
        }

        public void SendMouse(int kind, int keys, int data, int x, int y) =>
            _ = ((delegate* unmanaged<void*, int, int, int, Point, int>)Com.Slot(_composition, WebView2.CompositionController.SendMouseInput))(
                _composition,
                kind,
                keys,
                data,
                new Point(x, y)
            );

        // A description for each input, as WinUI 3 makes one (CreateCoreWebView2PointerInfo): WebView2 reads it during the call.
        public void SendPointer(int kind, in BrowserPointer pointer)
        {
            void* environment3 = Com.Query(_environment, WebView2.Environment3.Iid);
            if (environment3 == null)
            {
                return;
            }

            void* info;
            int made = ((delegate* unmanaged<void*, void**, int>)Com.Slot(environment3, WebView2.Environment3.CreateCoreWebView2PointerInfo))(
                environment3,
                &info
            );
            Com.Release(environment3);
            if (made < 0 || info == null)
            {
                return;
            }

            _ = Com.PutInt(info, WebView2.PointerInfo.PutPointerKind, pointer.Kind);
            _ = Com.PutInt(info, WebView2.PointerInfo.PutPointerId, pointer.PointerId);
            _ = Com.PutInt(info, WebView2.PointerInfo.PutFrameId, (int)pointer.FrameId);
            _ = Com.PutInt(info, WebView2.PointerInfo.PutPointerFlags, pointer.Flags);
            var at = new Point(pointer.X, pointer.Y);
            _ = ((delegate* unmanaged<void*, Point, int>)Com.Slot(info, WebView2.PointerInfo.PutPixelLocation))(info, at);
            _ = ((delegate* unmanaged<void*, Point, int>)Com.Slot(info, WebView2.PointerInfo.PutPixelLocationRaw))(info, at);
            _ = Com.PutInt(info, WebView2.PointerInfo.PutTime, (int)pointer.Time);
            _ = Com.PutInt(info, WebView2.PointerInfo.PutHistoryCount, 1);
            _ = ((delegate* unmanaged<void*, ulong, int>)Com.Slot(info, WebView2.PointerInfo.PutPerformanceCount))(info, pointer.PerformanceCount);
            _ = Com.PutInt(info, WebView2.PointerInfo.PutButtonChangeKind, pointer.ButtonChange);
            if (pointer.Kind == 3)
            {
                // PEN_MASK_PRESSURE, ROTATION, TILT_X, and TILT_Y.
                _ = Com.PutInt(info, WebView2.PointerInfo.PutPenFlags, pointer.PenFlags);
                _ = Com.PutInt(info, WebView2.PointerInfo.PutPenMask, 0xF);
                _ = Com.PutInt(info, WebView2.PointerInfo.PutPenPressure, (int)pointer.Pressure);
                _ = Com.PutInt(info, WebView2.PointerInfo.PutPenRotation, (int)pointer.Rotation);
                _ = Com.PutInt(info, WebView2.PointerInfo.PutPenTiltX, pointer.TiltX);
                _ = Com.PutInt(info, WebView2.PointerInfo.PutPenTiltY, pointer.TiltY);
            }
            else
            {
                // TOUCH_MASK_PRESSURE: the window knows no contact area or orientation of a touch.
                _ = Com.PutInt(info, WebView2.PointerInfo.PutTouchFlags, 0);
                _ = Com.PutInt(info, WebView2.PointerInfo.PutTouchMask, 0x4);
                _ = Com.PutInt(info, WebView2.PointerInfo.PutTouchPressure, (int)pointer.Pressure);
            }

            _ = ((delegate* unmanaged<void*, int, void*, int>)Com.Slot(_composition, WebView2.CompositionController.SendPointerInput))(
                _composition,
                kind,
                info
            );
            Com.Release(info);
        }

        public nint ReadCursor()
        {
            nint cursor;
            return
                ((delegate* unmanaged<void*, nint*, int>)Com.Slot(_composition, WebView2.CompositionController.GetCursor))(_composition, &cursor) >= 0
                ? cursor
                : 0;
        }

        // A WebView2 older than ICoreWebView2CompositionController3 takes no drag.
        public int Drag(NativeViewDropKind kind, nint data, int keyState, int x, int y, int allowed)
        {
            void* composition3 = Com.Query(_composition, WebView2.CompositionController.Iid3);
            if (composition3 == null)
            {
                return 0;
            }

            int effect = allowed;
            var at = new Point(x, y);
            void* slot = Com.Slot(
                composition3,
                kind switch
                {
                    NativeViewDropKind.Enter => WebView2.CompositionController.DragEnter,
                    NativeViewDropKind.Over => WebView2.CompositionController.DragOver,
                    NativeViewDropKind.Leave => WebView2.CompositionController.DragLeave,
                    _ => WebView2.CompositionController.Drop,
                }
            );
            int hr = kind switch
            {
                NativeViewDropKind.Over => ((delegate* unmanaged<void*, int, Point, int*, int>)slot)(composition3, keyState, at, &effect),
                NativeViewDropKind.Leave => ((delegate* unmanaged<void*, int>)slot)(composition3),
                _ => ((delegate* unmanaged<void*, nint, int, Point, int*, int>)slot)(composition3, data, keyState, at, &effect),
            };
            Com.Release(composition3);
            return hr >= 0 && kind != NativeViewDropKind.Leave ? effect : 0;
        }

        public void SetParent(nint window) =>
            Com.Check(
                ((delegate* unmanaged<void*, nint, int>)Com.Slot(_controller, WebView2.Controller.PutParentWindow))(_controller, window),
                "put_ParentWindow"
            );

        // Taking the visual out goes on past a failure, as the window's detach does; putting it in reports one.
        public void SetTarget(nint layer)
        {
            int hr = ((delegate* unmanaged<void*, void*, int>)Com.Slot(_composition, WebView2.CompositionController.PutRootVisualTarget))(
                _composition,
                (void*)layer
            );
            if (layer != 0)
            {
                Com.Check(hr, "put_RootVisualTarget");
            }
        }

        public void SetVisible(bool visible) => _ = Com.PutBool(_controller, WebView2.Controller.PutIsVisible, visible);

        public void SetBounds(int width, int height) =>
            _ = ((delegate* unmanaged<void*, Bounds, int>)Com.Slot(_controller, WebView2.Controller.PutBounds))(
                _controller,
                new Bounds(0, 0, width, height)
            );

        public void SetScale(double scale) =>
            _ = ((delegate* unmanaged<void*, double, int>)Com.Slot(_controller, WebView2.Controller.PutRasterizationScale))(_controller, scale);
    }

    // The part the window places; it is internal, as the seam is (design §5.0.6, row NV1), so that the controller's API has none of it.
    private sealed class Part(WebViewController owner) : INativeView
    {
        public bool IsOpaque => owner._settings.Background is not { A: 0 };

        public void Attached(nint layer, INativeViewSite site) => owner.Attach((void*)layer, site);

        public void Resized(int width, int height, float scale) => owner.Resize(width, height, scale);

        public void Zoomed(float zoom) => owner.Zoom(zoom);

        public void Detached() => owner.Detach();

        public void Refused() => owner.Fail();

        public nint Cursor => owner._cursor;

        public void Pointer(in NativeViewPointer pointer) => owner.Pointer(pointer);

        public DragEffects Drop(in NativeViewDrop drop) => owner.Drop(drop);
    }
}
