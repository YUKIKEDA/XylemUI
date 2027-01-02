using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames of a keystroke in a masked text box and in a one-time code field (row B9, design §13.1, "文字の入力の組", "測ること"
// 8), in a window of 420 x 360 with text and no GPU, with the focus. A sample is an input and its frame:
// - plain_: a text field holding "090-1234-567" (12 characters), the caret at the end; "8" typed and Backspace in turn.
// - mask_: a masked text box "000-0000-0000" holding the same text; "8" typed (which fills the mask) and Backspace in turn.
// - otp_type_: a one-time code field of 6 slots holding "123456", the last character selected; "7" and "8" typed in turn over it.
// - otp_move_: the same field; Left and Right in turn, which move the selected character between the last two slots.
// - otp_bare_type_ and otp_bare_move_: the same with slots of a bare box, which leave out the app's look of a slot (its sizes).
// - plain_replace_: a text field holding "123456", its last character selected again before each sample; "7" and "8" typed in turn
//   over it: the edit of otp_type_ in a field of no slots.
// - row_: a box filled by For from a list of one slot's state, which changes in turn between two lists made once, the row a bare
//   box: what For spends to make a row again, without the list.
// - row_slots_: the same box as the last of six slots, in the elements the one-time code field lays out (a row of the field laid
//   over the slots and not drawn, a row of the groups, a row of six boxes that each hold a bare box): what the layout of the
//   field's shape spends on a row made again, without the field's work.
// For each, the median microseconds of a sample and of its three stages (the input's delivery, the layout pass after it, and the
// rest of the frame), the bytes 1,000 samples allocate on the thread, the input included, and, for the one-time code field, the
// calls of the slots' function in those samples.
internal static class MaskedOtpCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("masked-otp");
        using (var plain = new FieldScene(FieldKind.Plain))
        {
            Write(report, "plain_", plain, plain.TypeOrErase);
        }

        using (var mask = new FieldScene(FieldKind.Mask))
        {
            Write(report, "mask_", mask, mask.TypeOrErase);
        }

        using (var otp = new FieldScene(FieldKind.Otp))
        {
            Write(report, "otp_type_", otp, otp.Overwrite);
            Write(report, "otp_move_", otp, otp.Move);
        }

        using (var bare = new FieldScene(FieldKind.OtpBare))
        {
            Write(report, "otp_bare_type_", bare, bare.Overwrite);
            Write(report, "otp_bare_move_", bare, bare.Move);
        }

        using (var replace = new FieldScene(FieldKind.Replace))
        {
            Write(report, "plain_replace_", replace, replace.Overwrite);
        }

        using (var row = new FieldScene(FieldKind.Row))
        {
            Write(report, "row_", row, row.Toggle);
        }

        using (var row = new FieldScene(FieldKind.RowField))
        {
            Write(report, "row_slots_", row, row.Toggle);
        }

        return 0;
    }

    private static void Write(Report report, string prefix, FieldScene scene, Action deliver)
    {
        for (int i = 0; i < 100; i++)
        {
            _ = scene.Stages(deliver);
        }

        var times = new double[4, Samples];
        for (int i = 0; i < Samples; i++)
        {
            (double input, double layout, double rest) = scene.Stages(deliver);
            times[0, i] = input;
            times[1, i] = layout;
            times[2, i] = rest;
            times[3, i] = input + layout + rest;
        }

        int calls = scene.SlotCalls;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Frames; i++)
        {
            _ = scene.Stages(deliver);
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        report.Number(prefix + "frame_us_p50", Median(times, 3));
        report.Number(prefix + "input_us_p50", Median(times, 0));
        report.Number(prefix + "layout_us_p50", Median(times, 1));
        report.Number(prefix + "rest_us_p50", Median(times, 2));
        report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
        if (scene.Kind is FieldKind.Otp or FieldKind.OtpBare)
        {
            report.Number(prefix + "slot_calls_per_frame", (double)(scene.SlotCalls - calls) / Frames);
        }
    }

    private static double Median(double[,] values, int stage)
    {
        var row = new double[Samples];
        for (int i = 0; i < Samples; i++)
        {
            row[i] = values[stage, i];
        }

        Array.Sort(row);
        return row[Samples / 2];
    }

    private enum FieldKind
    {
        Plain,
        Mask,
        Otp,
        OtpBare,
        Replace,
        Row,
        RowField,
    }

    private sealed class FieldScene : IDisposable
    {
        private const string Phone = "090-1234-567";

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;

        // The two lists of one slot's state that a row of For takes in turn, made once.
        private static readonly IReadOnlyList<OtpSlot>[] Rows =
        [
            [new OtpSlot(5, new System.Text.Rune('7'), true, false, null)],
            [new OtpSlot(5, new System.Text.Rune('8'), true, false, null)],
        ];

        private readonly Signal<string> _text;
        private readonly Signal<int> _row = Signal.Create(0);
        private readonly Signal<TextSelection> _selection = Signal.Create(default(TextSelection));
        private readonly InputClock _clock = new();
        private NodeHandle _field;
        private int _step;

        public FieldScene(FieldKind kind)
        {
            Kind = kind;
            _text = Signal.Create(
                kind switch
                {
                    FieldKind.Plain => Phone,
                    FieldKind.Mask => "0901234567",
                    _ => "123456",
                }
            );
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoFrames(), default, time: _clock);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Func<Element> window = () =>
                    {
                        Element made = kind switch
                        {
                            FieldKind.Plain => TextField(_text).Width(200),
                            FieldKind.Replace => TextField(_text, new TextFieldOptions { Selection = _selection }).Width(200),
                            FieldKind.Mask => MaskedTextBox("000-0000-0000", _text).Width(200),
                            FieldKind.Otp => OtpField(_text, 6, new OtpFieldOptions { Slot = Slot }),
                            FieldKind.Row => Box().For(Computed.Create(() => Rows[_row.Get()]), static row => row, static _ => Box()),
                            FieldKind.RowField => Row(
                                TextField(_text).Absolute(0, 0, 0, 0).Opacity(0).HitTestVisible(false),
                                Row(
                                    Row(
                                        Box(Box()),
                                        Box(Box()),
                                        Box(Box()),
                                        Box(Box()),
                                        Box(Box()),
                                        Box().For(Computed.Create(() => Rows[_row.Get()]), static row => row, static _ => Box())
                                    )
                                )
                            ),
                            _ => OtpField(_text, 6, new OtpFieldOptions { Slot = BareSlot }),
                        };
                        _field = kind is FieldKind.Otp or FieldKind.OtpBare ? _tree.Nodes.GetRef(made.Node).FirstChild : made.Node;
                        return Column(made);
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 360), 1);
            _frames.RunFrame();
            if (kind is FieldKind.Row or FieldKind.RowField)
            {
                return;
            }

            if (!_tree.MainWindow.Focus.Focus(_field))
            {
                throw new InvalidOperationException("The field did not take the focus.");
            }

            _frames.RunFrame();
            Press(Key.End);
            _frames.RunFrame();
        }

        public FieldKind Kind { get; }

        public int SlotCalls { get; private set; }

        // The microseconds of a delivery, of the layout pass after it, and of the rest of its frame.
        public (double Input, double Layout, double Draw) Stages(Action deliver)
        {
            long start = Stopwatch.GetTimestamp();
            deliver();
            long delivered = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            return (Us(start, delivered), Us(delivered, laidOut), Us(laidOut, end));
        }

        // A slot of no look, which counts the calls: what the field spends on a slot, without the app's sizes.
        private Element BareSlot(OtpSlot slot)
        {
            SlotCalls++;
            return Box();
        }

        // "8" typed at the end, then Backspace: the text keeps its length between two samples.
        public void TypeOrErase()
        {
            if ((_step++ & 1) == 0)
            {
                _ = _input.Handle(new TextInput("8", Next()));
                if (_text.Get().Length != (Kind == FieldKind.Mask ? 11 : 13))
                {
                    throw new InvalidOperationException("The typed character did not go in.");
                }
            }
            else
            {
                Press(Key.Back);
            }
        }

        // "7" and "8" in turn, over the selected last character.
        public void Overwrite()
        {
            if (Kind == FieldKind.Replace)
            {
                _selection.Set(new TextSelection(5, 6));
            }

            _ = _input.Handle(new TextInput((_step++ & 1) == 0 ? "7" : "8", Next()));
        }

        // The row's list changed to the other, and the frame: For makes the row of the new key and disposes the old one.
        public void Toggle()
        {
            _row.Set(_row.Get() ^ 1);
        }

        // Left and Right in turn.
        public void Move() => Press((_step++ & 1) == 0 ? Key.Left : Key.Right);

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A slot of 30 by 30 that counts the calls.
        private Element Slot(OtpSlot slot)
        {
            SlotCalls++;
            return Box().Width(30).Height(30);
        }

        private void Press(Key key)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
        }

        private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _clock.Next();
    }

    private sealed class NoFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
