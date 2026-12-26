using System.Diagnostics;
using System.Runtime.InteropServices;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// A character typed into a large text (row DV2, design §13.1, "大きな文字の入れ物"), with no window: a text of N characters (lines of
// 50 to 57) held by a string or by a TextBuffer, and a column of the 40 lines around the caret, each a text leaf of one line in the
// Windows fonts at 14 px, whose glyphs DirectWrite draws into the atlas. The code field (row DV3) does not exist yet: the column
// stands for the lines it will show, without its line numbers, colors, and caret.
//
// Each sample types one character at a caret that goes to a random line before it, untimed, with the lines around it shown:
// - edit_us: the text after the character: a new string of the whole text, or TextBuffer.Replace.
// - index_us: the starts of the lines after the character, and those of the 40 lines read: the string's are a list whose entries
//   after the caret move by one, the best a list does; the buffer has its own.
// - text_us: the 40 lines copied out and compared with those shown; the line that changed set on its leaf.
// - layout_us: the layout pass, which shapes that line; shape_us is the shaping of that line alone, timed again outside the sample.
// - draw_us: the rest of the frame.
// - total_us: all of them but shape_us. bytes: what a sample allocates on this thread.
// And for the text itself:
// - make_ms: the time to make it from the characters; kept_bytes: the bytes it keeps, its line starts included; edited_bytes: the
//   same after 100,000 characters put in and 100,000 taken out at random places.
// - line_start_ns, line_at_ns, copy_line_ns: one read at a random place, the mean of 100,000.
//
// "text-buffer N string" or "text-buffer N rope [chunk]" runs one in a process of its own.
internal static class TextBufferCost
{
    private const string Sentence = "The quick brown fox jumps over the lazy dog, and so ";
    private const int Shown = 40;
    private const int Samples = 301;
    private const int Warm = 20;
    private const int Reads = 100_000;

    public static int Run(int length, bool rope, int chunk)
    {
        UiThread.Initialize();
        using var report = new Report("text-buffer");
        report.Text("holder", rope ? "rope" : "string");
        report.Number("chunk", rope ? chunk : 0);
        report.Number("length", length);

        char[] text = Write(length);
        long before = GC.GetTotalMemory(forceFullCollection: true);
        long start = Stopwatch.GetTimestamp();
        IHolder holder = rope ? new RopeHolder(text, chunk) : new StringHolder(text);
        report.Number("make_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        report.Number("kept_bytes", GC.GetTotalMemory(forceFullCollection: true) - before);
        report.Number("lines", holder.LineCount);

        Type(report, holder);
        Read(report, holder);
        if (rope)
        {
            var random = new Random(3);
            for (int i = 0; i < Reads; i++)
            {
                holder.Insert(random.Next(holder.Length + 1), 'x');
                holder.Remove(random.Next(holder.Length));
            }

            report.Number("edited_bytes", GC.GetTotalMemory(forceFullCollection: true) - before);
        }

        GC.KeepAlive(text);
        GC.KeepAlive(holder);
        return 0;
    }

    private static char[] Write(int length)
    {
        char[] text = new char[length];
        for (int i = 0, line = 0; i < length; line++)
        {
            // Lines of 50 to 57 characters: the sentence from another word on each line, and its line end.
            int most = Math.Min(49 + (line % 8), length - i - 1);
            for (int c = 0; c < most; c++)
            {
                text[i++] = Sentence[(c + (line * 4)) % Sentence.Length];
            }

            text[i++] = '\n';
        }

        return text;
    }

    private static void Type(Report report, IHolder holder)
    {
        using var provider = new DirectWriteFontProvider();
        using var context = new TextContext(provider);
        using var rasterizer = new DirectWriteGlyphRasterizer();
        using var atlas = new GlyphAtlas(rasterizer);
        using var shaper = new TextShaper();
        TextLanguage language = TextLanguage.FromTag("en");
        Font font = provider.ResolveFont("e", 0, language, FontRequest.Default).Font!;
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        var style = new TextStyle(FontRequest.Default, 14, language, float.NaN);
        var leaves = new NodeHandle[Shown];
        var shown = new string[Shown];
        for (int i = 0; i < Shown; i++)
        {
            leaves[i] = tree.CreateTextNode(new LayoutStyle { Height = Length.Px(20), FlexShrink = 0 }, style, TextStyleFields.All);
            shown[i] = string.Empty;
            tree.AppendChild(root, leaves[i]);
        }

        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new HeldFrames(), Color.FromRgb(0xFFFFFF));
        frames.Resize(new Size(800, 800), 1);
        frames.RunFrame();

        var random = new Random(1);
        var starts = new int[Shown + 1];
        List<double> edit = new(Samples);
        List<double> index = new(Samples);
        List<double> lines = new(Samples);
        List<double> layout = new(Samples);
        List<double> draw = new(Samples);
        List<double> total = new(Samples);
        List<double> shape = new(Samples);
        List<double> bytes = new(Samples);
        for (int i = 0; i < Samples + Warm; i++)
        {
            int first = random.Next(Math.Max(1, holder.LineCount - Shown));
            int line = Math.Min(first + (Shown / 2), holder.LineCount - 1);
            ReadStarts(holder, first, starts);
            _ = Show(tree, holder, starts, leaves, shown);
            LayoutEngine.RunLayoutPass(tree);
            frames.RunFrame();
            int caret = holder.LineStart(line) + random.Next(20);
            caret = Math.Min(caret, holder.Length);

            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            holder.Insert(caret, 'e');
            long t1 = Stopwatch.GetTimestamp();
            holder.MoveStarts(caret, 1);
            ReadStarts(holder, first, starts);
            long t2 = Stopwatch.GetTimestamp();
            int changed = Show(tree, holder, starts, leaves, shown);
            long t3 = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(tree);
            long t4 = Stopwatch.GetTimestamp();
            frames.RunFrame();
            long t5 = Stopwatch.GetTimestamp();
            long made = GC.GetAllocatedBytesForCurrentThread() - allocated;

            long t6 = Stopwatch.GetTimestamp();
            _ = shaper.Shape(font, shown[changed], language);
            long t7 = Stopwatch.GetTimestamp();
            if (i >= Warm)
            {
                edit.Add(Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds);
                index.Add(Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds);
                lines.Add(Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds);
                layout.Add(Stopwatch.GetElapsedTime(t3, t4).TotalMicroseconds);
                draw.Add(Stopwatch.GetElapsedTime(t4, t5).TotalMicroseconds);
                total.Add(Stopwatch.GetElapsedTime(t0, t5).TotalMicroseconds);
                shape.Add(Stopwatch.GetElapsedTime(t6, t7).TotalMicroseconds);
                bytes.Add(made);
            }
        }

        report.Series("edit_us", edit);
        report.Series("index_us", index);
        report.Series("text_us", lines);
        report.Series("layout_us", layout);
        report.Series("shape_us", shape);
        report.Series("draw_us", draw);
        report.Series("total_us", total);
        report.Series("bytes", bytes);
    }

    // The starts of the shown lines, and the end of the last.
    private static void ReadStarts(IHolder holder, int first, int[] starts)
    {
        for (int i = 0; i < starts.Length; i++)
        {
            starts[i] = first + i < holder.LineCount ? holder.LineStart(first + i) : holder.Length;
        }
    }

    // Sets the lines that are not those shown on their leaves, and returns the last of them.
    private static int Show(UiTree tree, IHolder holder, int[] starts, NodeHandle[] leaves, string[] shown)
    {
        Span<char> line = stackalloc char[1_024];
        int changed = 0;
        for (int i = 0; i < Shown; i++)
        {
            Span<char> text = line[..Math.Min(line.Length, starts[i + 1] - starts[i])];
            holder.CopyTo(starts[i], text);
            text = text.TrimEnd('\n');
            if (!text.SequenceEqual(shown[i]))
            {
                shown[i] = text.ToString();
                tree.SetText(leaves[i], shown[i]);
                changed = i;
            }
        }

        return changed;
    }

    private static void Read(Report report, IHolder holder)
    {
        var random = new Random(2);
        int[] places = new int[Reads];
        int[] at = new int[Reads];
        for (int i = 0; i < Reads; i++)
        {
            places[i] = random.Next(holder.Length);
            at[i] = random.Next(holder.LineCount);
        }

        Span<char> line = stackalloc char[Math.Min(50, holder.Length)];
        int sum = 0;
        for (int round = 0; round < 2; round++)
        {
            long t0 = Stopwatch.GetTimestamp();
            foreach (int l in at)
            {
                sum += holder.LineStart(l);
            }

            long t1 = Stopwatch.GetTimestamp();
            foreach (int offset in places)
            {
                sum += holder.LineAt(offset);
            }

            long t2 = Stopwatch.GetTimestamp();
            foreach (int offset in places)
            {
                holder.CopyTo(Math.Min(offset, holder.Length - line.Length), line);
                sum += line[0];
            }

            long t3 = Stopwatch.GetTimestamp();
            if (round == 1)
            {
                report.Number("line_start_ns", Stopwatch.GetElapsedTime(t0, t1).TotalNanoseconds / Reads);
                report.Number("line_at_ns", Stopwatch.GetElapsedTime(t1, t2).TotalNanoseconds / Reads);
                report.Number("copy_line_ns", Stopwatch.GetElapsedTime(t2, t3).TotalNanoseconds / Reads);
            }
        }

        report.Number("read_sum", (long)sum);
    }

    private interface IHolder
    {
        int Length { get; }

        int LineCount { get; }

        int LineStart(int line);

        int LineAt(int offset);

        void CopyTo(int start, Span<char> destination);

        void Insert(int offset, char character);

        void Remove(int offset);

        void MoveStarts(int offset, int by);
    }

    // The text as a string, with a list of the starts of its lines. Only characters that are no line ends are typed.
    private sealed class StringHolder : IHolder
    {
        private readonly List<int> _starts = [0];
        private string _text;

        public StringHolder(ReadOnlySpan<char> text)
        {
            _text = text.ToString();
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    _starts.Add(i + 1);
                }
            }
        }

        public int Length => _text.Length;

        public int LineCount => _starts.Count;

        public int LineStart(int line) => _starts[line];

        public int LineAt(int offset)
        {
            int found = _starts.BinarySearch(offset);
            return found >= 0 ? found : ~found - 1;
        }

        public void CopyTo(int start, Span<char> destination) => _text.AsSpan(start, destination.Length).CopyTo(destination);

        public void Insert(int offset, char character) =>
            _text = string.Concat(_text.AsSpan(0, offset), new ReadOnlySpan<char>(in character), _text.AsSpan(offset));

        public void Remove(int offset) => _text = _text.Remove(offset, 1);

        public void MoveStarts(int offset, int by)
        {
            foreach (ref int start in CollectionsMarshal.AsSpan(_starts)[(LineAt(offset) + 1)..])
            {
                start += by;
            }
        }
    }

    private sealed class RopeHolder(ReadOnlySpan<char> text, int chunk) : IHolder
    {
        private readonly TextBuffer _text = new(text, chunk);

        public int Length => _text.Length;

        public int LineCount => _text.LineCount;

        public int LineStart(int line) => _text.LineStart(line);

        public int LineAt(int offset) => _text.LineAt(offset);

        public void CopyTo(int start, Span<char> destination) => _text.CopyTo(start, destination);

        public void Insert(int offset, char character) => _text.Replace(offset, 0, new ReadOnlySpan<char>(in character));

        public void Remove(int offset) => _text.Replace(offset, 1, []);

        public void MoveStarts(int offset, int by) { }
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }
}
