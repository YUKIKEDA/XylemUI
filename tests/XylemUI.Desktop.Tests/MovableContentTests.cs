using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// A content that moves between places (row RP1, design §2.7, "移せる中身"): what it keeps, who owns it, when its effects wait, the box
// of a place, and the mistakes it refuses. The window is 400 × 300.
public sealed class MovableContentTests
{
    /// <summary>
    /// A move in one frame keeps the content's nodes and state: the render runs once, and the focus, the scroll position, the text, its
    /// undo history, and the accessibility node stay; no focus-out is raised.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show with a place of the content in each part. The content is a text field over a list 40 high that scrolls 400. The field
    ///   has the focus and "ab" typed; the list is scrolled to 60.
    ///
    /// Steps:
    /// - Switch the Show and settle. Type "c". Undo until nothing is left to undo.
    ///
    /// Expected:
    /// - The field's node is the same and has the focus, with no focus-out; the list is at 60; the text is "abc", then empty; the
    ///   render ran once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_KeepsNodesFocusScrollAndUndo()
    {
        var left = Signal.Create(true);
        var text = Signal.Create(string.Empty);
        int renders = 0;
        int lost = 0;
        Element field = default;
        ScrollState scroll = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            scroll = new ScrollState();
            var content = MovableContent.Create(() =>
            {
                renders++;
                field = TextField(text).Width(200);
                return Column(field, Box(Box().Height(400)).Height(40).Overflow(Overflow.Visible, Overflow.Scroll).ScrollState(scroll));
            });
            return Show(left, () => Row(content.Place(), Box().Width(10)), () => Column(Box().Height(30), content.Place()));
        });
        Assert.True(app.Focus(field));
        _ = app.Keyboard.Type("a");
        _ = app.Keyboard.Type("b");
        scroll.ScrollTo(new Vector2(0, 60));
        _ = app.PumpAndSettle();
        NodeHandle node = field.Node;
        app.Tree.AddFocusHandler(node, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => lost++);

        left.Set(false);
        _ = app.PumpAndSettle();

        Assert.True(app.Tree.Nodes.IsAlive(node));
        Assert.Equal(node, app.Tree.MainWindow.Focus.Focused);
        Assert.Equal((1, 0), (renders, lost));
        Assert.Equal(60, scroll.Offset.Get().Y);
        _ = app.Keyboard.Type("c");
        Assert.Equal("abc", text.Peek());
        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Z, KeyModifiers.Control);
        }

        Assert.Equal(string.Empty, text.Peek());
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A composition of the input method and a captured pointer go on through a move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A content of a text field and a box that counts the pointer's moves and cancels, in one of two places. The field has the focus.
    ///
    /// Steps:
    /// - Compose "と"; switch the place and settle; commit "戸". Press the box, switch the place again and settle, move the pointer out
    ///   of the box, and release it.
    ///
    /// Expected:
    /// - The composition goes on after the first switch, and the text is "戸". The box gets the move from outside it, and no cancel.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_KeepsTheCompositionAndTheCapture()
    {
        var left = Signal.Create(true);
        var text = Signal.Create(string.Empty);
        int moves = 0;
        int cancels = 0;
        Element field = default;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var content = MovableContent.Create(() =>
            {
                field = TextField(text).Width(200);
                box = Box().Width(40).Height(40);
                return Column(field, box);
            });
            return Show(left, () => Row(content.Place()), () => Column(Box().Height(30), content.Place()));
        });
        app.Tree.AddPointerHandler(box.Node, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(box));
        app.Tree.AddPointerHandler(box.Node, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent _) => moves++);
        app.Tree.AddPointerHandler(box.Node, PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => cancels++);
        Assert.True(app.Focus(field));
        _ = app.Ime.Compose("と", cursor: 1);

        left.Set(false);
        _ = app.PumpAndSettle();

        Assert.True(app.Ime.IsComposing);
        _ = app.Ime.Commit("戸");
        Assert.Equal("戸", text.Peek());

        Rect at = app.Tree.WindowBoxOf(box.Node);
        app.Pointer.Move((int)at.X + 5, (int)at.Y + 5);
        app.Pointer.Down();
        left.Set(true);
        _ = app.PumpAndSettle();
        moves = 0;
        app.Pointer.Move(390, 290);

        Assert.Equal((1, 0), (moves, cancels));
        app.Pointer.Up();
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A content that holds another keeps the focus inside the inner one when it moves out of a place that is hidden in the same frame; the
    /// inner one loses it when the outer one stays there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An inner content, a focused box, placed in an outer content; a page with a place of the outer one, and another place beside it,
    ///   which a signal switches.
    ///
    /// Steps:
    /// - Hide the page and show the other place in one frame. Show the page and hide the other place in one frame. Hide
    ///   the page alone; settle.
    ///
    /// Expected:
    /// - The box has the focus after the first two, with no focus-out, and none has it after the last.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_OfAContentInAContent_OutOfAHiddenPage_KeepsTheFocus()
    {
        var beside = Signal.Create(false);
        Element box = default;
        Element page = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var inner = MovableContent.Create(() => box = Box().Width(20).Height(20).Focusable(), "Inner");
            var outer = MovableContent.Create(() => Column(inner.Place()), "Outer");
            return Column(page = Column(Show(Computed.Create(() => !beside.Get()), () => outer.Place())), Show(beside, () => outer.Place()));
        });
        void Hide(bool hidden) => app.Tree.SetStyle(page.Node, app.Tree.WrittenStyleOf(page.Node) with { Hidden = hidden });
        int lost = 0;
        app.Tree.AddFocusHandler(box.Node, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => lost++);
        Assert.True(app.Focus(box));

        Hide(true);
        beside.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle beyond = app.Tree.MainWindow.Focus.Focused;
        Hide(false);
        beside.Set(false);
        _ = app.PumpAndSettle();
        NodeHandle back = app.Tree.MainWindow.Focus.Focused;
        int lostWhileMoved = lost;
        Hide(true);
        _ = app.PumpAndSettle();

        Assert.Equal((box.Node, box.Node, 0), (beyond, back, lostWhileMoved));
        Assert.True(app.Tree.MainWindow.Focus.Focused.IsNone);
        Assert.Equal(1, lost);
    }

    /// <summary>
    /// A content placed nowhere at the end of a frame is kept: its effects wait, run once when it is placed again, and the focus in it is
    /// lost.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A content with an effect that reads a signal, and a focused box, in a place that a Show takes away.
    ///
    /// Steps:
    /// - Hide the place and settle; write the signal twice, settling each time. Show the place and settle.
    ///
    /// Expected:
    /// - The focus is lost; the effect does not run while the content is nowhere, and runs once after, with the last value. The box is
    ///   the same node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Nowhere_KeepsTheContent_AndItsEffectsWait()
    {
        var shown = Signal.Create(true);
        var value = Signal.Create(0);
        var seen = new List<int>();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var content = MovableContent.Create(() =>
            {
                _ = Effect.Create(() => seen.Add(value.Get()));
                return box = Box().Width(20).Height(20).Focusable();
            });
            return Column(Show(shown, () => Column(content.Place())));
        });
        Assert.True(app.Focus(box));

        shown.Set(false);
        _ = app.PumpAndSettle();
        Assert.True(app.Tree.Nodes.IsAlive(box.Node));
        Assert.True(app.Tree.MainWindow.Focus.Focused.IsNone);
        value.Set(1);
        _ = app.PumpAndSettle();
        value.Set(2);
        _ = app.PumpAndSettle();
        Assert.Equal([0], seen);

        shown.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal([0, 2], seen);
        Assert.Equal(20, app.Tree.WindowBoxOf(box.Node).Width);
        value.Set(3);
        Assert.Equal([0, 2, 3], seen);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The scope that made a content ends: the content goes with it when it is shown nowhere else, and stays while it is; then it goes
    /// away once it is shown nowhere. The values provided around its making are found all that time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two makers in Shows that provide 7: the first content is placed in its maker, the second outside, in a Show of its own. The
    ///   second has a Show inside whose part reads the provided value.
    ///
    /// Steps:
    /// - End both makers and settle. Open the part inside the second content. Take the second's place away and settle.
    ///
    /// Expected:
    /// - The first content's scope ends with its maker. The second's does not, and its part reads 7; it ends with its place.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MakerEnds_TheContentStaysWhileItIsPlaced()
    {
        var given = new Context<int>(0);
        var made = Signal.Create(true);
        var placed = Signal.Create(false);
        var inner = Signal.Create(false);
        var log = new List<string>();
        MovableContent kept = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Show(made, () =>
                    given.Provide(7, () =>
                    {
                        var own = MovableContent.Create(() =>
                        {
                            Scope.OnCleanup(() => log.Add("own"));
                            return Box();
                        });
                        kept = MovableContent.Create(() =>
                        {
                            Scope.OnCleanup(() => log.Add("kept"));
                            return Column(Show(inner, () =>
                                {
                                    log.Add($"read {given.Use()}");
                                    return Box();
                                }));
                        });
                        return Column(own.Place());
                    })
                ),
                Show(placed, () => Column(kept.Place()))
            )
        );
        placed.Set(true);
        _ = app.PumpAndSettle();

        made.Set(false);
        _ = app.PumpAndSettle();
        Assert.Equal(["own"], log);
        inner.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal(["own", "read 7"], log);

        placed.Set(false);
        _ = app.PumpAndSettle();
        Assert.Equal(["own", "read 7", "kept"], log);
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// A content's effects wait by the page it is shown on and not by the page that made it: moved off a hidden page they run, with what
    /// waited there, and moved onto one they wait.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Stack of two pages, "a" and "b", with "a" shown. Page "a" makes a content whose effect reads a signal; it is placed on page
    ///   "a", on page "b", or beside the stack, by a signal.
    ///
    /// Steps:
    /// - Show it beside the stack, hide page "a", and write 1. Move it onto the hidden page "a" and write 2. Move it beside the stack.
    ///
    /// Expected:
    /// - 1 is seen at once; 2 is not seen on the hidden page, and is seen once after the last move.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Effects_FollowThePlace_NotTheMaker()
    {
        var pages = Signal.Create<IReadOnlyList<string>>(["a", "b"]);
        var page = Signal.Create("a");
        var beside = Signal.Create(false);
        var value = Signal.Create(0);
        var seen = new List<int>();
        MovableContent content = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Stack(
                    pages,
                    static p => p,
                    page,
                    p =>
                    {
                        if (p.Get() != "a")
                        {
                            return Box();
                        }

                        content = MovableContent.Create(() =>
                        {
                            _ = Effect.Create(() => seen.Add(value.Get()));
                            return Box().Width(20).Height(20);
                        });
                        return Column(Show(beside, () => Box(), () => Column(content.Place())));
                    }
                ),
                Show(beside, () => Column(content.Place()))
            )
        );
        beside.Set(true);
        _ = app.PumpAndSettle();
        page.Set("b");
        _ = app.PumpAndSettle();
        value.Set(1);
        _ = app.PumpAndSettle();
        Assert.Equal([0, 1], seen);

        // The page "a" is hidden, and its Show waits with it: the content is nowhere, which holds the effect the same.
        beside.Set(false);
        _ = app.PumpAndSettle();
        value.Set(2);
        _ = app.PumpAndSettle();
        Assert.Equal([0, 1], seen);

        beside.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal([0, 1, 2], seen);
    }

    /// <summary>
    /// On a hidden page a placed content waits as the rest of the page does, and what waited runs when the content moves to a page shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Stack of two pages with "a" shown; a content made outside is placed on page "a", with an effect that reads a signal.
    ///
    /// Steps:
    /// - Show page "b"; write 1. Place the content outside the stack. Write 2.
    ///
    /// Expected:
    /// - 1 is not seen while page "a" is hidden, is seen once after the move, and 2 is seen at once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeldOnAHiddenPage_RunsAfterTheMove()
    {
        var pages = Signal.Create<IReadOnlyList<string>>(["a", "b"]);
        var page = Signal.Create("a");
        var beside = Signal.Create(false);
        var value = Signal.Create(0);
        var seen = new List<int>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var content = MovableContent.Create(() =>
            {
                _ = Effect.Create(() => seen.Add(value.Get()));
                return Box().Width(20).Height(20);
            });
            return Column(
                Stack(pages, static p => p, page, p => p.Get() == "a" ? Column(content.Place()) : Box()),
                Show(beside, () => Column(content.Place()))
            );
        });
        page.Set("b");
        _ = app.PumpAndSettle();
        value.Set(1);
        _ = app.PumpAndSettle();
        Assert.Equal([0], seen);

        beside.Set(true);
        Assert.Equal([0, 1], seen);
        value.Set(2);
        Assert.Equal([0, 1, 2], seen);

        // The page still holds its place: the frame's end finds two.
        _ = app.PumpAndSettle();
        _ = Assert.IsType<InvalidOperationException>(Assert.Single(app.TakeExceptions()).Exception);
    }

    /// <summary>
    /// A content placed in two places is refused at the end of the frame and not before: the new place may come first and the old one go
    /// later in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A content placed in one of two Shows, each with a condition of its own.
    ///
    /// Steps:
    /// - Open the second, then close the first, and settle. Open the first with the second still open, and settle. Close the second.
    ///
    /// Expected:
    /// - The first step reports nothing. The second reports one InvalidOperationException, and the content is in the last place. After
    ///   the third nothing more is reported.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoPlaces_AreReportedAtTheEndOfTheFrame()
    {
        var first = Signal.Create(true);
        var second = Signal.Create(false);
        Element box = default;
        Element firstPlace = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var content = MovableContent.Create(() => box = Box().Width(20).Height(20));
            return Column(Show(first, () => firstPlace = content.Place()), Show(second, () => content.Place()));
        });
        second.Set(true);
        first.Set(false);
        _ = app.PumpAndSettle();
        Assert.Empty(app.TakeExceptions());

        first.Set(true);
        _ = app.PumpAndSettle();
        _ = Assert.IsType<InvalidOperationException>(Assert.Single(app.TakeExceptions()).Exception);
        Assert.Equal(firstPlace.Node, app.Tree.Nodes.GetRef(box.Node).Parent);

        second.Set(false);
        _ = app.PumpAndSettle();
        Assert.Empty(app.TakeExceptions());
        Assert.Equal(20, app.Tree.WindowBoxOf(box.Node).Width);
    }

    /// <summary>
    /// A place takes the content's size when it has none of its own, and once its content is elsewhere it takes no room and no gap, in a
    /// row and in a column, as the first, the middle, or the last child, even with a size of its own; the size set on a place stays with
    /// it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row or a column with a gap of 4, aligned to the start: two boxes of 10 × 10 and a place, as the first, the middle, or the last
    ///   child. The content is 50 × 20. A Show beside it holds a second place of the width 120. In the second run the first place has a
    ///   width and a height of 30, and is shown again after the move, as a container's own setting does.
    ///
    /// Steps:
    /// - Lay out. Open the second place and read the container's length along its direction. Close it, and put the content back by a
    ///   new first place, made by a Show whose condition switches.
    ///
    /// Expected:
    /// - The first place is 50 × 20, or 30 × 30. With the content away, the container is 10 + 4 + 10 long. The content is 120 wide
    ///   there. After the way back the container is as long as at first.
    /// </remarks>
    /// <param name="row">Whether the container is a row.</param>
    /// <param name="index">Where the place is among its children.</param>
    /// <param name="sized">Whether the place has a size of its own.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, 0, false)]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, false)]
    [InlineData(false, 0, false)]
    [InlineData(false, 1, false)]
    [InlineData(false, 2, false)]
    [InlineData(true, 1, true)]
    [InlineData(false, 1, true)]
    public async Task Place_TakesTheContentsSize_AndLeavesNoRoomAndNoGap(bool row, int index, bool sized)
    {
        var second = Signal.Create(false);
        var turn = Signal.Create(true);
        Element place = default;
        Element holder = default;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var movable = MovableContent.Create(() => content = Box(Box().Width(50).Height(20)));
            Element Placed()
            {
                place = movable.Place();
                return sized ? place.Width(30).Height(30) : place;
            }

            var children = new List<Element> { Box().Width(10).Height(10), Box().Width(10).Height(10) };
            children.Insert(index, Show(turn, Placed, Placed));
            Element[] all = [.. children];
            holder = (row ? Row(all) : Column(all)).Gap(4).AlignItems(AlignItems.Start);
            return Column(holder, Show(second, () => movable.Place().Width(120))).AlignItems(AlignItems.Start);
        });
        Rect before = app.Tree.WindowBoxOf(place.Node);
        float length = LengthOf(app, holder, row);
        float part = row ? before.Width : before.Height;
        Assert.Equal(sized ? (30f, 30f) : (50f, 20f), (before.Width, before.Height));
        Assert.Equal(10 + 4 + 10 + 4 + part, length);

        second.Set(true);
        _ = app.PumpAndSettle();
        _ = app.TakeExceptions();
        app.Tree.SetStyle(place.Node, app.Tree.Nodes.GetRef(place.Node).Layout.Style with { Hidden = false });
        _ = app.PumpAndSettle();
        Assert.Equal(10 + 4 + 10, LengthOf(app, holder, row));
        Assert.Equal(120, app.Tree.WindowBoxOf(content.Node).Width);

        turn.Set(false);
        second.Set(false);
        _ = app.PumpAndSettle();
        _ = app.TakeExceptions();
        Assert.Equal(length, LengthOf(app, holder, row));

        static float LengthOf(HeadlessApp app, Element holder, bool row)
        {
            Rect box = app.Tree.WindowBoxOf(holder.Node);
            return row ? box.Width : box.Height;
        }
    }

    /// <summary>
    /// The box of a place is nothing to a screen reader, takes no focus, and takes no pointer: only what is in it does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A place 100 × 100 in a column, whose content has one button at its top; an empty one after the content moved away.
    ///
    /// Steps:
    /// - Read whether the box can take the focus and has a node for accessibility, and what is hit at the place's lower right.
    ///
    /// Expected:
    /// - No focus, no accessibility node, and no hit on the box, with the content and without it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PlaceBox_IsNothingToAReaderTheFocusAndThePointer()
    {
        var away = Signal.Create(false);
        Element place = default;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var movable = MovableContent.Create(() => Column(button = Button("Run", () => { })));
            return Column(place = movable.Place().Width(100).Height(100), Show(away, () => movable.Place()));
        });
        for (int i = 0; i < 2; i++)
        {
            Assert.False(app.Tree.MainWindow.Focus.CanFocus(place.Node));
            Assert.True(app.Tree.MainWindow.Focus.CanFocus(button.Node));
            Assert.NotEqual(place.Node, app.Frames.List.HitTest(90, 90));
            Assert.Null(app.Tree.Nodes.GetRef(place.Node).Input);
            Element read = Assert.Single(app.FindByRole(SemanticsRole.Button, "Run"));
            Assert.Equal(button.Node, read.Node);
            away.Set(true);
            _ = app.PumpAndSettle();
            _ = app.TakeExceptions();
        }
    }

    /// <summary>
    /// What a content takes from its ancestors is that of the new place: the text's size, and whether it is disabled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A content of a text and a focusable box, in a place whose parent has a font size of 10 and is disabled, or in one whose parent
    ///   has a font size of 30 and is not.
    ///
    /// Steps:
    /// - Move it from the first to the second and back.
    ///
    /// Expected:
    /// - The text is three times as high in the second, and as at first after the way back; the box is disabled in the first alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_TakesTheTextStyleAndDisabledOfTheNewPlace()
    {
        var first = Signal.Create(true);
        Element text = default;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var movable = MovableContent.Create(() => Column(text = Elements.Text("Run"), box = Box().Width(5).Height(5).Focusable()));
            return Column(Show(first, () => Column(movable.Place()).FontSize(10).Disabled(), () => Column(movable.Place()).FontSize(30)));
        });
        float small = app.Tree.WindowBoxOf(text.Node).Height;
        Assert.False(app.Tree.MainWindow.Focus.CanFocus(box.Node));

        first.Set(false);
        _ = app.PumpAndSettle();
        Assert.InRange(app.Tree.WindowBoxOf(text.Node).Height, small * 2.5f, small * 3.5f);
        Assert.True(app.Tree.MainWindow.Focus.CanFocus(box.Node));

        first.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal(small, app.Tree.WindowBoxOf(text.Node).Height);
        Assert.False(app.Tree.MainWindow.Focus.CanFocus(box.Node));
    }

    /// <summary>
    /// A move costs the places' siblings no more than a Show's swap does: the same number of texts measured and of draw functions run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The same tree in two windows: a column of a text with a draw function, a Show of a box 50 × 20 against another of the
    ///   same size, and a text with a draw function. In one the parts are places of one content, in the other boxes made again.
    ///
    /// Steps:
    /// - Switch the Show and settle; count the texts measured and the draw functions run in the siblings.
    ///
    /// Expected:
    /// - The counts of the move are not greater than those of the swap, and no sibling's text is measured.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_CostsTheSiblingsNoMoreThanASwap()
    {
        (int Measured, int Drawn) move = await SwitchAsync(moves: true);
        (int Measured, int Drawn) swap = await SwitchAsync(moves: false);

        Assert.Equal(0, move.Measured);
        Assert.True(move.Drawn <= swap.Drawn, $"move {move.Drawn}, swap {swap.Drawn}");

        static async Task<(int Measured, int Drawn)> SwitchAsync(bool moves)
        {
            var first = Signal.Create(true);
            int drawn = 0;
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                static Element Part() => Box().Width(50).Height(20);
                var movable = MovableContent.Create(Part);
                Element Shown() => moves ? movable.Place() : Part();
                Element Sibling() => Box(Elements.Text("Beside")).Draw((_, _) => drawn++);
                return Column(Sibling(), Show(first, Shown, Shown), Sibling());
            });
            int measured = app.Tree.TextsMeasured;
            drawn = 0;
            first.Set(false);
            _ = app.PumpAndSettle();
            return (app.Tree.TextsMeasured - measured, drawn);
        }
    }

    /// <summary>
    /// A content moved to where nobody sees it, or where it is disabled, is as if its page had been hidden or disabled where it was: the
    /// focus and the composition in it end, and the capture does as it does there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes, the first with a text field, which has the focus and composes, and a box that has captured the pointer. The field and
    ///   the box are in a content that a Show moves to the second box, or in the first box itself.
    ///
    /// Steps:
    /// - Hide or disable the second box and move the content into it, in that order or the other within one frame; or, with no move, hide
    ///   or disable the first box. Settle. Move the pointer. Move the content back, or show or enable the first box, and settle.
    ///
    /// Expected:
    /// - Both ways the field has no focus and is not the input method's, its handler was called for one focus-out when it is hidden
    ///   and for none when it is disabled, and the captured box got as many moves and cancels as in the other way. The focus does not come back by itself.
    /// </remarks>
    /// <param name="disable">Whether the box is disabled, and not hidden.</param>
    /// <param name="after">Whether the box is hidden or disabled after the content is placed in it.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MoveOutOfSight_EndsTheFocusAndTheComposition_AsHidingItsPageDoes(bool disable, bool after)
    {
        (int Lost, int Moves, int Cancels) moved = await LeaveAsync(moves: true, disable, after);
        (int Lost, int Moves, int Cancels) hidden = await LeaveAsync(moves: false, disable, after);

        // A disabled node's handlers are not called, the one of its own focus-out neither.
        Assert.Equal(disable ? 0 : 1, moved.Lost);
        Assert.Equal(hidden, moved);

        static async Task<(int Lost, int Moves, int Cancels)> LeaveAsync(bool moves, bool disable, bool after)
        {
            var first = Signal.Create(true);
            Element left = default;
            Element right = default;
            Element field = default;
            Element box = default;
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                Element Page() => Column(field = TextField(Signal.Create(string.Empty)).Width(200), box = Box().Width(40).Height(40));
                var content = MovableContent.Create(Page);
                left = Column(moves ? Show(first, () => content.Place()) : Page());
                right = Column(Show(first, () => Box(), () => moves ? content.Place() : Box()));
                return Column(left, right);
            });
            int lost = 0;
            int moved = 0;
            int cancels = 0;
            app.Tree.AddFocusHandler(field.Node, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => lost++);
            app.Tree.AddPointerHandler(box.Node, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(box));
            app.Tree.AddPointerHandler(box.Node, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent _) => moved++);
            app.Tree.AddPointerHandler(box.Node, PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => cancels++);
            Rect at = app.Tree.WindowBoxOf(box.Node);
            app.Pointer.Move((int)at.X + 5, (int)at.Y + 5);
            app.Pointer.Down();
            Assert.True(app.Focus(field));
            _ = app.Ime.Compose("と", cursor: 1);
            (lost, moved) = (0, 0);

            Element page = moves ? right : left;
            if (after)
            {
                first.Set(false);
                Leave(on: true);
            }
            else
            {
                Leave(on: true);
                first.Set(false);
            }

            _ = app.PumpAndSettle();
            Assert.True(app.Tree.MainWindow.Focus.Focused.IsNone);
            Assert.False(app.Ime.IsAttached);
            Assert.False(app.Tree.MainWindow.Focus.CanFocus(field.Node));
            app.Pointer.Move(390, 290);
            (int Lost, int Moves, int Cancels) result = (lost, moved, cancels);
            app.Pointer.Up();

            Leave(on: false);
            first.Set(true);
            _ = app.PumpAndSettle();
            Assert.True(app.Tree.MainWindow.Focus.Focused.IsNone);
            Assert.True(app.Tree.MainWindow.Focus.CanFocus(field.Node));
            return result;

            void Leave(bool on)
            {
                if (disable)
                {
                    app.Tree.SetDisabled(page.Node, on);
                }
                else
                {
                    app.Tree.SetStyle(page.Node, app.Tree.Nodes.GetRef(page.Node).Layout.Style with { Hidden = on });
                }
            }
        }
    }

    /// <summary>
    /// The mistakes are refused: a content placed inside itself, placed after Dispose, and made in no scope. Dispose takes a placed
    /// content away and leaves the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A content whose render places it, a content whose Show inside places it, and a third in a place.
    ///
    /// Steps:
    /// - Mount them; open the second's Show. Dispose the third twice and settle; place it.
    ///
    /// Expected:
    /// - The first two report an InvalidOperationException each. The third's node is gone, its box stays with no child, and the place
    ///   throws ObjectDisposedException. A content made with no scope throws InvalidOperationException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Mistakes_AreRefused_AndDisposeLeavesTheBox()
    {
        var open = Signal.Create(false);
        Exception? inRender = null;
        Element box = default;
        Element place = default;
        MovableContent third = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            MovableContent first = null!;
            first = MovableContent.Create(() =>
            {
                inRender = Record.Exception(() => first.Place());
                return Box();
            });
            MovableContent second = null!;
            second = MovableContent.Create(() => Column(Show(open, () => second.Place())));
            third = MovableContent.Create(() => box = Box().Width(20).Height(20));
            return Column(first.Place(), second.Place(), place = third.Place());
        });
        _ = Assert.IsType<InvalidOperationException>(inRender);
        open.Set(true);
        _ = app.PumpAndSettle();
        _ = Assert.IsType<InvalidOperationException>(Assert.Single(app.TakeExceptions()).Exception);

        third.Dispose();
        third.Dispose();
        _ = app.PumpAndSettle();
        Assert.False(app.Tree.Nodes.IsAlive(box.Node));
        Assert.True(app.Tree.Nodes.GetRef(place.Node).FirstChild.IsNone);
        _ = Assert.Throws<ObjectDisposedException>(() => third.Place());
        _ = Assert.Throws<InvalidOperationException>(() => MovableContent.Create(() => Box()));
    }
}
