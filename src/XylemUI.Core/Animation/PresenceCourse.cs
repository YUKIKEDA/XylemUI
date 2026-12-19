namespace XylemUI;

/// <summary>
/// How far a part is in, run from where it is to an end along a <see cref="ShowMotion"/> (design §2.14, "The entry and exit of
/// Show"; "Extending ShowMotion"): the course a <c>Show</c>'s part, a popup's node, and a stack's panel share. An entry takes the
/// motion's duration and an exit its exit's duration, each times the distance left. A run that turns halfway keeps the curve it
/// ran until it reaches an end, so that the presence does not jump (Flutter's <c>CurvedAnimation</c>, <c>animations.dart</c> lines
/// 400 to 434 at 3.47.8).
/// </summary>
internal struct PresenceCourse
{
    private float _from;
    private float _to;

    // The curve the run moves along, and whether it is the exit's own: chosen when a run starts at an end, and kept through turns
    // and through a change of the motion, until the run reaches an end.
    private Curve? _curve;
    private bool _exitCurve;

    /// <summary>
    /// Initializes a new instance of the <see cref="PresenceCourse"/> struct, wholly in.
    /// </summary>
    public PresenceCourse()
    {
        Value = 1;
        _to = 1;
    }

    /// <summary>
    /// Gets the presence now, 0 to 1.
    /// </summary>
    public float Value { get; private set; }

    /// <summary>
    /// Sets the presence, with no run.
    /// </summary>
    /// <param name="value">The presence.</param>
    public void Set(float value)
    {
        Value = value;
        _from = value;
        _to = value;
    }

    /// <summary>
    /// Starts a run to an end. It arrives at once (and the presence is the end) under less motion, when it is there already, and for
    /// an exit of a motion that has none (<see cref="ShowMotion.WithoutExit"/>).
    /// </summary>
    /// <param name="to">The end, 0 or 1.</param>
    /// <param name="motion">The motion; <see langword="null"/> for a run that ends at its first frame.</param>
    /// <param name="reduceMotion">Whether the OS asks for less motion.</param>
    /// <returns><see langword="true"/> when the run moves over frames; <see langword="false"/> when it arrived at once.</returns>
    public bool Begin(float to, ShowMotion? motion, bool reduceMotion)
    {
        if (Value is 0 or 1 || _curve is null)
        {
            _exitCurve = to < Value && motion?.ExitCurve is not null;
            _curve = _exitCurve ? motion!.ExitCurve : motion?.Curve;
        }

        _from = Value;
        _to = to;
        if (reduceMotion || Value == to || (to < Value && motion is { HasExit: false }))
        {
            Value = to;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Returns how long the run takes: the duration of its way times the distance.
    /// </summary>
    /// <param name="motion">The motion; <see langword="null"/> for none.</param>
    /// <returns>The length.</returns>
    public readonly TimeSpan Length(ShowMotion? motion) =>
        motion is null ? TimeSpan.Zero : (_to > _from ? motion.Duration : motion.ExitDuration) * Math.Abs(_to - _from);

    /// <summary>
    /// Moves to a progress of the run, below 1, along the curve chosen when it started (design §2.14, "Extending ShowMotion"): an
    /// entry runs the motion's curve forward; an exit runs the exit's own curve on its progress, or the motion's curve backward. A run
    /// on the exit's curve that turned halfway runs it backward on the way in.
    /// </summary>
    /// <param name="motion">The motion, whose curve a run that started with none of its own takes.</param>
    /// <param name="progress">The progress, 0 to 1.</param>
    public void At(ShowMotion motion, float progress)
    {
        Curve curve = _curve ?? motion.Curve;
        float distance = Math.Abs(_to - _from);
        Value = (_to > _from, _exitCurve) switch
        {
            (true, false) => _from + (distance * curve.Transform(progress)),
            (true, true) => _from + (distance * (1 - curve.Transform(1 - progress))),
            (false, false) => _to + (distance * curve.Transform(1 - progress)),
            (false, true) => _from - (distance * curve.Transform(progress)),
        };
    }

    /// <summary>
    /// Ends the run at its end.
    /// </summary>
    /// <returns>The end.</returns>
    public float End()
    {
        Value = _to;
        return _to;
    }
}
