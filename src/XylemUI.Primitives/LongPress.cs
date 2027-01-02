using System.Numerics;

namespace XylemUI.Primitives;

/// <summary>
/// Calls back when a touch or a pen has been held on a node for 500 ms without moving past 18 px, as a tooltip's long press (design
/// §13.1, "The tooltip's mechanism"). It is made in the node's scope, and its timer once a press starts; no frame runs while it waits.
/// </summary>
internal sealed class LongPress
{
    private const float Slop = 18;

    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(500);
    private static readonly SendOrPostCallback Fire = static state => ((LongPress)state!).Elapsed();

    private readonly UiTree _tree;
    private readonly Handle<UiNode> _node;
    private readonly Action<Handle<UiNode>> _pressed;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private ITimer? _timer;
    private bool _waiting;
    private Handle<UiNode> _target;
    private Vector2 _pressedAt;

    /// <summary>
    /// Initializes a new instance of the <see cref="LongPress"/> class that listens to a node.
    /// </summary>
    /// <param name="node">The node, whose descendants' presses count too.</param>
    /// <param name="pressed">What a long press calls, with the node the press began on.</param>
    public LongPress(Element node, Action<Handle<UiNode>> pressed)
    {
        (_tree, _node, _pressed) = (node.Tree!, node.Node, pressed);
        _ = node.On(PointerEventKind.Down, EventPhase.Bubble, Down)
            .On(PointerEventKind.Move, EventPhase.Bubble, Move)
            .On(PointerEventKind.Up, EventPhase.Bubble, End)
            .On(PointerEventKind.Cancel, EventPhase.Bubble, End);

        // A tick the timer posted before it was disposed finds nothing to wait for.
        Scope.OnCleanup(() =>
        {
            _waiting = false;
            _timer?.Dispose();
        });
    }

    private void Down(in PointerEvent e)
    {
        Stop();
        if (_ui is null || e.PointerType is not (PointerType.Touch or PointerType.Pen) || e.Button != PointerButton.Left)
        {
            return;
        }

        (_waiting, _target, _pressedAt) = (true, e.TargetNode, e.Position);
        if (_timer is null)
        {
            _timer = _tree.WindowOfPart(_node).Time.CreateTimer(static state => ((LongPress)state!).Tick(), this, Delay, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _timer.Change(Delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Move(in PointerEvent e)
    {
        if (_waiting && Vector2.Distance(e.Position, _pressedAt) > Slop)
        {
            Stop();
        }
    }

    private void End(in PointerEvent e) => Stop();

    private void Stop()
    {
        if (_waiting)
        {
            _waiting = false;
            _ = _timer!.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    // The timer may fire on another thread: its work runs on the UI thread.
    private void Tick()
    {
        if (SynchronizationContext.Current != _ui)
        {
            _ui!.Post(Fire, this);
            return;
        }

        Elapsed();
    }

    private void Elapsed()
    {
        if (_waiting && _tree.Nodes.IsAlive(_target))
        {
            _waiting = false;
            _pressed(_target);
        }
    }
}
