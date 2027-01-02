namespace XylemUI;

/// <summary>
/// The times of a window's last frames (design §12.6): the developer tools set it on the window (<see cref="WindowFrames.Log"/>), and its
/// frames write into it. It allocates only when it is made.
/// </summary>
internal sealed class FrameLog
{
    /// <summary>
    /// The number of frames kept.
    /// </summary>
    internal const int Kept = 600;

    private readonly WindowFrames _frames;
    private readonly UiWork _work;
    private readonly FrameRecord[] _records = new FrameRecord[Kept];

    // Which frame each draw since StartDetails was, for the GPU's times, which come some frames later.
    private readonly int[] _drawn = new int[64];
    private int _draws;

    // The frame that runs, when it started, when its last stage ended, and what the UI thread had allocated before it.
    private FrameRecord _frame;
    private long _start;
    private long _mark;
    private long _allocated;
    private bool _taken;

    // What times the nodes while the window is measured, which the tree holds in this window's frames alone, and what it held before.
    private NodeTimes? _nodes;
    private NodeTimes? _outerNodes;

    // The app's code since the frame before, from what asked for the next one on.
    private float _outsideTotal;
    private float _outsideLongest;
    private WorkKind _outsideKind;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrameLog"/> class.
    /// </summary>
    /// <param name="frames">The window's frames.</param>
    /// <param name="work">What times the UI thread outside them, whose clock this uses too.</param>
    public FrameLog(WindowFrames frames, UiWork work)
    {
        _frames = frames;
        _work = work;
    }

    /// <summary>
    /// Gets the number of frames written since the start, the ones no longer kept included.
    /// </summary>
    public int Written { get; private set; }

    /// <summary>
    /// Gets the number of the frame that shows a change made now: the one that runs until it takes the changes (<see cref="Taken"/>), and
    /// the one after it from there on.
    /// </summary>
    public int Next => Written + (_taken ? 2 : 1);

    /// <summary>
    /// Gets the number of frames kept.
    /// </summary>
    public int Count => Math.Min(Written, Kept);

    /// <summary>
    /// Gets the time between two refreshes of the window's screen, in milliseconds; 0 when it is not known.
    /// </summary>
    public float Interval => (float)(_frames.RefreshInterval?.TotalMilliseconds ?? 0);

    /// <summary>
    /// Gets a value indicating whether the time of each node and of the GPU is measured (<see cref="StartDetails"/>).
    /// </summary>
    public bool IsDetailed { get; private set; }

    /// <summary>
    /// Gets or sets what the tools' window is told at the end of each frame while it is open: whether the frame drew a change
    /// of the app, and the number of its layout passes. It asks for no frame and changes no tree.
    /// </summary>
    public Action<bool, int>? Ended { get; set; }

    /// <summary>
    /// Returns a frame.
    /// </summary>
    /// <param name="index">Its index among those kept, the oldest at 0.</param>
    /// <returns>The frame.</returns>
    public FrameRecord this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _records[(Written - Count + index) % Kept];
        }
    }

    /// <summary>
    /// A frame starts.
    /// </summary>
    internal void Begin()
    {
        _work.FrameStarts(this);
        _outerNodes = _frames.Tree.NodeTimes;
        _frames.Tree.NodeTimes = _nodes;
        _frame = new FrameRecord
        {
            Number = Written + 1,
            Gpu = float.NaN,
            OutsideTotal = _outsideTotal,
            OutsideLongest = _outsideLongest,
            OutsideKind = _outsideKind,
            Marks = IsDetailed ? FrameMarks.Detailed : FrameMarks.None,
        };
        ForgetWork();
        _allocated = GC.GetAllocatedBytesForCurrentThread();
        _start = _mark = _work.Now();
        _frame.Start = _work.SinceStart(_start);
    }

    /// <summary>
    /// Leaves the time since the last mark out of the stages.
    /// </summary>
    internal void Skip() => _mark = _work.Now();

    /// <summary>
    /// Gives a stage the time since the last mark.
    /// </summary>
    /// <param name="stage">The stage that ends.</param>
    internal void Mark(FrameStage stage)
    {
        long now = _work.Now();
        _frame.Stages[(int)stage] += _work.Between(_mark, now);
        _mark = now;
        if (stage == FrameStage.Submit && IsDetailed)
        {
            // Each draw, one that the renderer drops too: the GPU's times are told by the number of the draw.
            _drawn[_draws++ % _drawn.Length] = _frame.Number;
        }
    }

    /// <summary>
    /// The frame took the changes it draws.
    /// </summary>
    internal void Taken() => _taken = true;

    /// <summary>
    /// The frame's pixels were read back.
    /// </summary>
    internal void NoteCapture() => _frame.Marks |= FrameMarks.Captured;

    /// <summary>
    /// The frame draws the developer tools' overlay again, and the app changed nothing.
    /// </summary>
    internal void NoteTools() => _frame.Marks |= FrameMarks.Tools;

    /// <summary>
    /// The frame ended.
    /// </summary>
    /// <param name="drawn">Whether it drew.</param>
    /// <param name="layouts">The number of its layout passes.</param>
    internal void End(bool drawn, int layouts)
    {
        // Without what the tools draw over the window: an app is not slower for being looked at.
        _frame.Total = MathF.Max(0, _work.Between(_start, _work.Now()) - _frame.Stages[(int)FrameStage.Tools]);
        _frames.Tree.NodeTimes = _outerNodes;
        _outerNodes = null;
        _frame.Allocated = GC.GetAllocatedBytesForCurrentThread() - _allocated;
        _frame.Layouts = layouts;
        _frame.Interval = Interval;
        _frame.Marks |= drawn ? FrameMarks.Drawn : FrameMarks.None;
        _records[Written % Kept] = _frame;
        Written++;
        _taken = false;
        if (IsDetailed)
        {
            ReadGpu();
        }

        _work.FrameEnded();
        Ended?.Invoke(drawn && (_frame.Marks & FrameMarks.Tools) == 0, layouts);
    }

    /// <summary>
    /// Starts measuring the layout and the drawing of each node, and the GPU's time of each frame. The frames are marked until
    /// <see cref="StopDetails"/>.
    /// </summary>
    internal void StartDetails()
    {
        IsDetailed = true;
        _draws = 0;
        _nodes = _work.MeasureNodes();
        _frames.Target.MeasureGpu(true);
    }

    /// <summary>
    /// Ends what <see cref="StartDetails"/> started.
    /// </summary>
    /// <returns>The times of the nodes.</returns>
    internal NodeTimes StopDetails()
    {
        ReadGpu();
        _frames.Target.MeasureGpu(false);
        NodeTimes nodes = _nodes!;
        _nodes = null;
        IsDetailed = false;
        return nodes;
    }

    /// <summary>
    /// A run of the app's code ended. One that leaves the window with no frame asked for did not lead to the next frame, which comes at
    /// any time after it: the user did not wait for the two.
    /// </summary>
    /// <param name="duration">How long it took, in milliseconds.</param>
    /// <param name="kind">What it was.</param>
    /// <param name="frameStarts">Whether a frame of the window ended it.</param>
    internal void AddWork(float duration, WorkKind kind, bool frameStarts)
    {
        if (!frameStarts && !_frames.IsFrameRequested)
        {
            ForgetWork();
            return;
        }

        _outsideTotal += duration;
        if (duration > _outsideLongest)
        {
            (_outsideLongest, _outsideKind) = (duration, kind);
        }
    }

    private void ReadGpu()
    {
        while (_frames.Target.TryReadGpu(out int draw, out double milliseconds))
        {
            int number = draw < _draws && draw >= _draws - _drawn.Length ? _drawn[draw % _drawn.Length] : 0;
            if (number > Written - Count)
            {
                _records[(number - 1) % Kept].Gpu = (float)milliseconds;
            }
        }
    }

    private void ForgetWork() => (_outsideTotal, _outsideLongest, _outsideKind) = (0, 0, WorkKind.None);
}
