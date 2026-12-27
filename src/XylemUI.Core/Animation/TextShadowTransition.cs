namespace XylemUI;

/// <summary>
/// The shadows of a text following their changes over a duration (design §4.8, "文字の影", row T14): the lists are paired in the order
/// written and each pair mixes its color, offset, and blur; where one list is shorter, a shadow comes in or goes out in its place. The
/// lists drawn during a move are two of its own, written again each frame, so that a move allocates nothing after the first ones.
/// </summary>
internal sealed class TextShadowTransition
{
    private readonly Func<TextShadows?, TextShadows?, float, TextShadows?> _mix;
    private TransitionSlot<TextShadows?> _slot;
    private TextShadows? _around;
    private TextShadows? _one;
    private TextShadows? _other;

    /// <summary>
    /// Initializes a new instance of the <see cref="TextShadowTransition"/> class, which follows nothing until it is configured.
    /// </summary>
    public TextShadowTransition() => _mix = Mix;

    /// <summary>
    /// Gets a value indicating whether a move is under way.
    /// </summary>
    public bool Running => _slot.Running;

    /// <summary>
    /// Sets the duration and the curve of a move (<see cref="TransitionSlot{T}.Configure"/>).
    /// </summary>
    /// <param name="duration">The duration; 0 stops the shadows following.</param>
    /// <param name="curve">The curve.</param>
    public void Configure(TimeSpan duration, Curve curve) => _slot.Configure(duration, curve);

    /// <summary>
    /// Ends a move at its target.
    /// </summary>
    public void Finish() => _slot.Finish();

    /// <summary>
    /// Returns the shadows to draw with in this frame.
    /// </summary>
    /// <param name="target">The node's shadows, or <see langword="null"/> for those around it.</param>
    /// <param name="around">The shadows around the node, which <see langword="null"/> stands for at either end of a move.</param>
    /// <param name="now">The time of the frame.</param>
    /// <param name="reduce">Whether the OS asks for less motion.</param>
    /// <returns>The shadows, or <see langword="null"/> for those around it. A list of a move under way holds until the next call.</returns>
    public TextShadows? Apply(TextShadows? target, TextShadows? around, TimeSpan now, bool reduce)
    {
        _around = around;
        TextShadows? shown = _slot.Apply(target, now, reduce, _mix);
        _around = null;
        return shown;
    }

    // Into the list that the move does not start from: a move that turns around starts from the one on the screen.
    private TextShadows? Mix(TextShadows? from, TextShadows? to, float t)
    {
        TextShadows a = from ?? _around ?? TextShadows.None;
        TextShadows b = to ?? _around ?? TextShadows.None;
        ref TextShadows? into = ref _one;
        if (ReferenceEquals(from, _one))
        {
            into = ref _other;
        }

        int count = Math.Max(a.Count, b.Count);
        if (into is null || into.Count != count)
        {
            into = TextShadows.Room(count);
        }

        into.Mix(a, b, t);
        return into;
    }
}
