using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The one Direct3D device of a process and its renderers, and the one place that finds the device lost and makes it again (design
/// §5.0.2, "デバイスの喪失からの復帰"; §6.0.1, "デバイス、アトラス、資源"). A renderer that finds the loss in a call, or the host's loop
/// when the driver sets <see cref="LossEvent"/>, tells it; it then has every renderer let go of the device, makes the device's
/// shared objects again once, and has each renderer make its own on them.
/// </summary>
/// <remarks>
/// <para>
/// The tries: the first 0.35 s after the loss, then every 0.1 s, five in all on the kind of device lost; five that fail on the
/// hardware go on with five on WARP, and five that fail on WARP end (<see cref="Ended"/>). The waits run on a timer of
/// <see cref="TimeProvider"/> that posts to the UI thread, so the input and the effects go on meanwhile. A loss whose
/// <c>GetDeviceRemovedReason</c> is <c>DRIVER_INTERNAL_ERROR</c> or <c>DEVICE_HUNG</c> within 10 s of the one before is counted, and
/// more than five of them leave the process on WARP; on WARP every loss within 10 s of the one before is counted, and more than five
/// end (WinUI's <c>CanContinueOnInternalDriverError</c>).
/// </para>
/// <para>
/// It belongs to the UI thread. The host disposes it after the renderers.
/// </para>
/// </remarks>
internal sealed unsafe class D3D11SharedDevice : IDisposable
{
    /// <summary>The tries on one kind of device.</summary>
    public const int Tries = 5;

    /// <summary>The losses in a run, each within <see cref="RunWindow"/> of the one before, that are allowed.</summary>
    public const int RunLimit = 5;

    /// <summary>The wait from a loss to the first try.</summary>
    public static readonly TimeSpan FirstWait = TimeSpan.FromMilliseconds(350);

    /// <summary>The wait between two tries.</summary>
    public static readonly TimeSpan Between = TimeSpan.FromMilliseconds(100);

    /// <summary>The longest time between two losses of a run.</summary>
    public static readonly TimeSpan RunWindow = TimeSpan.FromSeconds(10);

    private readonly List<D3D11Renderer> _renderers = [];
    private readonly bool _useWarp;
    private readonly bool _featureLevel10;
    private readonly TimeProvider _time;
    private readonly Action<SendOrPostCallback, object?>? _post;
    private D3D11DeviceResources? _resources;
    private ITimer? _timer;
    private ITimer? _surfaceTimer;
    private int _surfaceRun;
    private long _lastSurfaceLoss = long.MinValue;
    private bool _recovering;
    private bool _tryWarp;
    private int _tries;
    private int _hungRun;
    private long _lastHung = long.MinValue;
    private int _warpRun;
    private long _lastWarpLoss = long.MinValue;
    private long _lostAt;
    private bool _ended;
    private bool _disposed;
    private IDXGIFactory7* _adapters;
    private HANDLE _adaptersEvent;
    private uint _adaptersCookie;

    /// <summary>
    /// Initializes a new instance of the <see cref="D3D11SharedDevice"/> class; the first renderer makes the device.
    /// </summary>
    /// <param name="useWarp"><see langword="true"/> to draw on WARP: the app asked, or the tests.</param>
    /// <param name="time">The clock of the waits between tries; the system's when not given.</param>
    /// <param name="post">What runs a try on the UI thread from the timer's thread; <see langword="null"/> to run it in the timer's
    /// callback, for a test clock that rings its timers on the UI thread.</param>
    /// <param name="featureLevel10"><see langword="true"/> to ask for feature level 10.0 only, for the tests.</param>
    public D3D11SharedDevice(bool useWarp, TimeProvider? time = null, Action<SendOrPostCallback, object?>? post = null, bool featureLevel10 = false)
    {
        UiThread.VerifyAccess();
        _useWarp = useWarp;
        _featureLevel10 = featureLevel10;
        _time = time ?? TimeProvider.System;
        _post = post;
    }

    /// <summary>
    /// Gets or sets what makes the hardware's device, or gives <see langword="null"/> when there is none: a test seam
    /// (<see cref="D3D11DeviceResources.CreateWarpAsHardware"/>).
    /// </summary>
    internal Func<bool, D3D11DeviceResources?> CreateHardware { get; set; } = D3D11DeviceResources.TryCreateHardware;

    /// <summary>
    /// Gets how long the driver is given to make the shaders ready that are made with the first draw that needs them: the paths'
    /// (<see cref="PathShaders.Wait"/>) and those for uneven scales (<see cref="UnevenShaders.Wait"/>).
    /// </summary>
    internal TimeSpan ShaderWait { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets the device's resources; <see langword="null"/> before the first renderer and while the device is lost.</summary>
    public D3D11DeviceResources? Resources => _resources;

    /// <summary>Gets a value indicating whether the device is lost and not made again yet.</summary>
    public bool IsLost => _recovering;

    /// <summary>Gets a value indicating whether the recovery failed: no renderer draws again.</summary>
    public bool HasEnded => _ended;

    /// <summary>Gets a value indicating whether losses that repeated left the process on WARP.</summary>
    public bool WarpOnly { get; private set; }

    /// <summary>Gets how many times the device was made again.</summary>
    public int Recoveries { get; private set; }

    /// <summary>Gets how many tries failed.</summary>
    public int FailedTries { get; private set; }

    /// <summary>Gets the renderers on the device.</summary>
    public IReadOnlyList<D3D11Renderer> Renderers => _renderers;

    /// <summary>
    /// Gets the event the driver sets when it removes the device, which the loop waits for; <see cref="HANDLE.NULL"/> with no device.
    /// </summary>
    public HANDLE LossEvent => _resources?.LossEvent ?? HANDLE.NULL;

    /// <summary>
    /// Gets or sets what is told of each renderer when the device is lost, before the renderer lets go of it: the host takes the
    /// window's frame clock off the renderer's waitable object, and has the window's frames wait.
    /// </summary>
    public Action<D3D11Renderer>? RendererLost { get; set; }

    /// <summary>
    /// Gets or sets what is told of each renderer when it was made again: the host gives the window's frame clock the new waitable
    /// object, reads <see cref="D3D11Renderer.IsComposed"/> again, and has the window draw everything again.
    /// </summary>
    public Action<D3D11Renderer>? RendererRecreated { get; set; }

    /// <summary>
    /// Gets the event the system sets when a graphics adapter comes or goes, which the loop waits for while the process draws on
    /// WARP because the GPU failed (design §5.0.2, "ハードウェアへの戻り"); <see cref="HANDLE.NULL"/> otherwise: on the hardware,
    /// on a WARP the app asked for, and on WARP after losses that repeated.
    /// </summary>
    public HANDLE AdaptersChangedEvent => _adaptersEvent;

    /// <summary>
    /// Gets how many times the renderers went back from WARP to the hardware.
    /// </summary>
    public int ReturnsToHardware { get; private set; }

    /// <summary>
    /// Gets or sets what is told when <see cref="LossEvent"/> or <see cref="AdaptersChangedEvent"/> changed: the loop waits for the
    /// new ones.
    /// </summary>
    public Action? LossEventChanged { get; set; }

    /// <summary>
    /// Gets or sets what is told when the recovery failed, after the exception was reported (<see cref="ErrorReporting"/>): the
    /// host ends the app with it.
    /// </summary>
    public Action<GpuDeviceLostException>? Ended { get; set; }

    /// <summary>
    /// Creates the renderer of a window, or an offscreen one for <paramref name="window"/> 0. The first picks the device: WARP when
    /// asked, or when the hardware's device, or the renderer on it, cannot be made. While the device is lost, the renderer holds
    /// nothing, and is made with the others.
    /// </summary>
    /// <param name="window">The window handle (<c>HWND</c>); 0 offscreen.</param>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <returns>The renderer; it is disposed before this.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, the recovery ended, or Direct3D could not
    /// create the renderer.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost while the renderer was made.</exception>
    public D3D11Renderer CreateRenderer(nint window, int width, int height, bool composed)
    {
        UiThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ended)
        {
            throw new InvalidOperationException("The GPU device was lost and could not be made again.");
        }

        D3D11Renderer renderer;
        if (_recovering)
        {
            renderer = D3D11Renderer.CreateLost(window, width, height, composed);
        }
        else if (_resources is null)
        {
            renderer = D3D11Renderer.CreateFirst(
                window,
                width,
                height,
                _useWarp || WarpOnly,
                _featureLevel10,
                composed,
                out D3D11DeviceResources made,
                CreateHardware
            );
            _resources = Clocked(made);
            WatchAdapters();
            LossEventChanged?.Invoke();
        }
        else
        {
            renderer = D3D11Renderer.Create(_resources, window, width, height, composed);
        }

        renderer.Shared = this;
        _renderers.Add(renderer);
        return renderer;
    }

    /// <summary>
    /// Takes a disposed renderer off the device; its <see cref="D3D11Renderer.Dispose"/> calls it.
    /// </summary>
    /// <param name="renderer">The renderer.</param>
    public void Remove(D3D11Renderer renderer) => _ = _renderers.Remove(renderer);

    /// <summary>
    /// Tells of a loss a renderer found in a call (design §5.0.2, "見つけ方"). The first loss starts the recovery; one found while the
    /// device is lost or made again changes nothing.
    /// </summary>
    /// <param name="lost">What the call threw.</param>
    public void DeviceLost(GpuDeviceLostException lost)
    {
        ArgumentNullException.ThrowIfNull(lost);
        int reason = lost.RemovedReason != 0 ? lost.RemovedReason : lost.HResult;
        Lose(reason, lost.Message);
    }

    /// <summary>
    /// Tells of the loss of the device that copies the pictures of the external surfaces (<see cref="SurfaceRelay"/>; design §5.0.5,
    /// "GPU の喪失"). When this device was removed too, the loss is this one's. Otherwise the windows go on: the surfaces are lost
    /// now, and have a new device after <see cref="FirstWait"/>; more than <see cref="RunLimit"/> such losses in a run leave them
    /// lost until this device is made again.
    /// </summary>
    internal void SurfacesLost()
    {
        if (_resources is null || _ended || _disposed)
        {
            // Lost already: the surfaces are made again with the device.
            return;
        }

        int reason = _resources.RemovedReason();
        if (reason != 0)
        {
            Lose(reason, "The device of the external surfaces was removed.");
            return;
        }

        ExternalSurface.LoseAll();
        _surfaceRun = Count(ref _lastSurfaceLoss, _surfaceRun, _time.GetTimestamp());
        if (_surfaceRun > RunLimit)
        {
            ErrorReporting.Report(
                new GpuDeviceLostException($"The device that copies the pictures of external surfaces was lost more than {RunLimit} times in a run."),
                ExceptionSource.Window
            );
            return;
        }

        _surfaceTimer?.Dispose();
        _surfaceTimer = _time.CreateTimer(
            static state => ((D3D11SharedDevice)state!).Post(static device => device.RestoreSurfaces()),
            this,
            FirstWait,
            Timeout.InfiniteTimeSpan
        );
    }

    /// <summary>
    /// Reads the device after <see cref="LossEvent"/> was set: the loop calls it. A device that was not removed is left as it is.
    /// </summary>
    public void LossEventSignaled()
    {
        if (_resources is null)
        {
            return;
        }

        int reason = DeviceLossFaults.TryTakeEventReason(out int faked) ? faked : _resources.RemovedReason();
        if (reason != 0)
        {
            Lose(reason, "The driver set the event of the device's removal.");
        }
    }

    /// <summary>
    /// Goes back to the hardware's device after <see cref="AdaptersChangedEvent"/> was set, when one can be made (design §5.0.2,
    /// "ハードウェアへの戻り"): the renderers let go of WARP's device and are made on the new one in the order of a loss, with no wait,
    /// as the device on WARP was not lost. When a renderer cannot be made on the hardware, the renderers are made on WARP again, and
    /// the next change of the adapters tries again. The loop calls it.
    /// </summary>
    public void AdaptersChanged()
    {
        if (_resources is not { IsWarp: true } warp || _recovering || _ended || _disposed || _useWarp || WarpOnly)
        {
            return;
        }

        D3D11DeviceResources? hardware;
        try
        {
            hardware = CreateHardware(_featureLevel10);
        }
        catch (Exception exception) when (exception is InvalidOperationException or GpuDeviceLostException)
        {
            hardware = null;
        }

        if (hardware is null || hardware.IsWarp)
        {
            hardware?.Dispose();
            return;
        }

        D3D11Renderer[] renderers = [.. _renderers];
        foreach (D3D11Renderer renderer in renderers)
        {
            Tell(RendererLost, renderer);
            renderer.ReleaseDevice();
        }

        _resources = null;
        ExternalSurface.LoseAll();
        warp.Dispose();
        try
        {
            foreach (D3D11Renderer renderer in renderers)
            {
                renderer.Rebuild(hardware);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or GpuDeviceLostException)
        {
            // The renderers go on as before, on a new WARP device, through the tries of a loss with no wait.
            foreach (D3D11Renderer renderer in renderers)
            {
                renderer.ReleaseDevice();
            }

            hardware.Dispose();
            Trace.TraceWarning($"XylemUI: going back to the GPU failed, and the renderers are made on WARP again: {exception.Message}");
            (_recovering, _tryWarp, _tries, _lostAt) = (true, true, 0, _time.GetTimestamp());
            LossEventChanged?.Invoke();
            Try();
            return;
        }

        _resources = Clocked(hardware);
        ReturnsToHardware++;
        StopWatchingAdapters();
        Trace.TraceInformation("XylemUI: the renderers went back from WARP to the GPU.");
        LossEventChanged?.Invoke();
        foreach (D3D11Renderer renderer in renderers)
        {
            Tell(RendererRecreated, renderer);
        }

        RestoreSurfaces();
    }

    /// <summary>
    /// Gets or sets when the last try to make the device again started, on <see cref="TimeProvider.System"/>, as the two marks
    /// after it; for the benchmarks.
    /// </summary>
    internal long TimingStart { get; set; }

    /// <summary>Gets when the last try had made the device and its shared objects; for the benchmarks.</summary>
    internal long TimingMade { get; private set; }

    /// <summary>Gets when the last try had made each renderer's own objects again; for the benchmarks.</summary>
    internal long TimingRebuilt { get; private set; }

    /// <summary>
    /// Sets <see cref="AdaptersChangedEvent"/> as the system does; for the tests.
    /// </summary>
    internal void RingAdaptersChangedForTest()
    {
        if (_adaptersEvent != HANDLE.NULL)
        {
            _ = SetEvent(_adaptersEvent);
        }
    }

    /// <summary>
    /// Sets <see cref="LossEvent"/> as the driver does; for <see cref="DeviceLossFaults.RingLossEvent"/>.
    /// </summary>
    internal void RingLossEventForTest()
    {
        if (LossEvent != HANDLE.NULL)
        {
            _ = SetEvent(LossEvent);
        }
    }

    /// <summary>
    /// Stops the tries and releases the device. The renderers are disposed before.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer?.Dispose();
        _timer = null;
        _surfaceTimer?.Dispose();
        _surfaceTimer = null;
        StopWatchingAdapters();
        _resources?.Dispose();
        _resources = null;
    }

    private static bool IsHungOrInternal(int reason) => reason is DXGI.DXGI_ERROR_DEVICE_HUNG or DXGI.DXGI_ERROR_DRIVER_INTERNAL_ERROR;

    // Runs the host's code for one renderer: an exception it throws is reported, and the other renderers are still told, so that
    // one window's failure leaves no other window lost or unpainted (design §5.0.2, "作り直す形").
    private static void Tell(Action<D3D11Renderer>? callback, D3D11Renderer renderer)
    {
        try
        {
            callback?.Invoke(renderer);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }
    }

    // On WARP because the GPU failed, the system's change of the adapters is waited for, to go back to the GPU.
    private void WatchAdapters()
    {
        bool fellBack = _resources is { IsWarp: true } && !_useWarp && !WarpOnly;
        if (!fellBack)
        {
            StopWatchingAdapters();
            return;
        }

        if (_adapters is not null)
        {
            return;
        }

        IDXGIFactory7* factory;
        if (CreateDXGIFactory2(0, __uuidof<IDXGIFactory7>(), (void**)&factory) < 0)
        {
            // A system with no IDXGIFactory7 does not tell of a GPU that comes back: the process stays on WARP.
            return;
        }

        HANDLE ready = CreateEventW(null, FALSE, FALSE, null);
        uint cookie;
        if (ready == HANDLE.NULL || factory->RegisterAdaptersChangedEvent(ready, &cookie) < 0)
        {
            if (ready != HANDLE.NULL)
            {
                _ = CloseHandle(ready);
            }

            _ = factory->Release();
            return;
        }

        _adapters = factory;
        _adaptersEvent = ready;
        _adaptersCookie = cookie;
    }

    private void StopWatchingAdapters()
    {
        if (_adapters is null)
        {
            return;
        }

        _ = _adapters->UnregisterAdaptersChangedEvent(_adaptersCookie);
        _ = _adapters->Release();
        _ = CloseHandle(_adaptersEvent);
        _adapters = null;
        _adaptersEvent = HANDLE.NULL;
        _adaptersCookie = 0;
    }

    // Each device gives the shaders that are made late the device's clock and wait: a new device makes them anew.
    private D3D11DeviceResources Clocked(D3D11DeviceResources made)
    {
        (made.Paths.Time, made.Paths.Wait) = (_time, ShaderWait);
        (made.Uneven.Time, made.Uneven.Wait) = (_time, ShaderWait);
        return made;
    }

    // Counts a loss of a run: one more when it is within RunWindow of the run's last, else the first of a new run.
    private int Count(ref long last, int run, long now)
    {
        bool inRun = last != long.MinValue && _time.GetElapsedTime(last, now) <= RunWindow;
        last = now;
        return inRun ? run + 1 : 1;
    }

    private void Lose(int reason, string found)
    {
        if (_resources is null || _ended || _disposed)
        {
            return;
        }

        long now = _time.GetTimestamp();
        bool warp = _resources.IsWarp;
        Trace.TraceWarning($"XylemUI: the GPU device was lost (0x{reason:X8}): {found}");
        if (warp)
        {
            _warpRun = Count(ref _lastWarpLoss, _warpRun, now);
        }
        else if (IsHungOrInternal(reason))
        {
            _hungRun = Count(ref _lastHung, _hungRun, now);
            WarpOnly |= _hungRun > RunLimit;
        }

        // The host takes each window's clock off its waitable object before the renderer closes it, then every object of the
        // device goes: the renderers' first, then the shared ones (design §5.0.2, "作り直す形", step 1).
        D3D11Renderer[] renderers = [.. _renderers];
        foreach (D3D11Renderer renderer in renderers)
        {
            Tell(RendererLost, renderer);
            renderer.ReleaseDevice();
        }

        _resources.Dispose();
        _resources = null;
        ExternalSurface.LoseAll();
        _recovering = true;
        _lostAt = now;
        LossEventChanged?.Invoke();
        if (warp && _warpRun > RunLimit)
        {
            End(
                new GpuDeviceLostException(
                    $"The GPU device was lost on WARP more than {RunLimit} times, each within {RunWindow.TotalSeconds} s of the one before."
                )
            );
            return;
        }

        _tryWarp = warp || _useWarp || WarpOnly;
        _tries = 0;
        Schedule(FirstWait);
    }

    private void Schedule(TimeSpan wait)
    {
        if (_timer is null)
        {
            _timer = _time.CreateTimer(static state => ((D3D11SharedDevice)state!).TimerRang(), this, wait, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _timer.Change(wait, Timeout.InfiniteTimeSpan);
        }
    }

    // On the timer's thread, or on the UI thread under a test clock.
    private void TimerRang() => Post(static device => device.Try());

    // Runs a function on the UI thread, from a timer's callback.
    private void Post(Action<D3D11SharedDevice> run)
    {
        if (_post is null)
        {
            run(this);
        }
        else
        {
            _post(
                static state =>
                {
                    (D3D11SharedDevice device, Action<D3D11SharedDevice> posted) = ((D3D11SharedDevice, Action<D3D11SharedDevice>))state!;
                    posted(device);
                },
                (this, run)
            );
        }
    }

    // Gives the surfaces that were lost the device that copies for the renderers' adapter, and tells the app (design §5.0.5, "GPU の
    // 喪失"). The renderers were told before, and one of them may have found the next loss: then the surfaces wait for that one's end.
    private void RestoreSurfaces()
    {
        if (_resources is not { } resources || _ended || _disposed)
        {
            return;
        }

        try
        {
            ExternalSurface.Restore(() => SurfaceRelay.For(resources.Device, this));
        }
        catch (GpuDeviceLostException lost)
        {
            DeviceLost(lost);
        }
    }

    // One try: the device, its shared objects, and every renderer's own (design §5.0.2, "作り直しの時と回数"). A failure part way
    // releases what was made, and the next try comes after Between.
    private void Try()
    {
        if (_disposed || _ended || !_recovering)
        {
            return;
        }

        _tries++;
        D3D11DeviceResources? made = null;
        TimingStart = TimeProvider.System.GetTimestamp();
        try
        {
            made = _tryWarp
                ? D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE_WARP, _featureLevel10)
                : CreateHardware(_featureLevel10) ?? throw new InvalidOperationException("There is no hardware device.");
            TimingMade = TimeProvider.System.GetTimestamp();
            foreach (D3D11Renderer renderer in _renderers)
            {
                renderer.Rebuild(made);
            }

            TimingRebuilt = TimeProvider.System.GetTimestamp();
        }
        catch (Exception exception) when (exception is InvalidOperationException or GpuDeviceLostException)
        {
            foreach (D3D11Renderer renderer in _renderers)
            {
                renderer.ReleaseDevice();
            }

            made?.Dispose();
            FailedTries++;
            Trace.TraceWarning(
                $"XylemUI: try {_tries} to make the GPU device again failed ({(_tryWarp ? "WARP" : "hardware")}): {exception.Message}"
            );
            if (_tries < Tries)
            {
                Schedule(Between);
            }
            else if (!_tryWarp)
            {
                (_tryWarp, _tries) = (true, 0);
                Schedule(Between);
            }
            else
            {
                End(new GpuDeviceLostException($"The GPU device was lost and could not be made again in {Tries} tries, also on WARP.", exception));
            }

            return;
        }

        _resources = Clocked(made);
        _recovering = false;
        Recoveries++;
        WatchAdapters();
        Trace.TraceInformation(
            $"XylemUI: the GPU device was made again on {(made.IsWarp ? "WARP" : "the hardware")} after {_time.GetElapsedTime(_lostAt).TotalMilliseconds:F0} ms and {_tries} tries."
        );
        LossEventChanged?.Invoke();
        D3D11Renderer[] renderers = [.. _renderers];
        foreach (D3D11Renderer renderer in renderers)
        {
            Tell(RendererRecreated, renderer);
        }

        RestoreSurfaces();
    }

    private void End(GpuDeviceLostException exception)
    {
        _ended = true;
        _recovering = false;
        ErrorReporting.Report(exception, ExceptionSource.Window);
        Ended?.Invoke(exception);
    }
}
