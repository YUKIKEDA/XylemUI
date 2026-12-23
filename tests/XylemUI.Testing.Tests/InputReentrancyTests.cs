using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The input when a handler changes what it works on (Issue #1169): a node removed while an event is delivered, the explicit capture, and
// the timers of a window that closed. A handler removes a node at once with UiTree.Remove, as a nested batch's end does not.
public sealed class InputReentrancyTests
{
    /// <summary>
    /// An enter handler removes the node under the pointer: the hover goes on with the nodes left, and the next move works.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 100 x 100 holding a box 50 x 50; the outer one's enter handler removes the inner one.
    ///
    /// Steps:
    /// - Move to (20, 20), over both; move to (21, 20).
    ///
    /// Expected:
    /// - Nothing throws, and nothing is reported; the outer box is hovered.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_RemovesTheNodeUnderThePointer_TheHoverGoesOn()
    {
        Element inner = default;
        Element outer = default;
        bool removed = false;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            inner = Box().Width(50).Height(50);
            outer = Box(inner).Width(100).Height(100);
            return Box(outer);
        });
        _ = app.PumpAndSettle();

        // A handler of its own makes the inner box the node hit.
        app.Tree.AddPointerHandler(inner.Node, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent _) => { });
        app.Tree.AddPointerHandler(outer.Node, PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) =>
        {
            if (!removed)
            {
                removed = true;
                app.Tree.Remove(inner.Node);
            }
        });

        _ = app.PumpAndSettle();

        Exception? error = Record.Exception(() =>
        {
            app.Pointer.Move(20, 20);
            app.Pointer.Move(21, 20);
        });
        _ = app.PumpAndSettle();

        Assert.Null(error);
        Assert.True(removed);
        Assert.True(Has(app, outer, PseudoState.Hovered));
    }

    /// <summary>
    /// A touch's drag scrolls a container that a handler removes, at each step where one runs: the drag ends, and the touch goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A container 100 x 100 that scrolls a content 100 x 1,000. A handler of the content removes the container: of the first move
    ///   past the slop, before the container takes the drag; of the cancel the container's taking it sends; or of a move while the
    ///   container is dragged (the container's own capture handler).
    ///
    /// Steps:
    /// - Touch down at (50, 90) and move up by 10, six times; release. Touch again.
    ///
    /// Expected:
    /// - Nothing throws; the container was removed; no node holds the capture; the second touch works.
    /// </remarks>
    /// <param name="step">Where the handler removes the container.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("move")]
    [InlineData("cancel")]
    [InlineData("drag")]
    public async Task TouchDrag_AHandlerRemovesTheContainer_EndsTheDrag(string step)
    {
        Element container = default;
        int moves = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element content = Box().Width(100).Height(1_000).FlexShrink(0);
            container = Box(content).Width(100).Height(100).Overflow(Overflow.Visible, Overflow.Scroll);
            return Box(container);
        });
        _ = app.PumpAndSettle();
        var inner = app.Tree.Nodes.GetRef(container.Node).FirstChild;
        app.Tree.AddPointerHandler(inner, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent _) => Remove(step == "move" && ++moves == 2));
        app.Tree.AddPointerHandler(inner, PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => Remove(step == "cancel"));
        app.Tree.AddPointerHandler(container.Node, PointerEventKind.Move, EventPhase.Capture, (in PointerEvent _) =>
            Remove(step == "drag" && app.Tree.ScrollOffsetOf(container.Node).Y > 0)
        );

        // The frame writes the hit region of the content, which has handlers now.
        _ = app.PumpAndSettle();

        Exception? error = Record.Exception(() =>
        {
            Touch(app, PointerInputKind.Down, 90, 0);
            for (int i = 1; i <= 6; i++)
            {
                Touch(app, PointerInputKind.Move, 90 - (i * 10), i);
            }

            Touch(app, PointerInputKind.Up, 30, 7);
            _ = app.PumpAndSettle();
            Touch(app, PointerInputKind.Down, 50, 100);
            Touch(app, PointerInputKind.Up, 50, 101);
        });
        _ = app.PumpAndSettle();

        Assert.Null(error);
        Assert.False(app.Tree.Nodes.IsAlive(container.Node));

        void Remove(bool now)
        {
            if (now && app.Tree.Nodes.IsAlive(container.Node))
            {
                app.Tree.Remove(container.Node);
            }
        }
    }

    /// <summary>
    /// A drop target's leave handler removes the target the drag goes to: the drag has no target there, and goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source dragging "a" and two targets of strings, each 100 x 30, in a column; the first one's leave removes the second.
    ///
    /// Steps:
    /// - Press the source and move over the first target, then over the second; then back to the first, and release.
    ///
    /// Expected:
    /// - Nothing throws; the log holds the first target's enter, leave, enter, and drop, and nothing of the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragLeave_RemovesTheNextTarget_TheDragGoesOn()
    {
        var log = new List<string>();
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element source = Box().Width(100).Height(30).DragSource(() => "a");
            Element first = Box()
                .Width(100)
                .Height(30)
                .DropTarget(
                    new DropTargetOptions<string>
                    {
                        Enter = (in DragEvent<string> _) => log.Add("enter"),
                        Leave = (in DragEvent<string> _) =>
                        {
                            log.Add("leave");
                            UiTree tree = second.TreeOrThrow();
                            if (tree.Nodes.IsAlive(second.Node))
                            {
                                tree.Remove(second.Node);
                            }
                        },
                        Drop = (in DragEvent<string> _) => log.Add("drop"),
                    }
                );
            second = Box()
                .Width(100)
                .Height(30)
                .DropTarget(
                    new DropTargetOptions<string>
                    {
                        Enter = (in DragEvent<string> _) => log.Add("second enter"),
                        Drop = (in DragEvent<string> _) => log.Add("second drop"),
                    }
                );
            return Column(source, first, second);
        });
        _ = app.PumpAndSettle();

        app.Pointer.Move(10, 10);
        app.Pointer.Down();
        Exception? error = Record.Exception(() =>
        {
            app.Pointer.Move(30, 45);
            app.Pointer.Move(30, 75);
            app.Pointer.Move(30, 45);
            app.Pointer.Up();
        });
        _ = app.PumpAndSettle();

        Assert.Null(error);
        Assert.Equal(["enter", "leave", "enter", "drop"], log);
    }

    /// <summary>
    /// A long press's drag starts in one batch: an effect of two signals its value writes runs once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A drag source whose value writes two signals, which one effect reads.
    ///
    /// Steps:
    /// - Touch down on the source, and pass 1 s.
    ///
    /// Expected:
    /// - A drag runs; the effect ran once more, with both values.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LongPress_StartsTheDragInOneBatch()
    {
        var a = Signal.Create(0);
        var b = Signal.Create(0);
        var seen = new List<(int, int)>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            _ = Effect.Create(() => seen.Add((a.Get(), b.Get())));
            return Box(
                Box()
                    .Width(100)
                    .Height(100)
                    .DragSource(() =>
                    {
                        a.Set(1);
                        b.Set(1);
                        return "a";
                    })
            );
        });
        _ = app.PumpAndSettle();

        Touch(app, PointerInputKind.Down, 50, 0);
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.True(app.Input.Dragging);
        Assert.Equal([(0, 0), (1, 1)], seen);
    }

    /// <summary>
    /// A window that closed runs neither the long press that waits nor the keys kept for a longer binding.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A drag source that counts its reads; the keymap has <c>ctrl-k</c> with no action and <c>ctrl-k ctrl-t</c> for an action
    ///   (a longer row with no action keeps no key).
    ///
    /// Steps:
    /// - Touch down on the source; press Ctrl+K. Close the window, and settle.
    ///
    /// Expected:
    /// - No read; no timer is left, and the clock did not move for one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosedWindow_RunsNoTimerOfItsInput()
    {
        int reads = 0;
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box(
                Box()
                    .Width(100)
                    .Height(100)
                    .DragSource(() =>
                    {
                        reads++;
                        return "a";
                    })
            )
        );
        await using (app)
        {
            _ = app.PumpAndSettle();
            _ = app.Keymap.Bind("ctrl-k", null);
            _ = app.Keymap.Bind("ctrl-k ctrl-t", new Later());
            int before = app.Time.PendingTimers;
            Touch(app, PointerInputKind.Down, 50, 0);
            Assert.True(app.Keyboard.Press(Key.K, KeyModifiers.Control));
            Assert.Equal(before + 2, app.Time.PendingTimers);

            TimeSpan closed = app.Time.Elapsed;
            app.AssertNoLeakedScopes();

            // The settling after the close waited for no timer.
            Assert.Equal(before, app.Time.PendingTimers);
            Assert.Equal(closed, app.Time.Elapsed);
            Assert.Equal(0, reads);
        }
    }

    private sealed class Later : IAction;

    private static bool Has(HeadlessApp app, Element element, PseudoState state) => (app.Tree.Nodes.GetRef(element.Node).Pseudo & state) == state;

    // One input of a touch at (50, y), at the time given in milliseconds.
    private static void Touch(HeadlessApp app, PointerInputKind kind, int y, double milliseconds) =>
        app.Input.Handle(
            new PointerInput(
                kind,
                50,
                y,
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                KeyModifiers.None,
                1,
                TimeSpan.FromMilliseconds(milliseconds),
                PointerType.Touch,
                PointerId: 1
            )
        );
}
