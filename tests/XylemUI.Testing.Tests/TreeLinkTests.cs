using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// A node linked under itself, a node that goes, and a popup that stops taking the focus (Issue #1167).
public sealed class TreeLinkTests
{
    /// <summary>
    /// A row function that returns the box of its list, or a box around it, cannot be put in its place: it is reported, and the row is
    /// the error node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box in an outer box with no parent, and a list of one item in it, of each kind. Its row function returns the inner box, or
    ///   the outer.
    ///
    /// Steps:
    /// - Start the app.
    ///
    /// Expected:
    /// - One exception reported from building, an <see cref="InvalidOperationException"/>; the inner box has one hidden child.
    /// </remarks>
    /// <param name="kind">The kind of the list.</param>
    /// <param name="outer">Whether the row function returns the outer box.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("for", false)]
    [InlineData("for", true)]
    [InlineData("splice", false)]
    [InlineData("splice", true)]
    [InlineData("virtual", false)]
    [InlineData("loop", false)]
    public async Task Row_ThatIsAnAncestor_IsReported(string kind, bool outer)
    {
        var items = Signal.Create<IReadOnlyList<int>>([1]);
        var list = Signal.CreateList<int, int>([1], static n => n);
        Element inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            inner = Box().Width(50).Height(50).Overflow(Overflow.Visible, Overflow.Scroll);
            Element around = Box(inner);
            Element Row() => outer ? around : inner;
            _ = kind switch
            {
                "for" => inner.For(items, static n => n, _ => Row()),
                "splice" => inner.For(list, _ => Row()),
                "virtual" => inner.VirtualFor(items, static n => n, _ => Row()),
                _ => inner.VirtualFor(items, static n => n, _ => Row(), new VirtualListState(), new VirtualOptions { Loop = true }),
            };
            return around;
        });
        _ = app.PumpAndSettle();

        IReadOnlyList<ErrorReport> reports = app.TakeExceptions();
        Assert.NotEmpty(reports);
        Assert.All(reports, static report => Assert.Equal(ExceptionSource.Build, report.Source));
        Assert.All(reports, static report => Assert.IsType<InvalidOperationException>(report.Exception));
        Assert.NotEqual(inner.Node, app.Tree.Nodes.GetRef(inner.Node).FirstChild);
        Assert.False(app.Tree.Nodes.GetRef(inner.Node).FirstChild.IsNone);
    }

    /// <summary>
    /// A popup that starts to leave with the focus in it loses the focus at once, though it pushed no scope: a tooltip's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An anchor with a tooltip's popup, open, that leaves in 100 ms; its content is focusable and has the focus.
    ///
    /// Steps:
    /// - Close it and pump 50 ms.
    ///
    /// Expected:
    /// - The popup is still there; one focus-out, and no node has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TooltipWithTheFocus_StartsToLeave_LosesIt()
    {
        var open = Signal.Create(true);
        int lost = 0;
        Element content = default;
        var options = new PopupOptions { IsTooltip = true, Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100)) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Popup(
                    open,
                    () =>
                        content = Box().Width(50).Height(20).Focusable().On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => lost++),
                    options
                )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(content));

        open.Set(false);
        app.Pump(TimeSpan.FromMilliseconds(50));

        (int Popups, int Lost, bool None) leaving = (app.Popups.Count, lost, app.Tree.MainWindow.Focus.Focused.IsNone);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 1, true), leaving);
        Assert.Equal(1, lost);
    }

    /// <summary>
    /// A drop target whose node goes before the scope that made it a target keeps no entry for the node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <c>Show</c> of a box, which the root function makes a drop target, so that the target's scope is the window's.
    ///
    /// Steps:
    /// - Read the tree's drop targets; hide the box; read them.
    ///
    /// Expected:
    /// - One, then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DropTarget_NodeGoesBeforeItsScope_LeavesNoEntry()
    {
        var shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element part = default;
            Element box = Box(Show(shown, () => part = Box().Width(10).Height(10)));
            _ = part.DropTarget(new DropTargetOptions<string> { Drop = static (in DragEvent<string> _) => { } });
            return box;
        });
        _ = app.PumpAndSettle();
        int before = app.Tree.DropTargets!.Count;

        shown.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 0), (before, app.Tree.DropTargets!.Count));
    }
}
