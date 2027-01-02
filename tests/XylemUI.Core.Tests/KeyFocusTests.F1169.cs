namespace XylemUI.Tests;

// The moves of the focus that a focus handler asks for when no move of the focus sent its event (Issue #1169): the node was removed,
// or the window's activation changed.
public sealed partial class KeyFocusTests
{
    /// <summary>
    /// A focus-out handler of a node that stops taking the focus moves the focus at once, and a later move goes where it is asked to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each way, a new window with a focused box whose focus-out focuses a second box, and a third box.
    ///
    /// Steps:
    /// - Remove the box; hide it; make it not focusable. After each, focus the third box.
    ///
    /// Expected:
    /// - The second box has the focus after the first step, and gets one focus-in; then the third has it.
    /// </remarks>
    /// <param name="way">How the box stops taking the focus.</param>
    [Theory]
    [InlineData("remove")]
    [InlineData("hide")]
    [InlineData("not focusable")]
    public void Lose_AFocusOutHandlerFocusesAnotherNode_MovesAtOnce(string way) =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle second, NodeHandle third) = ThreeBoxes();
            var log = new List<string>();
            scene.LogFocus(second, "second", log);
            scene.Tree.AddFocusHandler(box, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) =>
                scene.Tree.MainWindow.Focus.Focus(second)
            );

            switch (way)
            {
                case "remove":
                    scene.Tree.Remove(box);
                    break;
                case "hide":
                    scene.Hide(box);
                    break;
                default:
                    scene.Tree.SetFocusable(box, false);
                    break;
            }

            Assert.Equal(second, scene.Tree.MainWindow.Focus.Focused);
            Assert.True(scene.Has(second, PseudoState.Focused));
            Assert.Equal(["in second"], log);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(third));
            Assert.Equal(third, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A focus-out handler that focuses a node of the subtree being removed moves nothing, then or later; one that focuses a
    /// descendant of a node that stops being focusable moves there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a focused box that has a focusable child, whose focus-out focuses the child, and other boxes.
    ///
    /// Steps:
    /// - Remove the box in the first window, and focus the third box. Make the box not focusable in the second window.
    ///
    /// Expected:
    /// - No node has the focus after the removal; then the third box has it. The child has the focus in the second window.
    /// </remarks>
    [Fact]
    public void Lose_AFocusOutHandlerFocusesADescendant_MovesOnlyWhenItStays() =>
        ui.Invoke(() =>
        {
            (Scene removed, NodeHandle box, NodeHandle third) = WithChild(out _);
            removed.Tree.Remove(box);
            Assert.True(removed.Tree.MainWindow.Focus.Focused.IsNone);
            Assert.True(removed.Tree.MainWindow.Focus.Focus(third));
            Assert.Equal(third, removed.Tree.MainWindow.Focus.Focused);

            (Scene kept, box, _) = WithChild(out NodeHandle child);
            kept.Tree.SetFocusable(box, false);
            Assert.Equal(child, kept.Tree.MainWindow.Focus.Focused);

            static (Scene Scene, NodeHandle Box, NodeHandle Third) WithChild(out NodeHandle child)
            {
                (Scene scene, NodeHandle box, _, NodeHandle third) = ThreeBoxes();
                NodeHandle inner = scene.Focusable(box, 5, 5, 10, 10);
                scene.Tree.AddFocusHandler(box, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent e) =>
                {
                    if (e.TargetNode != inner)
                    {
                        _ = scene.Tree.MainWindow.Focus.Focus(inner);
                    }
                });
                child = inner;
                return (scene, box, third);
            }
        });

    /// <summary>
    /// A node that stops being focusable leaves the focus where it is when a descendant has it (Issue #2271).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box with a focusable child, which has the focus and logs.
    ///
    /// Steps:
    /// - Make the box not focusable.
    ///
    /// Expected:
    /// - The child has the focus and its state, and got no event.
    /// </remarks>
    [Fact]
    public void SetFocusable_FalseAroundTheFocus_KeepsIt() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, _, _) = ThreeBoxes();
            NodeHandle child = scene.Focusable(box, 5, 5, 10, 10);
            var log = new List<string>();
            Assert.True(scene.Tree.MainWindow.Focus.Focus(child));
            scene.LogFocus(child, "child", log);

            scene.Tree.SetFocusable(box, false);

            Assert.Equal(child, scene.Tree.MainWindow.Focus.Focused);
            Assert.True(scene.Has(child, PseudoState.Focused));
            Assert.Empty(log);
        });

    /// <summary>
    /// A node a handler focuses while the window's activation changes takes the focus: with its focus-in when the window becomes
    /// active, and kept until the window is active again when it stops being active.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box whose focus-out focuses a second box, whose focus-in focuses a third. The second and the third log.
    ///
    /// Steps:
    /// - Make the window not active; make it active; focus the box.
    ///
    /// Expected:
    /// - Not active: the second box is kept as the focused one, with no focus state and no event. Active: "in second", "out second",
    ///   "in third", and the third box has the focus. Then the box takes it, not a box asked for before.
    /// </remarks>
    [Fact]
    public void SetActive_AHandlerFocusesAnotherNode_TakesTheFocusWhileActive() =>
        ui.Invoke(() =>
        {
            (Scene scene, NodeHandle box, NodeHandle second, NodeHandle third) = ThreeBoxes();
            var log = new List<string>();
            scene.LogFocus(second, "second", log);
            scene.LogFocus(third, "third", log);
            scene.Tree.AddFocusHandler(box, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) =>
                scene.Tree.MainWindow.Focus.Focus(second)
            );
            scene.Tree.AddFocusHandler(second, FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) =>
                scene.Tree.MainWindow.Focus.Focus(third)
            );

            scene.Input.SetActive(false);
            Assert.Equal(second, scene.Tree.MainWindow.Focus.Focused);
            Assert.False(scene.Has(second, PseudoState.Focused));
            Assert.Empty(log);

            scene.Input.SetActive(true);
            Assert.Equal(third, scene.Tree.MainWindow.Focus.Focused);
            Assert.True(scene.Has(third, PseudoState.Focused));
            Assert.Equal(["in second", "out second", "in third"], log);

            Assert.True(scene.Tree.MainWindow.Focus.Focus(box));
            Assert.Equal(box, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A focus-out handler of a row that goes with other rows moves the focus to none of them, whichever is taken out first: not when
    /// the list becomes empty, and not when the block goes away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each list, a window with a box filled from 12 items by For or VirtualFor, over a signal, a ListSignal, or as a loop. Each
    ///   row is 20 high and focusable. The focused row's focus-out focuses another row: the second one's the first, or the first one's
    ///   the second. The other row logs.
    ///
    /// Steps:
    /// - Empty the items, or dispose the list's scope; run the frame asked for.
    ///
    /// Expected:
    /// - No node has the focus, and the other row got no focus event.
    /// </remarks>
    /// <param name="list">The list.</param>
    /// <param name="way">How the rows go.</param>
    /// <param name="first">Whether the first row has the focus, not the second.</param>
    [Theory]
    [MemberData(nameof(RemovedRows))]
    public void Lose_AFocusOutHandlerFocusesARowThatGoesToo_MovesNowhere(string list, string way, bool first) =>
        ui.Invoke(() =>
        {
            (Scene scene, List<NodeHandle> rows, Action<int[]> set, ScopeHandle scope) = WithRows(list);
            (NodeHandle focused, NodeHandle other) = first ? (rows[0], rows[1]) : (rows[1], rows[0]);
            var log = new List<string>();
            scene.LogFocus(other, "other", log);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(focused));
            scene.Tree.AddFocusHandler(focused, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) =>
                scene.Tree.MainWindow.Focus.Focus(other)
            );

            if (way == "empty")
            {
                set([]);
            }
            else
            {
                Scope.Dispose(scope);
            }

            scene.Draw();

            Assert.True(scene.Tree.MainWindow.Focus.Focused.IsNone);
            Assert.Empty(log);
        });

    /// <summary>
    /// A focus-out handler of a row that goes moves the focus to a row that stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each list but the loop, which makes all its rows again, the window of the test above. The first row has the focus, and its
    ///   focus-out focuses the third one, which logs.
    ///
    /// Steps:
    /// - Set the items to the third one alone; run the frame asked for.
    ///
    /// Expected:
    /// - The third row has the focus, and got one focus-in.
    /// </remarks>
    /// <param name="list">The list.</param>
    [Theory]
    [InlineData("For")]
    [InlineData("For, list signal")]
    [InlineData("VirtualFor")]
    [InlineData("VirtualFor, list signal")]
    public void Lose_AFocusOutHandlerFocusesARowThatStays_MovesToIt(string list) =>
        ui.Invoke(() =>
        {
            (Scene scene, List<NodeHandle> rows, Action<int[]> set, _) = WithRows(list);
            var log = new List<string>();
            scene.LogFocus(rows[2], "third", log);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(rows[0]));
            scene.Tree.AddFocusHandler(rows[0], FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) =>
                scene.Tree.MainWindow.Focus.Focus(rows[2])
            );

            set([2]);
            scene.Draw();

            Assert.Equal(rows[2], scene.Tree.MainWindow.Focus.Focused);
            Assert.Equal(["in third"], log);
        });

    // The lists, the ways their rows go, and which row has the focus.
    public static TheoryData<string, string, bool> RemovedRows()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (string list in (string[])["For", "For, list signal", "VirtualFor", "VirtualFor, list signal", "VirtualFor, loop"])
        {
            foreach (string way in (string[])["empty", "dispose"])
            {
                data.Add(list, way, true);
                data.Add(list, way, false);
            }
        }

        return data;
    }

    // An active window with a list of 12 focusable rows 20 high in a box of 200 x 100: the rows in the order they were made, what sets
    // the items, and the list's scope.
    private static (Scene Scene, List<NodeHandle> Rows, Action<int[]> Set, ScopeHandle Scope) WithRows(string list)
    {
        var scene = new Scene();
        var rows = new List<NodeHandle>();
        int[] start = [.. Enumerable.Range(0, 12)];
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(start);
        ListSignal<int, int> spliced = Signal.CreateList<int, int>(start, static i => i);
        UiWindow.Current = scene.Tree.MainWindow;
        ScopeHandle scope;
        try
        {
            scope = Scope.Create(() =>
            {
                Element box = Elements.Box().Width(200).Height(100);
                Element Scroller() => box.Overflow(Overflow.Visible, Overflow.Scroll);
                _ = list switch
                {
                    "For" => box.For(items, static i => i, Row),
                    "For, list signal" => box.For(spliced, Row),
                    "VirtualFor" => Scroller().VirtualFor(items, static i => i, Row),
                    "VirtualFor, list signal" => Scroller().VirtualFor(spliced, Row),
                    _ => Scroller().VirtualFor(items, static i => i, Row, options: new VirtualOptions { Loop = true }),
                };
                scene.Tree.AppendChild(scene.Root, box.Node);
            });
        }
        finally
        {
            UiWindow.Current = null;
        }

        scene.Start();
        return (scene, rows, Set, scope);

        Element Row(IReadOnlySignal<int> item)
        {
            Element row = Elements.Box().Height(20).Focusable();
            rows.Add(row.Node);
            return row;
        }

        void Set(int[] next)
        {
            if (list.EndsWith("list signal", StringComparison.Ordinal))
            {
                spliced.Set(next);
            }
            else
            {
                items.Set(next);
            }
        }
    }

    // An active window with three focusable boxes, the first of which has the focus.
    private static (Scene Scene, NodeHandle Box, NodeHandle Second, NodeHandle Third) ThreeBoxes()
    {
        var scene = new Scene();
        NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
        NodeHandle second = scene.Focusable(scene.Root, 70, 10, 50, 50);
        NodeHandle third = scene.Focusable(scene.Root, 130, 10, 50, 50);
        scene.Start();
        Assert.True(scene.Tree.MainWindow.Focus.Focus(box));
        return (scene, box, second, third);
    }
}
