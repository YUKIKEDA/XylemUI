using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The two measurements that check the shape of the API the message generator writes, before it is written (row LC3, design §4.11,
// "決める前に測ること" 1 and 2). The dictionary is a hand-written stand-in of the generated shape (design §4.11, "生成する API"): an
// abstract base whose virtual members return the template's (en) text, a subclass for ja that overrides them, one immutable object
// for each table of Localization.Data, and Use(), which returns that object through a signal computed from the key of the tables.
// Where the generator writes one virtual member for each message, the stand-in has one virtual method that takes the message's
// index, so that 1,000 messages need no 1,000 members written by hand: a read is one virtual call and one array read either way.
// The texts are made up ("Message 12 of the dictionary", "辞書のメッセージ 12"); each is another string, so no two text leaves shape
// the same text. No window opens: a tree of 800 x 600 with text and a target that draws nothing, as `readers` makes it.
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

    public static int Switch(bool sameText)
    {
        UiThread.Initialize();
        using var report = new Report("messages-switch");
        report.Number("messages", Messages);
        report.Number("switches", Switches);
        report.Number("same_text", sameText ? 1 : 0);
        using var scene = new SwitchScene(sameText);
        scene.Measure(report);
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

        public SwitchScene(bool sameText) =>
            _window.Mount(() =>
            {
                IReadOnlySignal<BenchStrings> strings = BenchStrings.Use();
                TextLanguage english = TextLanguage.FromTag("en");
                var leaves = new Element[Messages];
                for (int i = 0; i < leaves.Length; i++)
                {
                    int index = i;
                    string template = BenchStrings.TemplateText(index);
                    leaves[i] = Elements.Text(() =>
                    {
                        _reads++;
                        string text = strings.Get().Message(index);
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
            if (!ReferenceEquals(_first, BenchStrings.Text(tables, 0)))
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

    // The stand-in of a generated dictionary (design §4.11, "生成する API"): the base returns the template's text, and a locale's
    // subclass overrides what it translates. One object for each table, which formats with that table, as a generated object would.
    private abstract class BenchStrings
    {
        private static readonly string[] EnTexts = Make(static i => $"Message {i} of the dictionary");
        private static readonly string[] JaTexts = Make(static i => $"辞書のメッセージ {i}");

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

        // The text a message has in a locale's object, for the scene's check.
        public static string Text(LocaleData tables, int index) => For(tables).Message(index);

        // The template's text of a message, which a leaf of messages-switch --same-text shows in every locale.
        public static string TemplateText(int index) => EnTexts[index];

        public virtual string Message(int index) => EnTexts[index];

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

        private static string[] Make(Func<int, string> text)
        {
            var texts = new string[Messages];
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i] = text(i);
            }

            return texts;
        }

        // The template's object: it overrides nothing.
        private sealed class BenchStringsEn(LocaleData tables) : BenchStrings(tables);

        // ja has the category other alone, so its plural has one text.
        private sealed class BenchStringsJa(LocaleData tables) : BenchStrings(tables)
        {
            public override string Message(int index) => JaTexts[index];

            public override string ItemCount(long count) => $"{Numbers.Of(count)} 個の項目";

            public override void ItemCount(ref NodeTextWriter writer, long count) => writer.Write($"{Numbers.Of(count)} 個の項目");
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
