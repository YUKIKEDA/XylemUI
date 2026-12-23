using XylemUI.Text;

namespace XylemUI.Testing;

/// <summary>
/// The window tier of a headless app (design §6.0, "Headless"): the headless parts gathered into the window the window core
/// connects to, as Avalonia and GPUI give their tests half a window. It shows and is active from the start, is not maximized, has
/// the title bar of its options, and draws text with the defaults; the app changes the first three through the core
/// (<see cref="HeadlessApp.SetVisible"/>, <see cref="HeadlessApp.SetActive"/>, <see cref="HeadlessApp.SetMaximized"/>), as an
/// OS's notices would. It counts the operations it is asked for (design §6.0.2, "ヘッドレス"). The loop stays headless: no
/// <see cref="IPlatformApp"/>.
/// </summary>
/// <param name="target">What the frames draw on.</param>
/// <param name="scheduler">The frame scheduler that <see cref="HeadlessApp.PumpAndSettle"/> runs.</param>
/// <param name="pointer">The capture, the cursor, and the drags handed to the OS.</param>
/// <param name="ime">The OS's input method.</param>
/// <param name="fileDialogs">The recorder of the file dialogs the app opens.</param>
/// <param name="options">The options whose size and scale the window has.</param>
internal sealed class HeadlessWindow(
    HeadlessTarget target,
    HeadlessScheduler scheduler,
    HeadlessPlatform pointer,
    HeadlessIme ime,
    HeadlessFileDialogs fileDialogs,
    HeadlessOptions options
) : IPlatformWindow
{
    /// <inheritdoc/>
    public IFileDialogHost FileDialogs => fileDialogs;

    /// <inheritdoc/>
    public (int Width, int Height) ClientSize =>
        ((int)MathF.Ceiling(options.Width * options.Scale), (int)MathF.Ceiling(options.Height * options.Scale));

    /// <inheritdoc/>
    public float ScaleFactor => options.Scale;

    /// <inheritdoc/>
    public bool IsShowing => true;

    /// <inheritdoc/>
    public bool IsActive => true;

    /// <inheritdoc/>
    /// <remarks>
    /// The title is the one a desktop window has by default (<c>WindowOptions.Title</c>).
    /// </remarks>
    public string Title => "XylemUI";

    /// <inheritdoc/>
    /// <remarks>
    /// The one of the options (<see cref="HeadlessOptions.TitleBar"/>).
    /// </remarks>
    public TitleBarKind TitleBar => options.TitleBar;

    /// <inheritdoc/>
    /// <remarks>
    /// Always <see langword="false"/>: a headless window draws no Mica, whatever <see cref="HeadlessOptions.Backdrop"/> is (design
    /// §6.0.2, "ヘッドレス").
    /// </remarks>
    public bool UsesMica => false;

    /// <inheritdoc/>
    public bool IsMaximized { get; private set; }

    /// <summary>
    /// Gets or sets what receives whether the window is maximized, when <see cref="ToggleMaximize"/> or
    /// <see cref="SetMaximized"/> changes it: the window core's <see cref="WindowCore.SetMaximized"/>, set by the app.
    /// </summary>
    public Action<bool>? MaximizedChanged { get; set; }

    /// <summary>
    /// Gets the number of times <see cref="Minimize"/> was called.
    /// </summary>
    public int MinimizeRequests { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="ToggleMaximize"/> was called.
    /// </summary>
    public int ToggleMaximizeRequests { get; private set; }

    /// <summary>
    /// Gets the number of times <see cref="RequestClose"/> was called.
    /// </summary>
    public int CloseRequests { get; private set; }

    /// <inheritdoc/>
    public TextRenderingParameters TextRendering => TextRenderingParameters.Default;

    /// <inheritdoc/>
    public IRenderTarget Target => target;

    /// <inheritdoc/>
    public IFrameScheduler FrameScheduler => scheduler;

    /// <inheritdoc/>
    public IPointerPlatform Pointer => pointer;

    /// <inheritdoc/>
    public ITextInputPlatform? TextInput => ime;

    /// <summary>
    /// Gets the value the window core gave <see cref="SetDarkTitleBar"/> last; <see langword="null"/> before the first.
    /// </summary>
    public bool? DarkTitleBar { get; private set; }

    /// <inheritdoc/>
    /// <remarks>
    /// No OS sends notices: the tests call the core's input and frames through the app.
    /// </remarks>
    public void Attach() { }

    /// <inheritdoc/>
    /// <remarks>
    /// The app makes its accessibility tree when a test first asks for it (<see cref="HeadlessApp.FindByRole"/>).
    /// </remarks>
    public void RootMounted() { }

    /// <inheritdoc/>
    /// <remarks>
    /// Nothing: a headless window shows from the start (<see cref="IsShowing"/>), and the app does not open it through
    /// <c>XylemApp.OpenWindow</c>, which calls this.
    /// </remarks>
    public void Show() { }

    /// <inheritdoc/>
    /// <remarks>
    /// It counts the request (<see cref="CloseRequests"/>): a headless window closes when the app is disposed.
    /// </remarks>
    public void RequestClose() => CloseRequests++;

    /// <inheritdoc/>
    /// <remarks>
    /// It counts the request (<see cref="MinimizeRequests"/>): a headless window does not minimize.
    /// </remarks>
    public void Minimize() => MinimizeRequests++;

    /// <inheritdoc/>
    /// <remarks>
    /// It counts the request (<see cref="ToggleMaximizeRequests"/>) and changes the state at once, as the OS does when it handles
    /// the request.
    /// </remarks>
    public void ToggleMaximize()
    {
        ToggleMaximizeRequests++;
        SetMaximized(!IsMaximized);
    }

    /// <summary>
    /// Maximizes or restores the window, as the OS does, and tells <see cref="MaximizedChanged"/> when the state changed.
    /// </summary>
    /// <param name="maximized">Whether the window is maximized.</param>
    public void SetMaximized(bool maximized)
    {
        if (IsMaximized != maximized)
        {
            IsMaximized = maximized;
            MaximizedChanged?.Invoke(maximized);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The headless window keeps the value, which <see cref="HeadlessApp.DarkTitleBar"/> shows.
    /// </remarks>
    public void SetDarkTitleBar(bool dark) => DarkTitleBar = dark;

    /// <inheritdoc/>
    /// <remarks>
    /// Nothing: the app owns the renderer behind the target, and disposes it after the core.
    /// </remarks>
    public void Dispose() { }
}
