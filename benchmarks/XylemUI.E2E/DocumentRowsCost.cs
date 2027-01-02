using System.Diagnostics;
using XylemUI.Primitives;

namespace XylemUI.E2E;

// The cost of a document's rows (row DV6, design §13.1, "行の並び" and "後ろの番号"), with no window and no view: a document of one list
// of 10,000 items, each with a paragraph (20,001 rows). Timed, each as the median, least, and most of its samples, with the bytes it
// allocates:
// - make: the rows of the document made from its blocks (7 samples);
// - type: a paragraph in the middle item replaced in the document and in the rows, as one character typed there (101 samples);
// - front: an item put before the others, the list replaced in the document and in the rows (7 samples): the public
//   Replace(BlockId, Block) takes new items for the whole list, so all its rows are made again (a known limit until row RT1a's splice
//   of children);
// - scroll_all: a window of 60 rows moved down by one row, 10,000 times, with the place of each of its rows asked, as the accessibility
//   tree asks (the step's time, over 11 passes of 1,000 steps);
// - scroll_new: the same steps with the place of the row that comes in alone asked, as the number mark of a new row asks;
// - jump: the place of the first item and of the last asked in turn, as a drag of the scroll bar far away asks, which walks the
//   list's children from the last place (101 samples);
// - front_children: an item put before the others in the rows alone, as row RT1a's splice of children in the document will make it
//   (DocumentRows.ReplaceChildren; 101 samples), last, since the document does not hold those items.
// The places are checked against a walk over the parent's children after each pass, and their sum is reported, so that no call is
// optimized away.
internal static class DocumentRowsCost
{
    private const int Count = 10_000;
    private const int Window = 60;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("document-rows");
        report.Number("items", Count);
        Document document = ListDocument();
        var rows = new DocumentRows(document.Blocks);
        report.Number("rows", rows.Rows.Count);

        Measure(report, "make", 7, () => _ = new DocumentRows(document.Blocks).Rows.Count);

        int typed = 0;
        Measure(report, "type", 101, () =>
        {
            Block paragraph = Paragraph($"item {Count / 2} {typed++}");
            document.Replace(((ListBlock)document.Blocks[0]).Items[Count / 2].Blocks[0].Id, paragraph);
            rows.Replace(paragraph);
        });

        Measure(report, "front", 7, () =>
        {
            var current = (ListBlock)document.Blocks[0];
            var longer = new ListBlock(null, [new ListItemBlock(null, Paragraph("new")), .. Copies(current)]);
            document.Replace(current.Id, longer);
            rows.Replace(longer);
        });

        var places = new DocumentRowPlaces(document);
        Scroll(report, "scroll_all", document, rows, places, all: true);
        Scroll(report, "scroll_new", document, rows, places, all: false);

        // The rows of the first item and of the last: the list's row, then an item's row and its paragraph's row for each item.
        int first = 1;
        int end = rows.Rows.Count - 2;
        bool far = false;
        int row = first;
        int place = 0;
        Measure(
            report,
            "jump",
            101,
            () =>
            {
                row = (far = !far) ? end : first;
                place = places.PlaceOf(rows.Rows[row]);
            },
            () => Check(place == Expected(document, rows.Rows[row]), "place after a jump")
        );

        report.Number("list_items_at_end", ((ListBlock)document.Blocks[0]).Items.Count);
        BlockId listId = document.Blocks[0].Id;
        Measure(report, "front_children", 101, () => rows.ReplaceChildren(listId, 0, [], [new ListItemBlock(null, Paragraph("new"))]));
        report.Number("rows_at_end", rows.Rows.Count);
        return 0;
    }

    // Moves a window of rows down by one row at a time and asks the places its rows need; the places are checked against the rows'
    // order: each item's place is one more than the item before it in the window.
    private static void Scroll(Report report, string name, Document document, DocumentRows rows, DocumentRowPlaces places, bool all)
    {
        const int Steps = 1_000;
        const int Passes = 11;
        int last = rows.Rows.Count - Window;
        var times = new double[Passes];
        long bytes = 0;
        long sum = 0;
        int top = 0;
        for (int pass = -1; pass < Passes; pass++)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int step = 0; step < Steps; step++)
            {
                top = (top + 1) % last;
                if (all)
                {
                    for (int i = top; i < top + Window; i++)
                    {
                        sum += places.PlaceOf(rows.Rows[i]);
                    }
                }
                else
                {
                    sum += places.PlaceOf(rows.Rows[top + Window - 1]);
                }
            }

            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Steps;
            long made = GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (pass >= 0)
            {
                times[pass] = us;
                bytes += made;
            }

            for (int i = top; i < top + Window; i++)
            {
                Check(places.PlaceOf(rows.Rows[i]) == Expected(document, rows.Rows[i]), "place in a scroll");
            }
        }

        Array.Sort(times);
        report.Number($"{name}_step_us_median", times[Passes / 2]);
        report.Number($"{name}_step_us_min", times[0]);
        report.Number($"{name}_step_us_max", times[^1]);
        report.Number($"{name}_bytes", bytes);
        report.Number($"{name}_sink", sum);
    }

    // Times a change; the check after it is not timed.
    private static void Measure(Report report, string name, int samples, Action change, Action? check = null)
    {
        var times = new double[samples];
        long bytes = 0;
        for (int i = -1; i < samples; i++)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            change();
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long made = GC.GetAllocatedBytesForCurrentThread() - allocated;
            check?.Invoke();
            if (i >= 0)
            {
                times[i] = us;
                bytes += made;
            }
        }

        Array.Sort(times);
        report.Number($"{name}_us_median", times[samples / 2]);
        report.Number($"{name}_us_min", times[0]);
        report.Number($"{name}_us_max", times[^1]);
        report.Number($"{name}_bytes_each", bytes / samples);
    }

    // The place of a row as a walk over its parent's children from the start finds it.
    private static int Expected(Document document, DocumentRow row)
    {
        if (row.Parent is not { } parent || !document.TryGetBlock(parent.Id, out Block? block))
        {
            return -1;
        }

        IReadOnlyList<Block> children = block is ListBlock list ? list.Items : ((ListItemBlock)block).Blocks;
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].Id == row.Key)
            {
                return i;
            }
        }

        return -2;
    }

    private static Document ListDocument()
    {
        var items = new ListItemBlock[Count];
        for (int i = 0; i < Count; i++)
        {
            items[i] = new ListItemBlock(null, Paragraph($"item {i}"));
        }

        return new Document(new ListBlock(1, items));
    }

    // New items with the texts of a list's, since a block already in the document cannot be put in again.
    private static IEnumerable<ListItemBlock> Copies(ListBlock list) =>
        list.Items.Select(item => new ListItemBlock(null, Paragraph(((ParagraphBlock)item.Blocks[0]).Text.Text)));

    private static ParagraphBlock Paragraph(string text) => new(new InlineText(text));

    private static void Check(bool ok, string what)
    {
        if (!ok)
        {
            throw new InvalidOperationException($"The scene found a wrong {what}.");
        }
    }
}
