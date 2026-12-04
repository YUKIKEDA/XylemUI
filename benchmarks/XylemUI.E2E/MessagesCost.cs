using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

[assembly: XylemUI.Messages("XylemUI.E2E.BenchMessages", Template = "en", Directory = "l10n")]

namespace XylemUI.E2E;

// The two measurements that check the shape of the API the message generator writes (row LC3, design §4.11, "決める前に測ること" 1
// and 2). messages-switch reads the dictionary the generator writes from l10n/bench_en.arb and bench_ja.arb (row LC3's first pull
// request): an abstract base whose virtual property of each message returns the template's (en) text, a class of ja that overrides
// them, one immutable object for each table of Localization.Data, and Use(), which returns that object through a signal computed
// from the key of the tables. A leaf reads its message through BenchMessageReader, a switch on its index and the member's virtual
// call. messages-plural still reads a hand-written stand-in of the same shape (BenchStrings below), since the generator reads plural
// from row LC3's second pull request. bench_ja.arb lists message0 in @@x-xylem-untranslated, which it translates all the same: the
// scene never calls UntranslatedFor, so a map file of the binary shows that the list does not stay (design §4.11, "UntranslatedFor
// を持つ辞書"). The texts are made up ("Message 12 of the dictionary", "辞書のメッセージ 12"); each is another
// string, so no two text leaves shape the same text. No window opens: a tree of 800 x 600 with text and a target that draws nothing,
// as `readers` makes it.
//
// messages-switch: 1,000 text leaves in a column, each showing one message through Elements.Text(Func<string>). A frame sets the
// signal of the tables from en to ja or back and runs. Reported:
//   first_switch_us                the first switch to ja, the first time its glyphs are shaped.
//   switch_us                      the switches after 20 unmeasured, en to ja and ja to en alternating, as a series (200).
//   switch_to_en_us, switch_to_ja_us  the same switches by direction, as two series (100 each).
//   switch_cycles                  the UI thread's cycles in each of those switches (QueryThreadCycleTime), as a series (200).
//   longest_K_switch, _us, _cycles, _gen0, _gen1, _gen2  for K = 0 to 2, the three longest switches: their index in the series,
//                                  time, the thread's cycles, and the collections of each generation that began across the frame.
//   switch_bytes_per_frame         the bytes of those frames (GC.GetAllocatedBytesForCurrentThread around each frame).
//   idle_us, idle_bytes_per_frame  frames with no change, for a reference.
//   message_reads_per_switch       the reads of a message in the switch frames, divided by them: 1,000, or the scene throws.
//   message_read_chars             with --same-text, the characters of the messages read and not shown (0 without it).
//   same_text                      1 with --same-text, 0 without it.
//   reader                         how a leaf reads its message (--reader): 0 switch (the default, BenchMessageReader.Read's switch
//                                  on the index), 1 delegate (the member's delegate chosen once, BenchMessageReader.MemberOf), 2
//                                  array (the hand-written stand-in of the design PR, HandMessages). Each leaf calls one closure
//                                  of the same shape first in every way.
//   read_ns_switch, _delegate, _array, _switch_one, _delegate_one  the reads alone after the frames, outside any frame, in
//                                  nanoseconds a read: 200 rounds of the 1,000 messages of the en and the ja objects in turn, the
//                                  second of two passes of each way. The _one ways read message 0 at every index through the
//                                  same switch and through delegates that are all message 0's: one target of each indirect jump.
// messages-switch --same-text: the same switches, with each leaf showing the template's text whatever the locale and in a language
// of its own (en), so that a switch reads the 1,000 messages and lays out no text: the time of the reads and the signals alone.
// A leaf's language follows the locale unless the leaf has one of its own (UiTree.SetTextLanguage), and a switch to ja would shape
// every leaf again for the language even with an equal text.
// messages-plural: N text leaves (1 and 100), each showing ItemCount(count + i), the message "{count, plural, one {# item} other
// {# items}}" in en, whose count changes in every frame. Two runs for each N, the string form (Elements.Text(Func<string>) and
// ItemCount(long), which makes a string) and the writer form (Elements.Text(TextBuilder) and ItemCount(ref NodeTextWriter, long)).
// 1,000 frames each after 100 unmeasured, the count starting at 1,000. Reported under string_N_ and writer_N_: frame_us (a
// series), bytes_per_frame, bytes_max_frame, frames_that_allocated, and writes_per_frame (N, or the scene throws). Then the frames
// that allocated more than the pass's least (extra_frames, and for K = 0 to 7, extra_K_frame, _count, _bytes, _gen0, _gen1, _gen2,
// _background: the frame's index, the count it wrote, its bytes, and the collections and the background collections that ended
// across it), and the collections of the pass (gen0_collections and so on). The same four runs again with the count starting at
// 3,000 (still four digits), under string_N_from3000_ and writer_N_from3000_: a frame that allocates because of the count's value
// moves to another index, one that allocates because of the frames' number stays.
//
// What is expected before the run (.cursor/rules/bench.mdc): a switch shapes and lays out 1,000 leaves again, about 1 to 15 µs each
// (S8b's line: 1.35 µs in a loop, about 15 µs as the first call of a frame), so 2 to 20 ms; past 16.7 ms it drops a frame at 60 Hz,
// once, on a switch the user asked for. The string form allocates a string a leaf a frame (about 40 to 50 bytes for "1,234 items"),
// the writer form 0 bytes; their times differ by much less than a leaf's layout.
internal static class MessagesCost
{
    private const int Messages = 1_000;
    private const int SwitchWarmUp = 20;
    private const int Switches = 200;
    private const int Longest = 3;
    private const int PluralWarmUp = 100;
    private const int PluralFrames = 1_000;
    private const int ExtraFrames = 8;

    public static int Switch(bool sameText, string reader)
    {
        UiThread.Initialize();
        using var report = new Report("messages-switch");
        report.Number("messages", Messages);
        report.Number("switches", Switches);
        report.Number("same_text", sameText ? 1 : 0);
        if (reader == "alternate")
        {
            report.Number("reader", 3);
            Alternate(sameText, report);
            return 0;
        }

        Reader kind = reader switch
        {
            "switch" => Reader.Switch,
            "delegate" => Reader.Delegate,
            "array" => Reader.Array,
            _ => throw new ArgumentException($"The reader '{reader}' is not switch, delegate, array, or alternate.", nameof(reader)),
        };
        report.Number("reader", (int)kind);
        using var scene = new SwitchScene(sameText, kind);
        scene.Measure(report);
        scene.MeasureReads(report);
        return 0;
    }

    // The three ways in one process (--reader alternate): a tree for each, made one after the other, and the switches taken in turn,
    // a switch of each tree in a round whose order turns, so that the three series share the process, its code's addresses, and the
    // machine's state over the same span of time.
    private static void Alternate(bool sameText, Report report)
    {
        Reader[] kinds = [Reader.Switch, Reader.Delegate, Reader.Array];
        var scenes = new SwitchScene[kinds.Length];
        var series = new List<double>[kinds.Length];
        try
        {
            for (int k = 0; k < kinds.Length; k++)
            {
                scenes[k] = new SwitchScene(sameText, kinds[k]);
                series[k] = new List<double>(Switches);
                _ = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp()).TotalMicroseconds;
                _ = scenes[k].Step(CldrLocales.Ja);
                for (int i = 0; i < SwitchWarmUp; i++)
                {
                    _ = scenes[k].Step((i & 1) == 0 ? CldrLocales.En : CldrLocales.Ja);
                }
            }

            for (int i = 0; i < Switches; i++)
            {
                LocaleData tables = (i & 1) == 0 ? CldrLocales.En : CldrLocales.Ja;
                for (int k = 0; k < kinds.Length; k++)
                {
                    int turn = (k + i) % kinds.Length;
                    series[turn].Add(scenes[turn].Step(tables).Microseconds);
                }
            }

            for (int k = 0; k < kinds.Length; k++)
            {
                report.Series("alternate_" + kinds[k].ToString().ToLowerInvariant() + "_us", series[k]);
            }

            scenes[0].MeasureReads(report);
        }
        finally
        {
            foreach (SwitchScene? scene in scenes)
            {
                scene?.Dispose();
            }
        }
    }

    // message-reads <way> <rounds>: the scene's tree, then the read loop of one way alone, for a counter of hardware events.
    public static int Reads(string way, int rounds)
    {
        UiThread.Initialize();
        using var scene = new SwitchScene(sameText: true, Reader.Switch);
        Console.WriteLine(scene.RunReads(way, rounds));
        return 0;
    }

    public static int Plural()
    {
        UiThread.Initialize();
        using var report = new Report("messages-plural");
        report.Number("frames", PluralFrames);
        foreach (long start in new[] { 1_000L, 3_000L })
        {
            foreach (int leaves in new[] { 1, 100 })
            {
                foreach (bool writer in new[] { false, true })
                {
                    using var scene = new PluralScene(leaves, writer, start);
                    string from = start == 1_000 ? string.Empty : $"from{start}_";
                    scene.Measure(report, $"{(writer ? "writer" : "string")}_{leaves}_{from}");
                }
            }
        }

        return 0;
    }

    // The cycles the calling thread has run since it started (QueryThreadCycleTime): time on the processor, which a wait or
    // another thread on the same processor does not add to.
    private static ulong ThreadCycles()
    {
        // GetCurrentThread's pseudo handle is -2; TerraFX does not declare QueryThreadCycleTime.
        if (!ThreadCycleTime.Query(-2, out ulong cycles))
        {
            throw new InvalidOperationException("QueryThreadCycleTime did not return the thread's cycles.");
        }

        return cycles;
    }

    // One measured switch: its time, its bytes, the thread's cycles, and the collections of each generation that began across it.
    private readonly record struct SwitchSample(double Microseconds, long Bytes, ulong Cycles, int Gen0, int Gen1, int Gen2);

    // The fonts, the tree, and the frames of a window with no GPU, and the signal of the tables its content reads.
    private sealed class TreeFrames : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private ScopeHandle _scope;

        public TreeFrames()
        {
            _tree = new UiTree(new TextContext(_fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default);
        }

        public Signal<LocaleData> Tables { get; } = Signal.Create(CldrLocales.En);

        public WindowFrames Frames { get; }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // Makes the content under the tables' signal, as Localization.Provide gives a part of the screen, and lays it out once.
        public void Mount(Func<Element> content)
        {
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(_root, Localization.Provide(Tables, content).Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            Frames.Resize(new Size(800, 600), 1);
            Frames.RunFrame();
        }
    }

    private sealed class SwitchScene : IDisposable
    {
        private readonly TreeFrames _window = new();
        private long _reads;
        private long _readLength;
        private string _first = string.Empty;
        private IReadOnlySignal<BenchMessages>? _generated;
        private IReadOnlySignal<HandMessages>? _hand;

        public SwitchScene(bool sameText, Reader reader) =>
            _window.Mount(() =>
            {
                IReadOnlySignal<BenchMessages> strings = _generated = BenchMessages.Use();
                IReadOnlySignal<HandMessages> hand = _hand = HandMessages.Use();
                TextLanguage english = TextLanguage.FromTag("en");
                var leaves = new Element[Messages];
                for (int i = 0; i < leaves.Length; i++)
                {
                    int index = i;

                    // The tables start as en's, so the object at the mount is the template's. The way the leaf reads is chosen
                    // here: the generated member through the index's switch, the generated member's delegate chosen once, or the
                    // hand-written stand-in of the design PR's measurement (one virtual method and an array).
                    string template = BenchMessageReader.Read(strings.Get(), index);
                    Func<BenchMessages, string> member = BenchMessageReader.MemberOf(index);
                    Func<string> read = reader switch
                    {
                        Reader.Switch => () => BenchMessageReader.Read(strings.Get(), index),
                        Reader.Delegate => () => member(strings.Get()),
                        _ => () => hand.Get().Message(index),
                    };
                    leaves[i] = Elements.Text(() =>
                    {
                        _reads++;
                        string text = read();
                        if (index == 0)
                        {
                            _first = text;
                        }

                        if (sameText)
                        {
                            // The message is read and kept observable, and the leaf shows the same text as before.
                            _readLength += text.Length;
                            return template;
                        }

                        return text;
                    });
                    if (sameText)
                    {
                        _ = leaves[i].Language(english);
                    }
                }

                return Column(leaves);
            });

        public void Measure(Report report)
        {
            // The clock's first call in the process allocates (docs/benchmarks/km1a-actions.md), so it is made before the frames.
            _ = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp()).TotalMicroseconds;
            _ = ThreadCycles();
            SwitchSample first = SwitchFrame(CldrLocales.Ja);
            report.Number("first_switch_us", first.Microseconds);

            // Ends on ja, so that the first measured switch goes to en and each measured frame changes the tables.
            for (int i = 0; i < SwitchWarmUp; i++)
            {
                _ = SwitchFrame((i & 1) == 0 ? CldrLocales.En : CldrLocales.Ja);
            }

            var times = new List<double>(Switches);
            var toEn = new List<double>(Switches / 2);
            var toJa = new List<double>(Switches / 2);
            var cycles = new List<double>(Switches);
            var samples = new SwitchSample[Switches];
            long bytes = 0;
            _reads = 0;
            for (int i = 0; i < Switches; i++)
            {
                bool english = (i & 1) == 0;
                SwitchSample sample = SwitchFrame(english ? CldrLocales.En : CldrLocales.Ja);
                samples[i] = sample;
                times.Add(sample.Microseconds);
                (english ? toEn : toJa).Add(sample.Microseconds);
                cycles.Add(sample.Cycles);
                bytes += sample.Bytes;
            }

            if (_reads != (long)Messages * Switches)
            {
                throw new InvalidOperationException($"The switches read {_reads} messages, not {Messages} in each of {Switches}.");
            }

            report.Series("switch_us", times);
            report.Series("switch_to_en_us", toEn);
            report.Series("switch_to_ja_us", toJa);
            report.Series("switch_cycles", cycles);
            ReportLongest(report, samples);
            report.Number("switch_bytes_per_frame", (double)bytes / Switches);
            report.Number("message_reads_per_switch", (double)_reads / Switches);

            // With --same-text, the characters of the messages read and not shown, which keeps the reads from being taken out.
            report.Number("message_read_chars", _readLength);

            var idle = new List<double>(Switches);
            long idleBytes = 0;
            for (int i = 0; i < Switches; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                _window.Frames.RunFrame();
                long end = Stopwatch.GetTimestamp();
                idleBytes += GC.GetAllocatedBytesForCurrentThread() - before;
                idle.Add(Stopwatch.GetElapsedTime(start, end).TotalMicroseconds);
            }

            report.Series("idle_us", idle);
            report.Number("idle_bytes_per_frame", (double)idleBytes / Switches);
        }

        // The reads alone, outside any frame and with no signal read: for each way a leaf can read, 200 rounds of the 1,000 messages,
        // of the en object and the ja object in turn, timed together, in nanoseconds a read. Each way runs twice and the second pass
        // is reported, so that its code is warm. The lengths are summed so that the reads are not taken out.
        public void MeasureReads(Report report)
        {
            const int Rounds = 200;
            ReadLoop loop = Reads();
            long length = 0;
            for (int pass = 0; pass < 2 * ReadLoop.Ways.Length; pass++)
            {
                int way = pass % ReadLoop.Ways.Length;
                long start = Stopwatch.GetTimestamp();
                length += loop.Run(way, Rounds);
                double nanoseconds = Stopwatch.GetElapsedTime(start).TotalNanoseconds / (Rounds * (double)Messages);
                if (pass >= ReadLoop.Ways.Length)
                {
                    report.Number("read_ns_" + ReadLoop.Ways[way], nanoseconds);
                }
            }

            report.Number("read_loop_chars", length);
        }

        // The read loop of one way alone, for message-reads: what a profiler or a counter of hardware events samples.
        public long RunReads(string way, int rounds)
        {
            int index = Array.IndexOf(ReadLoop.Ways, way);
            if (index < 0)
            {
                throw new ArgumentException($"The way '{way}' is not one of {string.Join(", ", ReadLoop.Ways)}.", nameof(way));
            }

            return Reads().Run(index, rounds);
        }

        // The objects of en and ja of both dictionaries, read from the scene's signals.
        private ReadLoop Reads()
        {
            _window.Tables.Set(CldrLocales.En);
            (BenchMessages generatedEn, HandMessages handEn) = (_generated!.Get(), _hand!.Get());
            _window.Tables.Set(CldrLocales.Ja);
            (BenchMessages generatedJa, HandMessages handJa) = (_generated.Get(), _hand.Get());
            return new ReadLoop(generatedEn, generatedJa, handEn, handJa);
        }

        public void Dispose() => _window.Dispose();

        // The three longest switches of the series, longest first.
        private static void ReportLongest(Report report, SwitchSample[] samples)
        {
            int[] order = new int[samples.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) => samples[b].Microseconds.CompareTo(samples[a].Microseconds));
            for (int k = 0; k < Longest; k++)
            {
                SwitchSample sample = samples[order[k]];
                string name = $"longest_{k}_";
                report.Number(name + "switch", order[k]);
                report.Number(name + "us", sample.Microseconds);
                report.Number(name + "cycles", (double)sample.Cycles);
                report.Number(name + "gen0", sample.Gen0);
                report.Number(name + "gen1", sample.Gen1);
                report.Number(name + "gen2", sample.Gen2);
            }
        }

        // A frame that switches the tables: its time in microseconds, its bytes, the thread's cycles, and the collections that began
        // across it. The counts and the cycles are read outside the timed window. It throws when the first leaf did not read the
        // message of the new locale: the frame would time a switch that changed nothing.
        // One switch of the tables, for the rounds of --reader alternate.
        public SwitchSample Step(LocaleData tables) => SwitchFrame(tables);

        private SwitchSample SwitchFrame(LocaleData tables)
        {
            int gen0 = GC.CollectionCount(0);
            int gen1 = GC.CollectionCount(1);
            int gen2 = GC.CollectionCount(2);
            ulong cyclesBefore = ThreadCycles();
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _window.Tables.Set(tables);
            _window.Frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            ulong cyclesAfter = ThreadCycles();
            var sample = new SwitchSample(
                Stopwatch.GetElapsedTime(start, end).TotalMicroseconds,
                bytes,
                cyclesAfter - cyclesBefore,
                GC.CollectionCount(0) - gen0,
                GC.CollectionCount(1) - gen1,
                GC.CollectionCount(2) - gen2
            );
            if (_first != (tables == CldrLocales.Ja ? "辞書のメッセージ 0" : "Message 0 of the dictionary"))
            {
                throw new InvalidOperationException($"The first leaf read '{_first}' after the switch to {tables.Locale}.");
            }

            return sample;
        }
    }

    private sealed class PluralScene : IDisposable
    {
        private readonly TreeFrames _window = new();
        private readonly Signal<long> _count;
        private readonly int _leaves;
        private long _writes;

        public PluralScene(int leaves, bool writer, long start)
        {
            _leaves = leaves;
            _count = Signal.Create(start);
            _window.Mount(() =>
            {
                IReadOnlySignal<BenchStrings> strings = BenchStrings.Use();
                var texts = new Element[leaves];
                for (int i = 0; i < texts.Length; i++)
                {
                    long offset = i;
                    texts[i] = writer
                        ? Elements.Text(
                            (ref NodeTextWriter text) =>
                            {
                                _writes++;
                                strings.Get().ItemCount(ref text, _count.Get() + offset);
                            }
                        )
                        : Elements.Text(() =>
                        {
                            _writes++;
                            return strings.Get().ItemCount(_count.Get() + offset);
                        });
                }

                return Column(texts);
            });
        }

        public void Measure(Report report, string prefix)
        {
            for (int i = 0; i < PluralWarmUp; i++)
            {
                Frame();
            }

            // A glyph at a pen position it has not been drawn at is rasterized into the atlas the first time (design §5.0.3,
            // "Glyphs seen for the first time"), which is not the steady state: the measured numbers would draw a 5 and a 9 in the
            // hundreds for the first time (Issue #1007). The digits have one advance, so drawing each digit in each of the four
            // places (1,000, 1,111, ..., 9,999) puts every glyph the measured frames draw in the atlas.
            long count = _count.Get();
            for (int digit = 0; digit < 10; digit++)
            {
                _count.Set(digit == 0 ? 1_000 : 1_111 * digit);
                _window.Frames.RunFrame();
            }

            _count.Set(count);
            _window.Frames.RunFrame();
            _ = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp()).TotalMicroseconds;
            var times = new List<double>(PluralFrames);
            long[] frameBytes = new long[PluralFrames];
            long[] counts = new long[PluralFrames];
            int[] gen0 = new int[PluralFrames];
            int[] gen1 = new int[PluralFrames];
            int[] gen2 = new int[PluralFrames];
            long[] background = new long[PluralFrames];
            int gen0Start = GC.CollectionCount(0);
            int gen1Start = GC.CollectionCount(1);
            int gen2Start = GC.CollectionCount(2);
            _writes = 0;
            for (int i = 0; i < PluralFrames; i++)
            {
                // Read outside the counted window: GC.GetGCMemoryInfo allocates its result's data. The index of the last background
                // collection moves when one ends, which the counts of collections (they move when one begins) do not show.
                int collections0 = GC.CollectionCount(0);
                int collections1 = GC.CollectionCount(1);
                int collections2 = GC.CollectionCount(2);
                long backgroundBefore = GC.GetGCMemoryInfo(GCKind.Background).Index;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                Frame();
                long end = Stopwatch.GetTimestamp();
                frameBytes[i] = GC.GetAllocatedBytesForCurrentThread() - before;
                background[i] = GC.GetGCMemoryInfo(GCKind.Background).Index - backgroundBefore;
                gen0[i] = GC.CollectionCount(0) - collections0;
                gen1[i] = GC.CollectionCount(1) - collections1;
                gen2[i] = GC.CollectionCount(2) - collections2;
                counts[i] = _count.Get();
                times.Add(Stopwatch.GetElapsedTime(start, end).TotalMicroseconds);
            }

            long bytes = 0;
            long mostBytes = 0;
            long leastBytes = long.MaxValue;
            int framesThatAllocated = 0;
            for (int i = 0; i < PluralFrames; i++)
            {
                bytes += frameBytes[i];
                mostBytes = Math.Max(mostBytes, frameBytes[i]);
                leastBytes = Math.Min(leastBytes, frameBytes[i]);
                framesThatAllocated += frameBytes[i] > 0 ? 1 : 0;
            }

            // Whether the bytes are in every frame or in a few (a buffer that grows once).
            report.Number(prefix + "bytes_max_frame", mostBytes);
            report.Number(prefix + "frames_that_allocated", framesThatAllocated);

            // The frames that allocated more than the pass's least: in the writer form the frames that allocated at all, in the
            // string form those that allocated more than their strings.
            int extra = 0;
            for (int i = 0; i < PluralFrames; i++)
            {
                if (frameBytes[i] <= leastBytes)
                {
                    continue;
                }

                if (extra < ExtraFrames)
                {
                    string name = $"{prefix}extra_{extra}_";
                    report.Number(name + "frame", i);
                    report.Number(name + "count", counts[i]);
                    report.Number(name + "bytes", frameBytes[i]);
                    report.Number(name + "gen0", gen0[i]);
                    report.Number(name + "gen1", gen1[i]);
                    report.Number(name + "gen2", gen2[i]);
                    report.Number(name + "background", background[i]);
                }

                extra++;
            }

            report.Number(prefix + "extra_frames", extra);
            report.Number(prefix + "gen0_collections", GC.CollectionCount(0) - gen0Start);
            report.Number(prefix + "gen1_collections", GC.CollectionCount(1) - gen1Start);
            report.Number(prefix + "gen2_collections", GC.CollectionCount(2) - gen2Start);

            // A frame whose leaves did not write the new count would time a frame with nothing to lay out.
            if (_writes != (long)_leaves * PluralFrames)
            {
                throw new InvalidOperationException($"The frames wrote {_writes} texts, not {_leaves} in each of {PluralFrames}.");
            }

            report.Series(prefix + "frame_us", times);
            report.Number(prefix + "bytes_per_frame", (double)bytes / PluralFrames);
            report.Number(prefix + "writes_per_frame", (double)_writes / PluralFrames);
        }

        public void Dispose() => _window.Dispose();

        private void Frame()
        {
            _count.Set(_count.Get() + 1);
            _window.Frames.RunFrame();
        }
    }

    // The stand-in of a generated dictionary of a plural message, which the generator writes from row LC3's second pull request
    // (design §4.11, "生成する API"): the base returns the template's text, and a locale's subclass overrides what it translates. One
    // object for each table, which formats with that table, as a generated object does.
    private abstract class BenchStrings
    {
        // The dictionary's signal for each signal of the tables, so that every reader under one key shares one computed value.
        private static readonly ConditionalWeakTable<IReadOnlySignal<LocaleData>, IReadOnlySignal<BenchStrings>> Signals = new();

        // The object of each table: an object is immutable and the same for the same table.
        private static readonly ConditionalWeakTable<LocaleData, BenchStrings> Objects = new();

        private readonly PluralRules _plurals;

        protected BenchStrings(LocaleData tables)
        {
            _plurals = tables.Plurals;
            Numbers = tables.DecimalFormat;
        }

        // The format of #: the table's decimal format (design §4.11, "#").
        protected NumberFormatter Numbers { get; }

        // The object of the tables under the key, as a signal (the generated AppStrings.Use()).
        public static IReadOnlySignal<BenchStrings> Use() =>
            Signals.GetValue(Localization.Data.Use(), static tables => Computed.Create(() => For(tables.Get())));

        // "{count, plural, one {# item} other {# items}}", made into a string.
        public virtual string ItemCount(long count) =>
            _plurals.Select(count) == PluralCategory.One ? $"{Numbers.Of(count)} item" : $"{Numbers.Of(count)} items";

        // The same message, written into a text leaf's writer.
        public virtual void ItemCount(ref NodeTextWriter writer, long count)
        {
            if (_plurals.Select(count) == PluralCategory.One)
            {
                writer.Write($"{Numbers.Of(count)} item");
            }
            else
            {
                writer.Write($"{Numbers.Of(count)} items");
            }
        }

        private static BenchStrings For(LocaleData tables) =>
            Objects.GetValue(tables, static t => t.Locale.Language == "ja" ? new BenchStringsJa(t) : new BenchStringsEn(t));

        // The template's object: it overrides nothing.
        private sealed class BenchStringsEn(LocaleData tables) : BenchStrings(tables);

        // ja has the category other alone, so its plural has one text.
        private sealed class BenchStringsJa(LocaleData tables) : BenchStrings(tables)
        {
            public override string ItemCount(long count) => $"{Numbers.Of(count)} 個の項目";

            public override void ItemCount(ref NodeTextWriter writer, long count) => writer.Write($"{Numbers.Of(count)} 個の項目");
        }
    }

    // The reads alone, outside any frame and with no signal read: rounds of 1,000 reads, of the en object and the ja object in turn.
    // switch_one and delegate_one read message 0 at every index through the same switch and through delegates that are all message
    // 0's: the same code, with one target at each indirect jump and call in place of 1,000. switch_kK reads the messages 0 to K - 1
    // over and over (1,000 reads a round), so that the targets and the code they run grow with K. switch_shuffled and
    // delegate_shuffled read the 1,000 messages in one fixed shuffled order in place of 0 to 999: the same targets and code, in an
    // order a predictor cannot follow from the one before. switch_k1 reads message 0 through the same remainder as switch_kK
    // (i % 1), so that the division the kK ways do is compared with switch_one, which does none.
    private sealed class ReadLoop
    {
        public static readonly string[] Ways =
        [
            "switch",
            "delegate",
            "array",
            "switch_one",
            "delegate_one",
            "switch_k10",
            "switch_k100",
            "switch_k250",
            "switch_k500",
            "switch_shuffled",
            "delegate_shuffled",
            "switch_k1",
        ];

        private readonly BenchMessages _generatedEn;
        private readonly BenchMessages _generatedJa;
        private readonly HandMessages _handEn;
        private readonly HandMessages _handJa;
        private readonly Func<BenchMessages, string>[] _members = new Func<BenchMessages, string>[Messages];
        private readonly int[] _shuffled = new int[Messages];
        private readonly Func<BenchMessages, string> _first = BenchMessageReader.MemberOf(0);

        public ReadLoop(BenchMessages generatedEn, BenchMessages generatedJa, HandMessages handEn, HandMessages handJa)
        {
            (_generatedEn, _generatedJa, _handEn, _handJa) = (generatedEn, generatedJa, handEn, handJa);
            for (int i = 0; i < Messages; i++)
            {
                _members[i] = BenchMessageReader.MemberOf(i);
                _shuffled[i] = i;
            }

            new Random(1021).Shuffle(_shuffled);
        }

        // The rounds of one way; the lengths are summed so that the reads are not taken out.
        public long Run(int way, int rounds)
        {
            int k = way switch
            {
                5 => 10,
                6 => 100,
                7 => 250,
                8 => 500,
                11 => 1,
                _ => Messages,
            };
            long length = 0;
            for (int round = 0; round < rounds; round++)
            {
                BenchMessages generated = (round & 1) == 0 ? _generatedEn : _generatedJa;
                HandMessages hand = (round & 1) == 0 ? _handEn : _handJa;
                for (int i = 0; i < Messages; i++)
                {
                    length += way switch
                    {
                        0 => BenchMessageReader.Read(generated, i).Length,
                        1 => _members[i](generated).Length,
                        2 => hand.Message(i).Length,
                        3 => BenchMessageReader.Read(generated, 0).Length,
                        4 => _first(generated).Length,
                        9 => BenchMessageReader.Read(generated, _shuffled[i]).Length,
                        10 => _members[_shuffled[i]](generated).Length,
                        _ => BenchMessageReader.Read(generated, i % k).Length,
                    };
                }
            }

            return length;
        }
    }

    // How a leaf of messages-switch reads its message (--reader).
    private enum Reader
    {
        // The generated member through BenchMessageReader.Read's switch on the index.
        Switch,

        // The generated member through a delegate chosen once when the leaf is made (BenchMessageReader.MemberOf).
        Delegate,

        // The hand-written stand-in of the design PR's measurement: one virtual method that reads an array.
        Array,
    }

    // The hand-written dictionary that the design PR measured before the generator was written (commit 6f908c0's BenchStrings): an
    // abstract base whose one virtual method reads the template's array, a ja class that reads its own, and one object for each
    // table through Use(), so that messages-switch --reader array compares the generated shape with it in one binary.
    private abstract class HandMessages
    {
        private static readonly string[] EnTexts = Make(static i => $"Message {i} of the dictionary");
        private static readonly string[] JaTexts = Make(static i => $"辞書のメッセージ {i}");
        private static readonly ConditionalWeakTable<IReadOnlySignal<LocaleData>, IReadOnlySignal<HandMessages>> Signals = new();
        private static readonly ConditionalWeakTable<LocaleData, HandMessages> Objects = new();

        public static IReadOnlySignal<HandMessages> Use() =>
            Signals.GetValue(Localization.Data.Use(), static tables => Computed.Create(() => For(tables.Get())));

        public virtual string Message(int index) => EnTexts[index];

        private static HandMessages For(LocaleData tables) =>
            Objects.GetValue(tables, static t => t.Locale.Language == "ja" ? new HandMessagesJa() : new HandMessagesEn());

        private static string[] Make(Func<int, string> text)
        {
            var texts = new string[Messages];
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i] = text(i);
            }

            return texts;
        }

        private sealed class HandMessagesEn : HandMessages;

        private sealed class HandMessagesJa : HandMessages
        {
            public override string Message(int index) => JaTexts[index];
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void Present() { }
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}

// kernel32's QueryThreadCycleTime, which TerraFX.Interop.Windows does not declare.
internal static partial class ThreadCycleTime
{
    [LibraryImport("kernel32.dll", EntryPoint = "QueryThreadCycleTime")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool Query(nint thread, out ulong cycles);
}
