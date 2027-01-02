using XylemUI.WebView.Native;

namespace XylemUI.WebView;

/// <summary>
/// A wait for the app's answer to a page (design §5.0.6, 24): from <see cref="WebPermissionRequest.GetDeferral"/> or
/// <see cref="WebDownload.GetDeferral"/>. While it is not completed, the app may answer after its handler returned, as when it asked
/// the user in a dialog of its own; the page waits. <see cref="Complete"/> or <see cref="Dispose"/> ends the wait, and the answer
/// given by then goes to the page, or WebView2's own behavior when none was.
/// </summary>
public sealed unsafe class WebDeferral : IDisposable
{
    private readonly Action _ended;
    private void* _deferral;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebDeferral"/> class.
    /// </summary>
    /// <param name="deferral">WebView2's <c>ICoreWebView2Deferral</c>, whose reference the wait takes over.</param>
    /// <param name="ended">Tells the arguments that the wait ended.</param>
    internal WebDeferral(void* deferral, Action ended)
    {
        _deferral = deferral;
        _ended = ended;
    }

    /// <summary>
    /// Ends the wait. A second call does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Complete()
    {
        UiThread.VerifyAccess();
        if (_deferral == null)
        {
            return;
        }

        void* deferral = _deferral;
        _deferral = null;
        _ = Com.Call(deferral, WebView2.Args.DeferralComplete);
        Com.Release(deferral);
        _ended();
    }

    /// <summary>
    /// Ends the wait, as <see cref="Complete"/> does.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Dispose() => Complete();
}
