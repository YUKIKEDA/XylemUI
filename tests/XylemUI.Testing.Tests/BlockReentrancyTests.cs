using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The control-flow blocks when a handler of the focus-out they send changes what they work on, and a list that goes while its state
// lives on (Issue #1168).
public sealed class BlockReentrancyTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// A focus-out handler turns the condition of a <c>Show</c> back while the part goes, at each place where the part loses the
    /// focus: the part of the condition's last truth is shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a <c>Show</c> of a focusable box, which has the focus. The focus-out sets the condition true again, once.
    ///
    /// Steps:
    /// - Set the condition false; settle. "exit": with a motion of 100 ms, and the part, which lost the focus as it started to leave,
    ///   focused again after 50 ms, before which no focus-out counts.
    ///
    /// Expected:
    /// - Nothing throws or is reported; the box's one child is a part that shows.
    /// </remarks>
    /// <param name="step">Where the part loses the focus: "swap" with no motion, "leave" as it starts to leave, "exit" at the end of
    /// its exit.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("swap")]
    [InlineData("leave")]
    [InlineData("exit")]
    public async Task Show_FocusOutTurnsTheConditionBack_ShowsThePart(string step)
    {
        Signal<bool> shown = Signal.Create(true);
        bool armed = step != "exit";
        int turned = 0;
        Element part = default;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element block = step == "swap" ? Show(shown, Part) : Show(shown, Part, motion: ShowMotion.Fade(100 * Ms));
            return box = Box(block);

            Element Part() =>
                part = Box()
                    .Width(50)
                    .Height(50)
                    .Focusable()
                    .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) =>
                    {
                        if (armed)
                        {
                            armed = false;
                            turned++;
                            shown.Set(true);
                        }
                    });
        });
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(part));

        shown.Set(false);
        if (step == "exit")
        {
            app.Pump(50 * Ms);
            Assert.True(app.Focus(part));
            armed = true;
        }

        _ = app.PumpAndSettle();

        Assert.Equal(1, turned);
        Handle<UiNode> child = app.Tree.Nodes.GetRef(box.Node).FirstChild;
        Assert.Equal(part.Node, child);
        Assert.False(app.Tree.Nodes.GetRef(child).Layout.Style.Hidden);
        Assert.True(app.Tree.Nodes.GetRef(child).NextSibling.IsNone);
    }

    /// <summary>
    /// A state that outlives its list is no list's state any more, and holds nothing of it; a list made with the state before the old
    /// one went keeps it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <c>Show</c> of a list of 100 rows, with a state made outside; the kinds of list: rows, a list signal's rows, and rows that
    ///   loop.
    ///
    /// Steps:
    /// - Show, then hide; read the state's list. Swap between two lists with the one state; read it.
    ///
    /// Expected:
    /// - No list after the hide, and an <see cref="InvalidOperationException"/> from <see cref="VirtualListState.ScrollToIndex"/>; the
    ///   shown list after the swap.
    /// </remarks>
    /// <param name="kind">The kind of the list.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("rows")]
    [InlineData("signal")]
    [InlineData("loop")]
    public async Task VirtualFor_GoesBeforeItsState_LeavesTheState(string kind)
    {
        Signal<bool> shown = Signal.Create(true);
        Signal<bool> other = Signal.Create(false);
        var state = new VirtualListState();
        var numbers = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var list = Signal.CreateList<int, int>([.. Enumerable.Range(0, 100)], static n => n);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box(Show(shown, () => Box(Show(other, List, List)))));
        _ = app.PumpAndSettle();
        IVirtualHost? first = state.Host;

        other.Set(true);
        _ = app.PumpAndSettle();
        IVirtualHost? second = state.Host;
        shown.Set(false);
        _ = app.PumpAndSettle();

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.Null(state.Host);
        _ = Assert.Throws<InvalidOperationException>(() => state.ScrollToIndex(5));

        Element List()
        {
            Element box = Box().Width(100).Height(100).Overflow(Overflow.Visible, Overflow.Scroll);
            return kind == "signal"
                ? box.VirtualFor(list, static _ => Box().Height(20), state)
                : box.VirtualFor(
                    numbers,
                    static n => n,
                    static _ => Box().Height(20),
                    state,
                    kind == "loop" ? new VirtualOptions { Loop = true } : null
                );
        }
    }

    /// <summary>
    /// A row that <see cref="VirtualListState.FocusIndex"/> makes for the focus, whose handler changes the items: the call returns,
    /// and the list goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 rows of 20 in a box of 100. A row that takes the focus sets the items: to none, or to the first ten. In
    ///   "scroll", an effect that reads the scroll offset does, and the rows take no focus.
    ///
    /// Steps:
    /// - FocusIndex(50); settle.
    ///
    /// Expected:
    /// - Nothing throws or is reported; the list has the items set.
    /// </remarks>
    /// <param name="step">What changes the items.</param>
    /// <param name="left">How many items are left.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("focus", 0)]
    [InlineData("focus", 10)]
    [InlineData("scroll", 0)]
    [InlineData("scroll", 10)]
    public async Task FocusIndex_AHandlerChangesTheItems_GoesOn(string step, int left)
    {
        var state = new VirtualListState();
        var numbers = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            if (step == "scroll")
            {
                _ = Effect.Create(() =>
                {
                    if (state.Scroll.Offset.Get().Y > 0)
                    {
                        Cut();
                    }
                });
            }

            return Box().Width(100).Height(100).Overflow(Overflow.Visible, Overflow.Scroll).VirtualFor(numbers, static n => n, _ => Row(), state);
        });
        _ = app.PumpAndSettle();

        Exception? error = Record.Exception(() => state.FocusIndex(50));
        _ = app.PumpAndSettle();

        Assert.Null(error);
        Assert.Equal(left, state.Host!.Count);

        Element Row()
        {
            Element row = Box().Height(20);
            return step == "scroll" ? row : row.Focusable().On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => Cut());
        }

        void Cut() => numbers.Set([.. Enumerable.Range(0, left)]);
    }

    /// <summary>
    /// A position past what an <see langword="int"/> counts in rows gives the last row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 rows of the fixed extent 0.001, laid out.
    ///
    /// Steps:
    /// - IndexAt of 1e30 and of the largest float.
    ///
    /// Expected:
    /// - 99 for both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IndexAt_FarPastTheRows_IsTheLast()
    {
        var state = new VirtualListState();
        var numbers = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(numbers, static n => n, static _ => Box(), state, new VirtualOptions { FixedExtent = 0.001f })
        );
        _ = app.PumpAndSettle();

        Assert.Equal((99, 99), (state.IndexAt(1e30f), state.IndexAt(float.MaxValue)));
    }
}
