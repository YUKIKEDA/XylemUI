namespace XylemUI.Tests;

// The lines of a grid of tiles (TileLines, design §3.4, "タイルの格子"): the number of tiles in a line, and the cache of the lines,
// compared with a model that walks the items one by one. The model's tiles are 7 long along with 3 between the lines; a line holds
// floor(width / 10) tiles of at least 10 across, with no space between them.
public sealed class TileLinesTests
{
    private static readonly TileLayout Layout = new()
    {
        MinTileExtent = 10,
        TileExtent = 7,
        MainSpacing = 3,
    };

    /// <summary>
    /// The number of tiles in a line is floor((W + s) / (m + s)), at least 1 and at most the bound, as WinUI's UniformGridLayout
    /// counts them (design §3.4, "段の中の数", P2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Count the tiles for each width, least length, space, and bound of the table.
    ///
    /// Expected:
    /// - The count of the table: a width that fits 3 and a bit gives 3, one that fits exactly 2 gives 2, one under a tile gives 1,
    ///   and a bound of 5 holds 16 to 5.
    /// </remarks>
    /// <param name="width">The content box's length across.</param>
    /// <param name="min">The least length of a tile.</param>
    /// <param name="spacing">The space between two tiles.</param>
    /// <param name="max">The bound.</param>
    /// <param name="expected">The number.</param>
    [Theory]
    [InlineData(200f, 60f, 10f, int.MaxValue, 3)]
    [InlineData(130f, 60f, 10f, int.MaxValue, 2)]
    [InlineData(50f, 60f, 10f, int.MaxValue, 1)]
    [InlineData(0f, 60f, 10f, int.MaxValue, 1)]
    [InlineData(1_000f, 60f, 10f, 5, 5)]
    [InlineData(1_000f, 62.5f, 0f, 20, 16)]
    public void Columns_AreCountedFromTheLeastLength(float width, float min, float spacing, int max, int expected) =>
        Assert.Equal(expected, TileLines.CountColumns(width, min, spacing, max));

    /// <summary>
    /// The positions, the items at positions, the lines, and the places across follow the model through random insertions and
    /// removals that add and take items that take a line, measurements of those items, and changes of the number of tiles in a
    /// line; the segments' tree keeps its rules (design §3.4, "段のキャッシュ", the owner's decision of 2026-12-21).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 2,000 items, each tenth item one that takes a line; a width of 45 (4 tiles a line).
    ///
    /// Steps:
    /// - 200 random steps: insert 1 to 700 items (a third of them take a line), remove 1 to 700, measure an item that takes a line
    ///   10 to 40 long, or change the width between 5 and 95. After each, compare every item and the end with the model.
    ///
    /// Expected:
    /// - PositionOf, LengthOf, IndexAt (at each line's start, just before and after it, and past the end), LineOf, ColumnOf, IsFull,
    ///   and ContentLength agree with the model; the tree has no broken rule.
    /// </remarks>
    [Fact]
    public void RandomSplices_FollowTheModel()
    {
        var random = new Random(1503);
        var model = new Model();
        for (int i = 0; i < 2_000; i++)
        {
            model.Full.Add(i % 10 == 9);
            model.Lengths.Add(float.NaN);
        }

        var lines = new TileLines(Layout, null);
        lines.Begin(45);
        model.Columns = 4;
        lines.Reset(model.Full.Count, i => model.Full[i], default);
        Compare(lines, model);
        for (int step = 0; step < 200; step++)
        {
            switch (random.Next(4))
            {
                case 0:
                {
                    int start = random.Next(model.Full.Count + 1);
                    int count = random.Next(1, 700);
                    for (int i = 0; i < count; i++)
                    {
                        model.Full.Insert(start + i, random.Next(3) == 0);
                        model.Lengths.Insert(start + i, float.NaN);
                    }

                    lines.Insert(start, count, i => model.Full[i]);
                    break;
                }

                case 1 when model.Full.Count > 0:
                {
                    int start = random.Next(model.Full.Count);
                    int count = Math.Min(random.Next(1, 700), model.Full.Count - start);
                    lines.Remove(start, count);
                    model.Full.RemoveRange(start, count);
                    model.Lengths.RemoveRange(start, count);
                    break;
                }

                case 2 when model.Full.Count > 0:
                {
                    int index = random.Next(model.Full.Count);
                    float length = random.Next(10, 41);
                    if (model.Full[index])
                    {
                        model.Lengths[index] = length;
                    }

                    lines.SetLength(index, length);
                    break;
                }

                default:
                {
                    float width = random.Next(5, 96);
                    lines.Begin(width);
                    model.Columns = Math.Max(1, (int)(width / 10));
                    break;
                }
            }

            Compare(lines, model);
        }
    }

    /// <summary>
    /// More items that take a line than the scratch of one insertion holds (256 segments) go in through several, at a reset and at an
    /// insertion.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A width of 45 (4 tiles a line).
    ///
    /// Steps:
    /// - Reset to 3,000 items, each other one taking a line; insert 1,000 items that all take a line at 501.
    ///
    /// Expected:
    /// - Both agree with the model, with 1,500 and then 2,500 items that take a line.
    /// </remarks>
    [Fact]
    public void ManySegments_GoInThroughSeveralScratches()
    {
        var model = new Model { Columns = 4 };
        for (int i = 0; i < 3_000; i++)
        {
            model.Full.Add(i % 2 == 1);
            model.Lengths.Add(float.NaN);
        }

        var lines = new TileLines(Layout, 12);
        model.Estimate = 12;
        lines.Begin(45);
        lines.Reset(model.Full.Count, i => model.Full[i], default);
        int reset = lines.FullCount;
        Compare(lines, model);
        for (int i = 0; i < 1_000; i++)
        {
            model.Full.Insert(501 + i, true);
            model.Lengths.Insert(501 + i, float.NaN);
        }

        lines.Insert(501, 1_000, i => model.Full[i]);

        Assert.Equal(1_500, reset);
        Assert.Equal(2_500, lines.FullCount);
        Compare(lines, model);
    }

    /// <summary>
    /// With no function that names the items that take a line, the one segment holds every item, through a reset, an insertion, and
    /// a removal (design §3.4, "段のキャッシュ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A width of 45 (4 tiles a line), and no function for the items that take a line.
    ///
    /// Steps:
    /// - Reset to 10 items; insert 2 at 3; remove 4 at 0.
    ///
    /// Expected:
    /// - After each, the cache agrees with a model of as many tiles: one segment, its tiles the number of items.
    /// </remarks>
    [Fact]
    public void NoFullLine_TheSegmentHoldsEveryItem()
    {
        var model = new Model { Columns = 4 };
        void Resize(int count)
        {
            model.Full.Clear();
            model.Lengths.Clear();
            for (int i = 0; i < count; i++)
            {
                model.Full.Add(false);
                model.Lengths.Add(float.NaN);
            }
        }

        var lines = new TileLines(Layout, 12);
        model.Estimate = 12;
        lines.Begin(45);
        lines.Reset(10, null, default);
        Resize(10);
        Compare(lines, model);
        lines.Insert(3, 2, null);
        Resize(12);
        Compare(lines, model);
        lines.Remove(0, 4);
        Resize(8);
        Compare(lines, model);
        Assert.Equal(1, lines.SegmentCount);
    }

    /// <summary>
    /// A change of the number of tiles in a line, back and forth, sums the segments again in place and allocates nothing (design
    /// §3.4, "割り当て", PR #1505's proposal 8).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 100,000 items with an item that takes a line each 100 (1,000 segments); a width of 45.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: begin with a width of 95 or 45 by the
    ///   iteration's number, and read the position of item 50,000.
    ///
    /// Expected:
    /// - No window allocates.
    /// </remarks>
    [Fact]
    public void ColumnChange_AllocatesNothing()
    {
        var lines = new TileLines(Layout, 20);
        lines.Begin(45);
        lines.Reset(100_000, static i => i % 100 == 0, default);
        float sink = 0;
        void Step(int i)
        {
            lines.Begin(i % 2 == 0 ? 95 : 45);
            sink += lines.PositionOf(50_000);
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Step);
        Assert.True(sink > 0);
    }

    // Checks every item, the end, and the positions around each line's start against the model.
    private static void Compare(TileLines lines, Model model)
    {
        Assert.Null(lines.Violation());

        // Taken once: it reads every item, and the lengths of all of them are asked for.
        float estimate = model.MeanEstimate();
        model.Walk(estimate, out float[] starts, out List<(float Start, int First)> lineStarts);
        int count = model.Full.Count;
        for (int i = 0; i <= count; i++)
        {
            Near(starts[i], lines.PositionOf(i));
        }

        Near(count == 0 ? 0 : starts[count] - Layout.MainSpacing, lines.ContentLength());
        for (int i = 0; i < count; i++)
        {
            bool full = model.Full[i];
            Assert.Equal(full, lines.IsFull(i));
            Near(model.LengthOf(i, estimate), lines.LengthOf(i));
            IndexRange line = model.LineOf(i);
            Assert.Equal(line, lines.LineOf(i));
            Assert.Equal(full ? -1 : i - line.Start, lines.ColumnOf(i));
        }

        Assert.Equal(0, lines.IndexAt(-5));
        if (count == 0)
        {
            Assert.Equal(0, lines.IndexAt(0));
            return;
        }

        Assert.Equal(lineStarts[^1].First, lines.IndexAt(starts[count] + 100));
        for (int k = 0; k < lineStarts.Count; k++)
        {
            (float start, int first) = lineStarts[k];
            Assert.Equal(first, lines.IndexAt(start + Slack(start)));
            if (k > 0)
            {
                Assert.Equal(lineStarts[k - 1].First, lines.IndexAt(start - Slack(start)));
            }
        }
    }

    // A float of the size of a position, to within its rounding: the model adds in doubles, the lines in floats from double sums.
    private static void Near(float expected, float actual) => Assert.Equal(expected, actual, Slack(expected) / 2);

    // A distance from a position that is past its rounding and within the 3 between two lines.
    private static float Slack(float position) => Math.Max(0.01f, Math.Abs(position) * 4e-6f);

    // The items one by one: whether each takes a line, its measured length (NaN for none), and the tiles in a line.
    private sealed class Model
    {
        public List<bool> Full { get; } = [];

        public List<float> Lengths { get; } = [];

        public int Columns { get; set; } = 1;

        public float? Estimate { get; set; }

        public float LengthOf(int index, float estimate)
        {
            if (!Full[index])
            {
                return 7;
            }

            return float.IsNaN(Lengths[index]) ? estimate : Lengths[index];
        }

        public IndexRange LineOf(int index)
        {
            if (Full[index])
            {
                return new IndexRange(index, index + 1);
            }

            int runStart = index;
            while (runStart > 0 && !Full[runStart - 1])
            {
                runStart--;
            }

            int runEnd = index;
            while (runEnd < Full.Count && !Full[runEnd])
            {
                runEnd++;
            }

            int start = runStart + ((index - runStart) / Columns * Columns);
            return new IndexRange(start, Math.Min(start + Columns, runEnd));
        }

        // The start of each item's line and of the end, and the start and the first item of each line.
        public void Walk(float estimate, out float[] starts, out List<(float Start, int First)> lines)
        {
            int count = Full.Count;
            starts = new float[count + 1];
            lines = [];
            double position = 0;
            int column = 0;
            for (int i = 0; i < count; i++)
            {
                if (Full[i])
                {
                    if (column > 0)
                    {
                        position += 10;
                        column = 0;
                    }

                    starts[i] = (float)position;
                    lines.Add(((float)position, i));
                    position += LengthOf(i, estimate) + 3;
                    continue;
                }

                if (column == 0)
                {
                    lines.Add(((float)position, i));
                }

                starts[i] = (float)position;
                if (++column == Columns)
                {
                    position += 10;
                    column = 0;
                }
            }

            if (column > 0)
            {
                position += 10;
            }

            starts[count] = (float)position;
        }

        // The length of an item not measured yet: the given one, or the mean of the measured ones.
        public float MeanEstimate()
        {
            if (Estimate is { } estimate)
            {
                return estimate;
            }

            double sum = 0;
            int measured = 0;
            for (int i = 0; i < Full.Count; i++)
            {
                if (Full[i] && !float.IsNaN(Lengths[i]))
                {
                    sum += Lengths[i];
                    measured++;
                }
            }

            return measured > 0 ? (float)(sum / measured) : 0;
        }
    }
}
