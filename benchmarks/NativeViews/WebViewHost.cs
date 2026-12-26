namespace NativeViews;

/// <summary>
/// A window on DirectComposition with a gray frame and a WebView2 in visual hosting above it, placed as the WebView2
/// sample places it (WebView2Samples@e0f1def5 SampleApps/WebView2APISample/ViewComponent.cpp lines 586–596: put_Bounds
/// in the window's client, and the offset on the visual the WebView's root visual target is in). Parts webview, keys
/// and uia share it.
/// </summary>
internal sealed unsafe class WebViewHost : IDisposable
{
    public const int Width = 640;
    public const int Height = 400;
    public const int ViewLeft = 160;
    public const int ViewTop = 100;
    public const int ViewRight = 480;
    public const int ViewBottom = 300;

    private readonly TerraFX.Interop.DirectX.IDCompositionVisual3* _baseVisual;

    public WebViewHost(string title, string loader, string html)
    {
        WebView2.Load(loader);
        Report.Line("webview_runtime", ("version", WebView2.RuntimeVersion(loader)));
        Gpu = new Gpu();
        Window = new Window(title, Width, Height, noRedirectionBitmap: true);
        Window.Show();
        Composition = new Composition(Window.Handle);
        _baseVisual = Composition.NewVisual();
        BaseChain = SwapChain.ForComposition(Gpu, Width, Height);
        Composition.SetContent(_baseVisual, BaseChain);
        Composition.Add(Composition.Root, _baseVisual);
        Marker.Draw(BaseChain, 0);
        _ = BaseChain.Present();

        // The visual the decisions act on (clip, transform, opacity), and in it the WebView's root visual target.
        Container = Composition.NewVisual();
        Target = Composition.NewVisual();
        Composition.Add(Composition.Root, Container);
        Composition.Add(Container, Target);
        Composition.SetOffset(Container, ViewLeft, ViewTop);
        Composition.Commit();

        string folder = Path.Combine(Path.GetTempPath(), "XylemUI.NV0.WebView2");
        View = WebView2.Create(Window, folder);
        View.SetBounds(ViewLeft, ViewTop, ViewRight, ViewBottom);
        View.SetRootVisualTarget(Target);
        View.SetVisible(true);
        Composition.Commit();
        Report.Line("webview_navigated", ("done", View.Navigate(html, TimeSpan.FromSeconds(10))));
        // Let the first frames of the page reach the compositor.
        Window.PumpFor(TimeSpan.FromMilliseconds(500));
    }

    public Gpu Gpu { get; }

    public Window Window { get; }

    public Composition Composition { get; }

    public SwapChain BaseChain { get; }

    public TerraFX.Interop.DirectX.IDCompositionVisual3* Container { get; }

    public TerraFX.Interop.DirectX.IDCompositionVisual3* Target { get; }

    public WebView2.View View { get; }

    public void Dispose()
    {
        View.SetRootVisualTarget(null);
        View.Dispose();
        Composition.Remove(Container, Target);
        Composition.Remove(Composition.Root, Container);
        Composition.Remove(Composition.Root, _baseVisual);
        Composition.Commit();
        _ = Target->Release();
        _ = Container->Release();
        _ = _baseVisual->Release();
        BaseChain.Dispose();
        Composition.Dispose();
        Window.Dispose();
        Gpu.Dispose();
    }
}
