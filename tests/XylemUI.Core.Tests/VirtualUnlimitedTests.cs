using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// A virtualized list whose box has no length and no limit, in a part that scrolls (design §3.4, "長さの限りが無い場所", Issue #2400):
// only the rows that show through the boxes that clip it, and the cache before and after them, are made.
[Collection(UiThreadGroup.Name)]
public sealed class VirtualUnlimitedTests(UiThreadFixture ui)
{
    /// <summary>
    /// A list with no length makes only the rows that show in the box that scrolls around it, and the cache, wherever that box is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 400 × 300 whose root scrolls a column: a box of 200, a list of 100,000 rows of 20 with an estimate of 20 and a
    ///   cache of 100, and a box of 200.
    ///
    /// Steps:
    /// - Run the first frame; scroll the root to <paramref name="offset"/>; run a frame; read the made rows' indices.
    ///
    /// Expected:
    /// - The rows from <paramref name="first"/> to <paramref name="last"/> are made, and no other. Before Issue #2400, all 100,000
    ///   were.
    /// </remarks>
    /// <param name="offset">The root's position.</param>
    /// <param name="first">The first row made.</param>
    /// <param name="last">The last row made.</param>
    [Theory]
    [InlineData(0f, 0, 10)]
    [InlineData(1200f, 45, 70)]
    public void UnlimitedList_MakesOnlyTheRowsThatShow(float offset, int first, int last) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(100_000, static _ => 20);
            scene.ScrollTo(offset);

            Assert.Equal((first, last, last - first + 1), scene.Made());
        });

    /// <summary>
    /// The rows that show do not move when rows measured above them have another length than their estimate, and the parts after the
    /// list follow its last row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene of the test above with 2,000 rows of 20, 50, and 35 in turn, and no estimate given.
    ///
    /// Steps:
    /// - Scroll to 20,000, then up by 30 eighty times, a frame after each; before and after each, read the top of a row that shows in
    ///   both.
    ///
    /// Expected:
    /// - In each frame the row moved down by 30, within 0.01, and the rows made are fewer than 60.
    /// </remarks>
    [Fact]
    public void ScrollUp_OverRowsNotMeasured_MovesTheRowsByTheScroll() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(2_000, Uneven, estimate: null);
            scene.ScrollTo(20_000);
            for (int step = 0; step < 80; step++)
            {
                (int row, float before) = scene.FirstShown();
                scene.ScrollBy(-30);
                Assert.Equal(before + 30, scene.TopOf(row), 0.01f);
                Assert.InRange(scene.Made().Count, 1, 60);
            }
        });

    /// <summary>
    /// A part after the list stays where it is when the list above it is measured longer or shorter than its estimate.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 200 rows of 20, 50, and 35 in turn, no estimate given, and a box of 2,000 after the list.
    ///
    /// Steps:
    /// - Scroll to the end, then up by 40 sixty times, a frame after each; read the top of the box after the list before and after.
    ///
    /// Expected:
    /// - In each frame the box moved down by 40, within 0.01, until it has left the window.
    /// </remarks>
    [Fact]
    public void ScrollUp_FromUnderTheList_MovesThePartAfterItByTheScroll() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(200, Uneven, estimate: null, after: 2_000);
            scene.ScrollTo(1_000_000);
            for (int step = 0; step < 60 && scene.AfterTop < 300; step++)
            {
                float before = scene.AfterTop;
                scene.ScrollBy(-40);
                Assert.Equal(before + 40, scene.AfterTop, 0.01f);
            }
        });

    /// <summary>
    /// Two lists with no length next to each other in one box that scrolls each make only the rows that show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with two lists of 10,000 rows side by side: rows of 20, and rows of 40 with an estimate of 20.
    ///
    /// Steps:
    /// - Scroll to 1,200; run a frame; read the made rows of each list.
    ///
    /// Expected:
    /// - Each list made the rows of the window and of the cache of 100 on both sides, 25 and 13 and at most one more, and they cover
    ///   the window from its top to its bottom in both.
    /// </remarks>
    [Fact]
    public void TwoListsSideBySide_EachMakeTheRowsThatShow() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(10_000, static _ => 20, second: static _ => 40);
            scene.ScrollTo(1_200);

            Assert.InRange(scene.Made(0).Count, 25, 26);
            Assert.InRange(scene.Made(1).Count, 13, 14);
            Assert.Equal(((true, true), (true, true)), (scene.Covers(0), scene.Covers(1)));
        });

    /// <summary>
    /// Of two lists with no length next to each other, the first keeps what it shows when rows above are measured, and the second moves
    /// by what its own rows differ from their estimates: one position cannot keep both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with two lists of 2,000 rows side by side: rows of 20, and rows of 40 with an estimate of 20.
    ///
    /// Steps:
    /// - Scroll to 20,000, then up by 30 forty times, a frame after each; before and after each, read the top of a row of each list that
    ///   shows in both, and the second list's first row that was made.
    ///
    /// Expected:
    /// - In each frame the first list's row moved down by 30, and the second's by 30 and 20 for each row measured above it.
    /// </remarks>
    [Fact]
    public void TwoListsSideBySide_TheSecondMovesByItsNewRowsOnly() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(2_000, static _ => 20, second: static _ => 40);
            scene.ScrollTo(20_000);
            int least = scene.Made(1).First;
            for (int step = 0; step < 40; step++)
            {
                (int row, float before) = scene.FirstShown();
                (int other, float otherBefore) = scene.FirstShown(1);
                scene.ScrollBy(-30);

                int now = Math.Min(least, scene.Made(1).First);
                Assert.Equal(before + 30, scene.TopOf(row), 0.01f);
                Assert.Equal(otherBefore + 30 + (20 * (least - now)), scene.TopOf(other, 1), 0.01f);
                least = now;
            }
        });

    /// <summary>
    /// With no estimate given, the second of two lists next to each other stays within the difference of a few rows of where the scroll
    /// puts it: the differences do not add up.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with two lists of 2,000 rows side by side, no estimate given: the second one's rows are 20, 50, and 35 in turn; the
    ///   first one's are 20 each, or the same as the second one's in another order; or both are grids of 2 tiles in a line, with a line
    ///   for every second item.
    ///
    /// Steps:
    /// - Scroll to 20,000, then up by 30 forty times, a frame after each; before and after each, read the top of a row of the second list
    ///   that shows in both, and add up what it moved by more or less than 30.
    ///
    /// Expected:
    /// - In each frame the difference is at most 50, and the sum at most 100: the rows measured in the frame differ from the mean by that
    ///   much. It does not grow with the 600 rows before them.
    /// </remarks>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TwoListsSideBySide_NoEstimate_TheSecondStaysNear(bool bothUneven, bool tiles) =>
        ui.Invoke(() =>
        {
            var grid = new TileLayout
            {
                Columns = 2,
                TileExtent = 20,
                FullLine = static i => i % 2 == 0,
            };
            using var scene = new Scene(
                2_000,
                bothUneven ? static i => Uneven(i + 1) : static _ => 20,
                estimate: null,
                second: Uneven,
                change: options => tiles ? options with { Tiles = grid } : options
            );
            scene.ScrollTo(20_000);
            float sum = 0;
            for (int step = 0; step < 40; step++)
            {
                (int row, float before) = scene.FirstShown(1);
                scene.ScrollBy(-30);
                float by = scene.TopOf(row, 1) - before - 30;
                sum += by;
                Assert.InRange(by, -50, 50);
                Assert.InRange(sum, -100, 100);
            }
        });

    /// <summary>
    /// A list with no length in a box that scrolls inside another that scrolls makes the rows that show through both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene whose column is in a box of 250 that scrolls, in the root, after a box of 200: 100 of it show at first, and 200
    ///   after the scroll.
    ///
    /// Steps:
    /// - Run the first frame; read the made rows; scroll the root by 100; read them again.
    ///
    /// Expected:
    /// - 11 rows are made, and then 16: those that show through both boxes, and the cache of 100 after them.
    /// </remarks>
    [Fact]
    public void ListInTwoBoxesThatScroll_MakesWhatShowsThroughBoth() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(10_000, static _ => 20, before: 0, inner: 250);
            int first = scene.Made().Count;
            scene.ScrollTo(100);

            Assert.Equal((11, 16), (first, scene.Made().Count));
        });

    /// <summary>
    /// A fling of the box that scrolls goes on at its own pace over rows whose lengths differ from their estimates: what it shows moves
    /// by the fling's steps, in a list with no length and in one with a length, which scrolls itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 2,000 rows of 20, 50, and 35 in turn, no estimate given, scrolled to 20,000; the list has no length, or 300.
    ///
    /// Steps:
    /// - Move a touch down by 100 in 60 ms and release it; run 40 frames; in each, read how far a row that shows before and after it
    ///   moved.
    ///
    /// Expected:
    /// - The rows move down, by at least 400 in all, and no step is longer than the one before by more than 0.5: a correction of the
    ///   position does not show as a jump.
    /// </remarks>
    /// <param name="length">The list's own length; 0 for none.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(300f)]
    public void Fling_OverRowsNotMeasured_ShowsNoJump(float length) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(2_000, Uneven, estimate: null, before: length > 0 ? 0 : 200, own: length);
            scene.ScrollTo(20_000);
            scene.Touch(PointerInputKind.Down, 50, 0);
            for (int i = 1; i <= 6; i++)
            {
                scene.Touch(PointerInputKind.Move, 50 + (i * 17), i * 10);
                scene.RunFrame();
            }

            scene.Touch(PointerInputKind.Up, 152, 60);
            float last = float.PositiveInfinity;
            float way = 0;
            scene.RunFrame();
            for (int i = 0; i < 40; i++)
            {
                (int row, float before) = scene.FirstShown();
                scene.RunFrame();
                float step = scene.TopOf(row) - before;
                Assert.InRange(step, -0.01f, last + 0.5f);
                last = step;
                way += step;
            }

            Assert.True(way > 400, $"The fling moved the rows by {way}.");
        });

    /// <summary>
    /// While a scroll bar's thumb is held, the corrections of the position do not move what shows back and forth: the thumb's place
    /// gives the position once, for each move of the thumb.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 2,000 rows of 20, 50, and 35 in turn and no estimate given.
    ///
    /// Steps:
    /// - Write the position as a thumb at 50 % does, and at 49.9 % and so on, 20 times: that share of the range, from the scroll bar.
    ///   After each, run 3 frames and read the top of a row that shows after the first.
    ///
    /// Expected:
    /// - The row does not move in the second and the third frame, and the position stays within 2 % of the range of the thumb's.
    /// </remarks>
    [Fact]
    public void ThumbHeld_WhatShowsStays() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(2_000, Uneven, estimate: null);
            scene.RunFrame();
            for (int i = 0; i < 20; i++)
            {
                float share = 0.5f - (i * 0.001f);
                scene.DragThumbTo(share);
                scene.RunFrame();
                (int row, float top) = scene.FirstShown();
                scene.RunFrame();
                scene.RunFrame();
                Assert.Equal(top, scene.TopOf(row), 0.01f);
                Assert.Equal(share, scene.Share, 0.02f);
            }
        });

    /// <summary>
    /// A move of the focus to a row not made scrolls the box around the list to it, also while that box flings: the fling ends, and the
    /// row shows whole and stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 2,000 rows of 20, 50, and 35 in turn that take the focus, no estimate given; a fling of the box that scrolls
    ///   runs, or not.
    ///
    /// Steps:
    /// - Move the focus to the row 1,500; run 3 frames, and then 5 more; read the row's box after each part.
    ///
    /// Expected:
    /// - The row has the focus and is whole in the window after the first 3 frames, and at the same place after the others.
    /// </remarks>
    /// <param name="flings">Whether the box flings.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FocusIndex_ScrollsTheBoxAround_AndEndsItsFling(bool flings) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(2_000, Uneven, estimate: null);
            scene.ScrollTo(5_000);
            if (flings)
            {
                scene.Touch(PointerInputKind.Down, 50, 0);
                for (int i = 1; i <= 6; i++)
                {
                    scene.Touch(PointerInputKind.Move, 50 + (i * 17), i * 10);
                }

                scene.Touch(PointerInputKind.Up, 152, 60);
                scene.RunFrame();
                scene.RunFrame();
            }

            Assert.True(scene.List.FocusIndex(1_500));
            for (int i = 0; i < 3; i++)
            {
                scene.RunFrame();
            }

            Rect shown = scene.BoxOf(1_500);
            for (int i = 0; i < 5; i++)
            {
                scene.RunFrame();
            }

            Assert.Equal((true, true, shown), (scene.IsFocused(1_500), shown.Y >= -0.01f && shown.Y + shown.Height <= 300.01f, scene.BoxOf(1_500)));
        });

    /// <summary>
    /// A move by index scrolls the box around the list, so that the row goes where its alignment says in that box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 2,000 rows of 20, 50, and 35 in turn and no estimate given; the row 1,201 is 50 high.
    ///
    /// Steps:
    /// - Scroll to the row 1,201 with the alignment; run 3 frames; read its top.
    ///
    /// Expected:
    /// - The top is <paramref name="top"/>, within half a pixel.
    /// </remarks>
    /// <param name="align">The alignment.</param>
    /// <param name="top">The row's top in the window.</param>
    [Theory]
    [InlineData(ScrollAlign.Top, 0f)]
    [InlineData(ScrollAlign.Center, 125f)]
    [InlineData(ScrollAlign.Bottom, 250f)]
    [InlineData(ScrollAlign.Nearest, 250f)]
    public void ScrollToIndex_AlignsInTheBoxAround(ScrollAlign align, float top) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(2_000, Uneven, estimate: null);
            scene.RunFrame();
            scene.List.ScrollToIndex(1_201, align);
            for (int i = 0; i < 3; i++)
            {
                scene.RunFrame();
            }

            Assert.Equal(top, scene.TopOf(1_201), 0.5f);
        });

    /// <summary>
    /// A list whose later rows are much taller than the first ones, whose mean it keeps while its start does not show, is scrolled from
    /// one end of the page to the other and back: what shows moves by each scroll alone, and the range is right at both ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 40 rows of 20 and 560 of 80 after them, no estimate given: the page's range is 45,700.
    ///
    /// Steps:
    /// - Scroll down by 100 a frame until the page is at its end, and then up by 100 a frame to its start; in each frame read how far the
    ///   first row that showed moved.
    ///
    /// Expected:
    /// - Each frame moves the row by as much as the range let the page scroll, within half a pixel, and the window is never empty.
    /// - At the end, the part after the list shows at 100 and the range is 45,700; at the start, the first row is at 200 and the range
    ///   is the same.
    /// </remarks>
    [Fact]
    public void NoEstimate_TallerRowsLater_BothEndsAreReached() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(600, Taller, estimate: null);
            scene.RunFrame();
            while (scene.Offset < scene.Max - 0.5f)
            {
                MoveAndCheck(scene, 100);
            }

            Assert.Equal(45_700, scene.Max, 1f);
            Assert.Equal(100, scene.AfterTop, 1f);
            while (scene.Offset > 0)
            {
                MoveAndCheck(scene, -100);
            }

            Assert.Equal(45_700, scene.Max, 1f);
            Assert.Equal(200, scene.TopOf(0), 0.5f);
        });

    /// <summary>
    /// A move by index to a row far away, or to the last one, past rows much taller than the kept mean, shows the row, and both ends of
    /// the page are reached from there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 40 rows of 20 and 560 of 80 after them, no estimate given, scrolled to 500, so that the mean is kept.
    ///
    /// Steps:
    /// - Scroll to the row by its index, and run 3 frames; scroll down by 100 a frame until the page is at its end, and then up by 100 a
    ///   frame to its start; in each frame read how far the first row that showed moved.
    ///
    /// Expected:
    /// - The row's bottom is at the window's, and rows cover the window.
    /// - Each frame moves the row by as much as the range let the page scroll; the part after the list shows at 100 at the end, and the
    ///   first row at 200 at the start.
    /// </remarks>
    /// <param name="row">The row's index.</param>
    [Theory]
    [InlineData(300)]
    [InlineData(599)]
    public void NoEstimate_TallerRowsLater_AMoveFarAwayReachesBothEnds(int row) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(600, Taller, estimate: null);
            scene.RunFrame();
            scene.ScrollTo(500);
            scene.List.ScrollToIndex(row, ScrollAlign.Bottom);
            for (int i = 0; i < 3; i++)
            {
                scene.RunFrame();
            }

            Assert.Equal(300, scene.TopOf(row) + 80, 0.5f);
            Assert.Equal((true, true), scene.Covers(0));
            while (scene.Offset < scene.Max - 0.5f)
            {
                MoveAndCheck(scene, 100);
            }

            Assert.Equal(100, scene.AfterTop, 1f);
            while (scene.Offset > 0)
            {
                MoveAndCheck(scene, -100);
            }

            Assert.Equal(200, scene.TopOf(0), 0.5f);
        });

    /// <summary>
    /// The mean of the measured rows, kept while the list's start does not show, is taken again when the start shows, and nothing that
    /// shows moves by it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 40 rows of 20 and 560 of 80 after them, no estimate given.
    ///
    /// Steps:
    /// - Scroll to 300, and down by 100 a frame to 3,000; read the range; scroll up by 100 a frame to 200, where the list's start is at
    ///   the window's top; read the range; run one more frame.
    ///
    /// Expected:
    /// - Each frame moves the first row that showed by the scroll alone.
    /// - At the list's start the range is that of the rows measured, with the others at their mean, and it is more than 1.5 times as long
    ///   as before. The frame after moves nothing.
    /// </remarks>
    [Fact]
    public void NoEstimate_TheStartShowsAgain_TheMeanIsTakenWithNoJump() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(600, Taller, estimate: null);
            scene.RunFrame();
            scene.ScrollTo(300);
            while (scene.Offset < 3_000)
            {
                MoveAndCheck(scene, 100);
            }

            float kept = scene.Max;
            int measured = scene.Made().Last + 1;
            while (scene.Offset > 200)
            {
                MoveAndCheck(scene, -100);
            }

            float mean = Enumerable.Range(0, measured).Sum(Taller) / measured;
            Assert.Equal((mean * 600) + 100, scene.Max, 2f);
            Assert.True(scene.Max > kept * 1.5f, $"{kept} to {scene.Max}");
            Assert.Equal(0, scene.TopOf(0), 0.5f);
            scene.RunFrame();
            Assert.Equal(0, scene.TopOf(0), 0.5f);
        });

    // Scrolls by a distance, as far as the range lets, and checks that the first row that showed moved by that alone.
    private static void MoveAndCheck(Scene scene, float by)
    {
        float scrolled = Math.Clamp(scene.Offset + by, 0, scene.Max) - scene.Offset;
        (int row, float before) = scene.FirstShown();
        scene.ScrollBy(by);
        Assert.Equal(before - scrolled, scene.TopOf(row), 0.5f);
    }

    /// <summary>
    /// A move by index to a row that the app added just before, past the range the page had, shows that row in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 100 rows, of 20 with that estimate, or of 20, 50, and 35 in turn with none.
    ///
    /// Steps:
    /// - Give the list 200 items, scroll to the row 150 with its top at the window's, and run one frame; run 2 more.
    ///
    /// Expected:
    /// - After each, the row's top is at the window's, and rows cover the window.
    /// </remarks>
    /// <param name="even">Whether the rows are all of 20.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScrollToIndex_ToARowJustAdded_ShowsIt(bool even) =>
        ui.Invoke(() =>
        {
            using Scene scene = even ? new Scene(100, static _ => 20) : new Scene(100, Uneven, estimate: null);
            scene.RunFrame();
            scene.SetItems([.. Enumerable.Range(0, 200)]);
            scene.List.ScrollToIndex(150, ScrollAlign.Top);
            scene.RunFrame();
            Assert.Contains(150, scene.Live(0));
            (float, (bool, bool)) first = (MathF.Round(scene.TopOf(150)), scene.Covers(0));
            scene.RunFrame();
            scene.RunFrame();

            Assert.Equal(((0f, (true, true)), (0f, (true, true))), (first, (MathF.Round(scene.TopOf(150)), scene.Covers(0))));
        });

    /// <summary>
    /// A list with a maximum scrolls itself also while its rows are shorter than that: a scroll of the page up does not stop it from
    /// following its end once they are longer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 3 rows of 20 in a list of at most 100 that follows its end.
    ///
    /// Steps:
    /// - Scroll the page to 30, and up by 10 when told; add 5 items, a frame after each.
    ///
    /// Expected:
    /// - The list's own position is 60, its end, it follows, and the page stays where it was.
    /// </remarks>
    /// <param name="up">Whether the page is scrolled up.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ListWithAMaximum_ShorterThanIt_FollowsItsOwnEnd(bool up) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(3, static _ => 20, max: 100, after: 1_000, change: static o => o with { FollowEnd = true });
            scene.RunFrame();
            scene.ScrollTo(30);
            if (up)
            {
                scene.ScrollBy(-10);
            }

            float page = scene.Offset;
            for (int i = 0; i < 5; i++)
            {
                scene.Add();
            }

            Assert.Equal((60f, true, page), (scene.List.Scroll.OffsetValue.Y, scene.List.IsFollowing.Get(), scene.Offset));
        });

    /// <summary>
    /// Where the boxes around a list are in the cases of <see cref="ListInABoundedBox_ScrollsItself_AlsoWhileItsRowsAreShorter"/>.
    /// </summary>
    public enum Around
    {
        /// <summary>The list grows and shrinks in a column of 2,000.</summary>
        TallBox,

        /// <summary>The list shrinks in a column of at most 1,200.</summary>
        Maximum,

        /// <summary>The list shrinks in a column that shrinks in a column of 1,100.</summary>
        ShrinkingColumn,

        /// <summary>The list grows in a column of 2,000, and does not shrink: with more rows it is as long as they are.</summary>
        GrowsOnly,

        /// <summary>The list is in a row of a column as long as its content, in the page that scrolls.</summary>
        Page,
    }

    /// <summary>
    /// A list whose length a box anywhere around it bounds makes the rows of its own box, also after it was short, and scrolls itself
    /// when it has more; only one that nothing bounds makes the rows that show in the page alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 50 rows of 20 in the boxes of the case, after a box of 200 in the page of 300.
    ///
    /// Steps:
    /// - Read the number of rows made; give the list 3 items, and 50 again; read it; give it 200 items; read the range of the list's own
    ///   scrolling.
    ///
    /// Expected:
    /// - The bounded boxes are longer than the 50 rows: all are made each time, and the range is 4,000 less the bound. Where
    ///   nothing bounds the list, 10 rows or 11 are made, and the range is 0.
    /// </remarks>
    /// <param name="around">The boxes around the list.</param>
    /// <param name="range">The list's own range with 200 rows.</param>
    [Theory]
    [InlineData(Around.TallBox, 2_000f)]
    [InlineData(Around.Maximum, 2_800f)]
    [InlineData(Around.ShrinkingColumn, 2_900f)]
    [InlineData(Around.GrowsOnly, 0f)]
    [InlineData(Around.Page, 0f)]
    public void ListInABoundedBox_ScrollsItself_AlsoWhileItsRowsAreShorter(Around around, float range) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(
                50,
                static _ => 20,
                place: list =>
                    around switch
                    {
                        Around.TallBox => Column(list.FlexGrow(1).FlexShrink(1)).Height(2_000).FlexShrink(0),
                        Around.GrowsOnly => Column(list.FlexGrow(1)).Height(2_000).FlexShrink(0),
                        Around.Maximum => Column(list.FlexShrink(1)).MaxHeight(1_200).FlexShrink(0),
                        Around.ShrinkingColumn => Column(Column(list.FlexShrink(1)).MinHeight(0)).Height(1_100).FlexShrink(0),
                        _ => Column(Row(list)).FlexShrink(0),
                    }
            );
            scene.RunFrame();
            int first = scene.Made().Count;
            scene.SetItems([0, 1, 2]);
            scene.RunFrame();
            scene.SetItems([.. Enumerable.Range(0, 50)]);
            scene.RunFrame();
            int again = scene.Made().Count;
            scene.SetItems([.. Enumerable.Range(0, 200)]);
            scene.RunFrame();

            Assert.Equal(range, scene.List.Scroll.MaxOffsetValue.Y, 0.5f);
            Assert.Equal(first, again);
            if (around is Around.GrowsOnly or Around.Page)
            {
                Assert.InRange(first, 10, 11);
            }
            else
            {
                Assert.Equal(50, first);
            }
        });

    /// <summary>
    /// Items put in before the rows that show do not move them, and at the page's start they push the rows down as in any part.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 1,000 rows of 20, scrolled to <paramref name="offset"/>.
    ///
    /// Steps:
    /// - Put 3 items in before the first; run a frame; read how far a row that showed moved.
    ///
    /// Expected:
    /// - It moved by <paramref name="moved"/>.
    /// </remarks>
    /// <param name="offset">The root's position.</param>
    /// <param name="moved">How far the row moved.</param>
    [Theory]
    [InlineData(5_000f, 0f)]
    [InlineData(0f, 60f)]
    public void ItemsPutInBefore_MoveOnlyAListWhoseStartShows(float offset, float moved) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(1_000, static _ => 20);
            scene.ScrollTo(offset);
            (int row, float top) = scene.FirstShown();
            scene.SetItems([-3, -2, -1, .. Enumerable.Range(0, 1_000)]);
            scene.RunFrame();

            Assert.Equal(top + moved, scene.TopOf(row), 0.01f);
        });

    /// <summary>
    /// A list that follows its end moves the page while the end shows; the least scroll up stops it, and a scroll down to the end makes
    /// it follow again (the owner's decision on Issue #2400).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 100 rows of 20 with FollowEnd, and a part of 50 after the list; the page is at its end.
    ///
    /// Steps:
    /// - Add an item; run a frame; read the place of the part after the list. Scroll up by 5; add an item; read the place again.
    ///   Scroll to the end; add an item; read it once more.
    ///
    /// Expected:
    /// - The part stays at 250 with the first item; after the scroll up it is at 255, and the item moves it to 275; after the scroll
    ///   to the end it is at 250 again and stays. The list tells that it follows, does not, and follows.
    /// </remarks>
    [Fact]
    public void FollowEnd_MovesThePage_WhileTheEndShows() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(100, static _ => 20, after: 50, change: static o => o with { FollowEnd = true });
            scene.ScrollTo(1_000_000);
            scene.RunFrame();
            scene.Add();
            (float, bool) atEnd = (scene.AfterTop, scene.List.IsFollowing.Get());
            scene.ScrollBy(-5);
            float up = scene.AfterTop;
            scene.Add();
            (float, float, bool) stopped = (up, scene.AfterTop, scene.List.IsFollowing.Get());
            scene.ScrollTo(1_000_000);
            scene.Add();

            Assert.Equal(((250f, true), (255f, 275f, false), (250f, true)), (atEnd, stopped, (scene.AfterTop, scene.List.IsFollowing.Get())));
        });

    /// <summary>
    /// A list that follows its end in the middle of a page does not move the page while the end still shows with the new item, and moves
    /// it only as far as the end needs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 3 rows of 20 with FollowEnd after a part of 200, and a part of 1,000 after the list: the list's end is at 260.
    ///
    /// Steps:
    /// - Add 3 items, one at a time, a frame after each; read the page's position after each.
    ///
    /// Expected:
    /// - 0, 0, and 20: the end is at 280, 300, and 320.
    /// </remarks>
    [Fact]
    public void FollowEnd_InTheMiddleOfAPage_MovesItOnlyForTheEnd() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(3, static _ => 20, after: 1_000, change: static o => o with { FollowEnd = true });
            scene.RunFrame();
            float[] offsets = new float[3];
            for (int i = 0; i < 3; i++)
            {
                scene.Add();
                offsets[i] = scene.Offset;
            }

            Assert.Equal([0f, 0f, 20f], offsets);
        });

    /// <summary>
    /// The header of a group stays at the start of the part of the page that shows while the group's rows scroll under it, and the end
    /// of the list pushes it out (the owner's decision on Issue #2400).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 100 rows of 20, each tenth a header whose rows follow it; a part of 1,000 after the list.
    ///
    /// Steps:
    /// - Scroll so that the row 25 is at the window's top, and read the top of its header, the row 20; scroll to where 10 of the list
    ///   still show, and read the last header's top; scroll past the list, and read whether a header shows.
    ///
    /// Expected:
    /// - 0; -10; and none.
    /// </remarks>
    [Fact]
    public void StickyHeader_StaysAtTheStartOfWhatShows() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(
                100,
                static _ => 20,
                after: 1_000,
                change: static o => o with { StickyParent = static i => i % 10 == 0 ? -1 : i / 10 * 10 }
            );
            scene.ScrollTo(200 + (25 * 20));
            float inside = scene.TopOf(20);
            scene.ScrollTo(200 + 2_000 - 10);
            float pushed = scene.TopOf(90);
            scene.ScrollTo(200 + 2_000 + 100);

            Assert.Equal((0f, -10f, false), (inside, pushed, scene.Live(0).Any(i => scene.TopOf(i) > -20)));
        });

    /// <summary>
    /// The rows that show are told as those that show in the window, and the list's own position stays 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 1,000 rows of 20.
    ///
    /// Steps:
    /// - Scroll to 1,210; read the list's visible range and its own position; scroll to the page's end, past the list; read the range.
    ///
    /// Expected:
    /// - The rows from 50 up to 66, and 0; then none: the part after the list, 2,000 high, fills the window.
    /// </remarks>
    [Fact]
    public void VisibleRange_IsWhatShowsInTheWindow() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(1_000, static _ => 20, after: 2_000);
            scene.ScrollTo(1_210);
            (IndexRange, float) inside = (scene.List.VisibleRange.Get(), scene.List.Scroll.Offset.Get().Y);
            scene.ScrollTo(1_000_000);

            Assert.Equal(((new IndexRange(50, 66), 0f), default(IndexRange)), (inside, scene.List.VisibleRange.Get()));
        });

    /// <summary>
    /// A frame that scrolls the box around the list over rows that are made allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scene with 100 rows of 20 and a cache that makes them all, scrolled down and up three times.
    ///
    /// Steps:
    /// - Scroll down by 40 and up by 40, a frame after each.
    ///
    /// Expected:
    /// - No byte is allocated.
    /// </remarks>
    [Fact]
    public void ScrollOverRowsMade_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(100, static _ => 20, change: static o => o with { CacheExtent = 5_000 });
            for (int i = 0; i < 3; i++)
            {
                scene.ScrollBy(40);
                scene.ScrollBy(-40);
            }

            long start = GC.GetAllocatedBytesForCurrentThread();
            scene.ScrollBy(40);
            scene.ScrollBy(-40);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
        });

    // 40 rows of 20, and then rows of 80: the mean of the first ones is a fourth of the others' height.
    private static float Taller(int i) => i < 40 ? 20 : 80;

    private static float Uneven(int i) =>
        (((i % 3) + 3) % 3) switch
        {
            0 => 20,
            1 => 50,
            _ => 35,
        };

    // A window of 400 × 300 whose root scrolls a column of a box, the list or the two lists next to each other, and a box. With
    // `inner`, the column is in a box of that height that scrolls too, 200 under the root's start.
    private sealed class Scene : IDisposable
    {
        private static readonly Color Gray = Color.FromRgb(0x808080);

        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly ScopeHandle _scope;
        private readonly CountingScheduler _scheduler = new();
        private readonly TestTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly Signal<IReadOnlyList<int>> _items;
        private readonly Dictionary<int, NodeHandle>[] _rows = [new(), new()];
        private ScrollState _scroll = new();
        private NodeHandle _after;

        public Scene(
            int count,
            Func<int, float> length,
            float? estimate = 20,
            float before = 200,
            float after = 200,
            Func<int, float>? second = null,
            float? inner = null,
            float own = 0,
            float max = 0,
            Func<Element, Element>? place = null,
            Func<VirtualOptions, VirtualOptions>? change = null
        )
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new CountingTarget(), _atlas, _scheduler, Gray, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _frames.Input = _input;
            _input.SetActive(true);
            _items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, count).ToArray());
            var options = new VirtualOptions { EstimatedExtent = estimate, CacheExtent = 100 };
            options = change?.Invoke(options) ?? options;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element MakeList(int which, Func<int, float> lengthOf) =>
                        Box()
                            .Width(200)
                            .FlexShrink(0)
                            .Overflow(Overflow.Visible, Overflow.Scroll)
                            .VirtualFor(
                                _items,
                                static i => i,
                                item =>
                                {
                                    Element row = Box().Height(lengthOf(item.Get())).Focusable();
                                    _rows[which][item.Get()] = row.Node;
                                    return row;
                                },
                                which == 0 ? List : new VirtualListState(),
                                options
                            );

                    Element lists = MakeList(0, length);
                    if (second is not null)
                    {
                        lists = Row(lists, MakeList(1, second)).AlignItems(AlignItems.FlexStart).FlexShrink(0);
                    }

                    if (own > 0)
                    {
                        lists = lists.Height(own);
                    }

                    if (max > 0)
                    {
                        lists = lists.MaxHeight(max);
                    }

                    lists = place?.Invoke(lists) ?? lists;

                    Element end = Box().Height(after).FlexShrink(0);
                    _after = end.Node;
                    Element column = Column(Box().Height(before).FlexShrink(0), lists, end);
                    if (inner is { } height)
                    {
                        column = Column(
                            Box().Height(200).FlexShrink(0),
                            column.Height(height).FlexShrink(0).Overflow(Overflow.Visible, Overflow.Scroll),
                            Box().Height(300).FlexShrink(0)
                        );
                    }

                    _tree.AppendChild(root, column.Height(300).Overflow(Overflow.Visible, Overflow.Scroll).ScrollState(_scroll).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            if (own > 0)
            {
                // The list scrolls itself.
                _scroll = List.Scroll;
            }

            _frames.Resize(new Size(400, 300), 1);
        }

        public VirtualListState List { get; } = new();

        public float Offset => _scroll.OffsetValue.Y;

        public float Max => _scroll.MaxOffsetValue.Y;

        public float Share => Offset / _scroll.MaxOffsetValue.Y;

        public float AfterTop => _frames.WindowBox(_after).Y;

        public float TopOf(int row, int list = 0) => _frames.WindowBox(_rows[list][row]).Y;

        public Rect BoxOf(int row) => _frames.WindowBox(_rows[0][row]);

        public bool IsFocused(int row) => _tree.MainWindow.Focus.Focused == _rows[0][row];

        // The first and the last row made, and how many.
        public (int First, int Last, int Count) Made(int list = 0)
        {
            int[] made = [.. Live(list).Order()];
            return made.Length == 0 ? (-1, -1, 0) : (made[0], made[^1], made.Length);
        }

        // The first row whose top is in the window, and its top.
        public (int Row, float Top) FirstShown(int list = 0)
        {
            int row = Live(list).Order().First(i => TopOf(i, list) >= 0);
            return (row, TopOf(row, list));
        }

        // Whether a made row is at the window's top, and one at its bottom.
        public (bool Top, bool Bottom) Covers(int list)
        {
            Rect[] boxes = [.. Live(list).Select(i => _frames.WindowBox(_rows[list][i]))];
            return (boxes.Any(static b => b.Y <= 0 && b.Y + b.Height > 0), boxes.Any(static b => b.Y < 300 && b.Y + b.Height >= 300));
        }

        public void ScrollTo(float offset)
        {
            _scroll.ScrollTo(new Vector2(0, offset));
            RunFrame();
        }

        public void ScrollBy(float delta) => ScrollTo(_scroll.OffsetValue.Y + delta);

        // Writes the position as a scroll bar whose thumb is at a share of its track does.
        public void DragThumbTo(float share) =>
            ((IScrollable)_scroll).ScrollTo(new Vector2(0, share * _scroll.MaxOffsetValue.Y), ScrollSource.ScrollBar);

        public void SetItems(int[] items) => _items.Set(items);

        // Adds an item after the last, and runs a frame.
        public void Add()
        {
            SetItems([.. _items.Peek(), _items.Peek().Count]);
            RunFrame();
        }

        public void Touch(PointerInputKind kind, int y, double milliseconds)
        {
            bool down = kind != PointerInputKind.Up;
            _input.Handle(
                new PointerInput(
                    kind,
                    50,
                    y,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    down ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true,
                    Pressure: down ? 0.5f : 0
                )
            );
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        public IEnumerable<int> Live(int list) => _rows[list].Where(pair => _tree.Nodes.IsAlive(pair.Value)).Select(static pair => pair.Key);

        public void RunFrame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Run();
        }
    }

    // A window that captures nothing and shows no cursor.
    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
