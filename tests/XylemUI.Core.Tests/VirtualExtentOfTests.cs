using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The lengths an app gives a virtualized list's rows before they are made (VirtualOptions.ExtentOf, design §3.4, "予定表のタイムラインが足す
// 2 つの口"). The list is a box 200 wide and 100 high of 10,000 rows with a gap of 2, whose content asks for 5; the length of the row i is
// 10 + (i * 7 % 23). Each test runs with the items in a signal of a list and in a list signal.
[Collection(UiThreadGroup.Name)]
public sealed class VirtualExtentOfTests(UiThreadFixture ui)
{
    private const int Count = 10_000;
    private const float Gap = 2;

    /// <summary>
    /// The content's length is exact from the first frame and stays so while the rows are made, and an index far from them is reached
    /// in one frame at its exact position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, drawn once.
    ///
    /// Steps:
    /// - Read the content's length; move to the index 7,000 at the top; run one frame; read the length, the offset, and the row's box.
    ///
    /// Expected:
    /// - The length is the sum of the 10,000 lengths and the 9,999 gaps, before and after. The offset is the sum of the lengths and gaps
    ///   before the row, and the row is at the window's top with its given length.
    /// </remarks>
    /// <param name="signal">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Positions_AreExact_BeforeTheRowsAreMade(bool signal) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal);

            float before = scene.List.PositionOf(Count);
            scene.List.ScrollToIndex(7000, ScrollAlign.Top);
            scene.Frame();

            Assert.Equal(PositionOf(Count), before);
            Assert.Equal(before, scene.List.PositionOf(Count));
            Assert.Equal(PositionOf(7000), scene.List.Scroll.OffsetValue.Y);
            Assert.Equal(new Rect(0, 0, 200, LengthOf(7000)), scene.RowRect(7000));
        });

    /// <summary>
    /// A row takes its given length whatever its content asks for, and the next row starts after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, whose rows' content is 5 or 90 high, and each given length 10 to 32; drawn once.
    ///
    /// Steps:
    /// - Read the boxes of the rows 0 to 2.
    ///
    /// Expected:
    /// - The heights are 10, 17, and 24, and the rows start at 0, 12, and 31.
    /// </remarks>
    /// <param name="content">The height the rows' content asks for.</param>
    [Theory]
    [InlineData(5)]
    [InlineData(90)]
    public void Rows_TakeTheGivenLength_NotTheirContents(float content) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal: false, content: content);

            Assert.Equal(
                [new Rect(0, 0, 200, 10), new Rect(0, 12, 200, 17), new Rect(0, 31, 200, 24)],
                new[] { scene.RowRect(0), scene.RowRect(1), scene.RowRect(2) }
            );
        });

    /// <summary>
    /// When the length of a row above the viewport changes, the rows after it move by the difference and the rows in view stay where
    /// they are; when one in view changes, the rows under it move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, scrolled 3 into the row 500, whose place is then the viewport's start.
    ///
    /// Steps:
    /// - Make the row 100 as long as before and 40 more, tell the list, and run a frame; make the row 501 20 longer, tell the list, and
    ///   run a frame. Read the position of the row 600, the offset, and the boxes of the rows 501 and 502 after each.
    ///
    /// Expected:
    /// - After the first, the row 600 and the offset are 40 further, and the rows in view are where they were. After the second, the row
    ///   600 is 60 further, the offset the same as after the first, the row 501 is 20 longer, and the row 502 starts 20 lower.
    /// </remarks>
    /// <param name="signal">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidateExtent_MovesTheRowsAfter_AndKeepsTheRowAtTheStart(bool signal) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal);
            scene.List.Scroll.ScrollTo(new Vector2(0, PositionOf(500) + 3));
            scene.Frame();
            (Rect second, Rect third) = (scene.RowRect(501), scene.RowRect(502));

            scene.Longer[100] = 40;
            scene.List.InvalidateExtent(100);
            scene.Frame();
            float above = scene.List.PositionOf(600);
            float offset = scene.List.Scroll.OffsetValue.Y;
            (Rect Second, Rect Third) kept = (scene.RowRect(501), scene.RowRect(502));
            scene.Longer[501] = 20;
            scene.List.InvalidateExtent(501);
            scene.Frame();

            Assert.Equal(PositionOf(600) + 40, above);
            Assert.Equal(PositionOf(500) + 3 + 40, offset);
            Assert.Equal((second, third), kept);
            Assert.Equal(PositionOf(600) + 60, scene.List.PositionOf(600));
            Assert.Equal(offset, scene.List.Scroll.OffsetValue.Y);
            Assert.Equal(second with { Height = second.Height + 20 }, scene.RowRect(501));
            Assert.Equal(third with { Y = third.Y + 20 }, scene.RowRect(502));
        });

    /// <summary>
    /// A row whose length is told to have changed again and again is laid out with the last one, and a length that is the same asks
    /// for no frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, drawn until it asks for no frame.
    ///
    /// Steps:
    /// - Tell the list that the row 1 changed, with the same length; read whether a frame is asked for. Tell it of every row, all 1
    ///   longer; run a frame.
    ///
    /// Expected:
    /// - No frame is asked for first. Then the row 1 is 18 high at 13, and the content is 10,000 longer.
    /// </remarks>
    /// <param name="signal">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidateExtents_ReadsEveryRow_AndTheSameLengthAsksForNoFrame(bool signal) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal);
            scene.Frame();
            bool pending = scene.Scheduler.Pending;

            scene.List.InvalidateExtent(1);
            bool asked = scene.Scheduler.Pending;
            scene.More = 1;
            scene.List.InvalidateExtents();
            scene.Frame();

            Assert.Equal((false, false), (pending, asked));
            Assert.Equal(new Rect(0, 13, 200, 18), scene.RowRect(1));
            Assert.Equal(PositionOf(Count) + Count, scene.List.PositionOf(Count));
        });

    /// <summary>
    /// The list reads the lengths when the items change and not while it scrolls, which allocates nothing between rows: a signal of a
    /// list reads each item once, a list signal the items put in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, drawn once.
    ///
    /// Steps:
    /// - Count the calls of the first frame. Scroll by 1 inside the first row twice, and measure the second's allocations. Scroll far. Put
    ///   3 items before the first; count the calls.
    ///
    /// Expected:
    /// - 10,000 calls first, none for the scrolls, 0 bytes; then 10,003 calls for the signal of a list and 3 for the list signal; the
    ///   content is as long as the 10,003 lengths.
    /// </remarks>
    /// <param name="signal">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtentOf_IsCalledWhenTheItemsChange_NotInAScroll(bool signal) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal);
            int first = scene.Calls;
            _ = Scroll(1);
            _ = Scroll(2);
            PerformanceAssert.EndBackgroundGc();
            long allocated = Scroll(3);
            _ = Scroll(50_000);
            int scrolled = scene.Calls;
            _ = Scroll(0);

            scene.Insert(3);
            scene.Frame();

            Assert.Equal((Count, Count), (first, scrolled));
            Assert.Equal(0, allocated);
            Assert.Equal(signal ? 3 : Count + 3, scene.Calls - scrolled);

            // The function goes by index: the list signal's rows kept the lengths they had.
            Assert.Equal(signal ? PositionOf(Count) + PositionOf(3) : PositionOf(Count + 3), scene.List.PositionOf(Count + 3));

            long Scroll(float y)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                scene.List.Scroll.ScrollTo(new Vector2(0, y));
                scene.Frame();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
        });

    /// <summary>
    /// A length that is not a finite number above 0 throws where the app told of the change, and the list keeps the lengths before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, drawn once.
    ///
    /// Steps:
    /// - Make the row 5's length the case's; tell the list of the row 5, then of every row; read the content's length.
    ///
    /// Expected:
    /// - Both throw InvalidOperationException, and the content's length is the one before.
    /// </remarks>
    /// <param name="length">The length.</param>
    /// <param name="signal">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, true)]
    [InlineData(float.NaN, false)]
    [InlineData(float.PositiveInfinity, true)]
    public void ABadLength_Throws_AndKeepsTheLengths(float length, bool signal) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal);
            scene.Bad = (5, length);

            _ = Assert.Throws<InvalidOperationException>(() => scene.List.InvalidateExtent(5));
            _ = Assert.Throws<InvalidOperationException>(scene.List.InvalidateExtents);

            Assert.Equal(PositionOf(Count), scene.List.PositionOf(Count));
        });

    /// <summary>
    /// A change of the items whose lengths are bad is reported; the list keeps the items before it, and with a list signal, which has
    /// the new items already, it stays whole and reads the lengths at the next change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list, drawn once; the handler of ErrorReporting records.
    ///
    /// Steps:
    /// - Make the length of the index 0 NaN; put 1 item before the first; run a frame. Make the length good; put 1 item more; run a frame.
    ///
    /// Expected:
    /// - One report, of an InvalidOperationException. The position of the end is that of 10,002 rows at the end.
    /// </remarks>
    /// <param name="signal">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABadLengthOfAChange_IsReported_AndTheNextChangeReadsAgain(bool signal) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal);
            List<ErrorReport> reports = [];
            Action<ErrorReport> before = ErrorReporting.Handler;
            ErrorReporting.Handler = reports.Add;
            try
            {
                scene.Bad = (0, float.NaN);
                scene.Insert(1);
                scene.Frame();
                scene.Bad = (-1, 0);
                scene.Insert(1);
                scene.Frame();
            }
            finally
            {
                ErrorReporting.Handler = before;
            }

            ErrorReport report = Assert.Single(reports);
            _ = Assert.IsType<InvalidOperationException>(report.Exception);

            // With the list signal the 10,000 rows keep their lengths, and the two put in take those of the indices 0 and 1.
            Assert.Equal(signal ? PositionOf(Count) + PositionOf(2) : PositionOf(Count + 2), scene.List.PositionOf(Count + 2));
        });

    /// <summary>
    /// The function goes with no other source of the rows' lengths, and a list without it is not told of a change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make the list with ExtentOf and each of FixedExtent, EstimatedExtent, Tiles, Loop, and FillsViewport; make one with
    ///   FixedExtent alone, and tell it that a length changed; tell the list of the index 10,000.
    ///
    /// Expected:
    /// - ArgumentException for each pair; InvalidOperationException for the two calls; ArgumentOutOfRangeException for the index.
    /// </remarks>
    [Fact]
    public void OtherLengths_AreRefused() =>
        ui.Invoke(() =>
        {
            VirtualOptions[] refused =
            [
                new() { ExtentOf = LengthOf, FixedExtent = 20 },
                new() { ExtentOf = LengthOf, EstimatedExtent = 20 },
                new()
                {
                    ExtentOf = LengthOf,
                    Tiles = new TileLayout { Columns = 2, TileExtent = 20 },
                },
                new() { ExtentOf = LengthOf, Loop = true },
                new() { ExtentOf = LengthOf, FillsViewport = true },
            ];
            Assert.All(refused, static options => Assert.Throws<ArgumentException>(() => new Scene(signal: false, options: options).Dispose()));

            using var fixedRows = new Scene(signal: false, options: new VirtualOptions { FixedExtent = 20 });
            _ = Assert.Throws<InvalidOperationException>(() => fixedRows.List.InvalidateExtent(0));
            _ = Assert.Throws<InvalidOperationException>(fixedRows.List.InvalidateExtents);

            using var given = new Scene(signal: false);
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => given.List.InvalidateExtent(Count));
        });

    /// <summary>
    /// A list that follows its end stays at it when the last row, or one far above, changes its given length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list with FollowEnd, drawn once.
    ///
    /// Steps:
    /// - Read the offset; make the last row 40 longer, tell the list, run a frame, and read it; make the row 100 5 longer, tell the
    ///   list, run a frame, and read it.
    ///
    /// Expected:
    /// - The offset is each time the last row's end less the viewport's 100, and the list still follows.
    /// </remarks>
    /// <param name="signal">Whether the items are in a list signal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidateExtent_KeepsAListThatFollowsItsEnd_AtTheEnd(bool signal) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(signal, follow: true);
            float end = PositionOf(Count) - Gap - 100;
            float first = scene.List.Scroll.OffsetValue.Y;

            scene.Longer[Count - 1] = 40;
            scene.List.InvalidateExtent(Count - 1);
            scene.Frame();
            float grown = scene.List.Scroll.OffsetValue.Y;
            scene.Longer[100] = 5;
            scene.List.InvalidateExtent(100);
            scene.Frame();

            Assert.Equal([end, end + 40, end + 45], new[] { first, grown, scene.List.Scroll.OffsetValue.Y });
            Assert.True(scene.List.IsFollowing.Get());
        });

    private static float LengthOf(int index) => 10 + ((index * 7) % 23);

    // The position of a row's start, or with the count the end of the last row's gap.
    private static float PositionOf(int index)
    {
        float position = 0;
        for (int i = 0; i < index; i++)
        {
            position += LengthOf(i) + Gap;
        }

        return position;
    }

    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly Dictionary<int, NodeHandle> _rows = [];
        private readonly ScopeHandle _scope;
        private readonly WindowFrames _frames;
        private readonly Signal<IReadOnlyList<int>>? _items;
        private readonly ListSignal<int, int>? _list;
        private int _next = -1;

        public Scene(bool signal, float content = 5, VirtualOptions? options = null, bool follow = false)
        {
            NodeHandle root = Tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(Tree, root, new CountingTarget(), _atlas, Scheduler, Color.FromRgb(0x808080));
            int[] items = [.. Enumerable.Range(0, Count)];
            options ??= new VirtualOptions
            {
                CacheExtent = 0,
                ExtentOf = Extent,
                FollowEnd = follow,
            };
            if (signal)
            {
                _list = Signal.CreateList<int, int>(items, static item => item);
            }
            else
            {
                _items = Signal.Create<IReadOnlyList<int>>(items);
            }

            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = Box().Width(200).Height(100).Overflow(Overflow.Visible, Overflow.Scroll);
                    box = _list is not null
                        ? box.VirtualFor(_list, Render, List, options)
                        : box.VirtualFor(_items!, static item => item, Render, List, options);
                    Tree.AppendChild(root, Column(box.Gap(Gap)).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(400, 300), 1);

            Element Render(IReadOnlySignal<int> item)
            {
                Element row = Box(Box().Height(content));
                _rows[item.Get()] = row.Node;
                return row;
            }
        }

        public UiTree Tree { get; } = new();

        public VirtualListState List { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        // What each row is longer than LengthOf by, and every row; a row whose length is bad; the calls of the function.
        public Dictionary<int, float> Longer { get; } = [];

        public float More { get; set; }

        public (int Index, float Length) Bad { get; set; } = (-1, 0);

        public int Calls { get; private set; }

        public Rect RowRect(int item) => _frames.WindowBox(_rows[item]);

        public void Frame() => Scheduler.Run();

        // Puts new items before the first.
        public void Insert(int count)
        {
            int[] added = new int[count];
            for (int i = 0; i < count; i++)
            {
                added[i] = _next--;
            }

            if (_list is not null)
            {
                _list.Splice(0, 0, added);
            }
            else
            {
                _items!.Set([.. added, .. _items.Peek()]);
            }
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private float Extent(int index)
        {
            Calls++;
            return index == Bad.Index ? Bad.Length : LengthOf(index) + More + Longer.GetValueOrDefault(index);
        }
    }
}
