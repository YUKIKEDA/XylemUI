using XylemUI.WebView.Native;

namespace XylemUI.WebView;

/// <summary>
/// The arguments of an event that WebView2 keeps only while the handler runs (design §5.0.6, "導いた"): the calls that answer the
/// page work while the app's handlers run, and after them only while a <see cref="WebDeferral"/> of them waits.
/// </summary>
internal sealed unsafe class PageAnswer
{
    private void* _args;
    private int _waits;
    private bool _returned;

    /// <summary>
    /// Initializes a new instance of the <see cref="PageAnswer"/> class, which keeps a reference of the arguments.
    /// </summary>
    /// <param name="args">WebView2's arguments.</param>
    public PageAnswer(void* args)
    {
        _args = args;
        Com.AddRef(args);
    }

    /// <summary>Gets WebView2's arguments, for a call that answers the page.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the handlers returned and no deferral waits.</exception>
    public void* Args
    {
        get
        {
            UiThread.VerifyAccess();
            return _args != null
                ? _args
                : throw new InvalidOperationException("The page is answered while the handler runs, or while a deferral of it waits; both are over.");
        }
    }

    /// <summary>Starts a wait of the app (design §5.0.6, 24).</summary>
    /// <param name="slot">The slot of the arguments' <c>GetDeferral</c>.</param>
    /// <returns>The wait.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    public WebDeferral Defer(int slot)
    {
        void* args = Args;
        void* deferral;
        Com.Check(((delegate* unmanaged<void*, void**, int>)Com.Slot(args, slot))(args, &deferral), "GetDeferral");
        _waits++;
        return new WebDeferral(deferral, Ended);
    }

    /// <summary>Tells the answer that the handlers returned: WebView2's arguments go, unless a wait holds them.</summary>
    public void HandlersReturned()
    {
        _returned = true;
        LetGoWhenDone();
    }

    private void Ended()
    {
        _waits--;
        LetGoWhenDone();
    }

    private void LetGoWhenDone()
    {
        if (_returned && _waits == 0 && _args != null)
        {
            Com.Release(_args);
            _args = null;
        }
    }
}
