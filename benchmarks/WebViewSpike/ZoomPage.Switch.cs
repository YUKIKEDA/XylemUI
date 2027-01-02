using System.Diagnostics;
using System.Globalization;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace WebViewSpike;

// The second question of the variant zoom: whether the frames of a wrong size at the switch can be taken away. Each run switches a
// page stretched by the layer to the page drawn again `--repeat` times, at a random point of the screen's period, by one method:
// - now: put_RasterizationScale and the layer's scale back to 1 in one turn (the method mode above);
// - flush1, flush2: the layer's scale goes back one or two of the compositor's frames later (DwmFlush);
// - event: when the page's script hears that its resolution changed; raf1 and raf2: in its first or second animation frame after that;
// - cover: a picture of the page (CapturePreview) lies over it, stretched as the page was, until 50 ms after raf2.
// The report counts, for each switch, the frames of the screen that showed the page too small, too large, or not at all, and for how
// long, and the time to the first sharp frame that stays.
internal sealed unsafe partial class ZoomPage
{
    private const nuint HoldTimer = 3;

    // `--short`: the cover for as short a time as it can lie there: a JPEG picture, one frame of the compositor before the page changes
    // and one after the page's second frame.
    public bool Short { get; init; }

    private static readonly Guid IID_CapturePreviewCompleted = new("697e05e9-3d8f-45fa-96f4-8ffe1ededaf5");

    private readonly CoverView _cover = new();
    private readonly Random _random = new(1810);
    private readonly int _repeat;
    private readonly List<string> _switches = [];
    private int _switch;
    private int _switchStep;
    private bool _switching;
    private IStream* _picture;
    private long _pictureAt;

    private bool UsesMode => _method == "mode" || _repeat > 0 || MenuScale > 0;

    private float SwitchScale => _switch % 2 == 0 ? 2 : 4;

    private void StartSwitches()
    {
        _capture.Start(_window, this);
        Phase("1x");
        Next(2000);
    }

    private void SwitchStep()
    {
        switch (_switchStep++)
        {
            case 0:
                if (_switch == 0)
                {
                    Colors();
                }

                SetScale(SwitchScale);
                Next(500 + (uint)_random.Next(0, 34));
                break;
            case 1:
                _capture.Record();
                Next(100 + (uint)_random.Next(0, 34));
                break;
            case 2:
                Switch();
                Next(900);
                break;
            case 3:
                Count();
                if (_switch < 2)
                {
                    Phase(SwitchScale == 2 ? "2x" : "4x");
                }

                Next(_switch < 2 ? 1500u : 50u);
                break;
            case 4:
                _switching = false;
                SetRaster(_dpiScale);
                SetScale(1);
                Next(500);
                break;
            default:
                _switchStep = 0;
                if (++_switch < _repeat)
                {
                    Next(1);
                    break;
                }

                foreach (string line in _switches)
                {
                    Line("switch", line);
                }

                Finish();
                break;
        }
    }

    private void Switch()
    {
        _changedAt = Stopwatch.GetTimestamp();
        _switching = true;
        if (_method == "cover")
        {
            IStream* stream = SHCreateMemStream(null, 0);
            _picture = stream;
            ComHandler taken = Keep(new ComHandler(IID_CapturePreviewCompleted, (hr, _) => Pictured((int)hr)));

            // ICoreWebView2: 30 CapturePreview, 0 for PNG and 1 for JPEG.
            Com.Check(
                ((delegate* unmanaged<void*, int, void*, void*, int>)Com.Slot(_webView, 30))(_webView, Short ? 1 : 0, stream, taken.Pointer),
                "CapturePreview"
            );
            return;
        }

        SetRaster(_dpiScale * SwitchScale);
        int wait = _method switch
        {
            "now" => 0,
            "flush1" => 1,
            "flush2" => 2,
            _ => -1,
        };
        for (int i = 0; i < wait; i++)
        {
            _ = DwmFlush();
        }

        if (wait >= 0)
        {
            SetScale(1);
        }
    }

    private void Pictured(int hr)
    {
        string taken = Since();
        Com.Check(hr, "CapturePreview's result");
        string size = _cover.Show(_picture, SwitchScale);
        _site?.ContentChanged();
        _ = _picture->Release();
        _picture = null;
        if (_switch < 4)
        {
            Line("cover", $"{size} taken {taken} shown {Since()}");
        }

        // The cover is on the screen before the page under it changes.
        _ = DwmFlush();
        if (!Short)
        {
            _ = DwmFlush();
        }

        _pictureAt = Stopwatch.GetTimestamp();
        SetRaster(_dpiScale * SwitchScale);
        SetScale(1);
    }

    private void SwitchMessage(string message)
    {
        if (!_switching)
        {
            return;
        }

        string name = message.Split(' ')[0];
        if (_switch < 4)
        {
            Line("page_" + name, Since() + " " + message);
        }

        string awaited = _method switch
        {
            "event" => "event",
            "raf1" => "raf1",
            "raf2" or "cover" => "frame",
            _ => string.Empty,
        };
        if (name != awaited)
        {
            return;
        }

        if (_method == "cover")
        {
            if (Short)
            {
                // The page's second frame is made: the compositor has it at its next one.
                _ = DwmFlush();
                EndCover();
            }
            else
            {
                _ = SetTimer(_window, HoldTimer, 50, &OnTimer);
            }
        }
        else
        {
            SetScale(1);
        }
    }

    private void EndCover()
    {
        _cover.Hide();
        _site?.ContentChanged();
        if (_switch < 4)
        {
            Line("cover_off", Since() + " " + Stopwatch.GetElapsedTime(_pictureAt).TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture));
        }
    }

    // How far the moving bar's picture is behind the clock in each frame, from the median of the frames before the switch: a frame that
    // shows an older picture of the page than the page would is late by as much. The bar starts again every 1,000 ms.
    private void Movement(List<Capture.Frame> frames)
    {
        var before = new List<double>();
        var after = new List<(double At, double Clock)>();
        foreach (Capture.Frame frame in frames)
        {
            if (frame.Size > 0 && frame.Moving >= 0)
            {
                double at = Stopwatch.GetElapsedTime(_changedAt, frame.Time).TotalMilliseconds;
                double picture = frame.Moving * (double)Square / frame.Size / 60 * 1000;
                double clock = Around(at - picture);
                if (at < 0)
                {
                    before.Add(clock);
                }
                else if (at < 500)
                {
                    after.Add((at, clock));
                }
            }
        }

        if (before.Count == 0)
        {
            Line("movement", "no frame before the switch");
            return;
        }

        // The median about the first, as the values go round.
        double first = before[0];
        double[] sorted = [.. before.Select(value => Around(value - first)).Order()];
        double middle = first + sorted[sorted.Length / 2];
        var text = new System.Text.StringBuilder();
        double most = 0;
        foreach ((double at, double clock) in after)
        {
            double late = Around(clock - middle);
            most = Math.Max(most, late);
            _ = text.Append(CultureInfo.InvariantCulture, $" {at:0}:{late:0}");
        }

        Line(
            "movement",
            string.Create(
                CultureInfo.InvariantCulture,
                $"{SwitchScale}x most_late_ms {most:0} before {before.Count} spread {sorted[^1] - sorted[0]:0} late{text}"
            )
        );
    }

    private static double Around(double ms) => ms - (1000 * Math.Round(ms / 1000));

    private void Count()
    {
        List<Capture.Frame> frames = _capture.Stop();
        int expected = (int)MathF.Round(Square * _dpiScale * SwitchScale);
        int small = 0;
        int large = 0;
        int blank = 0;
        double wrongTime = 0;
        double? wrongFrom = null;
        double? sharpFrom = null;
        var text = new System.Text.StringBuilder();
        foreach (Capture.Frame frame in frames)
        {
            double ms = Stopwatch.GetElapsedTime(_changedAt, frame.Time).TotalMilliseconds;
            if (ms < 0)
            {
                continue;
            }

            bool wrong = frame.Size == 0 || Math.Abs(frame.Size - expected) > 2;
            blank += frame.Size == 0 ? 1 : 0;
            small += frame.Size != 0 && frame.Size < expected - 2 ? 1 : 0;
            large += frame.Size > expected + 2 ? 1 : 0;
            if (wrong)
            {
                wrongFrom ??= ms;
            }
            else if (wrongFrom is { } from)
            {
                wrongTime += ms - from;
                wrongFrom = null;
            }

            sharpFrom = !wrong && frame.Edge <= 2 ? sharpFrom ?? ms : null;
            if (ms < 400)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $" {ms:0}:{frame.Size}/{frame.Edge}");
            }
        }

        if (Moving)
        {
            Movement(frames);
        }

        _switches.Add(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{SwitchScale}x small {small} large {large} blank {blank} wrong_ms {wrongTime:0.0} sharp_ms {sharpFrom ?? -1:0.0} frames{text}"
            )
        );
    }
}
