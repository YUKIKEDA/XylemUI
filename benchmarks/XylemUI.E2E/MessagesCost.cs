using System.Diagnostics;
using System.Runtime.CompilerServices;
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
//   switch_bytes_per_frame         the bytes of those frames (GC.GetAllocatedBytesForCurrentThread around each frame).
//   idle_us, idle_bytes_per_frame  frames with no change, for a reference.
//   message_reads_per_switch       the reads of a message in the switch frames, divided by them: 1,000, or the scene throws.
// messages-plural: N text leaves (1 and 100), each showing ItemCount(count + i), the message "{count, plural, one {# item} other
// {# items}}" in en, whose count changes in every frame. Two runs for each N, the string form (Elements.Text(Func<string>) and
// ItemCount(long), which makes a string) and the writer form (Elements.Text(TextBuilder) and ItemCount(ref NodeTextWriter, long)).
// 1,000 frames each after 100 unmeasured. Reported under string_N_ and writer_N_: frame_us (a series), bytes_per_frame, and
// writes_per_frame (N, or the scene throws).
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
    private const int PluralWarmUp = 100;
    private const int PluralFrames = 1_000;

    public static int Switch()
    {
        UiThread.Initialize();
        using var report = new Report("messages-switch");
        report.Number("messages", Messages);
        report.Number("switches", Switches);
        using var scene = new SwitchScene();
        scene.Measure(report);
        return 0;
    }

    public static int Plural()
    {
        UiThread.Initialize();
        using var report = new Report("messages-plural");
        report.Number("frames", PluralFrames);
        foreach (int leaves in new[] { 1, 100 })
        {
            foreach (bool writer in new[] { false, true })
            {
                using var scene = new PluralScene(leaves, writer);
                scene.Measure(report, $"{(writer ? "writer" : "string")}_{leaves}_");
            }
        }

        return 0;
    }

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
        private string _first = string.Empty;

        public SwitchScene() =>
            _window.Mount(() =>
            {
                IReadOnlySignal<BenchStrings> strings = BenchStrings.Use();
                var leaves = new Element[Messages];
                for (int i = 0; i < leaves.Length; i++)
                {
                    int index = i;
                    leaves[i] = Elements.Text(() =>
                    {
                        _reads++;
                        string text = strings.Get().Message(index);
                        if (index == 0)
                        {
                            _first = text;
                        }

                        return text;
                    });
                }

                return Column(leaves);
            });

        public void Measure(Report report)
        {
            // The clock's first call in the process allocates (docs/benchmarks/km1a-actions.md), so it is made before the frames.
            _ = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp()).TotalMicroseconds;
            (double first, _) = SwitchFrame(CldrLocales.Ja);
            report.Number("first_switch_us", first);

            // Ends on ja, so that the first measured switch goes to en and each measured frame changes the tables.
            for (int i = 0; i < SwitchWarmUp; i++)
            {
                _ = SwitchFrame((i & 1) == 0 ? CldrLocales.En : CldrLocales.Ja);
            }

            var times = new List<double>(Switches);
            long bytes = 0;
            _reads = 0;
            for (int i = 0; i < Switches; i++)
            {
                (double time, long allocated) = SwitchFrame((i & 1) == 0 ? CldrLocales.En : CldrLocales.Ja);
                times.Add(time);
                bytes += allocated;
            }

            if (_reads != (long)Messages * Switches)
            {
                throw new InvalidOperationException($"The switches read {_reads} messages, not {Messages} in each of {Switches}.");
            }

            report.Series("switch_us", times);
            report.Number("switch_bytes_per_frame", (double)bytes / Switches);
            report.Number("message_reads_per_switch", (double)_reads / Switches);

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

        // A frame that switches the tables, its time in microseconds and its bytes. It throws when the first leaf does not show the
        // message of the new locale: the frame would time a switch that changed nothing.
        private (double Microseconds, long Bytes) SwitchFrame(LocaleData tables)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _window.Tables.Set(tables);
            _window.Frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (!ReferenceEquals(_first, BenchStrings.Text(tables, 0)))
            {
                throw new InvalidOperationException($"The first leaf shows '{_first}' after the switch to {tables.Locale}.");
            }

            return (Stopwatch.GetElapsedTime(start, end).TotalMicroseconds, bytes);
        }
    }

    private sealed class PluralScene : IDisposable
    {
        private readonly TreeFrames _window = new();
        private readonly Signal<long> _count = Signal.Create(1_000L);
        private readonly int _leaves;
        private long _writes;

        public PluralScene(int leaves, bool writer)
        {
            _leaves = leaves;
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

            _ = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp()).TotalMicroseconds;
            var times = new List<double>(PluralFrames);
            long bytes = 0;
            long mostBytes = 0;
            int framesThatAllocated = 0;
            _writes = 0;
            for (int i = 0; i < PluralFrames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                Frame();
                long end = Stopwatch.GetTimestamp();
                long frameBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                bytes += frameBytes;
                mostBytes = Math.Max(mostBytes, frameBytes);
                framesThatAllocated += frameBytes > 0 ? 1 : 0;
                times.Add(Stopwatch.GetElapsedTime(start, end).TotalMicroseconds);
            }

            // Whether the bytes are in every frame or in a few (a buffer that grows once).
            report.Number(prefix + "bytes_max_frame", mostBytes);
            report.Number(prefix + "frames_that_allocated", framesThatAllocated);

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
