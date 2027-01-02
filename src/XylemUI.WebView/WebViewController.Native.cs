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
    private int _width;
    private int _height;

    /// <summary>
    /// Gives the controller what the element reads from its tree, for the start of the browser: the app's language and the color of
    /// the window's theme (design §5.0.6, 20 and 26). The settings come first when they have their own.
    /// </summary>
    /// <param name="language">The app's language, as <c>ja-JP</c>.</param>
    /// <param name="background">The color behind the window's tree.</param>
    internal void UseDefaults(string language, Color background) => (_language, _background) = (language, background);

    private void Attach(void* layer, INativeViewSite site)
    {
        _layer = layer;
        _site = site;
        if (_composition != null)
        {
            Com.Check(
                ((delegate* unmanaged<void*, void*, int>)Com.Slot(_composition, WebView2.CompositionController.PutRootVisualTarget))(
                    _composition,
                    layer
                ),
                "put_RootVisualTarget"
            );
            _ = Com.PutBool(_controller, WebView2.Controller.PutIsVisible, true);

            // The browser's visual is in the layer; the window shows it with the frame under way, or at once between frames (Issue
            // #2436: the first run on a PC with a screen showed no page when the controller came after the frame).
            site.ContentChanged();
        }
        else if (!_started && !_disposed && _state.Peek() == WebViewState.Starting)
        {
            _started = true;
            StartEnvironment(site.Window);
        }
    }

    private void Detach()
    {
        _layer = null;
        _site = null;
        if (_composition != null)
        {
            _ = Com.PutBool(_controller, WebView2.Controller.PutIsVisible, false);
            _ = ((delegate* unmanaged<void*, void*, int>)Com.Slot(_composition, WebView2.CompositionController.PutRootVisualTarget))(
                _composition,
                null
            );
        }
    }

    private void Resize(int width, int height)
    {
        (_width, _height) = (width, height);
        if (_controller != null)
        {
            var bounds = new Bounds(0, 0, width, height);
            _ = ((delegate* unmanaged<void*, Bounds, int>)Com.Slot(_controller, WebView2.Controller.PutBounds))(_controller, bounds);
        }
    }

    private void Fail()
    {
        Close();
        _pending = null;
        _isLoading.Set(false);
        _state.Set(WebViewState.Failed);
    }

    private void StartEnvironment(nint window)
    {
        string folder = _settings.DataFolder
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "XylemUI",
                "WebView2"
            );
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

        void* controller = hr >= 0 && composition != null ? Com.Query(composition, WebView2.Controller.Iid) : null;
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
        if (_layer != null && _site != null)
        {
            Attach(_layer, _site);
        }

        Resize(_width, _height);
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

        if (Com.Query(_controller, WebView2.Controller.Iid2) is var controller2 && controller2 != null)
        {
            Color color = _settings.Background ?? _background;
            var argb = new Argb(color.A == 0 ? (byte)0 : (byte)255, color.R, color.G, color.B);
            _ = ((delegate* unmanaged<void*, Argb, int>)Com.Slot(controller2, WebView2.Controller.PutDefaultBackgroundColor))(controller2, argb);
            Com.Release(controller2);
        }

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

    // COREWEBVIEW2_COLOR (WebView2.h line 3000): A, R, G, B, in that order.
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Argb(byte a, byte r, byte g, byte b)
    {
        public readonly byte A = a;
        public readonly byte R = r;
        public readonly byte G = g;
        public readonly byte B = b;
    }

    // The part the window places; it is internal, as the seam is (design §5.0.6, row NV1), so that the controller's API has none of it.
    private sealed class Part(WebViewController owner) : INativeView
    {
        public bool IsOpaque => owner._settings.Background is not { A: 0 };

        public void Attached(nint layer, INativeViewSite site) => owner.Attach((void*)layer, site);

        public void Resized(int width, int height) => owner.Resize(width, height);

        public void Detached() => owner.Detach();

        public void Refused() => owner.Fail();
    }
}
