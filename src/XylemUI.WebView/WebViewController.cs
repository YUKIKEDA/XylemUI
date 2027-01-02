using XylemUI.WebView.Native;

namespace XylemUI.WebView;

/// <summary>
/// A browser that shows web pages, which an element of <see cref="Web.WebView"/> places in a window (design §5.0.6, 21): on Windows, a
/// WebView2 in visual hosting. The app keeps the controller, loads pages, runs scripts, and exchanges messages with them; the element
/// only shows it, and can be made again without losing the page.
/// </summary>
/// <remarks>
/// <para>
/// Every member is for the UI thread (§2.12). The browser starts the first time an element shows the controller, as WebView2 needs
/// the window: <see cref="State"/> is <see cref="WebViewState.Starting"/> until then and until the browser is ready. A page given to
/// <see cref="Navigate"/> or <see cref="NavigateToString"/> before that loads when it is ready; the other methods that need a page
/// throw before it.
/// </para>
/// <para>
/// Show a controller in one element at a time: the page shows in one, and an update that ends with two elements sends an
/// <see cref="InvalidOperationException"/> to <see cref="ErrorReporting"/>. A move to another element in one update, or in a
/// <see cref="MovableContent"/>, is not two. The app disposes the controller when it no longer needs the page: that closes the
/// browser of this controller. An element that leaves the tree does not.
/// </para>
/// </remarks>
public sealed unsafe partial class WebViewController : IDisposable
{
    private readonly WebViewSettings _settings;
    private readonly Signal<WebViewState> _state;
    private readonly Signal<string?> _runtimeVersion;
    private readonly Signal<Uri?> _source = Signal.Create<Uri?>(null);
    private readonly Signal<string> _title = Signal.Create(string.Empty);
    private readonly Signal<bool> _isLoading = Signal.Create(false);
    private readonly Signal<bool> _canGoBack = Signal.Create(false);
    private readonly Signal<bool> _canGoForward = Signal.Create(false);
    private readonly Part _part;
    private readonly List<object> _places = [];
    private Action? _pending;
    private bool _checking;
    private void* _environment;
    private void* _composition;
    private void* _controller;
    private void* _webView;
    private bool _started;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebViewController"/> class.
    /// </summary>
    /// <param name="settings">How the browser starts; the defaults when <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public WebViewController(WebViewSettings? settings = null)
        : this(settings, OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000), WebView2Loader.RuntimeVersion) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WebViewController"/> class, with the OS's support and the runtime's version
    /// given, for the tests of the states the browser is never started in.
    /// </summary>
    /// <param name="settings">How the browser starts; the defaults when <see langword="null"/>.</param>
    /// <param name="supported">Whether the OS has a web view XylemUI shows.</param>
    /// <param name="runtime">Reads the runtime's version; <see langword="null"/> when none is installed.</param>
    [UiThreadOnly]
    internal WebViewController(WebViewSettings? settings, bool supported, Func<string?> runtime)
    {
        UiThread.VerifyAccess();
        _settings = settings ?? new WebViewSettings();
        string? version = supported ? runtime() : null;
        _runtimeVersion = Signal.Create(version);
        _state = Signal.Create(
            !supported ? WebViewState.Unsupported
            : version is null ? WebViewState.NoRuntime
            : WebViewState.Starting
        );
        _part = new Part(this);
        ZoomFactor = Signal.Create(1.0);
    }

    /// <summary>Occurs when a page starts to load; the app may stop it (<see cref="WebNavigationStarting.Cancel"/>).</summary>
    public event Action<WebNavigationStarting>? NavigationStarting;

    /// <summary>Occurs when a load ended, with the page or with WebView2's error page (design §5.0.6, 22).</summary>
    public event Action<WebNavigationCompleted>? NavigationCompleted;

    /// <summary>Occurs when a page sent a message with <c>window.chrome.webview.postMessage</c>.</summary>
    public event Action<WebMessage>? MessageReceived;

    /// <summary>Occurs when a page asked for a new window, which is not opened (design §5.0.6, 13).</summary>
    public event Action<WebNewWindowRequest>? NewWindowRequested;

    /// <summary>Occurs when a page asks for a permission; with no answer, WebView2 asks the user (design §5.0.6, 17).</summary>
    public event Action<WebPermissionRequest>? PermissionRequested;

    /// <summary>Occurs when a page starts a download; with no answer, WebView2 shows its download panel (design §5.0.6, 18).</summary>
    public event Action<WebDownload>? DownloadStarting;

    /// <summary>Occurs when a process of the browser failed.</summary>
    public event Action<WebProcessFailure>? ProcessFailed;

    /// <summary>Gets where the controller is.</summary>
    public IReadOnlySignal<WebViewState> State => _state;

    /// <summary>Gets the version of the WebView2 runtime, as <c>159.0.4402.78</c>; <see langword="null"/> when none is installed.</summary>
    public IReadOnlySignal<string?> RuntimeVersion => _runtimeVersion;

    /// <summary>Gets the address of the page; <see langword="null"/> before the first.</summary>
    public IReadOnlySignal<Uri?> Source => _source;

    /// <summary>Gets the title of the page; empty before the first.</summary>
    public IReadOnlySignal<string> Title => _title;

    /// <summary>Gets a value indicating whether a page is loading.</summary>
    public IReadOnlySignal<bool> IsLoading => _isLoading;

    /// <summary>Gets a value indicating whether <see cref="GoBack"/> has a page to go to.</summary>
    public IReadOnlySignal<bool> CanGoBack => _canGoBack;

    /// <summary>Gets a value indicating whether <see cref="GoForward"/> has a page to go to.</summary>
    public IReadOnlySignal<bool> CanGoForward => _canGoForward;

    /// <summary>
    /// Gets the zoom of the page, 1 for 100 %: the app sets it, and it follows the user's Ctrl+wheel (design §5.0.6, 23).
    /// </summary>
    public Signal<double> ZoomFactor { get; }

    /// <summary>Gets the part the element places in the window (the seam of row NV1).</summary>
    internal INativeView View => _part;

    /// <summary>Gets the number of the elements that show the controller now, for the tests of decision 31 (design §5.0.6).</summary>
    internal int Places => _places.Count;

    /// <summary>
    /// Tells the controller that an element shows it (design §5.0.6, 31). The browser has one visual, so one element draws it: the
    /// first of those still in the tree. When the update that placed an element ends with two in the tree, an
    /// <see cref="InvalidOperationException"/> goes to <see cref="ErrorReporting"/> and the second stays empty. A move in one update,
    /// the new element made before the old one is removed, ends with one and reports nothing.
    /// </summary>
    /// <param name="place">The element's own object, which it gives back to <see cref="Unplace"/>.</param>
    internal void Place(object place)
    {
        _places.Add(place);
        if (_places.Count > 1 && !_checking)
        {
            _checking = true;
            ReactiveRuntime.WhenSettled(CheckPlaces);
        }
    }

    /// <summary>Tells the controller that an element that showed it left the tree.</summary>
    /// <param name="place">The object the element gave to <see cref="Place"/>.</param>
    internal void Unplace(object place) => _places.Remove(place);

    /// <summary>Gets a value indicating whether the given element draws the browser.</summary>
    /// <param name="place">The element's object.</param>
    /// <returns><see langword="true"/> for the first element in the tree that shows the controller.</returns>
    internal bool IsShownBy(object place) => _places.Count > 0 && ReferenceEquals(_places[0], place);

    private void CheckPlaces()
    {
        _checking = false;
        if (_places.Count > 1)
        {
            ErrorReporting.Report(
                new InvalidOperationException(
                    $"A WebViewController is shown in {_places.Count} elements; its page shows in one, so the others stay empty. Give each place a controller of its own, or move the element (MovableContent) to show the page elsewhere."
                ),
                ExceptionSource.Build,
                nameof(WebViewController)
            );
        }
    }

    /// <summary>
    /// Loads a page.
    /// </summary>
    /// <param name="uri">The page's address, absolute.</param>
    /// <exception cref="ArgumentException">The address is relative.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void Navigate(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri)
        {
            throw new ArgumentException("A page is loaded from an absolute address.", nameof(uri));
        }

        string text = uri.AbsoluteUri;
        WhenReady(() => Com.Check(Com.PutString(_webView, WebView2.WebView.Navigate, text), "Navigate"));
    }

    /// <summary>
    /// Shows a page made of the given HTML, whose address is <c>about:blank</c>.
    /// </summary>
    /// <param name="html">The page's HTML, at most 2 MB, as WebView2 takes.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void NavigateToString(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        WhenReady(() => Com.Check(Com.PutString(_webView, WebView2.WebView.NavigateToString, html), "NavigateToString"));
    }

    /// <summary>Loads the page again.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the browser is not ready.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void Reload() => Com.Check(Com.Call(Ready(), WebView2.WebView.Reload), "Reload");

    /// <summary>Stops loading the page.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the browser is not ready.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void Stop() => Com.Check(Com.Call(Ready(), WebView2.WebView.Stop), "Stop");

    /// <summary>Goes to the page before this one; nothing when there is none.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the browser is not ready.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void GoBack() => Com.Check(Com.Call(Ready(), WebView2.WebView.GoBack), "GoBack");

    /// <summary>Goes to the page after this one; nothing when there is none.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the browser is not ready.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void GoForward() => Com.Check(Com.Call(Ready(), WebView2.WebView.GoForward), "GoForward");

    /// <summary>
    /// Runs a script in the page.
    /// </summary>
    /// <param name="script">The script.</param>
    /// <returns>A task that completes on the UI thread with the script's result as JSON, <c>null</c> for none.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the browser is not ready.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public Task<string> ExecuteScriptAsync(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        void* webView = Ready();
        var done = new TaskCompletionSource<string>();
        void* handler = ComHandler.Create(WebView2.Handlers.ExecuteScriptCompleted, (hr, json) =>
        {
            if ((int)hr < 0)
            {
                done.SetException(Com.Failure((int)hr, "ExecuteScript"));
            }
            else
            {
                done.SetResult(json == 0 ? "null" : new string((char*)json));
            }
        });
        Start(webView, WebView2.WebView.ExecuteScript, script, handler, "ExecuteScript");
        return done.Task;
    }

    /// <summary>
    /// Runs a script at the start of every page loaded after this call, before the page's own scripts.
    /// </summary>
    /// <param name="script">The script.</param>
    /// <returns>A task that completes on the UI thread with the script's handle, which removes it.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the browser is not ready.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public Task<WebScript> AddScriptOnEveryPageAsync(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        void* webView = Ready();
        var done = new TaskCompletionSource<WebScript>();
        void* handler = ComHandler.Create(WebView2.Handlers.AddScriptCompleted, (hr, id) =>
        {
            if ((int)hr < 0)
            {
                done.SetException(Com.Failure((int)hr, "AddScriptToExecuteOnDocumentCreated"));
            }
            else
            {
                done.SetResult(new WebScript(this, new string((char*)id)));
            }
        });
        Start(webView, WebView2.WebView.AddScriptToExecuteOnDocumentCreated, script, handler, "AddScriptToExecuteOnDocumentCreated");
        return done.Task;
    }

    /// <summary>
    /// Sends the page a string, which its <c>window.chrome.webview</c> gets as the <c>data</c> of a <c>message</c> event.
    /// </summary>
    /// <param name="text">The string.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the browser is not ready.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void PostMessage(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Com.Check(Com.PutString(Ready(), WebView2.WebView.PostWebMessageAsString, text), "PostWebMessageAsString");
    }

    /// <summary>
    /// Sends the page a value of JSON, which its <c>window.chrome.webview</c> gets parsed as the <c>data</c> of a <c>message</c> event.
    /// </summary>
    /// <param name="json">The JSON.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, the browser is not ready, or WebView2 refused the JSON.</exception>
    /// <exception cref="ObjectDisposedException">The controller was disposed.</exception>
    [UiThreadOnly]
    public void PostMessageJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        Com.Check(Com.PutString(Ready(), WebView2.WebView.PostWebMessageAsJson, json), "PostWebMessageAsJson");
    }

    /// <summary>
    /// Closes the browser of this controller and lets go of it. A second call does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pending = null;
        StopSettling();
        _settle?.Dispose();
        Close();
    }

    /// <summary>Stops running a script of <see cref="AddScriptOnEveryPageAsync"/>.</summary>
    /// <param name="id">WebView2's identifier of the script.</param>
    internal void RemoveScript(string id)
    {
        if (!_disposed && _webView != null)
        {
            _ = Com.PutString(_webView, WebView2.WebView.RemoveScriptToExecuteOnDocumentCreated, id);
        }
    }

    private static void Start(void* self, int slot, string text, void* handler, string what)
    {
        int hr;
        fixed (char* value = text)
        {
            hr = ((delegate* unmanaged<void*, char*, void*, int>)Com.Slot(self, slot))(self, value, handler);
        }

        Com.Release(handler);
        Com.Check(hr, what);
    }

    private void* Ready()
    {
        UiThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _webView != null ? _webView : throw new InvalidOperationException($"The browser is not ready; its state is {_state.Peek()}.");
    }

    private void WhenReady(Action load)
    {
        UiThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_webView != null)
        {
            load();
        }
        else
        {
            // Only the last page asked for loads, as the browser would show only it.
            _pending = load;
        }
    }

    private void Close()
    {
        if (_controller != null)
        {
            // Before the window goes (design §5.0.6, decision 12's "閉じる順").
            _ = Com.Call(_controller, WebView2.Controller.Close);
        }

        Com.Release(_webView);
        Com.Release(_controller);
        Com.Release(_composition);
        Com.Release(_environment);
        _webView = _controller = _composition = _environment = null;
        _placement = null;
    }
}
