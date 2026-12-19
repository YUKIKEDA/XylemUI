namespace XylemUI.Primitives.Tests;

// The marks of the annotated scroll bar as one node draws them (row B10, design §13.1, "The shape of the annotated scroll bar", item
// 8). Unless a test says otherwise, the content is 800 long and the track 200, so a mark's place on the track is a quarter of its
// position.
public sealed class ScrollMarkLayerTests
{
    private static readonly Color Red = new(1, 0, 0, 1);
    private static readonly Color Blue = new(0, 0, 1, 1);

    /// <summary>
    /// Marks of a kind join with the mark before them where they start no more than a pixel past its end, as zed joins its
    /// markers; a mark of another kind between them, or a gap over a pixel, keeps them apart.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Looks of kinds 0 and 1 with no least length.
    ///
    /// Steps:
    /// - Join the marks 0 to 40 and 44 to 48 (a gap of 1 pixel), 56 to 60 (a gap of 2), of kind 0; 60 to 64 of kind 1; 64 to 68 of
    ///   kind 0. Read the rectangles.
    ///
    /// Expected:
    /// - 0 to 12 (the first two joined), 14 to 15, 15 to 16 of kind 1, 16 to 17.
    /// </remarks>
    [Fact]
    public void Join_JoinsMarksOfAKind_NoMoreThanAPixelApart()
    {
        ScrollMarkLayer layer = Joined(
            [new ScrollMark(0, 40, 0), new ScrollMark(44, 48, 0), new ScrollMark(56, 60, 0), new ScrollMark(60, 64, 1), new ScrollMark(64, 68, 0)],
            static kind => new ScrollMarkLook(kind == 0 ? Red : Blue, 0, 4, 0)
        );

        Assert.Equal([(0f, 12f, Red), (14f, 15f, Red), (15f, 16f, Blue), (16f, 17f, Red)], Spans(layer));
    }

    /// <summary>
    /// A mark's length is kept between its look's least and most lengths, and a mark that ends before it starts has the least.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A look of the least length 3 and the most 5.
    ///
    /// Steps:
    /// - Join the marks 200 to 204 (1 pixel), 300 to 280 (ends before it starts), and 400 to 500 (25 pixels). Read the rectangles.
    ///
    /// Expected:
    /// - 50 to 53, 75 to 78, 100 to 105.
    /// </remarks>
    [Fact]
    public void Join_KeepsALengthBetweenTheLeastAndTheMost()
    {
        ScrollMarkLayer layer = Joined(
            [new ScrollMark(200, 204, 0), new ScrollMark(300, 280, 0), new ScrollMark(400, 500, 0)],
            static _ => new ScrollMarkLook(Red, 0, 4, 3, 5)
        );

        Assert.Equal([(50f, 53f, Red), (75f, 78f, Red), (100f, 105f, Red)], Spans(layer));
    }

    /// <summary>
    /// Marks the app gives out of order are joined in the order of their starts, and a mark past the track's end is kept on it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Looks of kind 0 with no least length and of kind 1 with the least length 4.
    ///
    /// Steps:
    /// - Join the marks 790 to 800 of kind 0, 400 to 404 and 0 to 4 of kind 0, and 800 to 800 of kind 1. Read the rectangles.
    ///
    /// Expected:
    /// - 0 to 1, 100 to 101, 197.5 to 200, and 196 to 200 of kind 1 (moved back onto the track).
    /// </remarks>
    [Fact]
    public void Join_SortsMarksOutOfOrder_AndKeepsThemOnTheTrack()
    {
        ScrollMarkLayer layer = Joined(
            [new ScrollMark(790, 800, 0), new ScrollMark(400, 404, 0), new ScrollMark(0, 4, 0), new ScrollMark(800, 800, 1)],
            static kind => new ScrollMarkLook(kind == 0 ? Red : Blue, 0, 4, kind * 4)
        );

        Assert.Equal([(0f, 1f, Red), (100f, 101f, Red), (197.5f, 200f, Red), (196f, 200f, Blue)], Spans(layer));
    }

    /// <summary>
    /// The look of each kind is asked once however many marks it has, and with no look, no marks, no content, or no track there are
    /// no rectangles.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five marks of kinds 0 and 1, and a look that counts its calls.
    ///
    /// Steps:
    /// - Ask the looks; read the calls. Join with no look, with no marks, with a content 0 long, and with a track 0 long, reading the
    ///   rectangles' count after each.
    ///
    /// Expected:
    /// - Two calls; no rectangles each time.
    /// </remarks>
    [Fact]
    public void AskLooks_AsksEachKindOnce_AndNothingIsJoinedWithoutALookOrALength()
    {
        ScrollMark[] marks = [new(0, 4, 0), new(8, 12, 1), new(16, 20, 0), new(24, 28, 1), new(32, 36, 0)];
        int calls = 0;
        var layer = new ScrollMarkLayer(vertical: true);
        layer.AskLooks(marks, _ =>
        {
            calls++;
            return new ScrollMarkLook(Red, 0, 4, 0);
        });
        var counts = new List<int>();

        layer.Join(marks, 0, 200, null);
        counts.Add(layer.Rects.Length);
        layer.Join(marks, 800, 0, null);
        counts.Add(layer.Rects.Length);
        layer.Join(null, 800, 200, null);
        counts.Add(layer.Rects.Length);
        layer.AskLooks(marks, null);
        layer.Join(marks, 800, 200, null);
        counts.Add(layer.Rects.Length);

        Assert.Equal(2, calls);
        Assert.Equal([0, 0, 0, 0], counts);
    }

    /// <summary>
    /// The rectangles are drawn over the track's box: across a vertical track from its left edge, or from its right where the text
    /// runs right to left, and down from a horizontal track's top; none while the bar hides.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The mark 0 to 40 of a look 4 wide, 2 from the content's side, joined on a vertical layer and on a horizontal one.
    ///
    /// Steps:
    /// - Draw each over the box (10, 20, 12, 200): the vertical layer, then from the right, then hidden; the horizontal layer.
    ///
    /// Expected:
    /// - (12, 20, 4, 10); (16, 20, 4, 10); nothing; (10, 22, 10, 4).
    /// </remarks>
    [Fact]
    public void Draw_PutsTheRectanglesAcrossTheTrackFromTheContentsSide()
    {
        ScrollMark[] marks = [new(0, 40, 0)];
        Func<int, ScrollMarkLook> look = static _ => new(Red, 2, 4, 0);
        ScrollMarkLayer vertical = Joined(marks, look);
        ScrollMarkLayer horizontal = Joined(marks, look, vertical: false);
        var box = new Rect(10, 20, 12, 200);

        List<FillRectCommand> left = Draw(vertical, box);
        vertical.FromRight = true;
        List<FillRectCommand> right = Draw(vertical, box);
        vertical.Shown = false;
        List<FillRectCommand> hidden = Draw(vertical, box);

        Assert.Equal([new FillRectCommand(12, 20, 4, 10, Red)], left);
        Assert.Equal([new FillRectCommand(16, 20, 4, 10, Red)], right);
        Assert.Empty(hidden);
        Assert.Equal([new FillRectCommand(10, 22, 10, 4, Red)], Draw(horizontal, box));
    }

    private static ScrollMarkLayer Joined(ScrollMark[] marks, Func<int, ScrollMarkLook> look, bool vertical = true)
    {
        var layer = new ScrollMarkLayer(vertical);
        layer.AskLooks(marks, look);
        layer.Join(marks, 800, 200, null);
        return layer;
    }

    private static (float, float, Color)[] Spans(ScrollMarkLayer layer)
    {
        var spans = new List<(float, float, Color)>();
        foreach (ScrollMarkLayer.MarkRect rect in layer.Rects)
        {
            spans.Add((rect.Start, rect.End, rect.Color));
        }

        return [.. spans];
    }

    private static List<FillRectCommand> Draw(ScrollMarkLayer layer, Rect box)
    {
        var list = new DisplayList();
        layer.Draw(new DrawingContext(list, default), box);
        var rects = new List<FillRectCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.FillRect)
            {
                rects.Add(reader.ReadFillRect());
            }
        }

        return rects;
    }
}
