using System.Diagnostics;
using System.Globalization;
using System.Text;
using XylemUI;
using XylemUI.Markdown;
using XylemUI.Primitives;

namespace Markdown;

// `Markdown.exe --append-cost` (row DV5's measurement, design §13.1, "Markdown"): the UI thread's time and bytes of one append to a
// document of 100,000 characters, as a model's answer streams in. No window opens. The document is made on a thread with a
// synchronization context of this file's, whose posts are run here one at a time, so that the part of an append that runs on the
// UI thread is timed in its two pieces: the call of Append (the text added and the reading started), and the posted end of the
// reading (the blocks compared with those shown and the changed ones put in the document). The background reading between them
// is timed too, from the end of the call to the post. Each append adds a word of 4 to 7 characters to the last paragraph, and
// waits for its reading to end, so that each reading reads one append. After each, the scene checks that the last block's text
// ends with the word, and stops when it does not.
//
// The text is made of one section repeated: a heading, a paragraph with marks, a link and code, a list of 3, a quote, a code block
// of 4 lines, and a table of 3 rows (about 600 characters), until it reaches 100,000 characters, then the paragraph the words go to.
// The view is not mounted: its frame is row DV4's.
//
// Output: one JSON line, with append_ms, finish_ms, ui_ms (their sum), and read_ms as p50, p95, and max over the samples; the
// bytes of each piece on the UI thread, as the mean of the samples; the blocks and the characters of the document.
internal static class AppendCost
{
    private const int TextLength = 100_000;
    private const int Warmup = 20;
    private const int Samples = 200;

    private const string Section = """
        ## Section {0}

        A paragraph with **strong text**, *emphasis*, ~~struck text~~, `inline code`, and [a link](https://example.com/{0}), which
        goes on for a while so that it wraps over more than one line in the view, as a model's answer does.

        - The first item of the list
        - The second item, with **marks**
        - [x] A checked item

        > A quote that holds one sentence of text.

        ```cs
        int value = {0};
        string text = value.ToString();
        Console.WriteLine(text);
        return value;
        ```

        | Name | Value | Note |
        | --- | ---: | :---: |
        | a | 1 | first |
        | b | 2 | second |
        | c | 3 | third |


        """;

    // The words added, one per append, as tokens stream in.
    private static readonly string[] Words = [" the", " model", " writes", " more", " text", " here"];

    [UiThreadOnly]
    public static int Run()
    {
        UiThread.Initialize();
        var context = new QueueContext();
        SynchronizationContext.SetSynchronizationContext(context);
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;

        var text = new StringBuilder(TextLength + 1_000);
        for (int i = 0; text.Length < TextLength; i++)
        {
            _ = text.Append(Section.Replace("{0}", i.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        }

        _ = text.Append("The answer so far:");
        var markdown = new MarkdownDocument(text.ToString());
        context.RunNext();
        Check(markdown, "so far:");

        var append = new List<double>(Samples);
        var finish = new List<double>(Samples);
        var ui = new List<double>(Samples);
        var read = new List<double>(Samples);
        long appendBytes = 0;
        long finishBytes = 0;
        for (int i = 0; i < Warmup + Samples; i++)
        {
            string word = Words[i % Words.Length];
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            markdown.Append(word);
            long end = Stopwatch.GetTimestamp();
            long between = GC.GetAllocatedBytesForCurrentThread();
            context.WaitForPost();
            long posted = context.PostedAt;
            long finishBefore = GC.GetAllocatedBytesForCurrentThread();
            long finishStart = Stopwatch.GetTimestamp();
            context.RunNext();
            long finishEnd = Stopwatch.GetTimestamp();
            long after = GC.GetAllocatedBytesForCurrentThread();
            Check(markdown, word);
            if (i < Warmup)
            {
                continue;
            }

            append.Add(Stopwatch.GetElapsedTime(start, end).TotalMilliseconds);
            finish.Add(Stopwatch.GetElapsedTime(finishStart, finishEnd).TotalMilliseconds);
            ui.Add(append[^1] + finish[^1]);
            read.Add(Stopwatch.GetElapsedTime(end, posted).TotalMilliseconds);
            appendBytes += between - before;
            finishBytes += after - finishBefore;
        }

        var json = new StringBuilder("{\"scenario\":\"markdown-append\"");
        Number(json, "characters", markdown.Text.Length);
        Number(json, "blocks", markdown.Document.Blocks.Count);
        Number(json, "samples", Samples);
        Series(json, "append_ms", append);
        Series(json, "finish_ms", finish);
        Series(json, "ui_ms", ui);
        Series(json, "read_ms", read);
        Number(json, "append_bytes", (double)appendBytes / Samples);
        Number(json, "finish_bytes", (double)finishBytes / Samples);
        Console.WriteLine(json.Append('}').ToString());
        return 0;
    }

    // Stops the scene when the last block does not end with what was added last.
    private static void Check(MarkdownDocument markdown, string word)
    {
        IReadOnlyList<Block> blocks = markdown.Document.Blocks;
        if (blocks.Count == 0 || blocks[^1] is not ParagraphBlock last || !last.Text.Text.EndsWith(word, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The document's last block does not end with \"{word}\".");
        }
    }

    private static void Number(StringBuilder json, string name, double value) =>
        json.Append(CultureInfo.InvariantCulture, $",\"{name}\":{Math.Round(value, 4)}");

    private static void Series(StringBuilder json, string name, List<double> values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        Number(json, name + "_p50", sorted[sorted.Length / 2]);
        Number(json, name + "_p95", sorted[(int)Math.Min(sorted.Length - 1, Math.Ceiling(sorted.Length * 0.95) - 1)]);
        Number(json, name + "_max", sorted[^1]);
    }

    // Keeps the posts for the scene to run one at a time, with the time each came.
    private sealed class QueueContext : SynchronizationContext
    {
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

        private readonly Queue<Posted> _posts = [];
        private readonly object _lock = new();

        public long PostedAt { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_lock)
            {
                _posts.Enqueue(new Posted(d, state, Stopwatch.GetTimestamp()));
                Monitor.PulseAll(_lock);
            }
        }

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException("The scene runs no send.");

        public void WaitForPost()
        {
            lock (_lock)
            {
                PostedAt = First().At;
            }
        }

        public void RunNext()
        {
            Posted post;
            lock (_lock)
            {
                _ = First();
                post = _posts.Dequeue();
            }

            post.Callback(post.State);
        }

        // Waits under the lock for a post, and returns the first without taking it.
        private Posted First()
        {
            while (_posts.Count == 0)
            {
                if (!Monitor.Wait(_lock, Limit))
                {
                    throw new InvalidOperationException("No reading ended in 10 s.");
                }
            }

            return _posts.Peek();
        }

        private readonly record struct Posted(SendOrPostCallback Callback, object? State, long At);
    }
}
