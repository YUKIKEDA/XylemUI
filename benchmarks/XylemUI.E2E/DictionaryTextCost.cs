using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Text.Unicode;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of text leaves of the languages whose words a dictionary finds (row T26, design §4.15, "確かめ方"), with no window: a
// column of 1,000 leaves of one sentence at 14 px in the Windows fonts, wrapped, and one leaf of a long paragraph. Of what the row
// made it names only WordRun: a build of a commit before it walks with Words.NextBoundary(text, position) instead, and there these
// texts break between any two clusters.
//
// - layout_ms: the text of every leaf replaced by another of the same length, then a layout pass: each shaped, broken, and laid out.
//   characters: the characters of the 1,000 leaves, to give the time per 1,000 characters.
// - rewrap_ms: a layout pass at a new width each time: each broken and laid out.
// - type_ms: one character put into the middle of the long paragraph, or taken out again, then a layout pass: one keystroke.
// - words_ms: a walk by word through the long paragraph, as the screen reader's word starts of it.
// - move_ms: one move by word (Words.AtOrBefore and then Words.NextBoundary) at 100 places through the long paragraph, as a held
//   Control+Right.
// - layout_bytes, rewrap_bytes, type_bytes, words_bytes, and move_bytes: what each allocates in all after its warm-up.
//
// "dictionary-text <thai|lao|khmer|burmese|english> [paragraph length] [spaced|solid]" runs one text in a process of its own: a
// paragraph of the sentences, of 10,000 characters by default, with a space between them or none.
internal static class DictionaryTextCost
{
    private const int Leaves = 1_000;
    private const int Samples = 51;
    private const int Warmup = 10;

    public static int Run(string? kind, int paragraph, string? spacing)
    {
        // ICU's test sentences (icu4c/source/test/testdata/rbbitst.txt, release-79.1, lines 1318, 1437, 1478, and 1457), each with
        // another of the same length that one letter changes.
        (string one, string other, char typed) = kind switch
        {
            "thai" => (
                "หนึ่งคำไทยสามารถประกอบด้วยหลายพยางค์ และไปๆมาๆระหว่างกรุงเทพและเชียงใหม่",
                "หนึ่งคำไทยสามารถประกอบด้วยหลายพยางค์ และไปๆมาๆระหว่างกรุงเทพและเชียงราย",
                'ก'
            ),
            "lao" => ("ເຈົ້າເວົ້າພາສາອັງກິດໄດ້ບໍ່ ກະລຸນາເວົ້າຊ້າໆ", "ເຈົ້າເວົ້າພາສາອັງກິດໄດ້ບໍ່ ກະລຸນາເວົ້າໄວໆ", 'ກ'),
            "khmer" => (
                "ប្រយោគពីរបៀបដែលនិងភាពផ្សេងគ្នាដែលអាចចូល សូមចំណាយពេលបន្តិច",
                "ប្រយោគពីរបៀបដែលនិងភាពផ្សេងគ្នាដែលអាចចូល សូមចំណាយពេលបន្ថែម",
                'ក'
            ),
            "burmese" => ("လူတိုင်းသည် တူညီ လွတ်လပ်သော ဂုဏ်သိက္ခါဖြင့်", "လူတိုင်းသည် တူညီ လွတ်လပ်သော ဂုဏ်သိက္ခါဖြင့်း", 'က'),
            _ => (
                "The quick brown fox jumps over the lazy dog, and runs off at 9:45.",
                "The quick black fox jumps over the lazy dog, and runs off at 9:45.",
                'a'
            ),
        };
        bool solid = spacing == "solid";
        string sentence = solid ? one.Replace(" ", string.Empty, StringComparison.Ordinal) : one;
        var built = new System.Text.StringBuilder(paragraph + sentence.Length);
        while (built.Length < paragraph)
        {
            built.Append(sentence);
            if (!solid)
            {
                built.Append(' ');
            }
        }

        string longText = built.ToString(0, paragraph);
        string longTyped = longText.Insert(paragraph / 2, typed.ToString());

        UiThread.Initialize();
        using var report = new Report("dictionary-text");
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var atlas = new GlyphAtlas(rasterizer);
        _ = Stopwatch.GetTimestamp();
        var style = new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("en"), float.NaN);
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        var leaves = new NodeHandle[Leaves];
        for (int i = 0; i < Leaves; i++)
        {
            leaves[i] = tree.CreateTextNode(new LayoutStyle(), style);
            tree.SetText(leaves[i], one);
            tree.AppendChild(root, leaves[i]);
        }

        NodeHandle paragraphLeaf = tree.CreateTextNode(new LayoutStyle(), style);
        tree.SetText(paragraphLeaf, longText);
        tree.AppendChild(root, paragraphLeaf);
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new HeldFrames(), Color.FromRgb(0xFFFFFF));
        frames.Resize(new Size(260, 2_000_000), 1);
        LayoutEngine.RunLayoutPass(tree);

        long bytes = 0;
        report.Series(
            "layout_ms",
            Time(
                i =>
                {
                    foreach (NodeHandle leaf in leaves)
                    {
                        tree.SetText(leaf, i % 2 == 0 ? other : one);
                    }

                    LayoutEngine.RunLayoutPass(tree);
                },
                ref bytes
            )
        );
        report.Number("layout_bytes", bytes);
        report.Number("characters", (long)Leaves * one.Length);
        bytes = 0;
        report.Series(
            "rewrap_ms",
            Time(
                i =>
                {
                    Invalidation.NotifyWindowResized(tree, root, new Size(i < Warmup ? 190 + i : 270 - i, 2_000_000));
                    LayoutEngine.RunLayoutPass(tree);
                },
                ref bytes
            )
        );
        report.Number("rewrap_bytes", bytes);
        bytes = 0;
        report.Series(
            "type_ms",
            Time(
                i =>
                {
                    tree.SetText(paragraphLeaf, i % 2 == 0 ? longTyped : longText);
                    LayoutEngine.RunLayoutPass(tree);
                },
                ref bytes
            )
        );
        report.Number("type_bytes", bytes);
        bytes = 0;
        int sum = 0;
        report.Series(
            "words_ms",
            Time(
                _ =>
                {
                    var run = default(WordRun);
                    for (int position = 0; position < longText.Length; )
                    {
                        position = Words.NextBoundary(longText, position, ref run);
                        sum++;
                    }
                },
                ref bytes
            )
        );
        report.Number("words_bytes", bytes);
        bytes = 0;
        report.Series(
            "move_ms",
            Time(
                _ =>
                {
                    for (int k = 1; k <= 100; k++)
                    {
                        var run = default(WordRun);
                        sum += Words.NextBoundary(longText, Words.AtOrBefore(longText, k * (longText.Length - 1) / 100), ref run);
                    }
                },
                ref bytes
            )
        );
        report.Number("move_bytes", bytes);
        report.Number("paragraph", longText.Length);
        report.Number("height", tree.GetRect(leaves[0]).Height);
        report.Text("text", one);
        GC.KeepAlive(tree);
        return sum > 0 ? 0 : 1;
    }

    private static List<double> Time(Action<int> action, ref long bytes)
    {
        var times = new List<double>(Samples);
        for (int i = 0; i < Samples + Warmup; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            action(i);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i >= Warmup)
            {
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                times.Add(ms);
            }
        }

        return times;
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    // Takes no frame: the scene runs each itself.
    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
