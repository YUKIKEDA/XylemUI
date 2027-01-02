using XylemUI.WebView.Native;

namespace XylemUI.WebView;

/// <summary>
/// A page that starts to load (<see cref="WebViewController.NavigationStarting"/>), which the app may stop.
/// </summary>
public sealed unsafe class WebNavigationStarting
{
    private readonly PageAnswer _answer;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebNavigationStarting"/> class, from WebView2's arguments of the event.
    /// </summary>
    /// <param name="args">The arguments, which are kept until the answer is over.</param>
    internal WebNavigationStarting(void* args)
    {
        _answer = new PageAnswer(args);
        Uri = Com.GetString(args, WebView2.Args.NavigationStartingUri) ?? string.Empty;
        IsUserInitiated = Com.GetBool(args, WebView2.Args.NavigationStartingIsUserInitiated);
    }

    /// <summary>Gets the address of the page, as the browser has it.</summary>
    public string Uri { get; }

    /// <summary>Gets a value indicating whether the user started the load, as with a click on a link, rather than a script.</summary>
    public bool IsUserInitiated { get; }

    /// <summary>Gets the answer, which the controller tells when its handlers returned.</summary>
    internal PageAnswer Answer => _answer;

    /// <summary>
    /// Stops the load: the page stays as it was, and <see cref="WebViewController.NavigationCompleted"/> tells of a canceled load.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the handlers returned.</exception>
    [UiThreadOnly]
    public void Cancel() => Com.Check(Com.PutBool(_answer.Args, WebView2.Args.NavigationStartingPutCancel, true), "put_Cancel");
}
