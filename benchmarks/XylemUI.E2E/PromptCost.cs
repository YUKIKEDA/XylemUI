using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the dialog that asks for a value and of the about dialog (row B7's fifth implementation, design §13.1, "The dialog and
// flyout group", "What to measure" 7): PromptAsync and an about dialog over 1,000 buttons of text, in a window of 800 x 600 with text
// by DirectWrite and no GPU, with the dialog presenter of no look (a title, a box that scrolls, and the buttons in a column).
//
// 1. open_*: the frame that opens the prompt, timed in three parts as the dialog scene does: the call of PromptAsync (which makes the
//    dialog's scope and popup), the layout pass, and the rest of the frame; open_round_bytes is the bytes of the call, its frame, Esc,
//    and the frame that closes it.
// 2. steady_* and tab_*: a frame with the prompt open and nothing changed, and a frame of Tab inside it (the focus moves among the
//    field, "OK", and "Cancel"): the median microseconds, the bytes per frame of 1,000, and the window's builds; the Tab frames
//    apart by where the focus goes (tab_through_field_*, into or out of the field, and tab_between_buttons_*), each in all and in
//    three stages, with the popup list's builds per frame; and all the Tab frames in three stages as the dialog scene times its own (tab_input_*, tab_layout_*, tab_draw_stage_*,
//    with tab_list_builds_per_frame).
// 3. type_* and type_validated_*: "c" typed at the end of the field's "ab", timed in three parts (the delivery, the layout pass, the
//    rest of the frame), each followed by an untimed Backspace and its frame; the median of 400 after 20, and the bytes of 1,000 such
//    typings. In type_ the prompt has no rule; in type_validated_ its rule ("Short" below 3 characters, a string the program holds)
//    found the error at Enter, so it runs again at each change: "c" makes the text valid and takes the error away, and the Backspace
//    brings it back. The rule's calls and the text it saw are checked after each typing; the typed text is checked at the end by
//    the text the prompt ends with.
// 4. prompt_*_bytes and confirm_*_bytes: the bytes of one PromptAsync call and of its whole round (the call, the frame that opens,
//    Esc, the frame that closes, the task done with null), beside the same of ConfirmAsync with the same title and message, each the
//    last of 100 rounds.
// 5. about_*: the frame that opens an about dialog of a version, a small print, a web site, and two licenses, by its signal, timed
//    as 1; about_round_bytes is the bytes of the open, Esc, and the frame that closes it, the last of the samples.
internal static class PromptCost
{
    private const int Samples = 31;
    private const int TypeSamples = 400;
    private const int Warm = 20;
    private const int Frames = 1_000;
    private const int Rounds = 100;
    private const string ShortError = "Short";
    private const string Title = "Rename the item";
    private const string Message = "New name:";

    public static int Run()
    {
        UiThread.Initialize();

        using var report = new Report("prompt");
        report.Number("buttons", 1_000);
        using var scene = new PromptScene();

        var change = new double[Samples];
        var layout = new double[Samples];
        var draw = new double[Samples];
        long roundBytes = 0;
        for (int i = -3; i < Samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            (double c, double l, double d) = scene.TimeOpen(validated: false);
            scene.Cancel();
            if (i >= 0)
            {
                (change[i], layout[i], draw[i]) = (c, l, d);
                roundBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }

        report.Number("open_change_us_p50", Median(change));
        report.Number("open_layout_us_p50", Median(layout));
        report.Number("open_draw_stage_us_p50", Median(draw));
        report.Number("open_round_bytes", roundBytes);

        scene.Open(validated: false);
        (double steadyUs, long steadyBytes, int steadyBuilds) = scene.TimeFrames(static () => { }, moves: false);
        report.Number("steady_frame_us_p50", steadyUs);
        report.Number("steady_bytes_per_frame", (double)steadyBytes / Frames);
        report.Number("steady_window_builds", steadyBuilds);
        (double tabUs, long tabBytes, int tabBuilds) = scene.TimeFrames(scene.Tab, moves: true);
        report.Number("tab_frame_us_p50", tabUs);
        report.Number("tab_bytes_per_frame", (double)tabBytes / Frames);
        report.Number("tab_window_builds", tabBuilds);
        (TabGroup throughField, TabGroup betweenButtons) = scene.TimeTabsApart();
        throughField.Report(report, "tab_through_field_");
        betweenButtons.Report(report, "tab_between_buttons_");
        (double tabInput, double tabLayout, double tabDraw, double tabListBuilds) = scene.TimeTabStages();
        report.Number("tab_input_us_p50", tabInput);
        report.Number("tab_layout_us_p50", tabLayout);
        report.Number("tab_draw_stage_us_p50", tabDraw);
        report.Number("tab_list_builds_per_frame", tabListBuilds);
        scene.Cancel();

        foreach (bool validated in (ReadOnlySpan<bool>)[false, true])
        {
            string prefix = validated ? "type_validated_" : "type_";
            (List<double> input, List<double> laidOut, List<double> rest, long bytes) = scene.TimeTyping(validated);
            report.Number(prefix + "input_us_p50", Median(input));
            report.Number(prefix + "layout_us_p50", Median(laidOut));
            report.Number(prefix + "draw_stage_us_p50", Median(rest));
            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
        }

        (long promptCall, long promptRound, long confirmCall, long confirmRound) = scene.TimeRounds();
        report.Number("prompt_call_bytes", promptCall);
        report.Number("prompt_round_bytes", promptRound);
        report.Number("confirm_call_bytes", confirmCall);
        report.Number("confirm_round_bytes", confirmRound);

        long aboutBytes = 0;
        for (int i = -3; i < Samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            (double c, double l, double d) = scene.TimeAbout();
            scene.CloseAbout();
            if (i >= 0)
            {
                (change[i], layout[i], draw[i]) = (c, l, d);
                aboutBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }

        report.Number("about_change_us_p50", Median(change));
        report.Number("about_layout_us_p50", Median(layout));
        report.Number("about_draw_stage_us_p50", Median(draw));
        report.Number("about_round_bytes", aboutBytes);
        return 0;
    }

    // Rounds of one form for a trace that counts their objects (design §13.1, "What to measure" 7): "prompt", PromptAsync called,
    // opened, cancelled by Esc, and closed; "confirm", the same with ConfirmAsync; "about", the about dialog opened by its signal and
    // closed by Esc. The count of a round is the difference of the objects of two runs over the difference of their rounds.
    public static int Count(string form, int rounds)
    {
        if (form is not ("prompt" or "confirm" or "about"))
        {
            throw new ArgumentException("The form is prompt, confirm, or about.", nameof(form));
        }

        UiThread.Initialize();
        using var scene = new PromptScene();
        for (int round = 0; round < rounds; round++)
        {
            switch (form)
            {
                case "prompt":
                    scene.PromptCall(validated: false);
                    scene.EndPrompt();
                    break;
                case "confirm":
                    scene.ConfirmCall();
                    scene.EndConfirm();
                    break;
                default:
                    _ = scene.TimeAbout();
                    scene.CloseAbout();
                    break;
            }
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    // 1,000 buttons, a host of the awaited dialogs, and an about dialog opened by a signal.
    private sealed class PromptScene : IDisposable
    {
        private static readonly LicenseEntry[] Licenses =
        [
            new("Package A", "Permission is hereby granted, free of charge, to any person obtaining a copy of this software."),
            new("Package B", "Licensed under the Apache License, Version 2.0."),
        ];

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly Signal<bool> _about = Signal.Create(false);
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly PromptOptions _plain = new() { InitialText = "ab" };
        private readonly PromptOptions _validated;
        private readonly InputClock _clock = new();
        private DialogHost? _host;
        private Task<string?>? _prompt;
        private Task<bool>? _confirm;
        private int _ruleCalls;
        private string? _ruleSaw;

        public PromptScene()
        {
            _validated = _plain with { Validate = Rule };
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _clock);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var info = new AboutInfo("Xylem Notes")
            {
                Version = "1.2.3",
                Legalese = "Copyright 2026 The Xylem Notes authors.",
                Website = new Uri("https://example.com/notes"),
                Licenses = Licenses,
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

                    // The window's locale and launcher, as a window gives them at its root: the strings and the web site's link
                    // come from them.
                    Element Window()
                    {
                        _host = Dialogs.Use();
                        return Column(AboutDialog(_about, info), Column(buttons));
                    }

                    _tree.AppendChild(
                        root,
                        Launcher.Current.Provide(new NoLauncher(), () => Localization.Provide(Signal.Create(CldrLocales.En), Window)).Node
                    );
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

        public void PromptCall(bool validated) => _prompt = _host!.PromptAsync(Title, Message, validated ? _validated : _plain);

        // The prompt opened, with its frame; the focus on its field.
        public void Open(bool validated)
        {
            PromptCall(validated);
            _frames.RunFrame();
            CheckFocusInField();
        }

        // Esc and the frame that closes the prompt, which ends its task with null.
        public void Cancel()
        {
            Press(Key.Escape, PhysicalKey.Escape);
            _frames.RunFrame();
            if (
                _prompt is not { IsCompletedSuccessfully: true, Result: null }
                || _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is not null
            )
            {
                throw new InvalidOperationException("Esc did not end the prompt with null.");
            }
        }

        public void EndPrompt()
        {
            _frames.RunFrame();
            Cancel();
        }

        // The microseconds of the call, of the layout pass after it, and of the rest of the frame.
        public (double Change, double Layout, double Draw) TimeOpen(bool validated)
        {
            long start = Stopwatch.GetTimestamp();
            PromptCall(validated);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            CheckFocusInField();
            return (Us(start, changed), Us(changed, laidOut), Us(laidOut, drawn));
        }

        // The median microseconds of a frame of an input over the samples, and the bytes and the window's builds of 1,000 such
        // frames after a warm-up.
        public (double Us, long Bytes, int Builds) TimeFrames(Action input, bool moves)
        {
            for (int i = 0; i < 99; i++)
            {
                Frame(input);
            }

            // An input that moves the focus moves it inside the prompt; one that did not would time nothing.
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            Frame(input);
            if (
                _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is null
                || (moves && _tree.MainWindow.Focus.Focused == focused)
            )
            {
                throw new InvalidOperationException("The focus is not inside the prompt.");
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

        public void Tab() => Press(Key.Tab, PhysicalKey.Tab);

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

        // Tab frames apart by where the focus goes, into or out of the field and between the two buttons, each timed in the three
        // stages of TimeTabStages, with the popup list's builds; a Tab that leaves the focus where it was would time nothing.
        public (TabGroup ThroughField, TabGroup BetweenButtons) TimeTabsApart()
        {
            var throughField = new TabGroup(Samples * 2);
            var betweenButtons = new TabGroup(Samples);
            while (throughField.Count < Samples * 2 || betweenButtons.Count < Samples)
            {
                NodeHandle from = _tree.MainWindow.Focus.Focused;
                int builds = _frames.Builds;
                long start = Stopwatch.GetTimestamp();
                Tab();
                long delivered = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long end = Stopwatch.GetTimestamp();
                NodeHandle to = _tree.MainWindow.Focus.Focused;
                if (to == from || _tree.MainWindow.Popups.PopupContaining(to) is null)
                {
                    throw new InvalidOperationException("Tab did not move the focus inside the prompt.");
                }

                bool field = _tree.AccessibilityInfoOf(from)?.Role == SemanticsRole.Edit || _tree.AccessibilityInfoOf(to)?.Role == SemanticsRole.Edit;
                (field ? throughField : betweenButtons).Add(Us(start, delivered), Us(delivered, laidOut), Us(laidOut, end), _frames.Builds - builds);
            }

            return (throughField, betweenButtons);
        }

        // "c" typed at the end of "ab" in three timed stages, and an untimed Backspace with its frame after it; with a rule, Enter
        // first, which finds the error. Then "c" and Enter, which must end the prompt with "abc": a typing or a Backspace that did
        // nothing would leave another text.
        public (List<double> Input, List<double> Layout, List<double> Draw, long Bytes) TimeTyping(bool validated)
        {
            Open(validated);
            Press(Key.End, PhysicalKey.End);
            _frames.RunFrame();
            if (validated)
            {
                Press(Key.Enter, PhysicalKey.Enter);
                _frames.RunFrame();
                CheckFocusInField();
                if (_prompt!.IsCompleted || (_ruleCalls, _ruleSaw) != (1, "ab"))
                {
                    throw new InvalidOperationException("Enter did not find the error of the short text.");
                }
            }

            var input = new List<double>(TypeSamples);
            var layout = new List<double>(TypeSamples);
            var rest = new List<double>(TypeSamples);
            long bytes = 0;
            for (int i = 0; i < Warm + TypeSamples + Frames; i++)
            {
                int calls = _ruleCalls;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                Type("c");
                long delivered = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long end = Stopwatch.GetTimestamp();
                long typed = GC.GetAllocatedBytesForCurrentThread() - before;
                if (validated && (_ruleCalls, _ruleSaw) != (calls + 1, "abc"))
                {
                    throw new InvalidOperationException($"The rule ran {_ruleCalls - calls} times and saw \"{_ruleSaw}\" after \"c\".");
                }

                Press(Key.Back, PhysicalKey.None);
                _frames.RunFrame();
                if (validated && (_ruleCalls, _ruleSaw) != (calls + 2, "ab"))
                {
                    throw new InvalidOperationException($"The rule saw \"{_ruleSaw}\" after the Backspace.");
                }

                if (i >= Warm + TypeSamples)
                {
                    bytes += typed;
                }
                else if (i >= Warm)
                {
                    input.Add(Us(start, delivered));
                    layout.Add(Us(delivered, laidOut));
                    rest.Add(Us(laidOut, end));
                }
            }

            Type("c");
            Press(Key.Enter, PhysicalKey.Enter);
            _frames.RunFrame();
            if (_prompt is not { IsCompletedSuccessfully: true, Result: "abc" })
            {
                throw new InvalidOperationException($"The prompt ended with \"{_prompt?.Result}\", not \"abc\".");
            }

            _ruleCalls = 0;
            _ruleSaw = null;
            return (input, layout, rest, bytes);
        }

        public void ConfirmCall() => _confirm = _host!.ConfirmAsync(Title, Message);

        public void EndConfirm()
        {
            _frames.RunFrame();
            Press(Key.Escape, PhysicalKey.Escape);
            _frames.RunFrame();
            if (_confirm is not { IsCompletedSuccessfully: true, Result: false })
            {
                throw new InvalidOperationException("Esc did not end the confirm dialog with false.");
            }
        }

        // The bytes of one PromptAsync call and of its round, and of one ConfirmAsync call and of its round, each the last of 100.
        public (long PromptCall, long PromptRound, long ConfirmCall, long ConfirmRound) TimeRounds()
        {
            (long, long, long, long) last = default;
            for (int round = 0; round < Rounds; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                PromptCall(validated: false);
                long called = GC.GetAllocatedBytesForCurrentThread();
                EndPrompt();
                long done = GC.GetAllocatedBytesForCurrentThread();
                (last.Item1, last.Item2) = (called - before, done - before);

                before = GC.GetAllocatedBytesForCurrentThread();
                ConfirmCall();
                called = GC.GetAllocatedBytesForCurrentThread();
                EndConfirm();
                done = GC.GetAllocatedBytesForCurrentThread();
                (last.Item3, last.Item4) = (called - before, done - before);
            }

            return last;
        }

        // The microseconds of the signal set that opens the about dialog, of the layout pass, and of the rest of the frame; the focus
        // then on its default button, "Close".
        public (double Change, double Layout, double Draw) TimeAbout()
        {
            long start = Stopwatch.GetTimestamp();
            _about.Set(true);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            if (_tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is null)
            {
                throw new InvalidOperationException("The about dialog did not take the focus.");
            }

            return (Us(start, changed), Us(changed, laidOut), Us(laidOut, drawn));
        }

        // Esc, which presses "Close", and the frame that closes the about dialog.
        public void CloseAbout()
        {
            Press(Key.Escape, PhysicalKey.Escape);
            _frames.RunFrame();
            if (_about.Peek() || _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is not null)
            {
                throw new InvalidOperationException("Esc did not close the about dialog.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static double Us(long start, long end) => Stopwatch.GetElapsedTime(start, end).TotalMicroseconds;

        private string? Rule(string text)
        {
            _ruleCalls++;
            _ruleSaw = text;
            return text.Length < 3 ? ShortError : null;
        }

        private void CheckFocusInField()
        {
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            if (_tree.MainWindow.Popups.PopupContaining(focused) is null || _tree.AccessibilityInfoOf(focused)?.Role != SemanticsRole.Edit)
            {
                throw new InvalidOperationException("The focus is not on the prompt's field.");
            }
        }

        private void Type(string text) => _ = _input.Handle(new TextInput(text, Next()));

        private void Press(Key key, PhysicalKey physical)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, physical, default, KeyModifiers.None, false, Next()));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, physical, default, KeyModifiers.None, false, Next()));
        }

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _clock.Next();

        private void Frame(Action input)
        {
            input();
            _frames.RunFrame();
        }
    }

    // The Tab frames of one group: each frame's microseconds in all and by stage, and the popup list's builds.
    private sealed class TabGroup(int capacity)
    {
        private readonly List<double> _frame = new(capacity);
        private readonly List<double> _input = new(capacity);
        private readonly List<double> _layout = new(capacity);
        private readonly List<double> _draw = new(capacity);
        private int _builds;

        public int Count => _frame.Count;

        public void Add(double input, double layout, double draw, int builds)
        {
            _frame.Add(input + layout + draw);
            _input.Add(input);
            _layout.Add(layout);
            _draw.Add(draw);
            _builds += builds;
        }

        public void Report(Report report, string prefix)
        {
            report.Number(prefix + "us_p50", Median(_frame));
            report.Number(prefix + "input_us_p50", Median(_input));
            report.Number(prefix + "layout_us_p50", Median(_layout));
            report.Number(prefix + "draw_stage_us_p50", Median(_draw));
            report.Number(prefix + "list_builds_per_frame", (double)_builds / _frame.Count);
        }
    }

    private sealed class NoLauncher : ILauncher
    {
        public Task<bool> LaunchUriAsync(Uri uri) => Task.FromResult(false);

        public Task<bool> LaunchFileAsync(string path) => Task.FromResult(false);

        public Task<bool> RevealPathAsync(string path) => Task.FromResult(false);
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
