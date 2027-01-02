namespace XylemUI.WebView;

/// <summary>
/// Which process of the browser failed (<see cref="WebProcessFailure.Kind"/>): the values of WebView2's
/// <c>COREWEBVIEW2_PROCESS_FAILED_KIND</c> (<c>WebView2.h</c> 1.0.4402.50, line 2824), one for one (design §5.0.6, "導いた").
/// </summary>
public enum WebProcessFailureKind
{
    /// <summary>The browser's main process exited: the controller is <see cref="WebViewState.Failed"/>.</summary>
    BrowserProcessExited,

    /// <summary>The process that drew the page exited; WebView2 shows its error page, and <see cref="WebViewController.Reload"/> loads it again.</summary>
    RenderProcessExited,

    /// <summary>The process that draws the page stopped answering.</summary>
    RenderProcessUnresponsive,

    /// <summary>The process of a frame inside the page exited.</summary>
    FrameRenderProcessExited,

    /// <summary>A helper process, such as the one of sound, exited; the browser starts it again.</summary>
    UtilityProcessExited,

    /// <summary>The sandbox's helper process exited.</summary>
    SandboxHelperProcessExited,

    /// <summary>The GPU's process exited; the browser starts it again.</summary>
    GpuProcessExited,

    /// <summary>A plugin's process exited.</summary>
    PpapiPluginProcessExited,

    /// <summary>A plugin broker's process exited.</summary>
    PpapiBrokerProcessExited,

    /// <summary>Another process exited.</summary>
    UnknownProcessExited,
}
