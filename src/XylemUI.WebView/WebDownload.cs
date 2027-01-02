using XylemUI.WebView.Native;

namespace XylemUI.WebView;

/// <summary>
/// A download the page started (<see cref="WebViewController.DownloadStarting"/>). With no answer, WebView2 shows its own download
/// panel and saves the file where it suggests (design §5.0.6, 18).
/// </summary>
public sealed unsafe class WebDownload
{
    private readonly PageAnswer _answer;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebDownload"/> class, from WebView2's arguments of the event.
    /// </summary>
    /// <param name="args">The arguments, which are kept until the answer is over.</param>
    internal WebDownload(void* args)
    {
        _answer = new PageAnswer(args);
        SuggestedPath = Com.GetString(args, WebView2.Args.DownloadResultFilePath) ?? string.Empty;
        void* operation;
        if (((delegate* unmanaged<void*, void**, int>)Com.Slot(args, WebView2.Args.DownloadOperation))(args, &operation) >= 0 && operation != null)
        {
            Uri = Com.GetString(operation, WebView2.Args.DownloadOperationUri) ?? string.Empty;
            Com.Release(operation);
        }
        else
        {
            Uri = string.Empty;
        }
    }

    /// <summary>Gets the address of the file.</summary>
    public string Uri { get; }

    /// <summary>Gets the path WebView2 would save the file at.</summary>
    public string SuggestedPath { get; }

    /// <summary>Gets the answer, which the controller tells when its handlers returned.</summary>
    internal PageAnswer Answer => _answer;

    /// <summary>Stops the download before it starts.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    [UiThreadOnly]
    public void Cancel() => Com.Check(Com.PutBool(_answer.Args, WebView2.Args.DownloadPutCancel, true), "put_Cancel");

    /// <summary>Saves the file at another path, as one the user picked in a dialog of the app.</summary>
    /// <param name="path">The full path of the file.</param>
    /// <exception cref="ArgumentException">The path is empty or not a full path.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    [UiThreadOnly]
    public void SaveTo(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("A download is saved at a full path.", nameof(path));
        }

        Com.Check(Com.PutString(_answer.Args, WebView2.Args.DownloadPutResultFilePath, path), "put_ResultFilePath");
    }

    /// <summary>Hides WebView2's download panel for this download; the app shows its progress, if it wants.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    [UiThreadOnly]
    public void HideUi() => Com.Check(Com.PutBool(_answer.Args, WebView2.Args.DownloadPutHandled, true), "put_Handled");

    /// <summary>
    /// Makes the download wait for the app's answer, as when the app asks the user for a path in a dialog of its own (design §5.0.6,
    /// 24). The other methods then work until the wait is completed.
    /// </summary>
    /// <returns>The wait, which the app completes.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the answer is over.</exception>
    [UiThreadOnly]
    public WebDeferral GetDeferral() => _answer.Defer(WebView2.Args.DownloadGetDeferral);
}
