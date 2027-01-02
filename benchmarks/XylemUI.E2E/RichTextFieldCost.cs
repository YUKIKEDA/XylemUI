using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the field that edits a document (row RT1's second part, design §13.1, "書式のある文字を編集する欄", "確かめ方"), over a
// document of 10,000 paragraphs in a window of 640 x 720 with text and no GPU, the field as high as the window (Q2 of the part, the
// owner's answer): the field as it is, which makes the blocks that show and the caret's block in its virtualized list ("virtualized"),
// against the same field making every block in a plain list ("every_block"). For each:
//
// - mount_ms: the mount with its first frame.
// - typed_: a character typed at the end of the first block through the field's client of the input method, before the field has the
//   focus: the change (typed_us_p50) and the frame after it (typed_frame_us_p50), and the bytes of that frame (typed_frame_bytes).
// - Then the field takes the focus, and the caret goes to the start of the 5,000th paragraph by Control+End and Control+Up, through the
//   window's input as keys come. middle_: a character typed there as a key's character comes: the change (middle_us_p50), the frame
//   after it (middle_frame_us_p50), and its bytes (middle_frame_bytes).
// - right_, down_, paragraph_down_: Right, Down, and Control+Down from there (Control+Down after 20 unmeasured Control+Up, so that
//   its first presses move inside the rows made and the later ones scroll): the key and the frame after it (*_us_p50), and the
//   frame's bytes (*_frame_bytes), of the presses whose frame made no row. The presses whose frame made a row, as the list scrolled a
//   paragraph into its range, are counted apart (*_row_us_p50, *_row_frame_bytes), with their number (*_row_samples): a row made
//   builds its nodes and shapes its text.
// - drag_, of the virtualized field alone: a press on the top paragraph shown and a move down by one paragraph a sample, as many as
//   the paragraphs shown allow, at most 31 after one unmeasured: the move and the frame after it (drag_us_p50), and the frame's bytes
//   (drag_frame_bytes). The field that makes every block is there to compare against, and the scene found no two paragraphs of its
//   plain list shown to drag over.
// - paint_frame_bytes: the most bytes of a frame that draws the field again and changes nothing; 0 is the aim.
// - *_rows: the most rows the field's list had made after a sample of the operation. The virtualized field stops the scene when its list
//   has made more than a tenth of the blocks: it would then measure a list that is no longer virtualized.
//
// Each sample is preceded by unmeasured ones, comes a second after the input before it, and is checked to have done its work: the text
// grew, the caret moved, the selection grew; the scene stops when it did not.
internal static class RichTextFieldCost
{
    private const int Count = 10_000;
    private const int Middle = 4_999;
    private const int SampleCount = 31;
    private const int Warm = 3;
    private const int ParagraphsUp = 20;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("rich-text-field");
        report.Number("blocks", Count);
        Measure(report, "virtualized", everyBlock: false);
        Measure(report, "every_block", everyBlock: true);
        return 0;
    }

    private static Document ParagraphDocument()
    {
        var blocks = new Block[Count];
        for (int i = 0; i < Count; i++)
        {
            blocks[i] = new ParagraphBlock(new InlineText($"Paragraph {i + 1} of the document, with a few words"));
        }

        return new Document(blocks);
    }

    private static string TextOf(Document document, int index) => ((ParagraphBlock)document.Blocks[index]).Text.Text;

    private static void Measure(Report report, string name, bool everyBlock)
    {
        Document document = ParagraphDocument();
        long mountStart = Stopwatch.GetTimestamp();
        using var scene = new FieldScene(document, everyBlock);
        report.Number($"{name}_mount_ms", Stopwatch.GetElapsedTime(mountStart).TotalMilliseconds);
        int rows = scene.Rows(everyBlock);
        report.Number($"{name}_mount_rows", rows);
        StopOnErrors(name, "mount");

        // A character typed at the end of the first block through the client, before the focus.
        var typed = new double[SampleCount];
        var frame = new double[SampleCount];
        long frameBytes = 0;
        for (int i = -Warm; i < SampleCount; i++)
        {
            scene.Advance(TimeSpan.FromSeconds(1));
            string before = TextOf(document, 0);
            (double c, double f, long fb) = scene.TimeTyping();
            if (TextOf(document, 0) != before + "x")
            {
                throw new InvalidOperationException("The field did not type.");
            }

            if (i >= 0)
            {
                (typed[i], frame[i]) = (c, f);
                frameBytes += fb;
            }
        }

        report.Number($"{name}_typed_us_p50", Median(typed));
        report.Number($"{name}_typed_frame_us_p50", Median(frame));
        report.Number($"{name}_typed_frame_bytes", (double)frameBytes / SampleCount);
        report.Number($"{name}_typed_rows", scene.Rows(everyBlock));

        // The caret to the start of the 5,000th paragraph through the window's input.
        scene.Start();
        string middle = TextOf(document, Middle);
        scene.Type("y");
        if (TextOf(document, Middle) != "y" + middle)
        {
            throw new InvalidOperationException("The caret did not reach the 5,000th paragraph.");
        }

        var samples = new Samples(SampleCount);
        for (int i = -Warm; i < SampleCount; i++)
        {
            string before = TextOf(document, Middle);
            (double c, double f, long fb) = scene.TimeCharacter();
            if (TextOf(document, Middle).Length != before.Length + 1)
            {
                throw new InvalidOperationException("The character did not go in.");
            }

            samples.Add(i, c, f, fb, scene.Rows(everyBlock));
        }

        samples.Write(report, $"{name}_middle", withChange: true);
        MeasureKey(report, scene, $"{name}_right", Key.Right, KeyModifiers.None, everyBlock);
        MeasureKey(report, scene, $"{name}_down", Key.Down, KeyModifiers.None, everyBlock);

        // Down left the caret at the foot of the rows shown; Control+Up, unmeasured, takes it up so that Control+Down first moves
        // inside the rows made, then scrolls the list a paragraph a press and makes a row.
        scene.PressUnmeasured(Key.Up, KeyModifiers.Control, ParagraphsUp);
        MeasureKey(report, scene, $"{name}_paragraph_down", Key.Down, KeyModifiers.Control, everyBlock);

        // The field that makes every block is there to compare against; its drag is left out, as the virtualized field's is what a
        // user pays, and the scene found no two paragraphs of its plain list shown to press and drag over.
        if (!everyBlock)
        {
            MeasureDrag(report, scene, name);
        }

        StopOnErrors(name, "the operations");

        // Frames that draw the field again and change nothing.
        long paint = 0;
        for (int i = -Warm; i < SampleCount; i++)
        {
            long bytes = scene.TimePaint();
            if (i >= 0)
            {
                paint = Math.Max(paint, bytes);
            }
        }

        report.Number($"{name}_paint_frame_bytes", paint);
    }

    // A drag from the top paragraph shown, down by one paragraph a sample, one unmeasured, to the last paragraph shown.
    private static void MeasureDrag(Report report, FieldScene scene, string name)
    {
        int steps = Math.Min(SampleCount, scene.PressTop() - 2);
        var samples = new Samples(steps);
        for (int i = -1; i < steps; i++)
        {
            int selected = scene.SelectedLeaves();
            (double t, long fb) = scene.TimeDragStep();
            if (scene.SelectedLeaves() <= selected)
            {
                throw new InvalidOperationException("The drag did not select more.");
            }

            samples.Add(i, t, 0, fb, scene.Rows(everyBlock: false));
        }

        scene.Release();
        samples.Write(report, $"{name}_drag", withChange: false);
    }

    // A key pressed SampleCount times after Warm unmeasured presses. A press whose frame made a row, because the list scrolled a paragraph
    // into its range, is counted apart (*_row_): making a row builds its nodes and shapes its text, which a frame that makes no row does
    // not, as the list box's scene counts its steps that make rows apart (ListBoxCost).
    private static void MeasureKey(Report report, FieldScene scene, string name, Key key, KeyModifiers modifiers, bool everyBlock)
    {
        var plain = new Samples(SampleCount);
        var made = new Samples(SampleCount);
        var rows = new List<NodeHandle>();
        for (int i = -Warm; i < SampleCount; i++)
        {
            (string Text, int Caret) before = scene.Caret();
            scene.RowNodes(rows);
            (double t, long fb) = scene.TimeKey(key, modifiers);
            if (scene.Caret() == before)
            {
                throw new InvalidOperationException($"{name}: the caret did not move.");
            }

            (scene.MadeRow(rows) ? made : plain).Append(i, t, fb, scene.Rows(everyBlock));
        }

        plain.Write(report, name, withChange: false);
        if (made.Length > 0)
        {
            made.Write(report, $"{name}_row", withChange: false);
        }

        report.Number($"{name}_row_samples", made.Length);
    }

    // A part that throws becomes an error node in its place, and the scene would go on measuring a row with no text; the every-block
    // field measured so until its tree was known before its rows were made.
    private static void StopOnErrors(string name, string step)
    {
        if (SceneErrors.Count != 0)
        {
            throw new InvalidOperationException($"{name}: {SceneErrors.Count} exceptions were reported by {step}.");
        }
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // The timed samples of one operation after its unmeasured ones: the input (or the whole), the frame, the frame's bytes, and the
    // most rows made.
    private sealed class Samples(int count)
    {
        private readonly double[] _frame = new double[count];
        private double[] _first = new double[count];
        private long _bytes;
        private int _rows;
        private int _appended;

        // The samples appended so far.
        public int Length => _appended;

        // A sample of a key, kept in the order it came; the timed ones of one kind are fewer than the samples taken.
        public void Append(int index, double first, long bytes, int rows)
        {
            _rows = Math.Max(_rows, rows);
            if (index >= 0)
            {
                _first[_appended++] = first;
                _bytes += bytes;
            }
        }

        public void Add(int index, double first, double frame, long bytes, int rows)
        {
            _rows = Math.Max(_rows, rows);
            if (index >= 0)
            {
                (_first[index], _frame[index]) = (first, frame);
                _bytes += bytes;
            }
        }

        public void Write(Report report, string name, bool withChange)
        {
            if (_appended > 0 && _appended < _first.Length)
            {
                _first = _first[.._appended];
            }

            if (_first.Length == 0)
            {
                throw new InvalidOperationException($"{name}: no sample was timed.");
            }

            report.Number($"{name}_us_p50", Median(_first));
            if (withChange)
            {
                report.Number($"{name}_frame_us_p50", Median(_frame));
            }

            report.Number($"{name}_frame_bytes", (double)_bytes / _first.Length);
            report.Number($"{name}_rows", _rows);
        }
    }

    // The tree with text tools, its frames and input, and the field mounted over the document.
    private sealed class FieldScene : IDisposable
    {
        private readonly XylemUI.Platform.Windows.DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new XylemUI.Platform.Windows.DirectWriteGlyphRasterizer());
        private readonly ManualTime _time = new();
        private readonly HeldFrames _scheduler = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private readonly ScopeHandle _scope;
        private WindowInput? _input;
        private NodeHandle _field;
        private Vector2 _pointer;
        private float _pitch;

        public FieldScene(Document document, bool everyBlock)
        {
            _tree = new UiTree(new TextContext(_fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            UiTree.Current = _tree;
            try
            {
                // The field reads the primitives' strings of the locale.
                Func<Element> view = () =>
                {
                    Element field = Primitive.RichTextField(document, new RichTextFieldOptions(), null, everyBlock: everyBlock);
                    _field = field.Node;
                    return field.Height(720);
                };
                _scope = Scope.Create(() => _tree.AppendChild(_root, Localization.Provide(Signal.Create(CldrLocales.En), view).Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(640, 720), 1);
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
            _frames.RunFrame();
            _scheduler.Forget();
        }

        private WindowInput Input => _input ?? throw new InvalidOperationException("The scene has not started its input.");

        public void Advance(TimeSpan by) => _time.Advance(by);

        // The microseconds of a character typed at the end of the first block through the field's client, and of the frame after
        // it, with no mark of its own; the bytes of the frame.
        public (double Change, double Frame, long FrameBytes) TimeTyping()
        {
            ITextInputClient client = _tree.TextInputClientOf(_field) ?? throw new InvalidOperationException("The field has no client.");
            int end = client.Length;
            long start = Stopwatch.GetTimestamp();
            client.Replace(end, end, "x");
            long changed = Stopwatch.GetTimestamp();
            long before = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long after = GC.GetAllocatedBytesForCurrentThread();
            _scheduler.Forget();
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, drawn).TotalMicroseconds,
                after - before
            );
        }

        // Makes the window active and focuses the field, and takes the caret to the start of the 5,000th paragraph by Control+End and
        // Control+Up, a frame after every hundred keys.
        public void Start()
        {
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _input.SetActive(true);
            if (!_tree.MainWindow.Focus.Focus(_field))
            {
                throw new InvalidOperationException("The field did not take the focus.");
            }

            Settle();
            Press(Key.End, KeyModifiers.Control);
            for (int i = 0; i <= Count - 1 - Middle; i++)
            {
                Press(Key.Up, KeyModifiers.Control);
                if (i % 100 == 0)
                {
                    Settle();
                }
            }

            Settle();
        }

        public void Type(string text)
        {
            _ = Input.Handle(new TextInput(text, Next()));
            Settle();
        }

        // A character as a key's character comes, and the frame after it.
        public (double Change, double Frame, long FrameBytes) TimeCharacter()
        {
            var input = new TextInput("x", Next());
            long start = Stopwatch.GetTimestamp();
            _ = Input.Handle(input);
            long changed = Stopwatch.GetTimestamp();
            long before = GC.GetAllocatedBytesForCurrentThread();
            _scheduler.Run();
            long drawn = Stopwatch.GetTimestamp();
            long after = GC.GetAllocatedBytesForCurrentThread();
            Settle();
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, drawn).TotalMicroseconds,
                after - before
            );
        }

        // A key down and up, and the frame after them: the time of the whole, and the bytes of the frame.
        public (double Us, long FrameBytes) TimeKey(Key key, KeyModifiers modifiers)
        {
            var down = new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, Next());
            var up = new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, Next());
            long start = Stopwatch.GetTimestamp();
            _ = Input.Handle(down);
            _ = Input.Handle(up);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _scheduler.Run();
            long after = GC.GetAllocatedBytesForCurrentThread();
            long drawn = Stopwatch.GetTimestamp();
            Settle();
            return (Stopwatch.GetElapsedTime(start, drawn).TotalMicroseconds, after - before);
        }

        // Where the caret is: the text of the input method's block, which names the paragraph, and the caret in it.
        public (string Text, int Caret) Caret()
        {
            ITextInputClient client = _tree.TextInputClientOf(_field) ?? throw new InvalidOperationException("The field has no client.");
            var text = new char[client.Length];
            client.CopyText(0, text);
            return (new string(text), client.Selection.Caret);
        }

        // Presses the middle of the top paragraph shown, and learns the distance between paragraphs; the paragraphs shown.
        public int PressTop()
        {
            List<Rect> shown = ShownLeaves();
            if (shown.Count < 2)
            {
                throw new InvalidOperationException("Fewer than two paragraphs show.");
            }

            _pitch = shown[1].Y - shown[0].Y;
            _pointer = new Vector2(shown[0].X + 40, shown[0].Y + (shown[0].Height / 2));
            Input.Handle(Pointer(PointerInputKind.Move, PointerButtons.None));
            Input.Handle(Pointer(PointerInputKind.Down, PointerButtons.Left));
            Settle();
            return shown.Count;
        }

        // A move down by one paragraph with the button held, and the frame after it.
        public (double Us, long FrameBytes) TimeDragStep()
        {
            _pointer.Y += _pitch;
            if (_pointer.Y >= 720)
            {
                throw new InvalidOperationException("The drag left the field.");
            }

            PointerInput move = Pointer(PointerInputKind.Move, PointerButtons.Left);
            long start = Stopwatch.GetTimestamp();
            Input.Handle(move);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _scheduler.Run();
            long after = GC.GetAllocatedBytesForCurrentThread();
            long drawn = Stopwatch.GetTimestamp();
            Settle();
            return (Stopwatch.GetElapsedTime(start, drawn).TotalMicroseconds, after - before);
        }

        public void Release()
        {
            Input.Handle(Pointer(PointerInputKind.Up, PointerButtons.None));
            Settle();
        }

        // The bytes of a frame that draws the field again.
        public long TimePaint()
        {
            Invalidation.Invalidate(_tree, _field, ChangeKind.Color);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _scheduler.Run();
            long after = GC.GetAllocatedBytesForCurrentThread();
            return after - before;
        }

        // The rows the field's list has made; the virtualized field stops the scene past a tenth of the blocks.
        // The rows the list has made now, into a list the scene keeps.
        public void RowNodes(List<NodeHandle> rows)
        {
            rows.Clear();
            for (NodeHandle row = _tree.Nodes.GetRef(Scroller).FirstChild; !row.IsNone; row = _tree.Nodes.GetRef(row).NextSibling)
            {
                rows.Add(row);
            }
        }

        // Whether the list has a row now that it had not made before.
        public bool MadeRow(List<NodeHandle> before)
        {
            for (NodeHandle row = _tree.Nodes.GetRef(Scroller).FirstChild; !row.IsNone; row = _tree.Nodes.GetRef(row).NextSibling)
            {
                if (!before.Contains(row))
                {
                    return true;
                }
            }

            return false;
        }

        public int Rows(bool everyBlock)
        {
            int rows = 0;
            for (NodeHandle row = _tree.Nodes.GetRef(Scroller).FirstChild; !row.IsNone; row = _tree.Nodes.GetRef(row).NextSibling)
            {
                rows++;
            }

            if (!everyBlock && rows > Count / 10)
            {
                throw new InvalidOperationException($"The virtualized field made {rows} rows of {Count}: it is not virtualized.");
            }

            return rows;
        }

        // The text leaves of the rows made whose text is selected.
        public int SelectedLeaves()
        {
            int selected = 0;
            for (NodeHandle row = _tree.Nodes.GetRef(Scroller).FirstChild; !row.IsNone; row = _tree.Nodes.GetRef(row).NextSibling)
            {
                if (LeafUnder(row) is { IsNone: false } leaf && _tree.Nodes.GetRef(leaf).Text!.Selection is { IsEmpty: false })
                {
                    selected++;
                }
            }

            return selected;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private NodeHandle Scroller => _tree.Nodes.GetRef(_field).FirstChild;

        // The boxes in the window of the text leaves that show in the field, from the top.
        private List<Rect> ShownLeaves()
        {
            var shown = new List<Rect>();
            for (NodeHandle row = _tree.Nodes.GetRef(Scroller).FirstChild; !row.IsNone; row = _tree.Nodes.GetRef(row).NextSibling)
            {
                if (LeafUnder(row) is { IsNone: false } leaf)
                {
                    Rect box = _tree.WindowBoxOf(leaf);
                    if (box.Y >= 0 && box.Y + box.Height <= 720)
                    {
                        shown.Add(box);
                    }
                }
            }

            shown.Sort(static (a, b) => a.Y.CompareTo(b.Y));
            return shown;
        }

        // The first text leaf under a node, depth first.
        private NodeHandle LeafUnder(NodeHandle node)
        {
            if (_tree.Nodes.GetRef(node).Text is not null)
            {
                return node;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (LeafUnder(child) is { IsNone: false } leaf)
                {
                    return leaf;
                }
            }

            return default;
        }

        // A key pressed a number of times, with the frames after each, and not measured.
        public void PressUnmeasured(Key key, KeyModifiers modifiers, int times)
        {
            for (int i = 0; i < times; i++)
            {
                Press(key, modifiers);
                Settle();
            }
        }

        private void Press(Key key, KeyModifiers modifiers)
        {
            _ = Input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, Next()));
            _ = Input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, Next()));
        }

        // The frames due, until none is.
        private void Settle()
        {
            while (_scheduler.Due)
            {
                _scheduler.Run();
            }
        }

        // The time of the next input, a second after the one before, so that no two edits are one group of undo.
        private TimeSpan Next()
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            return TimeSpan.FromTicks(_time.GetTimestamp());
        }

        private PointerInput Pointer(PointerInputKind kind, PointerButtons buttons) =>
            new(
                kind,
                (int)MathF.Round(_pointer.X),
                (int)MathF.Round(_pointer.Y),
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                buttons,
                KeyModifiers.None,
                1,
                Next(),
                PointerType.Mouse
            );
    }

    // A clock whose time moves only when told to, and whose timers, if anything in the window sets one, never tick.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> _timers = [];
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by) => _now += by.Ticks;

        private sealed class Timer(ManualTime time) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => _ = time._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public bool Due => _callback is not null;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Forget() => _callback = null;

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
        }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
