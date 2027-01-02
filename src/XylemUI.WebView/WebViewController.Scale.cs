namespace XylemUI.WebView;

// The scale the page is drawn at (design §5.0.6, "拡大", row WV1's third PR). The page is laid out in logical pixels, and WebView2 draws
// it at its RasterizationScale: the window's scale, times the zoom of the transforms around the box once the zoom is at rest. The
// window stretches the picture while the zoom moves, and shrinks the page drawn again by as much (INativeViewSite.SetContentScale).
public sealed unsafe partial class WebViewController
{
    /// <summary>
    /// The most the page is drawn again for a zoom; above it the page is stretched (decided by the owner,
    /// https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8307240185).
    /// </summary>
    internal const float MaxContentScale = 4;

    /// <summary>
    /// The most pixels of the picture of a page drawn again for a zoom; above it the page is stretched (decided by the owner,
    /// https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8311692412). A box that has more at a zoom of 1 is drawn at its size.
    /// </summary>
    internal const float MaxContentPixels = 16_000_000;

    /// <summary>
    /// The time a zoom stays the same before the page is drawn again for it: the one of the text of a moving scale
    /// (<see cref="ScaleMotion.SettleTime"/>), so that the text around the page and the page turn sharp together.
    /// </summary>
    internal static readonly TimeSpan SettleTime = ScaleMotion.SettleTime;

    private Func<TimeProvider>? _clock;
    private ITimer? _settle;
    private SynchronizationContext? _settleUi;
    private TimeSpan _settleAt;
    private bool _settling;

    // Whether the window has told no size for the layer it gave, which it tells after the zoom: the page does not show yet, so nothing
    // has to come to rest.
    private bool _isNewLayer;
    private float _pixelScale = 1;
    private float _zoom = 1;

    // How many of the page's pixels there are for a pixel of the box.
    private float _contentScale = 1;

    // What the browser draws at: the window's scale times the page's.
    private double _rasterScale = 1;

    private TimeProvider Clock => _clock?.Invoke() ?? TimeProvider.System;

    private TimeSpan Now => Clock.GetElapsedTime(0);

    private float MostScale => Math.Clamp(MathF.Sqrt(MaxContentPixels / ((float)_width * _height)), 1, MaxContentScale);

    // A page shown smaller than its box stays drawn at the box's size.
    private float WantedScale => Math.Clamp(_zoom, 1, MostScale);

    private void Zoom(float zoom)
    {
        _zoom = zoom;
        if (!_isNewLayer)
        {
            Rescale();
        }
    }

    private void Resize(int width, int height, float scale)
    {
        bool isNewLayer = _isNewLayer;
        bool isOtherScale = _pixelScale != scale;
        _isNewLayer = false;
        (_width, _height, _pixelScale) = (width, height, scale);
        if (isNewLayer)
        {
            Redraw(WantedScale);
        }
        else
        {
            if (isOtherScale)
            {
                // At once, at the zoom the page was drawn for, unless the box has too many pixels for it now.
                Redraw(MathF.Min(_contentScale, MostScale));
            }

            Rescale();
        }

        SetBounds();
    }

    // Draws the page again when the zoom, or the size that limits it, has come to rest.
    private void Rescale()
    {
        if (WantedScale == _contentScale)
        {
            StopSettling();
        }
        else if (_placement is null)
        {
            Redraw(WantedScale);
        }
        else
        {
            SettleAfter(SettleTime);
        }
    }

    // Draws the page at a zoom in the same place: WebView2 draws it larger by as much as the window shrinks it.
    private void Redraw(float scale)
    {
        StopSettling();
        _contentScale = scale;
        double rasterScale = (double)_pixelScale * scale;
        if (_rasterScale != rasterScale)
        {
            _rasterScale = rasterScale;
            _placement?.SetScale(rasterScale);
        }

        _site?.SetContentScale(_part, scale);
    }

    // The page's size in logical pixels, which WebView2 takes whole: one that ends inside a logical pixel gets all of it, and the
    // window cuts what lies past the box. The box in pixels over the scale may be over a whole number by its rounding.
    private void SetBounds() =>
        _placement?.SetBounds((int)MathF.Ceiling((_width / _pixelScale) - 0.001f), (int)MathF.Ceiling((_height / _pixelScale) - 0.001f));

    private void SettleAfter(TimeSpan delay)
    {
        _settling = true;
        _settleAt = Now + delay;
        _settleUi = SynchronizationContext.Current;
        if (_settle is null)
        {
            _settle = Clock.CreateTimer(static state => ((WebViewController)state!).SettleTick(), this, delay, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _settle.Change(delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void StopSettling()
    {
        if (_settling)
        {
            _settling = false;
            _ = _settle?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    // The timer may ring on another thread: its work runs on the UI thread.
    private void SettleTick()
    {
        if (_settleUi is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(static state => ((WebViewController)state!).Settled(), this);
            return;
        }

        Settled();
    }

    // A callback posted before the zoom moved again finds time left, and waits for it.
    private void Settled()
    {
        if (!_settling)
        {
            return;
        }

        if (TimerWait.Left(_settleAt, Now) is { } left)
        {
            SettleAfter(left);
            return;
        }

        Redraw(WantedScale);
    }
}
