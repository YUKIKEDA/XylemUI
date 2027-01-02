using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// A virtualized list that keeps to its end (VirtualOptions.FollowEnd and BottomAligned, design §3.4, "下にそろえる一覧"). The list is a
// box of 200 x 100 at the window's top left, with rows as wide as it and 40 high unless a test says another height; its items are
// their own keys. "The end" is the largest scroll position. Each test that changes the items runs with a list signal, whose splices
// the list takes, and with a signal of a whole new list.
[Collection(UiThreadGroup.Name)]
public sealed class VirtualEndTests(UiThreadFixture ui)
{
    private static readonly VirtualOptions Follow = new() { FollowEnd = true };
    private static readonly VirtualOptions Bottom = new() { BottomAligned = true };
    private static readonly VirtualOptions Chat = new() { BottomAligned = true, FollowEnd = true };

    /// <summary>
    /// A list that follows shows its last row first, and stays at the end when an item comes, when several come at once, when the
    /// last row grows past the box, and when the box changes its size. Each takes one frame: no motion to the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10 items with FollowEnd, drawn once.
    ///
    /// Steps:
    /// - Read the position; add an item; add 5; make the last row 90, then 250 high; make the box 60, then 140 high. After each, run
    ///   one frame and read the position and where the last row ends in the window.
    ///
    /// Expected:
    /// - The position is each time the largest one, the last row ends at the box's end, and the list follows.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Following_StaysAtTheEnd_WhateverComesOrGrows(bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices, 10);
            AtEnd(100);
            scene.Set([.. scene.Items, 10]);
            AtEnd(100);
            scene.Set([.. scene.Items, 11, 12, 13, 14, 15]);
            AtEnd(100);
            scene.Grow(15, 90);
            AtEnd(100);
            scene.Grow(15, 250);
            AtEnd(100);
            scene.Height(60);
            AtEnd(60);
            scene.Height(140);
            AtEnd(140);

            void AtEnd(float box)
            {
                Rect last = scene.RowRect(scene.Items[^1]);
                Assert.Equal(box, last.Y + last.Height, 0.01f);
                Assert.Equal((scene.List.Scroll.MaxOffset.Get().Y, true), (scene.Offset, scene.List.IsFollowing.Get()));
            }
        });

    /// <summary>
    /// The least move up stops the list, whatever moves it, and the list then keeps the rows that show where they are when items come
    /// over and under them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd, drawn once, at 700; the row of item 15 has the focus for the key.
    ///
    /// Steps:
    /// - Move up as <paramref name="how"/> says, and run a frame. Note where the row at the box's start is.
    /// - Put 3 items in before the first and 2 after the last, in one change, and run a frame.
    ///
    /// Expected:
    /// - The list does not follow after the move. After the change, the noted row is at the same place in the window, and the list
    ///   does not follow.
    /// </remarks>
    /// <param name="how">What moves the list: the wheel by half a pixel or by 30, a scroll bar, Page Up, a touch, the app's
    /// ScrollTo, or its ScrollToIndex.</param>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData("half", true)]
    [InlineData("wheel", false)]
    [InlineData("bar", true)]
    [InlineData("key", false)]
    [InlineData("touch", true)]
    [InlineData("app", false)]
    [InlineData("index", true)]
    [InlineData("wheel", true)]
    public void MovingUp_StopsFollowing_AndTheRowsStay(string how, bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices, 20);
            Assert.Equal(700, scene.Offset);

            scene.Move(how);
            scene.Settle();
            float moved = scene.Offset;
            int at = scene.List.VisibleRange.Get().Start;
            int item = scene.Items[at];
            float y = scene.RowRect(item).Y;
            bool following = scene.List.IsFollowing.Get();
            scene.Set([100, 101, 102, .. scene.Items, 200, 201]);

            Assert.True(moved < 700);
            Assert.False(following);
            Assert.Equal(y, scene.RowRect(item).Y, 0.01f);
            Assert.False(scene.List.IsFollowing.Get());
        });

    /// <summary>
    /// A move down to within 1 logical pixel of the end makes the list follow again, and one that stops further away does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd, drawn once, at 700.
    ///
    /// Steps:
    /// - Turn the wheel up by 60 and run a frame; turn it down so that it is <paramref name="short"/> from the end; run a frame; add an
    ///   item and run a frame.
    ///
    /// Expected:
    /// - Within 1 pixel, the list follows and is at the new end, 740; further away, it does not follow and stays where it was.
    /// </remarks>
    /// <param name="short">How far from the end the move stops, in logical pixels.</param>
    /// <param name="follows">Whether the list follows then.</param>
    [Theory]
    [InlineData(0f, true)]
    [InlineData(1f, true)]
    [InlineData(1.5f, false)]
    public void MovingDown_ToWithinAPixelOfTheEnd_FollowsAgain(float @short, bool follows) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices: true, 20);
            scene.Wheel(-60);
            scene.Frames(1);
            bool stopped = !scene.List.IsFollowing.Get();
            scene.Wheel(60 - @short);
            scene.Frames(1);
            scene.Set([.. scene.Items, 20]);

            Assert.True(stopped);
            Assert.Equal(follows, scene.List.IsFollowing.Get());
            Assert.Equal(follows ? 740 : 700 - @short, scene.Offset);
        });

    /// <summary>
    /// ScrollToEnd goes to the end and makes the list follow again, also over items whose rows were never measured; in a list that
    /// does not follow, it only goes there, once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 200 items, the rows of the odd ones 70 high, with FollowEnd or not, drawn once; scrolled to the start.
    ///
    /// Steps:
    /// - Call ScrollToEnd; run a frame; read the position and where the last row ends; add an item, run a frame, and read the position.
    ///
    /// Expected:
    /// - The last row ends at the box's end after the first frame. After the item came, a list with FollowEnd is at the new end, and
    ///   the other one is where it was. IsFollowing is true only for the first.
    /// </remarks>
    /// <param name="follow">Whether the list follows its end.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScrollToEnd_GoesToTheEnd_AndFollowsAgain(bool follow) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(follow ? Follow : new VirtualOptions(), splices: true, 200, i => i % 2 == 0 ? 40 : 70);
            scene.List.Scroll.ScrollTo(Vector2.Zero);
            scene.Frames(1);
            bool before = scene.List.IsFollowing.Get();

            scene.List.ScrollToEnd();
            scene.Frames(1);
            Rect last = scene.RowRect(199);
            float end = scene.Offset;
            bool following = scene.List.IsFollowing.Get();
            scene.Set([.. scene.Items, 200]);

            Assert.Equal((false, 100f, follow), (before, last.Y + last.Height, following));
            if (follow)
            {
                Rect added = scene.RowRect(200);
                Assert.Equal(100, added.Y + added.Height, 0.01f);
            }
            else
            {
                Assert.Equal(100, scene.RowRect(199).Y + scene.RowRect(199).Height, 0.01f);
                Assert.True(scene.Offset <= end + 0.01f || scene.List.Scroll.MaxOffset.Get().Y > scene.Offset);
            }
        });

    /// <summary>
    /// A list that stopped follows again when its end comes to where it is: with fewer items than fill the box there is nothing to
    /// scroll down to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd, drawn once, scrolled up by 60.
    ///
    /// Steps:
    /// - Take out all but the first 2 items and run a frame; add 5 items and run a frame.
    ///
    /// Expected:
    /// - The list follows after the first change, and is at the end, 180, after the second.
    /// </remarks>
    [Fact]
    public void Stopped_FollowsAgain_WhenItsItemsFit() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices: true, 20);
            scene.Wheel(-60);
            scene.Frames(1);
            scene.Set([0, 1]);
            bool following = scene.List.IsFollowing.Get();
            scene.Set([0, 1, 20, 21, 22, 23, 24]);

            Assert.True(following);
            Assert.Equal(180, scene.Offset);
        });

    /// <summary>
    /// The rows of a list that keeps to its bottom go to the bottom of its box while they are shorter than it, with the space over
    /// them, which takes no pointer; the order of the rows, and so of Tab and of the accessibility tree, is the items'.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 2 items with BottomAligned, its box with a padding of 5, drawn once.
    ///
    /// Steps:
    /// - Read the rows' boxes, their positions from the state and the items at 0, 10, and 50, what is hit in the space and on the
    ///   first row, and the order of the box's children; add an item, then grow the box to 200; read the first row's top each time.
    ///
    /// Expected:
    /// - The rows start at 15 and 55 (100 less the padding of 5 and 80 of rows), the last ends at 95; the state's positions are 10 and
    ///   50, which leave out the padding, and its items 0, 0, and 1; the space hits no row, the row
    ///   itself; the children are in the items' order. With 3 rows, which do not fit, the last row ends at the box's inner end; in the
    ///   box of 200, the first starts at 75.
    /// </remarks>
    [Fact]
    public void BottomAligned_PutsShortRowsAtTheBottom() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Bottom, splices: true, 2, padding: 5);
            (float first, float second) = (scene.RowRect(0).Y, scene.RowRect(1).Y);
            (float, float) positions = (scene.List.PositionOf(0), scene.List.PositionOf(1));
            (int, int, int) items = (scene.List.IndexAt(0), scene.List.IndexAt(10), scene.List.IndexAt(50));
            NodeHandle space = scene.Hit(100, 10);
            NodeHandle row = scene.Hit(100, 20);
            NodeHandle[] order = scene.Children();
            scene.Set([0, 1, 2]);
            scene.List.ScrollToEnd();
            scene.Frames(1);
            Rect last = scene.RowRect(2);
            scene.Height(200);

            Assert.Equal((15f, 55f), (first, second));
            Assert.Equal((10f, 50f), positions);
            Assert.Equal((0, 0, 1), items);
            Assert.NotEqual(scene.RowNode(0), space);
            Assert.Equal(scene.RowNode(0), row);
            Assert.Equal([scene.RowNode(0), scene.RowNode(1)], order);
            Assert.Equal(95, last.Y + last.Height);
            Assert.Equal(75, scene.RowRect(0).Y);
        });

    /// <summary>
    /// A list without the option puts short rows at the top, as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 2 items with FollowEnd alone, drawn once.
    ///
    /// Steps:
    /// - Read the first row's top.
    ///
    /// Expected:
    /// - It is 0.
    /// </remarks>
    [Fact]
    public void WithoutBottomAligned_ShortRowsStayAtTheTop() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices: true, 2);
            Assert.Equal(0, scene.RowRect(0).Y);
        });

    /// <summary>
    /// Tab from outside enters a list that keeps to its bottom at its last item, also when the list is scrolled away and the row is
    /// not made; the list then shows it. Inside the list, Tab and Shift+Tab go in the items' order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box before the list, and a list of 50 items whose rows take the focus, with BottomAligned and no cache extent;
    ///   scrolled to the start, so that the last row is not made.
    ///
    /// Steps:
    /// - Focus the box; press Tab and run a frame; press Shift+Tab, and Tab again.
    ///
    /// Expected:
    /// - The focus is on the last item's row, which ends at the box's end; then on the row before it; then on the last again.
    /// </remarks>
    [Fact]
    public void Tab_EntersABottomAlignedList_AtTheLastItem() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Bottom with { CacheExtent = 0 }, splices: true, 50);
            scene.List.Scroll.ScrollTo(Vector2.Zero);
            scene.Frames(1);
            bool made = scene.IsMade(49);
            _ = scene.Tree.MainWindow.Focus.Focus(scene.Before);

            scene.Tab();
            scene.Frames(1);
            NodeHandle entered = scene.Tree.MainWindow.Focus.Focused;
            Rect last = scene.RowRect(49);
            scene.Tab(backward: true);
            scene.Frames(1);
            NodeHandle back = scene.Tree.MainWindow.Focus.Focused;
            scene.Tab();

            Assert.False(made);
            Assert.Equal(scene.RowNode(49), entered);
            Assert.Equal(100, last.Y + last.Height);
            Assert.Equal(scene.RowNode(48), back);
            Assert.Equal(scene.RowNode(49), scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// Tab enters the list again at the row that had the focus, wherever it is now, and at the last row when that row's item is gone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box before a list of 50 items whose rows take the focus, with BottomAligned and no cache extent, drawn once.
    ///
    /// Steps:
    /// - Focus the row of item 48; focus the box; scroll to the start and run a frame, so that the row is not made; press Tab.
    /// - Focus the box; take item 48 out; press Tab.
    ///
    /// Expected:
    /// - The focus is on item 48's row, then on the last item's, 49.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tab_EntersAgain_AtTheRowThatHadTheFocus(bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Bottom with { CacheExtent = 0 }, splices, 50);
            _ = scene.Tree.MainWindow.Focus.Focus(scene.RowNode(48));
            _ = scene.Tree.MainWindow.Focus.Focus(scene.Before);
            scene.Settle();
            scene.List.Scroll.ScrollTo(Vector2.Zero);
            scene.Frames(1);
            bool made = scene.IsMade(48);
            scene.Tab();
            NodeHandle again = scene.Tree.MainWindow.Focus.Focused;
            bool same = again == scene.RowNode(48);
            _ = scene.Tree.MainWindow.Focus.Focus(scene.Before);
            scene.Set([.. scene.Items.Where(i => i != 48)]);
            scene.Tab();

            Assert.Equal((false, true), (made, same));
            Assert.Equal(scene.RowNode(49), scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A last row with nothing that takes the focus is passed: Tab enters at the nearest row over it that has something.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box before a list of 6 items with BottomAligned, whose rows take the focus but for the last two.
    ///
    /// Steps:
    /// - Focus the box; press Tab.
    ///
    /// Expected:
    /// - The focus is on the row of item 3.
    /// </remarks>
    [Fact]
    public void Tab_PassesALastRowThatTakesNoFocus() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Bottom, splices: true, 6, focusable: i => i < 4);
            _ = scene.Tree.MainWindow.Focus.Focus(scene.Before);
            scene.Tab();
            Assert.Equal(scene.RowNode(3), scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// While the list does not follow, AddedBelow counts the items that come after the last one that stays: not older items put in
    /// at the start, nor items put in between; it is 0 again when the list follows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd, drawn once.
    ///
    /// Steps:
    /// - Add an item while it follows. Scroll up by 60. Add 2 items; put 3 in at the start; put 1 in between; do all three in one
    ///   change; then call ScrollToEnd.
    ///
    /// Expected:
    /// - The count is 0, then 2, 2, 2, 3, and 0.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddedBelow_CountsWhatComesAfterTheLastItemThatStays(bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices, 20);
            List<int> counts = [];
            Change([.. scene.Items, 20]);
            scene.Wheel(-60);
            scene.Frames(1);
            Change([.. scene.Items, 21, 22]);
            Change([100, 101, 102, .. scene.Items]);
            Change([.. scene.Items[..5], 103, .. scene.Items[5..]]);
            Change([104, .. scene.Items[..5], 105, .. scene.Items[5..], 23]);
            scene.List.ScrollToEnd();
            counts.Add(scene.List.AddedBelow.Get());

            Assert.Equal([0, 2, 2, 2, 3, 0], counts);

            void Change(int[] items)
            {
                scene.Set(items);
                counts.Add(scene.List.AddedBelow.Get());
            }
        });

    /// <summary>
    /// The last item can go in the change that brings another, as a "typing" row that the answer takes the place of: the item before
    /// it is the one that stays, so the new one counts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd, drawn once, scrolled up by 60.
    ///
    /// Steps:
    /// - Put item 30 in the place of the last item, 19, in one change; add item 31; put 32 in the place of 31.
    ///
    /// Expected:
    /// - The count is 1, 2, and 2: an item that went is counted no more.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddedBelow_CountsAnItemInThePlaceOfTheLast(bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices, 20);
            scene.Wheel(-60);
            scene.Frames(1);
            scene.Set([.. scene.Items[..^1], 30]);
            int replaced = scene.List.AddedBelow.Get();
            scene.Set([.. scene.Items, 31]);
            int added = scene.List.AddedBelow.Get();
            scene.Set([.. scene.Items[..^1], 32]);

            Assert.Equal((1, 2, 2), (replaced, added, scene.List.AddedBelow.Get()));
        });

    /// <summary>
    /// A list whose items are all others now, as when the app shows another conversation, starts again: it follows from its end, and
    /// has counted nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd and BottomAligned, drawn once, scrolled up by 60, with one item come below.
    ///
    /// Steps:
    /// - Set 30 other items, and run a frame.
    ///
    /// Expected:
    /// - The position is the end, 1,100; the list follows, and the count is 0.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OtherItems_StartTheListAgainAtItsEnd(bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Chat, splices, 20);
            scene.Wheel(-60);
            scene.Frames(1);
            scene.Set([.. scene.Items, 20]);
            int before = scene.List.AddedBelow.Get();
            scene.Set([.. Enumerable.Range(500, 30)]);

            Assert.Equal(1, before);
            Assert.Equal((1_100f, true, 0), (scene.Offset, scene.List.IsFollowing.Get(), scene.List.AddedBelow.Get()));
        });

    /// <summary>
    /// A list with BottomAligned alone shows its end first and then stays where it is, and neither says it follows nor counts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with BottomAligned alone, drawn once.
    ///
    /// Steps:
    /// - Read the position; add an item and run a frame.
    ///
    /// Expected:
    /// - The position is the end, 700, and stays; IsFollowing is false and AddedBelow 0.
    /// </remarks>
    [Fact]
    public void BottomAlignedAlone_StartsAtTheEnd_AndDoesNotFollow() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Bottom, splices: true, 20);
            float first = scene.Offset;
            scene.Set([.. scene.Items, 20]);

            Assert.Equal((700f, 700f), (first, scene.Offset));
            Assert.Equal((false, 0), (scene.List.IsFollowing.Get(), scene.List.AddedBelow.Get()));
        });

    /// <summary>
    /// A list made again with the state of the one before it goes on as that one was: it follows its end, or stays where it stopped with
    /// the number of the items that came below, also at the very start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with BottomAligned and FollowEnd, drawn once, at 700.
    ///
    /// Steps:
    /// - Unless <paramref name="stop"/> is -1, scroll to it and run a frame; add an item and run a frame.
    /// - Make the list again with the same state and run a frame; then add an item and run a frame.
    ///
    /// Expected:
    /// - A list that followed is at its end and follows, before and after the second item, and counts none below. One that stopped is
    ///   where it stopped, does not follow, and counts 1 below, then 2.
    /// </remarks>
    /// <param name="stop">Where the list stops, or -1.</param>
    /// <param name="newFirst">Whether the new list is made before the old one goes.</param>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData(-1f, false, true)]
    [InlineData(-1f, true, false)]
    [InlineData(300f, false, false)]
    [InlineData(300f, true, true)]
    [InlineData(0f, false, true)]
    [InlineData(0f, true, false)]
    public void MadeAgain_WithTheSameState_GoesOnAsItWas(float stop, bool newFirst, bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Chat, splices, 20);
            if (stop >= 0)
            {
                scene.List.Scroll.ScrollTo(new Vector2(0, stop));
                scene.Settle();
            }

            scene.Set([.. scene.Items, 20]);

            scene.Remake(newFirst);
            scene.Settle();
            (float, bool, int) again = (scene.Offset, scene.List.IsFollowing.Get(), scene.List.AddedBelow.Get());
            scene.Set([.. scene.Items, 21]);
            (float, bool, int) added = (scene.Offset, scene.List.IsFollowing.Get(), scene.List.AddedBelow.Get());

            Assert.Equal(stop < 0 ? (740, true, 0) : (stop, false, 1), again);
            Assert.Equal(stop < 0 ? (780, true, 0) : (stop, false, 2), added);
        });

    /// <summary>
    /// The items change while the list is away: a list that followed is at the new end when it is made again; one that stopped stays, and
    /// counts the items that came, not one that went. With none of the items before, it is at its end and follows, as a list that is there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with BottomAligned and FollowEnd, drawn once, at 700; stopped at 300 when <paramref name="stop"/> is true.
    ///   Item 20 comes, and a frame runs.
    ///
    /// Steps:
    /// - Take the list away; put items 21 and 22 in place of item 20, or 22 other items in place of all; make the list again with the same
    ///   state, and run a frame.
    ///
    /// Expected:
    /// - One that stopped is at 300 and counts 2 items below. One that followed, and any with other items, is at its end, 780, and follows.
    /// </remarks>
    /// <param name="stop">Whether the list stopped.</param>
    /// <param name="others">Whether all the items are others.</param>
    /// <param name="splices">Whether the items are a list signal.</param>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void MadeAgain_AfterTheItemsChanged_GoesOnWithThem(bool stop, bool others, bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Chat, splices, 20);
            if (stop)
            {
                scene.List.Scroll.ScrollTo(new Vector2(0, 300));
                scene.Settle();
            }

            int[] items = [.. scene.Items];
            scene.Set([.. items, 20]);
            scene.Remake(newFirst: false, () => scene.Put(others ? [.. Enumerable.Range(100, 22)] : [.. items, 21, 22]));
            scene.Settle();

            Assert.Equal(
                stop && !others ? (300f, false, 2) : (780f, true, 0),
                (scene.Offset, scene.List.IsFollowing.Get(), scene.List.AddedBelow.Get())
            );
        });

    /// <summary>
    /// A position the app gives before the first layout is where the list starts, not its end, whether or not it moves the position:
    /// an item by its index, or the start; and a ScrollToEnd after it wins.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 items, rows of 40 with no estimate given, BottomAligned and FollowEnd, BottomAligned alone, or neither.
    ///
    /// Steps:
    /// - Make the list; before its first frame, scroll as <paramref name="how"/> says; run frames until it rests.
    ///
    /// Expected:
    /// - The list is at <paramref name="offset"/>, and follows only when that is its end and it has FollowEnd. An item added at the end moves only a list that follows.
    /// </remarks>
    /// <param name="how">The app's calls before the first layout.</param>
    /// <param name="offset">Where the list starts.</param>
    /// <param name="list">The options: "chat" both, "bottom" the first, "plain" neither.</param>
    [Theory]
    [InlineData("index 0", 0f, "chat")]
    [InlineData("index 5", 200f, "chat")]
    [InlineData("index 0", 0f, "bottom")]
    [InlineData("index 5", 200f, "bottom")]
    [InlineData("index 19", 700f, "chat")]
    [InlineData("start", 0f, "chat")]
    [InlineData("start before the list", 0f, "chat")]
    [InlineData("start", 0f, "bottom")]
    [InlineData("start, end", 700f, "chat")]
    [InlineData("nothing", 700f, "chat")]
    [InlineData("nothing", 0f, "plain")]
    [InlineData("at 300", 300f, "chat")]
    [InlineData("at 300", 300f, "plain")]
    [InlineData("index 0", 0f, "plain")]
    [InlineData("index 5", 200f, "plain")]
    [InlineData("index 19", 700f, "plain")]
    public void APositionBeforeTheFirstLayout_IsWhereTheListStarts(string how, float offset, string list) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(
                list == "chat" ? Chat
                    : list == "bottom" ? Bottom
                    : new VirtualOptions(),
                splices: true,
                20,
                first: how == "start before the list" ? static state => state.Scroll.ScrollTo(Vector2.Zero) : null,
                made: state =>
                {
                    if (how.StartsWith("index ", StringComparison.Ordinal))
                    {
                        state.ScrollToIndex(int.Parse(how[6..], System.Globalization.CultureInfo.InvariantCulture), ScrollAlign.Top);
                    }
                    else if (how == "at 300")
                    {
                        state.Scroll.ScrollTo(new Vector2(0, 300));
                    }
                    else if (how is "start" or "start, end")
                    {
                        state.Scroll.ScrollTo(Vector2.Zero);
                        if (how == "start, end")
                        {
                            state.ScrollToEnd();
                        }
                    }
                }
            );
            scene.Settle();

            Assert.Equal(offset, scene.Offset, 0.01f);
            Assert.Equal(offset == 700, scene.List.Scroll.OffsetValue == scene.List.Scroll.MaxOffset.Get());
            Assert.Equal(list == "chat" && offset == 700, scene.List.IsFollowing.Get());

            scene.Set([.. scene.Items, 20]);
            Assert.Equal(list == "chat" && offset == 700 ? 740 : offset, scene.Offset, 0.01f);
        });

    /// <summary>
    /// The three options go with a list of rows that go down only: any other is refused when it is made, with the names of both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a list with BottomAligned, FollowEnd, or Growing and with Loop, with Tiles, or along the horizontal axis.
    ///
    /// Expected:
    /// - Each throws an ArgumentException whose message names the option given and the one it does not go with.
    /// </remarks>
    /// <param name="end">The option given.</param>
    /// <param name="other">The option it does not go with.</param>
    [Theory]
    [InlineData("BottomAligned", "Loop")]
    [InlineData("BottomAligned", "Tiles")]
    [InlineData("BottomAligned", "Axis")]
    [InlineData("FollowEnd", "Loop")]
    [InlineData("FollowEnd", "Tiles")]
    [InlineData("FollowEnd", "Axis")]
    [InlineData("Growing", "Loop")]
    [InlineData("Growing", "Tiles")]
    [InlineData("Growing", "Axis")]
    public void OtherLists_AreRefused(string end, string other) =>
        ui.Invoke(() =>
        {
            var options = new VirtualOptions
            {
                BottomAligned = end == "BottomAligned",
                FollowEnd = end == "FollowEnd",
                Growing = end == "Growing" ? static _ => false : null,
                Loop = other == "Loop",
                Tiles = other == "Tiles" ? new TileLayout { Columns = 2, TileExtent = 40 } : null,
                Axis = other == "Axis" ? ScrollAxis.Horizontal : null,
            };
            ArgumentException thrown = Assert.Throws<ArgumentException>(() => new Scene(options, splices: false, 3, horizontal: other == "Axis"));
            Assert.Contains(end, thrown.Message);
            Assert.Contains(other, thrown.Message);
        });

    /// <summary>
    /// A list whose rows loop has no end: ScrollToEnd throws, and the position stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with Loop, drawn once.
    ///
    /// Steps:
    /// - Call ScrollToEnd.
    ///
    /// Expected:
    /// - It throws an InvalidOperationException, and the position is what it was.
    /// </remarks>
    [Fact]
    public void ScrollToEnd_OfALoopingList_Throws() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(new VirtualOptions { Loop = true, FixedExtent = 40 }, splices: false, 20);
            float before = scene.Offset;
            _ = Assert.Throws<InvalidOperationException>(scene.List.ScrollToEnd);
            Assert.Equal(before, scene.Offset);
        });

    /// <summary>
    /// An effect that reads both states sees them change together: it never reads that the list follows with items counted below.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd, drawn once; an effect reads IsFollowing and AddedBelow and notes them.
    ///
    /// Steps:
    /// - Scroll up by 60; add an item; call ScrollToEnd, a frame after each.
    ///
    /// Expected:
    /// - The effect noted (true, 0), (false, 0), (false, 1), and (true, 0).
    /// </remarks>
    [Fact]
    public void IsFollowing_AndAddedBelow_ChangeTogether() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow, splices: true, 20);
            List<(bool, int)> seen = [];
            ScopeHandle readers = Scope.Create(() => _ = Effect.Create(() => seen.Add((scene.List.IsFollowing.Get(), scene.List.AddedBelow.Get()))));
            scene.Wheel(-60);
            scene.Frames(1);
            scene.Set([.. scene.Items, 20]);
            scene.List.ScrollToEnd();
            scene.Frames(1);
            Scope.Dispose(readers);

            Assert.Equal([(true, 0), (false, 0), (false, 1), (true, 0)], seen);
        });

    /// <summary>
    /// A frame in which a list follows its growing last row allocates nothing, nor does one whose scroll stops the list or makes it
    /// follow again, which writes IsFollowing and AddedBelow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 20 items with FollowEnd, drawn once, that makes every row, so that no scroll makes one; an effect reads IsFollowing
    ///   and AddedBelow; the last row grew, and the list stopped and followed again, three times before.
    ///
    /// Steps:
    /// - Grow the last row and run a frame; turn the wheel up by 60, and back down, a frame each.
    ///
    /// Expected:
    /// - Neither allocates a byte.
    /// </remarks>
    [Fact]
    public void FollowingFrames_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(Follow with { CacheExtent = 2_000 }, splices: true, 20);
            int reads = 0;
            ScopeHandle readers = Scope.Create(() =>
                _ = Effect.Create(() =>
                {
                    _ = scene.List.IsFollowing.Get();
                    _ = scene.List.AddedBelow.Get();
                    reads++;
                })
            );
            float height = 40;
            for (int i = 0; i < 3; i++)
            {
                Grow();
                StopAndFollow();
            }

            int before = reads;
            PerformanceAssert.EndBackgroundGc();
            long start = GC.GetAllocatedBytesForCurrentThread();
            Grow();
            long grown = GC.GetAllocatedBytesForCurrentThread() - start;
            PerformanceAssert.EndBackgroundGc();
            start = GC.GetAllocatedBytesForCurrentThread();
            StopAndFollow();
            long moved = GC.GetAllocatedBytesForCurrentThread() - start;
            Scope.Dispose(readers);

            Assert.True(scene.List.IsFollowing.Get());
            Assert.Equal((0L, 0L, 2), (grown, moved, reads - before));

            void Grow()
            {
                height += 7;
                scene.Grow(19, height);
            }

            void StopAndFollow()
            {
                scene.Wheel(-60);
                scene.Frames(1);
                scene.Wheel(60);
                scene.Frames(1);
            }
        });

    // A window with a focusable box, 0 high, over the list.
    /// <summary>
    /// A change of the items that keeps the place (VirtualListState.KeepPlace, a data grid's sort) keeps the scroll offset, at the
    /// top, in the middle, and at the end, and shows the rows now at it; the rows do not follow the row that was at the top.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list 100 high of 100 rows 10 high, in a signal of a list or in a list signal, scrolled to the offset.
    ///
    /// Steps:
    /// - Read the top row's place. Keep the place; reverse the items; run a frame; read the offset and the place of the row now at
    ///   the top's index.
    ///
    /// Expected:
    /// - The offset as before, and that row at the place the top row had.
    /// </remarks>
    /// <param name="splices">Whether the items are in a list signal.</param>
    /// <param name="offset">The offset before the change.</param>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 500)]
    [InlineData(false, 900)]
    [InlineData(true, 0)]
    [InlineData(true, 500)]
    [InlineData(true, 900)]
    public void KeepPlace_ReversedItems_KeepTheOffset(bool splices, float offset) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(new VirtualOptions { CacheExtent = 0 }, splices, 100, height: _ => 10);
            scene.List.Scroll.ScrollTo(new Vector2(0, offset));
            scene.Frames(1);
            int top = (int)(offset / 10);
            float place = scene.RowRect(top).Y;

            scene.List.KeepPlace();
            scene.Set([.. Enumerable.Range(0, 100).Reverse()]);

            Assert.Equal(offset, scene.Offset);
            Assert.Equal(place, scene.RowRect(99 - top).Y);
        });

    /// <summary>
    /// A change that keeps the place and leaves fewer items than the offset reaches ends at the new end, and the focus that was in a
    /// row goes to the last row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list 100 high of 100 rows 10 high, in a signal of a list or in a list signal, scrolled to 800, the row 85 focused.
    ///
    /// Steps:
    /// - Keep the place; make the items 0 to 19; run a frame; read the offset and the focus.
    ///
    /// Expected:
    /// - The offset 100, the most the 20 rows allow; the focus on the row 19.
    /// </remarks>
    /// <param name="splices">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepPlace_FewerItemsThanTheOffset_EndsAtTheEnd_AndTheFocusGoesToTheLastRow(bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(new VirtualOptions { CacheExtent = 0 }, splices, 100, height: _ => 10);
            scene.List.Scroll.ScrollTo(new Vector2(0, 800));
            scene.Frames(1);
            _ = scene.Tree.MainWindow.Focus.Focus(scene.RowNode(85));

            scene.List.KeepPlace();
            scene.Set([.. Enumerable.Range(0, 20)]);
            scene.Frames(1);

            Assert.Equal(100, scene.Offset);
            Assert.Equal(scene.RowNode(19), scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// The focus in a row out of view goes, in a change that keeps the place, to the row now at its index, and the list does not
    /// scroll to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list 100 high of 100 rows 10 high, in a signal of a list or in a list signal, the row 5 focused, then scrolled to 500.
    ///
    /// Steps:
    /// - Keep the place; reverse the items; run a frame; read the offset and the focus.
    ///
    /// Expected:
    /// - The offset 500; the focus on the row 94, which is now at the index 5.
    /// </remarks>
    /// <param name="splices">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepPlace_FocusOutOfView_GoesToItsIndex_WithoutAScroll(bool splices) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(new VirtualOptions { CacheExtent = 0 }, splices, 100, height: _ => 10);
            scene.Frames(1);
            _ = scene.Tree.MainWindow.Focus.Focus(scene.RowNode(5));
            scene.List.Scroll.ScrollTo(new Vector2(0, 500));
            scene.Frames(1);

            scene.List.KeepPlace();
            scene.Set([.. Enumerable.Range(0, 100).Reverse()]);
            scene.Frames(1);

            Assert.Equal(500, scene.Offset);
            Assert.Equal(scene.RowNode(94), scene.Tree.MainWindow.Focus.Focused);
        });

    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly Dictionary<int, NodeHandle> _rows = [];
        private readonly Dictionary<int, Signal<float>> _heights = [];
        private readonly ScopeHandle _scope;
        private readonly Action _make;
        private readonly ListSignal<int, int>? _list;
        private readonly Signal<IReadOnlyList<int>>? _items;
        private ScopeHandle _listScope;
        private Element _column;
        private Element _box;

        public Scene(
            VirtualOptions options,
            bool splices,
            int count,
            Func<int, float>? height = null,
            float padding = 0,
            Func<int, bool>? focusable = null,
            bool horizontal = false,
            Action<VirtualListState>? first = null,
            Action<VirtualListState>? made = null
        )
        {
            first?.Invoke(List);
            Items = [.. Enumerable.Range(0, count)];
            NodeHandle root = Tree.CreateNode(new LayoutStyle());
            Runner = new WindowFrames(Tree, root, new CountingTarget(), _atlas, Scheduler, Color.FromRgb(0x808080), time: Time);
            Input = new WindowInput(Tree, Runner, new NoPlatform());
            Runner.Input = Input;
            Input.SetActive(true);
            if (splices)
            {
                _list = Signal.CreateList<int, int>(Items, static i => i);
            }
            else
            {
                _items = Signal.Create<IReadOnlyList<int>>(Items);
            }

            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element before = Box().Focusable();
                    Before = before.Node;
                    _column = Column(before);
                    Tree.AppendChild(root, _column.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _make = () =>
            {
                Element box = Box()
                    .Overflow(horizontal ? Overflow.Scroll : Overflow.Visible, horizontal ? Overflow.Visible : Overflow.Scroll)
                    .Width(200)
                    .Height(100)
                    .Padding(padding);
                _box = _list is not null ? box.VirtualFor(_list, Row, List, options) : box.VirtualFor(_items!, static i => i, Row, List, options);
                Tree.AppendChild(_column.Node, _box.Node);
            };
            _listScope = In(_make);
            made?.Invoke(List);
            Runner.Resize(new Size(400, 300), 1);

            Element Row(IReadOnlySignal<int> item)
            {
                int index = item.Get();
                if (!_heights.TryGetValue(index, out Signal<float>? length))
                {
                    _heights[index] = length = Signal.Create(height?.Invoke(index) ?? 40);
                }

                Element row = Box();
                _ = Effect.Create(() => row.Height(length.Get()));
                if (focusable?.Invoke(index) ?? true)
                {
                    _ = row.Focusable();
                }

                _rows[index] = row.Node;
                return row;
            }
        }

        public int[] Items { get; private set; }

        public UiTree Tree { get; } = new();

        public VirtualListState List { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public TestTime Time { get; } = new();

        public WindowFrames Runner { get; }

        public WindowInput Input { get; }

        public NodeHandle Before { get; private set; }

        public float Offset => List.Scroll.OffsetValue.Y;

        public Rect RowRect(int item) => Runner.WindowBox(_rows[item]);

        public NodeHandle RowNode(int item) => _rows[item];

        public bool IsMade(int item) => _rows.TryGetValue(item, out NodeHandle row) && Tree.Nodes.IsAlive(row);

        public NodeHandle Hit(int x, int y) => Runner.List.HitTest(x, y);

        public NodeHandle[] Children()
        {
            List<NodeHandle> children = [];
            for (NodeHandle c = Tree.Nodes.GetRef(_box.Node).FirstChild; !c.IsNone; c = Tree.Nodes.GetRef(c).NextSibling)
            {
                children.Add(c);
            }

            return [.. children];
        }

        // Takes the list away and makes it again with the same state, the new one before the old one goes or after.
        public void Remake(bool newFirst, Action? away = null)
        {
            ScopeHandle old = _listScope;
            if (newFirst)
            {
                _listScope = In(_make);
                Scope.Dispose(old);
                return;
            }

            Scope.Dispose(old);
            away?.Invoke();
            _listScope = In(_make);
        }

        private ScopeHandle In(Action make)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                return Scope.Create(make);
            }
            finally
            {
                UiWindow.Current = null;
            }
        }

        // Sets the items, for a list signal as the splices of one batch that make its items these, and runs a frame.
        public void Set(int[] items)
        {
            Put(items);
            Frames(1);
        }

        public void Put(int[] items)
        {
            Items = items;
            if (_list is not null)
            {
                _list.Set(items);
            }
            else
            {
                _items!.Set(items);
            }
        }

        public void Grow(int item, float height)
        {
            _heights[item].Set(height);
            Frames(1);
        }

        public void Height(float height)
        {
            _ = _box.Height(height);
            Frames(1);
        }

        // Moves the list up from its end.
        public void Move(string how)
        {
            switch (how)
            {
                case "half":
                    Wheel(-0.5f);
                    break;
                case "wheel":
                    Wheel(-30);
                    break;
                case "bar":
                    ((IScrollable)List.Scroll).ScrollTo(new Vector2(0, 400), ScrollSource.ScrollBar);
                    break;
                case "key":
                    _ = Tree.MainWindow.Focus.Focus(_rows[Items[^1]]);
                    Press(Key.PageUp, KeyModifiers.None);
                    break;
                case "touch":
                    Swipe();
                    break;
                case "app":
                    List.Scroll.ScrollTo(new Vector2(0, 330));
                    break;
                default:
                    List.ScrollToIndex(3, ScrollAlign.Top);
                    break;
            }
        }

        public void Wheel(float delta) => Input.Handle(Pointer(PointerInputKind.Wheel, 50, PointerType.Mouse) with { Delta = new Vector2(0, delta) });

        public void Tab(bool backward = false) => Press(Key.Tab, backward ? KeyModifiers.Shift : KeyModifiers.None);

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Time.Advance(TimeSpan.FromMilliseconds(16));
                Scheduler.Run();
            }
        }

        // Runs frames while one is asked for, at most 200.
        public void Settle()
        {
            for (int i = 0; i < 200 && Scheduler.Pending; i++)
            {
                Frames(1);
            }
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_listScope);
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private void Press(Key key, KeyModifiers modifiers) =>
            Input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));

        // A finger that goes down the list by 60, slowly enough that its release throws nothing.
        private void Swipe()
        {
            for (int i = 0; i <= 6; i++)
            {
                Time.Advance(TimeSpan.FromMilliseconds(100));
                Input.Handle(Pointer(i == 0 ? PointerInputKind.Down : PointerInputKind.Move, 20 + (10 * i), PointerType.Touch));
            }

            Time.Advance(TimeSpan.FromMilliseconds(300));
            Input.Handle(Pointer(PointerInputKind.Up, 80, PointerType.Touch));
        }

        private PointerInput Pointer(PointerInputKind kind, int y, PointerType type)
        {
            bool down = kind is PointerInputKind.Down or PointerInputKind.Move;
            return new PointerInput(
                kind,
                100,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                down ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                Time.Elapsed,
                type,
                PointerId: type == PointerType.Touch ? 1 : 0,
                Pressure: down ? 0.5f : 0
            );
        }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
