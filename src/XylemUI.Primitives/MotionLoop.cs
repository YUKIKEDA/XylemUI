using System.Runtime.CompilerServices;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// A motion that never ends (design §13.1, "Progress", "The indeterminate motion"): a phase from 0 to 1 and again from 0, one round
/// in a fixed time, that the window's frames move while it runs, and whether the OS asks for less motion. While the OS asks for less
/// motion, the phase stops where it is and no frame is asked for, as an animated image stops; it goes on from there when the setting
/// goes. The indeterminate progress moves its phase with it, and Theme.Fluent the shimmer of its skeleton, whose items share one loop
/// of a round in a window (<see cref="Share"/>). A loop made with the constructor belongs to the current scope, which stops it when it
/// is disposed; a shared one stops when the last scope that shares it is disposed. A loop none of whose nodes (<see cref="Watch"/>)
/// is seen in the frame drawn last, because it or an ancestor is hidden, asks for no next frame and stays where it is, and goes on
/// from there after a shown frame in which one is seen again (design §5.0.4, "When it stops"). Whether a node is seen does not hang
/// on its draw function: a look that draws again only at some phases, and an app's own draw function on the part, keep it moving.
/// </summary>
internal sealed class MotionLoop : Ticking, IShownFrameWatcher
{
    // The shared loops of each window, by their round.
    private static readonly ConditionalWeakTable<UiTree, Dictionary<TimeSpan, MotionLoop>> Shared = new();

    private readonly TimeSpan _round;
    private readonly UiWindow _window;
    private readonly Signal<double> _phase = Signal.Create(0.0);
    private readonly Signal<bool> _reduced;

    // The nodes it moves: it runs while one is seen, or while it knows none.
    private readonly List<NodeHandle> _nodes = [];

    // Whether it is asked to run, and the frame time the phase last moved at, none until the first frame of a run.
    private bool _running;
    private TimeSpan? _last;

    // Whether it waits, out of the clock, for a shown frame in which one of its nodes is seen.
    private bool _waiting;

    // The scopes that share it, for a shared loop.
    private int _users;

    /// <summary>
    /// Initializes a new instance of the <see cref="MotionLoop"/> class: stopped at phase 0, in the current window's tree.
    /// </summary>
    /// <param name="round">The time of one round; above 0.</param>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public MotionLoop(TimeSpan round)
        : this(round, UiTree.Current?.MainWindow ?? throw new InvalidOperationException("A motion loop is made while a window's root function runs."))
    {
        Scope.OnCleanup(End);
    }

    private MotionLoop(TimeSpan round, UiWindow window)
    {
        _round = round;
        _window = window;
        _reduced = Signal.Create(_window.Animations.ReduceMotion);
        _window.Animations.WatchMotion(this);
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
            loop = new MotionLoop(round, tree.MainWindow);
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
        if (Slot < 0 && !_window.Animations.ReduceMotion)
        {
            _last = null;
            StopWaiting();
            _window.Animations.Add(this);
        }
    }

    /// <summary>
    /// Has the loop move while the element is seen, until the current scope is disposed: the loop stops while none of its elements
    /// is.
    /// </summary>
    /// <param name="element">An element of the part the loop moves.</param>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public void Watch(Element element)
    {
        NodeHandle node = element.Node;
        _nodes.Add(node);
        Scope.OnCleanup(() => _ = _nodes.Remove(node));
    }

    /// <inheritdoc/>
    void IShownFrameWatcher.FrameShown()
    {
        if (_waiting && IsSeen(null))
        {
            Run();
        }
    }

    /// <summary>
    /// Stops the motion and puts the phase back to 0.
    /// </summary>
    public void Stop()
    {
        _running = false;
        StopWaiting();
        LeaveClock();
        if (_phase.Peek() != 0)
        {
            _phase.Set(0);
        }
    }

    /// <inheritdoc/>
    internal override bool Tick(TimeSpan now)
    {
        if (!_running || _window.Animations.ReduceMotion)
        {
            return false;
        }

        // None of its nodes is seen: it stays where it is until a shown frame in which one is. The motions of the window share the
        // answers of the nodes above theirs in one tick of the clock: the app may change the tree between two ticks of the same time.
        if (_window.Frames is { } frames && frames.SeenAt != _window.Animations.Passes)
        {
            frames.SeenNodes.Clear();
            frames.SeenAt = _window.Animations.Passes;
        }

        if (!IsSeen(_window.Frames?.SeenNodes))
        {
            if (!_waiting)
            {
                _waiting = true;
                _window.ShownFrameWatchers.Add(this);
            }

            return false;
        }

        if (_last is { } last)
        {
            double next = _phase.Peek() + ((now - last).Ticks / (double)_round.Ticks);
            next -= Math.Floor(next);
            if (next != _phase.Peek())
            {
                _phase.Set(next);
            }
        }

        _last = now;
        return true;
    }

    /// <inheritdoc/>
    internal override void ReduceMotionChanged()
    {
        bool reduced = _window.Animations.ReduceMotion;
        _reduced.Set(reduced);
        if (reduced)
        {
            LeaveClock();
        }
        else if (_running)
        {
            Run();
        }
    }

    // Whether one of its nodes is seen in the frame drawn last, or it knows none: a walk up from each node to the first that is seen,
    // each walk stopping at a node whose answer is known.
    private bool IsSeen(Dictionary<NodeHandle, bool>? known)
    {
        if (_nodes.Count == 0 || _window.Frames is not { } frames)
        {
            return true;
        }

        UiTree tree = _window.Tree;
        foreach (NodeHandle node in _nodes)
        {
            if (tree.Nodes.IsAlive(node) && frames.IsDrawn(node, known))
            {
                return true;
            }
        }

        return false;
    }

    private void StopWaiting()
    {
        if (_waiting)
        {
            _waiting = false;
            _ = _window.ShownFrameWatchers.Remove(this);
        }
    }

    // Stops it for good: no frame moves it, and the OS's setting is no longer watched.
    private void End()
    {
        _running = false;
        StopWaiting();
        _window.Animations.UnwatchMotion(this);
        LeaveClock();
    }
}
