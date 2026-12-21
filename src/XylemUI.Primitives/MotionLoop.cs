using System.Runtime.CompilerServices;

namespace XylemUI.Primitives;

/// <summary>
/// A motion that never ends (design §13.1, "Progress", "The indeterminate motion"): a phase from 0 to 1 and again from 0, one round
/// in a fixed time, that the window's frames move while it runs, and whether the OS asks for less motion. While the OS asks for less
/// motion, the phase stops where it is and no frame is asked for, as an animated image stops; it goes on from there when the setting
/// goes. The indeterminate progress moves its phase with it, and Theme.Fluent the shimmer of its skeleton, whose items share one loop
/// of a round in a window (<see cref="Share"/>). A loop made with the constructor belongs to the current scope, which stops it when it
/// is disposed; a shared one stops when the last scope that shares it is disposed.
/// </summary>
internal sealed class MotionLoop : Ticking
{
    // The shared loops of each window, by their round.
    private static readonly ConditionalWeakTable<UiTree, Dictionary<TimeSpan, MotionLoop>> Shared = new();

    private readonly TimeSpan _round;
    private readonly UiTree _tree;
    private readonly Signal<double> _phase = Signal.Create(0.0);
    private readonly Signal<bool> _reduced;

    // Whether it is asked to run, and the frame time the phase last moved at, none until the first frame of a run.
    private bool _running;
    private TimeSpan? _last;

    // The scopes that share it, for a shared loop.
    private int _users;

    /// <summary>
    /// Initializes a new instance of the <see cref="MotionLoop"/> class: stopped at phase 0, in the current window's tree.
    /// </summary>
    /// <param name="round">The time of one round; above 0.</param>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public MotionLoop(TimeSpan round)
        : this(round, UiTree.Current ?? throw new InvalidOperationException("A motion loop is made while a window's root function runs."))
    {
        Scope.OnCleanup(End);
    }

    private MotionLoop(TimeSpan round, UiTree tree)
    {
        _round = round;
        _tree = tree;
        _reduced = Signal.Create(_tree.Animations.ReduceMotion);
        _tree.Animations.WatchMotion(this);
    }

    /// <summary>
    /// Gets where the motion is, from 0 to 1 and again from 0.
    /// </summary>
    public IReadOnlySignal<double> Phase => _phase;

    /// <summary>
    /// Gets whether the OS asks for less motion.
    /// </summary>
    public IReadOnlySignal<bool> Reduced => _reduced;

    /// <summary>
    /// Gets the current window's running loop of the round that the current scope shares, made when no scope shares one: the phase
    /// is the same for every scope that shares it, as one clock moves all the items of a skeleton. When the last of those scopes is
    /// disposed, the loop stops and is dropped, and the next share makes a new one from phase 0.
    /// </summary>
    /// <param name="round">The time of one round; above 0.</param>
    /// <returns>The running loop.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static MotionLoop Share(TimeSpan round)
    {
        UiTree tree = UiTree.Current ?? throw new InvalidOperationException("A motion loop is shared while a window's root function runs.");
        Dictionary<TimeSpan, MotionLoop> loops = Shared.GetOrCreateValue(tree);
        if (!loops.TryGetValue(round, out MotionLoop? loop))
        {
            loop = new MotionLoop(round, tree);
            loops.Add(round, loop);
        }

        Scope.OnCleanup(() =>
        {
            if (--loop._users == 0)
            {
                _ = loops.Remove(round);
                loop.End();
            }
        });
        loop._users++;
        loop.Run();
        return loop;
    }

    /// <summary>
    /// Has the window's frames move the phase from where it is, unless it runs or the OS asks for less motion: the first frame takes
    /// the time the phase moves from.
    /// </summary>
    public void Run()
    {
        _running = true;
        if (Slot < 0 && !_tree.Animations.ReduceMotion)
        {
            _last = null;
            _tree.Animations.Add(this);
        }
    }

    /// <summary>
    /// Stops the motion and puts the phase back to 0.
    /// </summary>
    public void Stop()
    {
        _running = false;
        _tree.Animations.Remove(this);
        if (_phase.Peek() != 0)
        {
            _phase.Set(0);
        }
    }

    /// <inheritdoc/>
    internal override bool Tick(TimeSpan now)
    {
        if (!_running || _tree.Animations.ReduceMotion)
        {
            return false;
        }

        if (_last is { } last)
        {
            double next = _phase.Peek() + ((now - last).Ticks / (double)_round.Ticks);
            _phase.Set(next - Math.Floor(next));
        }

        _last = now;
        return true;
    }

    /// <inheritdoc/>
    internal override void ReduceMotionChanged()
    {
        bool reduced = _tree.Animations.ReduceMotion;
        _reduced.Set(reduced);
        if (reduced)
        {
            _tree.Animations.Remove(this);
        }
        else if (_running)
        {
            Run();
        }
    }

    // Stops it for good: no frame moves it, and the OS's setting is no longer watched.
    private void End()
    {
        _running = false;
        _tree.Animations.UnwatchMotion(this);
        _tree.Animations.Remove(this);
    }
}
