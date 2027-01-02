using System.Runtime.InteropServices;

namespace XylemUI.WebView;

/// <summary>
/// The functions of the WebView2 loader (design §5.0.6, 7): the official static loader <c>WebView2LoaderStatic.lib</c>, which a
/// NativeAOT executable links, and the package's <c>WebView2Loader.dll</c> under the JIT (<c>XylemUI.WebView.targets</c>). The
/// prototypes are those of <c>build/native/include/WebView2.h</c> of Microsoft.Web.WebView2 1.0.4402.50, lines 3019 and 3020.
/// </summary>
internal static unsafe partial class WebView2Loader
{
    private const string Library = "WebView2Loader";

    /// <summary>
    /// Starts to make a WebView2 environment, which <paramref name="completed"/> is told of on the calling thread's message loop.
    /// </summary>
    /// <param name="browserFolder">The folder of a fixed runtime; <see langword="null"/> for the runtime installed in Windows.</param>
    /// <param name="userDataFolder">The folder of the profiles; <see langword="null"/> for the loader's own choice.</param>
    /// <param name="options">An <c>ICoreWebView2EnvironmentOptions</c>, or <see langword="null"/>.</param>
    /// <param name="completed">An <c>ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler</c>.</param>
    /// <returns>An HRESULT.</returns>
    [LibraryImport(Library)]
    internal static partial int CreateCoreWebView2EnvironmentWithOptions(char* browserFolder, char* userDataFolder, void* options, void* completed);

    /// <summary>
    /// Reads the version of the WebView2 runtime that an environment would use.
    /// </summary>
    /// <param name="browserFolder">The folder of a fixed runtime; <see langword="null"/> for the runtime installed in Windows.</param>
    /// <param name="version">The version, which the caller frees with <c>CoTaskMemFree</c>; <see langword="null"/> with no runtime.</param>
    /// <returns>An HRESULT.</returns>
    [LibraryImport(Library)]
    internal static partial int GetAvailableCoreWebView2BrowserVersionString(char* browserFolder, char** version);

    /// <summary>
    /// Gets the version of the WebView2 runtime installed in Windows.
    /// </summary>
    /// <returns>The version, as <c>159.0.4402.78</c>; <see langword="null"/> when no runtime is installed.</returns>
    internal static string? RuntimeVersion()
    {
        char* version = null;
        if (GetAvailableCoreWebView2BrowserVersionString(null, &version) < 0 || version == null)
        {
            return null;
        }

        try
        {
            return new string(version);
        }
        finally
        {
            Marshal.FreeCoTaskMem((nint)version);
        }
    }
}
