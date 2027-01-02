using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a dialog (row B7, design §13.1, "The dialog and flyout group", "What to measure" 1 to 5): a confirm dialog of a
// title, a description, and a row of two buttons (Remove, the default and destructive one, and Cancel), over 1,000 buttons of text,
// in a window of 800 x 600 with text and no GPU.
//
// 1. The frame that opens it, timed in three parts as the menu scene does: the change (the signal set, whose effect makes the
//    popup), the layout pass, and the rest of the frame (the window's list and the popup's built, their glyphs rasterized by
//    DirectWrite), with the bytes of the open and the close after it.
// 2. A frame with the dialog open and nothing changed: its time and bytes.
// 3. A frame of Tab inside the dialog (the focus between its two buttons): its time and bytes, and its time in three stages (the
//    delivery of the key, the layout pass, and the rest of the frame) as the prompt scene times its own, with the popup list's
//    builds per frame (tab_list_builds_per_frame).
// 4. The frames of the open and close motions, the surface and the backdrop moved apart (a fade of 200 ms and of 150 ms), stepped
//    16 ms a frame by the scene's clock: the bytes of the frames after the one that opens, and of those after the one that closes.
// 5. ConfirmAsync, opened, cancelled by Esc, and closed: the bytes of the call, and of the whole round, beside the same dialog
//    opened and closed by its signal, so that the difference is what the awaited form adds.
internal static class DialogCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Rounds = 100;

    public static int Run()
    {
        UiThread.Initialize();

        using var report = new Report("dialog");
        report.Number("buttons", 1_000);
        using (var scene = new DialogScene(moves: false))
        {
            var change = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            long openBytes = 0;
            for (int i = -3; i < Samples; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                (double c, double l, double d) = scene.TimeOpen();
                scene.Close();
                if (i >= 0)
                {
                    (change[i], layout[i], draw[i]) = (c, l, d);
                    openBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                }
            }

            report.Number("open_change_us_p50", Median(change));
            report.Number("open_layout_us_p50", Median(layout));
            report.Number("open_draw_stage_us_p50", Median(draw));
            report.Number("open_close_bytes", openBytes);

            scene.Open();
            (double steadyUs, long steadyBytes, int steadyBuilds) = scene.TimeFrames(static () => { }, moves: false);
            report.Number("steady_frame_us_p50", steadyUs);
            report.Number("steady_bytes_per_frame", (double)steadyBytes / Frames);
            report.Number("steady_window_builds", steadyBuilds);
            (double tabUs, long tabBytes, int tabBuilds) = scene.TimeFrames(scene.Tab, moves: true);
            report.Number("tab_frame_us_p50", tabUs);
            report.Number("tab_bytes_per_frame", (double)tabBytes / Frames);
            report.Number("tab_window_builds", tabBuilds);
            (double tabInput, double tabLayout, double tabDraw, double tabListBuilds) = scene.TimeTabStages();
            report.Number("tab_input_us_p50", tabInput);
            report.Number("tab_layout_us_p50", tabLayout);
            report.Number("tab_draw_stage_us_p50", tabDraw);
            report.Number("tab_list_builds_per_frame", tabListBuilds);
            scene.Close();

            (long callBytes, long awaitedBytes, long declaredBytes) = scene.TimeConfirm();
            report.Number("confirm_call_bytes", callBytes);
            report.Number("confirm_round_bytes", awaitedBytes);
            report.Number("declared_round_bytes", declaredBytes);
        }

        using (var scene = new DialogScene(moves: true))
        {
            (int inFrames, long inBytes, int outFrames, long outBytes) = scene.TimeMotion();
            report.Number("motion_in_frames", inFrames);
            report.Number("motion_in_bytes", inBytes);
            report.Number("motion_out_frames", outFrames);
            report.Number("motion_out_bytes", outBytes);
        }

        return 0;
    }

    // Rounds of one form for a trace that counts their objects (design §13.1, "What to measure" 5): "awaited", ConfirmAsync called,
    // opened, cancelled by Esc, and closed; "declared", the same dialog opened by its signal and closed by Esc. The count of a round
    // is the difference of the objects of two runs over the difference of their rounds, so that the start of the app is taken out.
    public static int Count(string form, int rounds)
    {
        if (form is not ("awaited" or "declared"))
        {
            throw new ArgumentException("The form is awaited or declared.", nameof(form));
        }

        UiThread.Initialize();
        using var scene = new DialogScene(moves: false);
        for (int round = 0; round < rounds; round++)
        {
            if (form == "awaited")
            {
                scene.ConfirmCall();
                scene.EndConfirm();
            }
            else
            {
                scene.DeclaredRound();
            }
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    // 1,000 buttons with the confirm dialog over them, opened by a signal or by ConfirmAsync.
    private sealed class DialogScene : IDisposable
    {
        private static readonly ShowMotion SurfaceMotion = ShowMotion.Fade(TimeSpan.FromMilliseconds(200));
        private static readonly ShowMotion BackdropMotion = ShowMotion.Fade(TimeSpan.FromMilliseconds(150));

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private DialogHost? _host;

        public DialogScene(bool moves)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var options = new DialogOptions
            {
                Backdrop = new Paint(new Color(0, 0, 0, 0x66)),
                Motion = moves ? SurfaceMotion : null,
                BackdropMotion = moves ? BackdropMotion : null,
                Kind = DialogKind.Alert,
                Margin = 24,
            };
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var buttons = new Element[1_000];
                    for (int i = 0; i < buttons.Length; i++)
                    {
                        buttons[i] = Button(Elements.Text($"Button {i + 1}"), static () => { });
                    }

                    // The window's locale, as a window gives it at its root: the dialogs' strings come from it.
                    Element Window()
                    {
                        _host = Dialogs.Use();
                        return Column(Dialog(_open, Panel, options), Column(buttons));
                    }

                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The window is active, so that the dialog's focus moves.
            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
        }

        public void Open()
        {
            _open.Set(true);
            _frames.RunFrame();
        }

        public void Close()
        {
            _open.Set(false);
            _frames.RunFrame();
        }

        // The microseconds of the signal set, of the layout pass after it, and of the rest of the frame.
        public (double Change, double Layout, double Draw) TimeOpen()
        {
            long start = Stopwatch.GetTimestamp();
            _open.Set(true);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds
            );
        }

        // The median microseconds of a frame of an input over the samples, and the bytes and the window's builds of 1,000 such
        // frames after a warm-up.
        public (double Us, long Bytes, int Builds) TimeFrames(Action input, bool moves)
        {
            for (int i = 0; i < 100; i++)
            {
                Frame(input);
            }

            // An input that moves the focus moves it to the dialog's other button; one that did not would time nothing.
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            Frame(input);
            if (
                _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is null
                || (moves && _tree.MainWindow.Focus.Focused == focused)
            )
            {
                throw new InvalidOperationException("The focus is not on the dialog's buttons.");
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Frame(input);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            int builds = _frames.MainBuilds;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Frame(input);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return (Median(times), bytes, _frames.MainBuilds - builds);
        }

        public void Tab() => Key(XylemUI.Key.Tab, PhysicalKey.Tab);

        // A Tab frame in three timed stages (the delivery of the key, the layout pass, and the rest of the frame), the median of each
        // over the samples; a Tab that leaves the focus where it was, or outside the dialog, would time nothing.
        public (double Input, double Layout, double Draw, double Builds) TimeTabStages()
        {
            int builds = _frames.Builds;
            int mainBuilds = _frames.MainBuilds;
            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                NodeHandle from = _tree.MainWindow.Focus.Focused;
                long start = Stopwatch.GetTimestamp();
                Tab();
                long delivered = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long end = Stopwatch.GetTimestamp();
                if (_tree.MainWindow.Focus.Focused == from || _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is null)
                {
                    throw new InvalidOperationException("Tab did not move the focus inside the dialog.");
                }

                input[i] = Stopwatch.GetElapsedTime(start, delivered).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(delivered, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, end).TotalMicroseconds;
            }

            if (_frames.MainBuilds != mainBuilds)
            {
                throw new InvalidOperationException("Tab built the window's list.");
            }

            return (Median(input), Median(layout), Median(draw), (double)(_frames.Builds - builds) / Samples);
        }

        // ConfirmAsync called, and the task it returned.
        private Task<bool>? _confirm;

        public void ConfirmCall() => _confirm = _host!.ConfirmAsync("Remove the item?", "It cannot be brought back.");

        // The rest of the round after the call: the frame that opens, Esc, and the frame that closes, which ends the task with false.
        public void EndConfirm()
        {
            _frames.RunFrame();
            Key(XylemUI.Key.Escape, PhysicalKey.Escape);
            _frames.RunFrame();
            if (_confirm is not { IsCompletedSuccessfully: true, Result: false })
            {
                throw new InvalidOperationException("Esc did not end the confirm dialog with false.");
            }
        }

        // The dialog opened by its signal, Esc, and the frame that closes it.
        public void DeclaredRound()
        {
            Open();
            Key(XylemUI.Key.Escape, PhysicalKey.Escape);
            _frames.RunFrame();
            if (_open.Get() || _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is not null)
            {
                throw new InvalidOperationException("Esc did not close the dialog.");
            }
        }

        // The bytes of one ConfirmAsync call, of its whole round (the call, the frame that opens, Esc, the frame that closes, the task
        // done), and of the same round of the dialog opened by its signal, each the last of 100 rounds.
        public (long Call, long Awaited, long Declared) TimeConfirm()
        {
            long call = 0;
            long awaited = 0;
            long declared = 0;
            for (int round = 0; round < Rounds; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                ConfirmCall();
                long called = GC.GetAllocatedBytesForCurrentThread();
                EndConfirm();
                long done = GC.GetAllocatedBytesForCurrentThread();
                (call, awaited) = (called - before, done - before);

                before = GC.GetAllocatedBytesForCurrentThread();
                DeclaredRound();
                declared = GC.GetAllocatedBytesForCurrentThread() - before;
            }

            return (call, awaited, declared);
        }

        // The frames and their bytes after the frame that opens, until both motions arrive, and after the frame that closes, until
        // the dialog is gone; the last of 20 rounds.
        public (int InFrames, long InBytes, int OutFrames, long OutBytes) TimeMotion()
        {
            (int InFrames, long InBytes, int OutFrames, long OutBytes) last = default;
            for (int round = 0; round < 20; round++)
            {
                Step();
                Open();
                last.InFrames = 0;
                long before = GC.GetAllocatedBytesForCurrentThread();
                while (_tree.MainWindow.Animations.Count > 0)
                {
                    Step();
                    _frames.RunFrame();
                    last.InFrames++;
                }

                last.InBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Step();
                Close();
                last.OutFrames = 0;
                before = GC.GetAllocatedBytesForCurrentThread();
                while (_tree.MainWindow.Animations.Count > 0)
                {
                    Step();
                    _frames.RunFrame();
                    last.OutFrames++;
                }

                last.OutBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (_tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is not null)
                {
                    throw new InvalidOperationException("The dialog did not leave.");
                }
            }

            // Both motions take more than one frame each way; a dialog that did not move would time nothing.
            if (last.InFrames < 9 || last.OutFrames < 9)
            {
                throw new InvalidOperationException("The dialog did not move.");
            }

            return last;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The confirm dialog's content: a title, a description, and the two buttons.
        private Element Panel() =>
            Column(
                    DialogTitle(Elements.Text("Remove the item?")),
                    DialogDescription(Elements.Text("It cannot be brought back.")),
                    DialogButtons<bool>(
                        [new("Remove", true) { IsDefault = true, IsDestructive = true }, new("Cancel", false, DialogButtonKind.Cancel)],
                        _ => _open.Set(false)
                    )
                )
                .Gap(8)
                .Padding(16)
                .Background(Color.FromRgb(0x2B3245))
                .Foreground(Color.FromRgb(0xFFFFFF));

        private void Step() => _time.Now += TimeSpan.FromMilliseconds(16);

        private void Key(Key key, PhysicalKey physical) =>
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, physical, default, KeyModifiers.None, false, TimeSpan.Zero));

        private void Frame(Action input)
        {
            input();
            _frames.RunFrame();
        }
    }

    // A clock that moves only when the scene moves it.
    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
