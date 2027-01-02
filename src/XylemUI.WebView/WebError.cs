namespace XylemUI.WebView;

/// <summary>
/// Why a page did not load (<see cref="WebNavigationCompleted.Error"/>): the values of WebView2's <c>COREWEBVIEW2_WEB_ERROR_STATUS</c>
/// (<c>WebView2.h</c> 1.0.4402.50, line 2944), one for one (design §5.0.6, "導いた").
/// </summary>
public enum WebError
{
    /// <summary>No reason is known, and for a page that loaded.</summary>
    Unknown,

    /// <summary>The certificate's name is not the server's.</summary>
    CertificateCommonNameIsIncorrect,

    /// <summary>The certificate expired.</summary>
    CertificateExpired,

    /// <summary>The client's certificate has errors.</summary>
    ClientCertificateContainsErrors,

    /// <summary>The certificate was revoked.</summary>
    CertificateRevoked,

    /// <summary>The certificate is not valid.</summary>
    CertificateIsInvalid,

    /// <summary>The server could not be reached.</summary>
    ServerUnreachable,

    /// <summary>The connection took too long.</summary>
    Timeout,

    /// <summary>The server's answer was not valid HTTP.</summary>
    ErrorHttpInvalidServerResponse,

    /// <summary>The connection was stopped.</summary>
    ConnectionAborted,

    /// <summary>The connection was reset.</summary>
    ConnectionReset,

    /// <summary>The network is not connected.</summary>
    Disconnected,

    /// <summary>No connection could be made.</summary>
    CannotConnect,

    /// <summary>The server's name could not be found.</summary>
    HostNameNotResolved,

    /// <summary>The load was canceled, as by <see cref="WebViewController.Stop"/>.</summary>
    OperationCanceled,

    /// <summary>A redirect failed.</summary>
    RedirectFailed,

    /// <summary>An error the browser did not expect.</summary>
    UnexpectedError,

    /// <summary>The server asks for credentials.</summary>
    ValidAuthenticationCredentialsRequired,

    /// <summary>The proxy asks for credentials.</summary>
    ValidProxyAuthenticationRequired,
}
