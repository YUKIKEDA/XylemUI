using XylemUI.WebView.Native;

namespace XylemUI.WebView;

/// <summary>
/// A script that runs at the start of every page (<see cref="WebViewController.AddScriptOnEveryPageAsync"/>).
/// </summary>
public sealed unsafe class WebScript
{
    private readonly WebViewController _owner;
    private string? _id;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebScript"/> class.
    /// </summary>
    /// <param name="owner">The controller that added the script.</param>
    /// <param name="id">WebView2's identifier of the script.</param>
    internal WebScript(WebViewController owner, string id)
    {
        _owner = owner;
        _id = id;
    }

    /// <summary>
    /// Stops running the script on the pages loaded after this call. A second call does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Remove()
    {
        UiThread.VerifyAccess();
        if (_id is { } id)
        {
            _id = null;
            _owner.RemoveScript(id);
        }
    }
}
