using XylemUI.WebView.Native;

namespace XylemUI.WebView;

/// <summary>
/// A page that asks to use the camera, the microphone, the position, or another permission (<see cref="WebViewController.PermissionRequested"/>).
/// With no answer, WebView2 asks the user in its own prompt (design §5.0.6, 17).
/// </summary>
public sealed unsafe class WebPermissionRequest
{
    private const int Allowed = 1;
    private const int Denied = 2;

    private readonly PageAnswer _answer;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebPermissionRequest"/> class, from WebView2's arguments of the event.
    /// </summary>
    /// <param name="args">The arguments, which are kept until the answer is over.</param>
    internal WebPermissionRequest(void* args)
    {
        _answer = new PageAnswer(args);
        Kind = (WebPermissionKind)Com.GetInt(args, WebView2.Args.PermissionKind);
        Origin = Com.GetString(args, WebView2.Args.PermissionUri) ?? string.Empty;
    }

    /// <summary>Gets what the page asks to use.</summary>
    public WebPermissionKind Kind { get; }

    /// <summary>Gets the address of the page that asks.</summary>
    public string Origin { get; }

    /// <summary>Gets the answer, which the controller tells when its handlers returned.</summary>
    internal PageAnswer Answer => _answer;

    /// <summary>Lets the page use it, without WebView2's prompt.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    [UiThreadOnly]
    public void Allow() => Com.Check(Com.PutInt(_answer.Args, WebView2.Args.PermissionPutState, Allowed), "put_State");

    /// <summary>Refuses it, without WebView2's prompt.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    [UiThreadOnly]
    public void Deny() => Com.Check(Com.PutInt(_answer.Args, WebView2.Args.PermissionPutState, Denied), "put_State");

    /// <summary>
    /// Makes the page wait for the app's answer, as when the app asks the user in a dialog of its own (design §5.0.6, 24).
    /// <see cref="Allow"/> and <see cref="Deny"/> then work until the wait is completed.
    /// </summary>
    /// <returns>The wait, which the app completes.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    [UiThreadOnly]
    public WebDeferral GetDeferral() => _answer.Defer(WebView2.Args.PermissionGetDeferral);
}
