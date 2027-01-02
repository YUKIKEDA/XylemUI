using System.Numerics;

namespace XylemUI;

/// <summary>
/// What a <see cref="Elements.Show"/> keeps (design §2.7, "The shape of V3"): the node it put in its parent, the scope of that
/// node's part, and whether a part was shown yet. A change of the condition makes the other part in a new scope, puts it in the
/// place of the old node, and disposes the old part. With a motion (design §2.14), the old part first leaves, paused, and the new
/// one enters; a condition that comes back while the old part leaves turns its exit into an entry.
/// </summary>
internal sealed class ShowBlock
{
    private readonly UiTree _tree;
    private readonly Func<Element> _render;
    private readonly Func<Element>? _fallback;
    private readonly ScopeRef _owner;
    private readonly ShowMotion? _motion;
    private readonly Presence? _presence;

    // The name of the scope that made the block, which the report of a part that failed carries.
    private readonly string? _maker;
    private ScopeHandle _part;
    private NodeHandle _placeholder;
    private bool _hasPart;

    // The truth the shown part stands for, and the last truth of the condition; they differ while the part leaves.
    private bool _partShown;
    private bool _target;
    private bool _leaving;

    private ShowBlock(UiTree tree, Func<Element> render, Func<Element>? fallback, ShowMotion? motion, ScopeRef owner, string? maker)
    {
        _tree = tree;
        _maker = maker;
        _render = render;
        _fallback = fallback;
        _motion = motion;
        _owner = owner;
        _presence = motion is null ? null : new Presence(this);
    }

    /// <summary>
    /// Gets the node the block puts in its parent now: the part's node, or the empty hidden node.
    /// </summary>
    internal NodeHandle Node { get; private set; }

    /// <summary>
    /// Makes a block in a scope of its own under the current one, and its first part.
    /// </summary>
    /// <param name="tree">The tree the parts are made in.</param>
    /// <param name="when">The condition.</param>
    /// <param name="render">What the true state shows.</param>
    /// <param name="fallback">What the false state shows; nothing when <see langword="null"/>.</param>
    /// <param name="motion">How a part enters and leaves; at once when <see langword="null"/>.</param>
    /// <returns>The block.</returns>
    internal static ShowBlock Create(UiTree tree, IReadOnlySignal<bool> when, Func<Element> render, Func<Element>? fallback, ShowMotion? motion)
    {
        ShowBlock? block = null;
        string? maker = Scope.NameOf(Scope.CurrentRef);
        _ = Scope.Create(
            () =>
            {
                block = new ShowBlock(tree, render, fallback, motion, Scope.CurrentRef, maker);
                ShowBlock made = block;
                Scope.OnCleanup(made.FreePlaceholder);
                Scope.OnCleanup(made.StopMotion);
                _ = Effect.Create(() => made.Change(when.Get()));
            },
            "Show"
        );
        return block!;
    }

    // A change of the condition's truth. With no motion, or nothing shown yet, the part changes at once. With one, the shown part
    // leaves first (Leave), or, when the condition came back to its truth while it left, enters again from where it is.
    private void Change(bool shown)
    {
        _target = shown;
        if (_motion is null || !_hasPart)
        {
            // A condition set to the other truth and back within one batch runs the effect again with the truth the part stands
            // for: the part stays. Made again, a part with no fallback would free the empty node that it also takes as its new one.
            if (_hasPart && shown == _partShown)
            {
                return;
            }

            Show(shown);
            return;
        }

        if (shown == _partShown)
        {
            if (_leaving)
            {
                _leaving = false;
                if (!_part.IsNone)
                {
                    Scope.Resume(_part);
                }

                _presence!.Run(1);
            }

            return;
        }

        if (!_leaving)
        {
            Leave();
        }
    }

    // The shown part starts to leave: its scope paused, so it computes nothing, and its presence going to 0. Nothing shown (the
    // empty node) has nothing to fade, and gives way at once.
    private void Leave()
    {
        if (Node == _placeholder)
        {
            Swap();
            return;
        }

        if (_tree.Nodes.GetRef(Node).Parent.IsNone)
        {
            throw new InvalidOperationException("The condition of Show changed before its node was put in a parent; put the node in a parent first.");
        }

        _leaving = true;
        _tree.WindowOf(Node).Focus.Lose(Node);
        if (!_part.IsNone)
        {
            Scope.Pause(_part);
        }

        _presence!.Run(0);
    }

    // The part that left gives way to the part of the condition's last truth, which enters from nothing. A frame runs this outside
    // any batch, and a part that took the focus again while it left loses it here: what a handler of the focus-out sets, the
    // condition too, waits until the parts are exchanged (Issue #1168).
    private void Swap()
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            _leaving = false;
            Show(_target);
            if (Node != _placeholder)
            {
                _presence!.Start(0);
                _presence.Run(1);
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // The presence reached the end it ran to: a part that left gives way.
    private void Arrived(float presence)
    {
        if (presence == 0 && _leaving)
        {
            Swap();
        }
    }

    private void StopMotion() => _presence?.Stop();

    // Shows the part of the condition's truth at once. Change calls it only for a truth other than the one the part stands for.
    private void Show(bool shown)
    {
        _partShown = shown;
        bool first = !_hasPart;
        NodeHandle old = Node;
        ScopeHandle oldPart = _part;

        // The node the caller holds is the one it puts in a parent; a swap before that would leave the caller a freed node.
        if (!first && _tree.Nodes.GetRef(old).Parent.IsNone)
        {
            throw new InvalidOperationException("The condition of Show changed before its node was put in a parent; put the node in a parent first.");
        }

        _hasPart = true;
        Func<Element>? part = shown ? _render : _fallback;
        (NodeHandle next, ScopeHandle nextPart) = part is null ? (Placeholder(), default) : Build(part, !shown);
        if (!first)
        {
            _tree.WindowOf(old).Focus.Lose(old);
            _tree.ReplaceChild(old, next);
        }

        Node = next;
        _part = nextPart;
        if (!first)
        {
            if (old == _placeholder)
            {
                FreePlaceholder();
            }
            else
            {
                Scope.Dispose(oldPart);
            }
        }
    }

    // Makes a part in a new scope under the block's own, with the tree as the current one, and with no effect reading what the part
    // reads: the part's own effects follow its signals. A part that throws, or that returns a node that cannot be put in the
    // block's place, is reported, and the error node takes its place (design §2.2.2, question 5).
    private (NodeHandle Node, ScopeHandle Scope) Build(Func<Element> part, bool fallback)
    {
        Element element = default;
        ScopeHandle made = default;
        UiWindow? previousWindow = UiWindow.Current;
        Computation? running = ReactiveRuntime.Current;
        if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
        {
            throw new InvalidOperationException("The scope of Show was disposed.");
        }

        UiWindow.Current = _tree.WindowOfPart(Node);
        ReactiveRuntime.Current = null;
        if (KeptSignals.IsActive)
        {
            HotReloadKeys.NextIsShowPart(fallback);
        }

        try
        {
            made = Scope.Create(
                () =>
                {
                    try
                    {
                        element = part();
                        ErrorNode.Verify(_tree, element, "A part of Show must return a node of the same window with no parent.");
                    }
                    catch (Exception exception) when (exception is not InvariantViolationException)
                    {
                        element = ErrorNode.Create(_tree, exception, _maker);
                    }
                },
                "Show part"
            );
        }
        finally
        {
            ReactiveRuntime.Current = running;
            UiWindow.Current = previousWindow;
            Scope.Exit(previousScope);
        }

        return (element.Node, made);
    }

    // The empty node that keeps the place of a part that shows nothing: hidden, so the layout does not see it.
    private NodeHandle Placeholder()
    {
        if (!_tree.Nodes.IsAlive(_placeholder))
        {
            _placeholder = _tree.CreateNode(_tree.WindowOfPart(Node), new LayoutStyle { Hidden = true });
        }

        return _placeholder;
    }

    // How far the shown part is in, moved on the window's frames from where it is to an end along the motion's curve (design
    // §2.14): its root node's presence, which the frame multiplies into its opacity and its offset.
    private sealed class Presence(ShowBlock block) : Ticking
    {
        private PresenceCourse _course = new();
        private bool _started;
        private TimeSpan _start;

        // Sets where the part is now, with no move.
        public void Start(float value)
        {
            _course.Set(value);
            Write();
        }

        // Moves the part to an end: in the motion's duration of that way times the distance left, so that a turned exit takes as
        // long back as it went. Less motion, a part already there, or an exit the motion does not move arrives at once.
        public void Run(float to)
        {
            if (!_course.Begin(to, block._motion, block._tree.WindowOfPart(block.Node).Animations.ReduceMotion))
            {
                Stop();
                Write();
                block.Arrived(to);
                return;
            }

            _started = false;
            block._tree.WindowOfPart(block.Node).Animations.Add(this);
        }

        public void Stop() => LeaveClock();

        internal override bool Tick(TimeSpan now)
        {
            if (!_started)
            {
                _started = true;
                _start = now;
            }

            ShowMotion motion = block._motion!;
            TimeSpan length = _course.Length(motion);
            double progress = length <= TimeSpan.Zero ? 1 : (now - _start) / length;
            if (progress < 1)
            {
                // The curve runs forward on the way in, and backward on the way out (Flutter's reverse of a curved animation), or the
                // exit's own curve.
                _course.At(motion, (float)progress);
                Write();
                return true;
            }

            float to = _course.End();
            Write();

            // A part that left gives way here, and the part that enters runs this again (Run): it stays in the list then.
            block.Arrived(to);
            if (!_started && Slot >= 0)
            {
                // The part that entered starts at this frame's time: the frame that ended the exit.
                _started = true;
                _start = now;
                return true;
            }

            return false;
        }

        private void Write()
        {
            if (block._tree.Nodes.IsAlive(block.Node) && block.Node != block._placeholder)
            {
                block._tree.SetPresence(block.Node, _course.Value, block._motion, Vector2.One);
            }
        }
    }

    private void FreePlaceholder()
    {
        if (_tree.Nodes.IsAlive(_placeholder))
        {
            _tree.Remove(_placeholder);
        }

        _placeholder = default;
    }
}
