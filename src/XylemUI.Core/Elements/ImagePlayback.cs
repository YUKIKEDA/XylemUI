using XylemUI.Imaging;

namespace XylemUI;

/// <summary>
/// The playing of an animated image of the app's image cache (design §5.0.4, "Animations", "How it advances"): the entry's
/// decoder, the one buffer its frames are decoded into and uploaded from, the timer of the frame that shows, and the work that
/// decodes the next frame on a worker.
/// </summary>
/// <remarks>
/// <para>
/// After a frame of a window drew the image, the next frame of the animation is asked of a worker and the timer of the frame that
/// shows is started. When the timer rang and the pixels arrived, the playing joins the list of a frame clock (design §2.14), which asks
/// for a frame of its window; in that frame it gives the pixels to the texture and marks the elements that show the image for
/// paint, each in its own window, and leaves the list. The next step waits for a frame to draw the image: an image that is not
/// drawn does not advance.
/// </para>
/// <para>
/// The clock is that of a window that is neither hidden nor minimized and shows the image: the one that drew it last, or another
/// (<see cref="FindClock"/>). With none the playing waits outside every list, since a hidden window runs no frame.
/// </para>
/// <para>
/// Everything here runs on the UI thread but <see cref="Run"/>, which a worker runs while <see cref="_decoding"/> is set; the UI
/// thread does not touch the decoder or the buffer meanwhile. Playing allocates nothing on the UI thread: the work, the timer, and
/// the buffer are used again for each frame.
/// </para>
/// </remarks>
internal sealed class ImagePlayback : Ticking
{
    private readonly AppImageCache _cache;
    private readonly ImageEntry _entry;
    private readonly IAnimationFrames _frames;
    private readonly byte[] _buffer;
    private readonly SynchronizationContext _ui;
    private readonly FrameWork _work;
    private readonly List<ImageBlock> _showing = [];
    private ITimer? _timer;

    // The window that drew the image last; none once it closed (WindowClosed), since the playing can outlive it in the cache.
    private UiWindow? _drawnIn;

    // How long the frame that shows stays, and what the worker gave for the next.
    private TimeSpan _duration;
    private TimeSpan _nextDuration;
    private AnimationStep _nextStep;

    // The next frame was asked for; its timer rang; its pixels arrived.
    private bool _waiting;
    private bool _due;
    private bool _arrived;

    // A worker is in the decoder; the playing was closed meanwhile and the decoder goes when the worker is back.
    private bool _decoding;
    private bool _closed;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImagePlayback"/> class, for an entry whose first frame is decoded.
    /// </summary>
    /// <param name="cache">The app's cache.</param>
    /// <param name="entry">The animation's entry.</param>
    /// <param name="frames">The animation's decoder, which the playing owns from now on.</param>
    /// <param name="buffer">The first frame's pixels: the buffer each next frame is decoded into and uploaded from.</param>
    /// <param name="duration">How long the first frame shows.</param>
    /// <param name="ui">The UI thread's context.</param>
    public ImagePlayback(AppImageCache cache, ImageEntry entry, IAnimationFrames frames, byte[] buffer, TimeSpan duration, SynchronizationContext ui)
    {
        _cache = cache;
        _entry = entry;
        _frames = frames;
        _buffer = buffer;
        _duration = duration;
        _ui = ui;
        _work = new FrameWork(this);
    }

    /// <summary>
    /// Gets a value indicating whether a frame of a window drew the image since the cache last looked.
    /// </summary>
    public bool Drawn { get; private set; }

    /// <summary>
    /// Gets the number of elements counted as showing the image.
    /// </summary>
    public int ShowingCount => _showing.Count;

    /// <summary>
    /// Gets the bytes the decoder holds besides the texture and the buffer.
    /// </summary>
    public long HeldBytes => _frames.HeldBytes;

    /// <summary>
    /// Counts an element that shows the image, whose node is marked for paint when the image advances.
    /// </summary>
    /// <param name="block">The element.</param>
    public void Add(ImageBlock block)
    {
        block.ShowingIndex = _showing.Count;
        _showing.Add(block);
        FindClock();
    }

    /// <summary>
    /// Takes out an element that <see cref="Add"/> counted.
    /// </summary>
    /// <param name="block">The element.</param>
    public void Remove(ImageBlock block)
    {
        int last = _showing.Count - 1;
        ImageBlock moved = _showing[last];
        _showing[block.ShowingIndex] = moved;
        moved.ShowingIndex = block.ShowingIndex;
        _showing.RemoveAt(last);
        block.ShowingIndex = -1;
        if (Slot >= 0)
        {
            // It may have been the last one in the window whose clock the playing waits for.
            FindClock();
        }
    }

    /// <summary>
    /// Notes that an element drew the image in the frame running; the cache looks at the end of the frame
    /// (<see cref="AppImageCache.FrameEnded"/>).
    /// </summary>
    /// <param name="window">The element's window.</param>
    public void NoteDrawn(UiWindow window)
    {
        _drawnIn = window;
        if (!Drawn)
        {
            Drawn = true;
            _cache.NoteDrawn(this);
        }
    }

    /// <summary>
    /// Asks for the next frame after a frame of a window drew the image: the decode on a worker, and the timer of the frame that
    /// shows. Nothing is asked while one is asked for already, or while the window shows less motion (design §2.14).
    /// </summary>
    /// <param name="images">The app's images.</param>
    public void AfterDrawn(TextureCache images)
    {
        Drawn = false;

        // No window: the one that drew it closed in that frame. The next step is asked for when a window draws the image again.
        if (_waiting || _closed || _drawnIn is not { Animations.ReduceMotion: false } window)
        {
            return;
        }

        // The worker writes the buffer: an upload of it that no renderer took is withdrawn, and the texture keeps the frame before.
        _ = images.Withdraw(_entry.Image);
        _waiting = true;
        _due = false;
        _arrived = false;
        _decoding = true;
        ImageDecodeQueue.Enqueue(_work);
        if (_timer is null)
        {
            _timer = window.Time.CreateTimer(static state => ((ImagePlayback)state!).TimerRang(), this, _duration, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _timer.Change(_duration, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// Puts the playing in the list of the frame clock that shows its next frame, once that frame is due, and takes it out of
    /// another's: after the next frame came, and after a window or an element that showed the image came or went, or the setting of
    /// less motion changed. A frame that is due stays so while no window can show it.
    /// </summary>
    public void FindClock()
    {
        if (!_waiting || !_due || !_arrived || _closed)
        {
            return;
        }

        AnimationClock? clock = ShowingWindow()?.Animations;
        if (Slot >= 0)
        {
            if (ReferenceEquals(Clock, clock))
            {
                return;
            }

            LeaveClock();
        }

        if (clock is { ReduceMotion: false })
        {
            clock.Add(this);
        }
    }

    /// <summary>
    /// Lets go of a window that closed: the cache keeps the playing for a later element, and would keep the window and its tree with it.
    /// </summary>
    /// <param name="window">The window, which runs no frame any more and whose elements are gone.</param>
    public void WindowClosed(UiWindow window)
    {
        if (ReferenceEquals(_drawnIn, window))
        {
            _drawnIn = null;
        }
    }

    /// <summary>
    /// Marks the elements that show the image for paint.
    /// </summary>
    /// <param name="window">The window whose elements are marked; <see langword="null"/> for every window's.</param>
    public void Repaint(UiWindow? window = null)
    {
        foreach (ImageBlock block in _showing)
        {
            if (window is null || ReferenceEquals(block.Window, window))
            {
                block.Repaint();
            }
        }
    }

    /// <summary>
    /// Ends the playing: the timer stops, the playing leaves the frame clock's list, and the decoder is closed, once the worker that
    /// is in it is back.
    /// </summary>
    public void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _timer?.Dispose();
        _timer = null;
        LeaveClock();
        if (!_decoding)
        {
            _frames.Dispose();
        }
    }

    /// <inheritdoc/>
    internal override bool Tick(TimeSpan now)
    {
        _waiting = false;
        switch (_nextStep)
        {
            case AnimationStep.Frame:
                _duration = _nextDuration;
                _cache.Advance(_entry, _buffer);
                Repaint();
                break;
            case AnimationStep.End:
                _cache.EndPlaying(_entry);
                break;
            default:
                _cache.FailPlaying(_entry, _showing);
                break;
        }

        return false;
    }

    // On the timer's thread, or on the UI thread under a test clock.
    private void TimerRang()
    {
        if (SynchronizationContext.Current == _ui)
        {
            TimerElapsed();
        }
        else
        {
            _ui.Post(static state => ((ImagePlayback)state!).TimerElapsed(), this);
        }
    }

    private void TimerElapsed()
    {
        // The timer rings once for each frame asked for, so a frame waits here. A callback that was posted before the playing was
        // closed finds it closed in FindClock.
        _due = true;
        FindClock();
    }

    // On a worker: the next frame into the buffer.
    private void Run()
    {
        _nextStep = _frames.Next(_buffer, out _nextDuration);
        _ui.Post(static state => ((ImagePlayback)state!).Decoded(), this);
    }

    private void Decoded()
    {
        _decoding = false;
        if (_closed)
        {
            _frames.Dispose();
            return;
        }

        _arrived = true;
        FindClock();
    }

    // A window that runs frames and shows the image: the one that drew it last, which draws it again, or the first one found.
    private UiWindow? ShowingWindow()
    {
        UiWindow? found = null;
        foreach (ImageBlock block in _showing)
        {
            if (block.Window is not { IsVisible: true } window)
            {
                continue;
            }

            if (ReferenceEquals(window, _drawnIn))
            {
                return window;
            }

            found ??= window;
        }

        return found;
    }

    private sealed class FrameWork(ImagePlayback playback) : DecodeWork
    {
        public override void Run() => playback.Run();
    }
}
