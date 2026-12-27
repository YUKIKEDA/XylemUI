using System.Buffers;

namespace XylemUI;

/// <summary>
/// Pictures an app draws with its own GPU code, such as a chart, a video, a 3D view, or a map, shown in the window by
/// <see cref="Elements.ExternalSurfaceView"/> (design §5.0.5). The app makes a D3D11 device on the adapter
/// <see cref="AdapterLuid"/>, shares its textures with <see cref="Import"/>, and after drawing each picture gives it with
/// <see cref="Update"/>; the newest one is shown.
/// </summary>
/// <remarks>
/// <para>
/// It is made on the UI thread. <see cref="Import"/>, <see cref="Update"/>, <see cref="UpdatePixels"/>, <see cref="AdapterLuid"/>,
/// <see cref="IsShownNow"/>, <see cref="SizeNow"/>, and <see cref="CompletedUpdate"/> can be used on any thread, so that a thread of the
/// app draws the pictures; the rest is for the UI thread. The app disposes the surface when it no longer needs it, and stops drawing
/// first: the keys of the textures given after that do not come back.
/// </para>
/// <para>
/// XylemUI copies each picture on a thread of its own and shows it once the GPU finished the copy, so a slow drawing does not hold
/// up the window's frames, and the app need not wait for its GPU before it calls <see cref="Update"/>. The copies take the memory of
/// up to three pictures for each surface: about 95 MiB for one that fills a 4K display.
/// </para>
/// <para>
/// Draw in a <see cref="FrameCallback"/>, once for each picture that is shown, or on a clock of the app no faster than the display: a
/// picture drawn in a callback is shown one frame later. An app that draws without a pause fills the GPU's queue. Its pictures then
/// come about three frames after their drawing began (about 50 ms at 60 Hz, for pictures that take the GPU 6 ms), some are never
/// shown, and the window's own drawing waits for its turn on the GPU. Such an app does best with three textures: with one, it waits
/// for the copy before it can draw again. It keeps the queue short when it draws the next picture only once
/// <see cref="CompletedUpdate"/> is at most one behind the number <see cref="Update"/> returned last.
/// </para>
/// </remarks>
public sealed class ExternalSurface : IDisposable
{
    /// <summary>
    /// Guards the state that the UI thread, the apps' threads, and the hosts' threads share, for every surface: it is held for a few
    /// assignments, never while a texture is opened, drawn, or copied.
    /// </summary>
    internal static readonly Lock Gate = new();

    // The renderers of the windows open now, the newest last: a surface takes its host from them. The UI thread's.
    private static readonly List<IRenderTarget> Targets = [];

    // The surfaces not closed. Under the gate.
    private static readonly List<ExternalSurface> Live = [];

    // The surfaces updated inside the frame callbacks that run now: their hosts are told when the last callback ended, so that the
    // pictures of one frame are copied together. Under the gate.
    private static readonly List<ExternalSurface> HeldBack = [];

    private readonly Signal<bool> _isShown = Signal.Create(false);
    private readonly Signal<ExternalSurfaceSize> _size = Signal.Create(new ExternalSurfaceSize(0, 0, 1));
    private readonly List<ExternalSurfaceBlock> _views = [];
    private readonly List<ExternalImage> _images = [];
    private readonly SynchronizationContext? _context;
    private SurfaceHost _host;
    private long _luid;
    private bool _isShownNow;

    // As the signal has it, for the other threads: under the gate, as one read of it is of three numbers that belong together.
    private ExternalSurfaceSize _sizeNow = new(0, 0, 1);
    private long _given;
    private long _completed;
    private bool _disposed;

    // Between the loss of the device and the renderer made after it.
    private bool _lost;

    // From the loss to the first import that succeeds after it: a texture that does not open is not the app's mistake then.
    private bool _forgiving;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalSurface"/> class, for the display adapter XylemUI draws with.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or no window is open.</exception>
    [UiThreadOnly]
    public ExternalSurface()
    {
        UiThread.VerifyAccess();
        if (Targets.Count == 0)
        {
            throw new InvalidOperationException("An external surface is made while a window is open; there is none.");
        }

        _context = SynchronizationContext.Current;
        lock (Gate)
        {
            if (Targets[^1].SurfaceHost is { } host)
            {
                _host = host;
                _host.Surfaces.Add(this);
                _luid = _host.AdapterLuid;
            }
            else
            {
                // Made while the device is lost: it is told Lost with the others, once there is an adapter.
                _host = NoSurfaceHost.Instance;
                (_lost, _forgiving) = (true, true);
            }

            Live.Add(this);
        }
    }

    /// <summary>
    /// Occurs on the UI thread after the GPU device was lost and made again: the textures imported before it are gone
    /// (<see cref="ExternalImage.IsLost"/>), and nothing is shown until the app gives a new picture. <see cref="AdapterLuid"/> has the
    /// new adapter by then, on every surface, so the app makes its device and textures again as it first did.
    /// </summary>
    public event Action? Lost;

    /// <summary>
    /// Gets the identifier (LUID) of the display adapter XylemUI draws with, the high part in the upper 32 bits: the app makes its
    /// device on it, as a texture of another adapter cannot be shown. It is 0 in a headless test that draws nothing, and on a
    /// surface made while the GPU device is lost, until <see cref="Lost"/>: the app makes no device then, and its updates are done
    /// with at once.
    /// </summary>
    public long AdapterLuid => Volatile.Read(ref _luid);

    /// <summary>
    /// Gets a value indicating whether a window that is neither hidden nor minimized shows the surface: an app that draws on its own
    /// clock stops while it is <see langword="false"/>.
    /// </summary>
    public IReadOnlySignal<bool> IsShown => _isShown;

    /// <summary>
    /// Gets a value indicating whether the surface is shown, as <see cref="IsShown"/>, on any thread.
    /// </summary>
    public bool IsShownNow => Volatile.Read(ref _isShownNow);

    /// <summary>
    /// Gets the size the surface is shown at, that of the largest element where several show it: a picture of this size is shown
    /// pixel for pixel. An app that gives another size sees it fitted (<see cref="ExternalSurfaceOptions.Fit"/>).
    /// </summary>
    public IReadOnlySignal<ExternalSurfaceSize> Size => _size;

    /// <summary>
    /// Gets the size the surface is shown at, as <see cref="Size"/>, on any thread.
    /// </summary>
    public ExternalSurfaceSize SizeNow
    {
        get
        {
            lock (Gate)
            {
                return _sizeNow;
            }
        }
    }

    /// <summary>
    /// Gets the number of the last update XylemUI is done with (<see cref="Update"/>): it does not use the pictures given up to it
    /// any more. An update that was never shown, as a newer one came, counts too.
    /// </summary>
    public long CompletedUpdate => Volatile.Read(ref _completed);

    /// <summary>
    /// Gets the picture shown now; <see langword="null"/> before the first one, and after the device was lost. The UI
    /// thread writes it, with the gate held.
    /// </summary>
    internal SurfacePicture? Shown { get; private set; }

    /// <summary>
    /// Gets how often <see cref="Shown"/> changed. The UI thread's.
    /// </summary>
    internal int ShownVersion { get; private set; }

    /// <summary>
    /// Gets the newest picture copied and not shown yet. Under the gate.
    /// </summary>
    internal SurfacePicture? Ready { get; private set; }

    /// <summary>
    /// Gets the updates its host has not taken yet, the oldest first. Under the gate.
    /// </summary>
    internal List<SurfaceUpdate> Pending { get; } = [];

    /// <summary>
    /// Gets a value indicating whether its updates wait for the end of the frame callbacks. Under the gate.
    /// </summary>
    internal bool IsHeldBack { get; private set; }

    /// <summary>
    /// Shares a texture of the app with XylemUI. The texture is a 2D one with one mip level, no multisampling, and a keyed mutex
    /// (<c>D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX</c>), on the adapter <see cref="AdapterLuid"/>. The app may close the handle once this
    /// returned, and disposes the image when it no longer needs it, as after a change of size.
    /// </summary>
    /// <param name="handle">The handle of the shared texture.</param>
    /// <param name="width">The width of the texture in pixels.</param>
    /// <param name="height">The height of the texture in pixels.</param>
    /// <param name="format">The format of the texture.</param>
    /// <returns>
    /// The image to give to <see cref="Update"/>. When the GPU device was lost, or the surface was disposed, it is one that is lost
    /// already (<see cref="ExternalImage.IsLost"/>), as neither is a mistake of the thread that draws.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">A size is not positive, or <paramref name="format"/> is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">
    /// The texture cannot be opened (it is on another adapter, or is not shared), or it is not of the kind above or of the size and
    /// format given.
    /// </exception>
    public ExternalImage Import(ExternalImageHandle handle, int width, int height, ExternalImageFormat format)
    {
        if (handle.Kind == ExternalImageHandleKind.None)
        {
            throw new ArgumentException("The handle points to no texture.", nameof(handle));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Check(format);
        SurfaceHost host;
        bool forgiving;
        lock (Gate)
        {
            if (_disposed || _lost)
            {
                return new ExternalImage(this, null);
            }

            host = _host;
            forgiving = _forgiving;
            host.Opening++;
        }

        SurfaceTexture? texture = null;
        try
        {
            texture = host.Open(handle, width, height, format);
        }
        catch (ArgumentException exception) when (forgiving)
        {
            // The app may not have heard of the loss yet and share a texture of the device it had.
            System.Diagnostics.Trace.TraceWarning($"A texture was not imported after the GPU device was lost: {exception.Message}");
        }
        finally
        {
            lock (Gate)
            {
                host.Opening--;
                CloseUnused(host);
            }
        }

        lock (Gate)
        {
            if (texture is null || _disposed || _lost || _host != host)
            {
                texture?.Release();
                return new ExternalImage(this, null);
            }

            _forgiving = false;
            var image = new ExternalImage(this, texture);
            _images.Add(image);
            return image;
        }
    }

    /// <summary>
    /// Gives the picture the app drew into a texture: it is shown in one of the next frames, in place of the one before it, and the
    /// window draws a frame for it. The app calls it after it released the texture's keyed mutex, and need not wait for the GPU.
    /// XylemUI takes the mutex with <paramref name="acquireKey"/>, copies the picture, and gives the mutex back with
    /// <paramref name="releaseKey"/>, also for a picture it skips because a newer one came. After <see cref="Dispose"/>, or with an
    /// image that is lost, the update is dropped.
    /// </summary>
    /// <param name="image">The texture.</param>
    /// <param name="acquireKey">The key the app released the mutex with.</param>
    /// <param name="releaseKey">The key the app will acquire the mutex with to draw into the texture again.</param>
    /// <returns>The number of the update, one more than the last, which <see cref="CompletedUpdate"/> reaches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> was imported into another surface.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="image"/> was disposed.</exception>
    public long Update(ExternalImage image, ulong acquireKey, ulong releaseKey)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Owner != this)
        {
            throw new ArgumentException("The image was imported into another surface.", nameof(image));
        }

        lock (Gate)
        {
            if (_disposed)
            {
                return Dropped();
            }

            ObjectDisposedException.ThrowIf(image.IsDisposed, image);
            var update = new SurfaceUpdate { AcquireKey = acquireKey, ReleaseKey = releaseKey };
            if (!image.IsLost && !image.IsAbandoned)
            {
                update.Image = image;
            }

            return Give(update);
        }
    }

    /// <summary>
    /// Gives a picture as pixels in memory, which are copied before this returns: for an app with no GPU code. It takes about 2 ms
    /// for a picture of a 4K display, so a thread of the app calls it for large ones.
    /// </summary>
    /// <param name="pixels">The rows of the picture from the top, each <paramref name="rowBytes"/> after the one before it.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="rowBytes">The bytes from one row to the next, 4 times <paramref name="width"/> or more.</param>
    /// <param name="format">The format of the pixels.</param>
    /// <returns>The number of the update, as <see cref="Update"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A size is not from 1 to 8192, <paramref name="rowBytes"/> is less than a row, or <paramref name="format"/> is not a value of
    /// its enum.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> is shorter than the picture.</exception>
    public long UpdatePixels(ReadOnlySpan<byte> pixels, int width, int height, int rowBytes, ExternalImageFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, TextureCache.MaxSide);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, TextureCache.MaxSide);
        int row = width * 4;
        ArgumentOutOfRangeException.ThrowIfLessThan(rowBytes, row);
        Check(format);
        if (pixels.Length < ((long)rowBytes * (height - 1)) + row)
        {
            throw new ArgumentException("The pixels are shorter than the picture.", nameof(pixels));
        }

        // Asked first without the copy: nothing is copied for an update that is dropped.
        lock (Gate)
        {
            if (_disposed || _lost || !_host.Copies)
            {
                return Dropped();
            }
        }

        byte[] copy = ArrayPool<byte>.Shared.Rent(row * height);
        if (rowBytes == row)
        {
            pixels[..(row * height)].CopyTo(copy);
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                pixels.Slice(y * rowBytes, row).CopyTo(copy.AsSpan(y * row));
            }
        }

        lock (Gate)
        {
            if (_disposed || _lost)
            {
                ArrayPool<byte>.Shared.Return(copy);
                return Dropped();
            }

            return Give(
                new SurfaceUpdate
                {
                    Pixels = copy,
                    Width = width,
                    Height = height,
                    Format = format,
                }
            );
        }
    }

    /// <summary>
    /// Closes the surface: the elements that show it show nothing, and the images imported into it are let go. An update that comes
    /// after it, from a thread that still draws, is dropped.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        lock (Gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _ = Live.Remove(this);
            LetGo();
            for (int i = _images.Count - 1; i >= 0; i--)
            {
                _images[i].DisposeHeld();
            }

            CloseUnused(_host);
        }

        ShowNothing();
    }

    /// <summary>
    /// Adds the renderer of a window that opened, whose adapter the surfaces made from here on are for.
    /// </summary>
    /// <param name="target">The renderer.</param>
    internal static void AddTarget(IRenderTarget target) => Targets.Add(target);

    /// <summary>
    /// Takes out the renderer of a window that closed.
    /// </summary>
    /// <param name="target">The renderer.</param>
    internal static void RemoveTarget(IRenderTarget target) => _ = Targets.Remove(target);

    /// <summary>
    /// Tells the hosts of the updates the frame callbacks made (design §5.0.5, "まとめて出す"): after the last callback of a frame.
    /// </summary>
    internal static void SendHeldBack()
    {
        // Read without the gate: the callbacks ran on this thread.
        if (HeldBack.Count == 0)
        {
            return;
        }

        lock (Gate)
        {
            // All of them first: a host takes the updates of every surface that is not held back at once.
            foreach (ExternalSurface surface in HeldBack)
            {
                surface.IsHeldBack = false;
            }

            foreach (ExternalSurface surface in HeldBack)
            {
                if (surface.Pending.Count > 0)
                {
                    surface._host.Wake();
                }
            }

            HeldBack.Clear();
        }
    }

    /// <summary>
    /// Shows the newest copies in place of the ones the views show, all of them at once, right before a frame is drawn.
    /// </summary>
    /// <param name="views">The views of a window.</param>
    /// <returns>Whether a view shows another picture than the last frame did.</returns>
    internal static bool ShowNewest(List<ExternalSurfaceBlock> views)
    {
        lock (Gate)
        {
            foreach (ExternalSurfaceBlock view in views)
            {
                ExternalSurface surface = view.Surface;
                if (surface.Ready is { } ready)
                {
                    surface.Shown = ready;
                    surface.Ready = null;
                    surface.ShownVersion++;
                }
            }
        }

        bool changed = false;
        foreach (ExternalSurfaceBlock view in views)
        {
            changed |= view.TakeShown();
        }

        return changed;
    }

    /// <summary>
    /// Waits for the copies of the updates given so far (design §5.0.5, "テストの `Pump`"): a headless app's frame shows them.
    /// </summary>
    internal static void WaitForCopies()
    {
        List<SurfaceHost>? hosts = null;
        lock (Gate)
        {
            foreach (ExternalSurface surface in Live)
            {
                if (surface._host.Copies && hosts?.Contains(surface._host) != true)
                {
                    (hosts ??= []).Add(surface._host);
                }
            }
        }

        if (hosts is not null)
        {
            foreach (SurfaceHost host in hosts)
            {
                host.WaitForCopies();
            }
        }
    }

    /// <summary>
    /// The GPU device was lost (design §5.0.5, "喪失の間の取り込み"): nothing is shown, the images are lost, and what comes is dropped
    /// until <see cref="Restore"/>. The renderers' shared device calls both (design §5.0.2).
    /// </summary>
    internal static void LoseAll()
    {
        UiThread.VerifyAccess();
        ExternalSurface[] surfaces;
        lock (Gate)
        {
            surfaces = [.. Live];
            foreach (ExternalSurface surface in surfaces)
            {
                (surface._lost, surface._forgiving) = (true, true);
                surface.LetGo();
                foreach (ExternalImage image in surface._images)
                {
                    image.Lose();
                }

                CloseUnused(surface._host);
            }
        }

        foreach (ExternalSurface surface in surfaces)
        {
            surface.ShowNothing();
        }
    }

    /// <summary>
    /// The renderer was made again after <see cref="LoseAll"/>: every surface is for its adapter first, then <see cref="Lost"/> is
    /// raised on each.
    /// </summary>
    /// <param name="create">Returns what copies the pictures for the new renderer; it is called when a surface was lost, with the gate
    /// held.</param>
    internal static void Restore(Func<SurfaceHost> create)
    {
        UiThread.VerifyAccess();
        ExternalSurface[] surfaces;
        lock (Gate)
        {
            surfaces = [.. Live.Where(static surface => surface._lost)];
            if (surfaces.Length == 0)
            {
                return;
            }

            SurfaceHost host = create();
            foreach (ExternalSurface surface in surfaces)
            {
                surface._host = host;
                host.Surfaces.Add(surface);
                Volatile.Write(ref surface._luid, host.AdapterLuid);
                surface._lost = false;
            }
        }

        foreach (ExternalSurface surface in surfaces)
        {
            try
            {
                surface.Lost?.Invoke();
            }
            catch (Exception exception) when (exception is not InvariantViolationException)
            {
                ErrorReporting.Report(exception, ExceptionSource.Dispatch, null);
            }
        }
    }

    /// <summary>
    /// Gives the surface a copy that the GPU finished, in place of one not shown yet. Its host calls it with the gate held.
    /// </summary>
    /// <param name="picture">The copy.</param>
    internal void Publish(SurfacePicture picture)
    {
        if (!_disposed && !_lost)
        {
            Ready = picture;
        }
    }

    /// <summary>
    /// Returns whether a copy is the one shown now, with the gate held.
    /// </summary>
    /// <param name="picture">The copy.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal bool IsShowing(SurfacePicture picture) => ReferenceEquals(Shown, picture);

    /// <summary>
    /// Counts the updates up to a number as done with. Its host calls it with the gate held.
    /// </summary>
    /// <param name="number">The number.</param>
    internal void Complete(long number) => Volatile.Write(ref _completed, Math.Max(_completed, number));

    /// <summary>
    /// Asks each window that shows the surface for a frame.
    /// </summary>
    internal void RequestFrames()
    {
        foreach (ExternalSurfaceBlock view in _views)
        {
            view.Tree.WindowOfPart(view.Node).NoteWork();
        }
    }

    /// <summary>
    /// Calls a function on the UI thread later; with no UI thread's loop, as in a test of the tree alone, it is not called.
    /// </summary>
    /// <param name="callback">The function.</param>
    /// <param name="state">What it is given.</param>
    internal void Post(SendOrPostCallback callback, object state) => _context?.Post(callback, state);

    /// <summary>
    /// Takes in an element that shows the surface.
    /// </summary>
    /// <param name="view">The element.</param>
    internal void Add(ExternalSurfaceBlock view)
    {
        _views.Add(view);
        PublishShown();
    }

    /// <summary>
    /// Takes out an element whose scope ended.
    /// </summary>
    /// <param name="view">The element.</param>
    internal void Remove(ExternalSurfaceBlock view)
    {
        _ = _views.Remove(view);
        PublishShown();
        PublishSize();
    }

    /// <summary>
    /// Takes out an image that was disposed, with the gate held.
    /// </summary>
    /// <param name="image">The image.</param>
    internal void Remove(ExternalImage image) => _ = _images.Remove(image);

    /// <summary>
    /// Writes whether a window that is not hidden shows the surface.
    /// </summary>
    internal void PublishShown()
    {
        bool shown = false;
        foreach (ExternalSurfaceBlock view in _views)
        {
            shown |= view.Tree.IsWindowVisible;
        }

        Volatile.Write(ref _isShownNow, shown);
        _isShown.Set(shown);
    }

    /// <summary>
    /// Writes the size of the largest element that shows the surface.
    /// </summary>
    internal void PublishSize()
    {
        // Read without the gate: this thread alone writes it.
        ExternalSurfaceSize size = _sizeNow with { Width = 0, Height = 0 };
        long area = 0;
        foreach (ExternalSurfaceBlock view in _views)
        {
            ExternalSurfaceSize place = view.Size;
            if ((long)place.Width * place.Height > area)
            {
                size = place;
                area = (long)place.Width * place.Height;
            }
        }

        if (size != _sizeNow)
        {
            lock (Gate)
            {
                _sizeNow = size;
            }

            _size.Set(size);
        }
    }

    // Ends a host no surface uses.
    private static void CloseUnused(SurfaceHost host)
    {
        if (host.Surfaces.Count == 0 && host.Opening == 0)
        {
            host.Close();
        }
    }

    private static void Check(ExternalImageFormat format)
    {
        if (format is not (ExternalImageFormat.Bgra8 or ExternalImageFormat.Rgba8))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not a value of its enum.");
        }
    }

    // The number of an update that nothing is done for. With updates before it not done with, it is given to be counted after them.
    private long Dropped() => Give(default);

    private long Give(SurfaceUpdate update)
    {
        update.Number = ++_given;
        bool empty = update.Image is null && update.Pixels is null;
        if (_disposed || _lost || !_host.Copies || (empty && _completed == _given - 1))
        {
            Complete(_given);
            return _given;
        }

        update.Image?.BeginUse();
        Pending.Add(update);
        if (UiThread.CheckAccess() && FrameCallback.IsRunning && !IsHeldBack)
        {
            IsHeldBack = true;
            HeldBack.Add(this);
        }

        if (!IsHeldBack)
        {
            _host.Wake();
        }

        return _given;
    }

    // Leaves the host, drops what it has not copied, and counts every update as done with.
    private void LetGo()
    {
        foreach (SurfaceUpdate update in Pending)
        {
            Drop(update);
        }

        Pending.Clear();
        Ready = null;
        Complete(_given);
        _ = _host.Surfaces.Remove(this);
        _host.Forget(this);
    }

    /// <summary>
    /// Lets go of what an update holds, with the gate held.
    /// </summary>
    /// <param name="update">The update.</param>
    internal static void Drop(in SurfaceUpdate update)
    {
        update.Image?.EndUse();
        if (update.Pixels is { } pixels)
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    private void ShowNothing()
    {
        lock (Gate)
        {
            Shown = null;
        }

        ShownVersion++;
        foreach (ExternalSurfaceBlock view in _views)
        {
            view.Repaint();
        }
    }
}
