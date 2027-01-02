using System.Diagnostics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The one place the exceptions go that the framework catches and goes on from (row ER1, design §2.2.2, "未処理の例外の行き先"): one
// report from each source, with its owner; the same exception once; the default handler's text; and the check at a test's end.
public sealed class ErrorReportingTests
{
    /// <summary>
    /// The handler cannot be set to null.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The session's handler.
    ///
    /// Steps:
    /// - Set the handler to null.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/>; the handler is the one before.
    /// </remarks>
    [UiFact]
    public void Handler_Null_Throws()
    {
        Action<ErrorReport> before = ErrorReporting.Handler;

        _ = Assert.Throws<ArgumentNullException>(() => ErrorReporting.Handler = null!);

        Assert.Same(before, ErrorReporting.Handler);
    }

    /// <summary>
    /// An effect that throws, and an effect that reads a computed value that throws, are each reported once with the source Effect
    /// and the effect's name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a scope, effect "Direct" throws when a signal is 1; effect "ThroughComputed" reads a computed value that throws when the
    ///   signal is 1.
    ///
    /// Steps:
    /// - Set the signal to 1; take the reports.
    ///
    /// Expected:
    /// - Two reports of the source Effect, owned by "Direct" and "ThroughComputed", with their exceptions.
    /// </remarks>
    [UiFact]
    public void Effect_Throws_IsReportedWithItsName()
    {
        Signal<int> source = Signal.Create(0);
        var direct = new FormatException("direct");
        var computed = new ArgumentException("computed");
        Computed<int> value = Computed.Create(() => source.Get() == 1 ? throw computed : source.Get());
        ScopeHandle scope = Scope.Create(() =>
        {
            _ = Effect.Create(
                () =>
                {
                    if (source.Get() == 1)
                    {
                        throw direct;
                    }
                },
                "Direct"
            );
            _ = Effect.Create(() => _ = value.Get(), "ThroughComputed");
        });

        source.Set(1);
        IReadOnlyList<ErrorReport> reports = HeadlessSession.TakeExceptions();
        Scope.Dispose(scope);

        Assert.Equal(
            [new ErrorReport(direct, ExceptionSource.Effect, "Direct"), new ErrorReport(computed, ExceptionSource.Effect, "ThroughComputed")],
            reports
        );
    }

    /// <summary>
    /// An effect that keeps throwing the same type is reported once; a run that does not throw clears the record, and another type
    /// is reported again (design §2.2.2, question 8).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An effect that reads a signal and throws <see cref="FormatException"/> for 1 and 2, nothing for 3, and
    ///   <see cref="ArgumentException"/> for 4.
    ///
    /// Steps:
    /// - Set the signal to 1, 2, 3, 1, 4, taking the reports after each.
    ///
    /// Expected:
    /// - 1 is reported; 2 is not, and the count of reports left out grows by one; 3 reports nothing; 1 again is reported; 4 is
    ///   reported.
    /// </remarks>
    [UiFact]
    public void Effect_SameExceptionAgain_IsReportedOnce()
    {
        Signal<int> source = Signal.Create(0);
        using Effect effect = Effect.Create(() =>
        {
            switch (source.Get())
            {
                case 1:
                case 2:
                    throw new FormatException("format");
                case 4:
                    throw new ArgumentException("argument");
            }
        });
        int suppressed = ErrorReporting.SuppressedCount;

        source.Set(1);
        Assert.Single(HeadlessSession.TakeExceptions());
        source.Set(2);
        Assert.Empty(HeadlessSession.TakeExceptions());
        Assert.Equal(suppressed + 1, ErrorReporting.SuppressedCount);
        source.Set(3);
        Assert.Empty(HeadlessSession.TakeExceptions());
        source.Set(1);
        Assert.IsType<FormatException>(Assert.Single(HeadlessSession.TakeExceptions()).Exception);
        source.Set(4);
        Assert.IsType<ArgumentException>(Assert.Single(HeadlessSession.TakeExceptions()).Exception);
    }

    /// <summary>
    /// A cleanup that throws before its effect runs again is reported with the source Cleanup and the effect's name; a flush that
    /// does not stabilize is reported with the source Stabilization.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Effect "Cleans" reads signal A and adds a cleanup that throws while a flag is set. Effect "Loops" reads signal B and, while a flag is set, sets B
    ///   to the next value.
    ///
    /// Steps:
    /// - Set A; take the reports. Set the flag and B; take the reports.
    ///
    /// Expected:
    /// - The first: one report of the source Cleanup, owned by "Cleans", whose exception holds the cleanup's. The second: one
    ///   report of the source Stabilization with <see cref="ReactiveStabilizationException"/>.
    /// </remarks>
    [UiFact]
    public void CleanupAndStabilization_AreReportedWithTheirSources()
    {
        Signal<int> a = Signal.Create(0);
        Signal<int> b = Signal.Create(0);
        var thrown = new FormatException("cleanup");
        bool throwing = true;
        bool looping = false;
        using Effect cleans = Effect.Create(
            () =>
            {
                _ = a.Get();
                Scope.OnCleanup(() =>
                {
                    if (throwing)
                    {
                        throw thrown;
                    }
                });
            },
            "Cleans"
        );
        using Effect loops = Effect.Create(
            () =>
            {
                int value = b.Get();
                if (looping)
                {
                    b.Set(value + 1);
                }
            },
            "Loops"
        );

        a.Set(1);
        ErrorReport cleanup = Assert.Single(HeadlessSession.TakeExceptions());
        throwing = false;
        looping = true;
        b.Set(1);
        ErrorReport stabilization = Assert.Single(HeadlessSession.TakeExceptions());
        looping = false;
        ReactiveRuntime.Batch(() => { });

        Assert.Equal(ExceptionSource.Cleanup, cleanup.Source);
        Assert.Equal("Cleans", cleanup.Owner);
        Assert.Same(thrown, Assert.Single(Assert.IsType<AggregateException>(cleanup.Exception).InnerExceptions));
        Assert.Equal(new ErrorReport(stabilization.Exception, ExceptionSource.Stabilization, null), stabilization);
        Assert.IsType<ReactiveStabilizationException>(stabilization.Exception);
        _ = HeadlessSession.TakeExceptions();
    }

    /// <summary>
    /// A measure function, a draw function, and a click handler that throw are reported with the sources Layout, Paint, and Input;
    /// the click's report carries the name of the scope its handler was added in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a column that holds a box whose draw function throws while a flag is set, and a box 40 x 20 whose click handler,
    ///   added in scope "Clicks", throws.
    ///
    /// Steps:
    /// - Start the app; take the reports. Put a leaf whose measure function throws in the column; pump one frame; take the reports.
    ///   Click the box; take the reports. Clear the flag, mark the leaf, and settle.
    ///
    /// Expected:
    /// - One report of each, in that order: Paint with no owner, Layout with no owner, and Input owned by "Clicks".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LayoutPaintAndInput_AreReportedWithTheirSources()
    {
        bool failing = true;
        Element column = default;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element drawn = Box()
                .Width(10)
                .Height(10)
                .Draw(
                    (_, _) =>
                    {
                        if (failing)
                        {
                            throw new FormatException("draw");
                        }
                    }
                );
            _ = Scope.Create(() => button = Box().Width(40).Height(20).OnClick(() => throw new ArgumentException("click")), "Clicks");
            return column = Column(drawn, button);
        });
        ErrorReport paint = Assert.Single(app.TakeExceptions());

        Handle<UiNode> leaf = app.Tree.CreateNode(app.Core.UiWindow, new LayoutStyle(), (_, _) =>
            failing ? throw new InvalidOperationException("measure") : MeasureResult.Of(10, 10)
        );
        app.Tree.AppendChild(column.Node, leaf);
        app.Pump(TimeSpan.FromMilliseconds(16));
        ErrorReport layout = Assert.Single(app.TakeExceptions());

        app.Pointer.Click(button);
        ErrorReport input = Assert.Single(app.TakeExceptions());

        failing = false;
        Invalidation.Invalidate(app.Tree, leaf, ChangeKind.Size);
        _ = app.PumpAndSettle();

        Assert.Equal((ExceptionSource.Paint, null), (paint.Source, paint.Owner));
        Assert.IsType<FormatException>(paint.Exception);
        Assert.Equal((ExceptionSource.Layout, null), (layout.Source, layout.Owner));
        Assert.IsType<InvalidOperationException>(layout.Exception);
        Assert.Equal((ExceptionSource.Input, "Clicks"), (input.Source, input.Owner));
        Assert.IsType<ArgumentException>(input.Exception);
    }

    /// <summary>
    /// A draw function that ends its scope twice ends only its own: the second Dispose throws, as Avalonia's PushedState does, and
    /// is reported as the function's exception; the group of the parent stays open for the parent, and the frame is drawn (Issue
    /// #1172).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a column at opacity 0.5 that holds a box 10 x 10 whose draw function counts its calls, pushes a clip, and
    ///   disposes its scope twice.
    ///
    /// Steps:
    /// - Start the app; take the reports; mark the box and pump a frame.
    ///
    /// Expected:
    /// - One report, of the source Paint, an <see cref="InvalidOperationException"/>; the second frame runs and calls the
    ///   function again, whose repeated exception is not reported again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DrawFunction_ThatEndsItsScopeTwice_EndsOnlyItsOwn()
    {
        Element drawn = default;
        int draws = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            drawn = Box()
                .Width(10)
                .Height(10)
                .Draw(
                    (context, box) =>
                    {
                        draws++;
                        DrawingScope scope = context.PushClip(box.X, box.Y, box.Width, box.Height, default);
                        scope.Dispose();
                        scope.Dispose();
                    }
                );
            return Column(drawn).Opacity(0.5f);
        });
        ErrorReport first = Assert.Single(app.TakeExceptions());

        Invalidation.Invalidate(app.Tree, drawn.Node, ChangeKind.Color);
        app.Pump(TimeSpan.FromMilliseconds(16));

        Assert.Equal(ExceptionSource.Paint, first.Source);
        Assert.IsType<InvalidOperationException>(first.Exception);
        Assert.Empty(app.TakeExceptions());
        Assert.Equal(2, draws);
    }

    /// <summary>
    /// A scope ended again after a later push at the same depth does not end the later one: each push is told apart, so the second
    /// Dispose of the first scope throws, as one ended twice does, and the frame ends the later scope (Issue #1172, PR #1731's
    /// review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a column at opacity 0.5 that holds a box 10 x 10 whose draw function pushes a clip, disposes its scope, pushes a
    ///   second clip, disposes the first scope again, and records whether that Dispose threw.
    ///
    /// Steps:
    /// - Start the app; take the reports.
    ///
    /// Expected:
    /// - The second Dispose of the first scope threw; one report, of the source Paint, an <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DrawFunction_ThatEndsAScopeAgainAfterAnotherPush_DoesNotEndTheOther()
    {
        bool threw = false;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    Box()
                        .Width(10)
                        .Height(10)
                        .Draw(
                            (context, box) =>
                            {
                                DrawingScope first = context.PushClip(box.X, box.Y, box.Width, box.Height, default);
                                first.Dispose();
                                DrawingScope second = context.PushClip(box.X, box.Y, box.Width, box.Height, default);
                                try
                                {
                                    first.Dispose();
                                }
                                catch (InvalidOperationException)
                                {
                                    threw = true;
                                    throw;
                                }
                            }
                        )
                )
                .Opacity(0.5f)
        );

        ErrorReport report = Assert.Single(app.TakeExceptions());

        Assert.True(threw);
        Assert.Equal(ExceptionSource.Paint, report.Source);
        Assert.IsType<InvalidOperationException>(report.Exception);
    }

    /// <summary>
    /// A node's handler that keeps throwing is reported once, while the node's other handlers, of the same kind and of another,
    /// run without throwing between its throws: each handler is a place of its own (design §2.2.2, question 8; PR #1078's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box 40 x 20 with three handlers: a press handler that throws, a second press handler that counts, and a move
    ///   handler that counts.
    ///
    /// Steps:
    /// - Click the box three times (each click moves the pointer, presses, and releases); read the suppressed count before and
    ///   after.
    ///
    /// Expected:
    /// - One report, of the source Input with the throwing handler's exception; the other two left out; the second press handler
    ///   ran three times, and the move handler ran at least once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Input_TwoHandlersOfANode_TheThrowingOneIsReportedOnce()
    {
        int presses = 0;
        int moves = 0;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = Box()
                .Width(40)
                .Height(20)
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => throw new FormatException("press"))
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => presses++)
                .On(PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent _) => moves++)
        );
        int suppressed = ErrorReporting.SuppressedCount;

        app.Pointer.Click(box);
        app.Pointer.Click(box);
        app.Pointer.Click(box);

        ErrorReport report = Assert.Single(app.TakeExceptions());
        Assert.Equal(ExceptionSource.Input, report.Source);
        Assert.IsType<FormatException>(report.Exception);
        Assert.Equal(suppressed + 2, ErrorReporting.SuppressedCount);
        Assert.Equal(3, presses);
        Assert.True(moves > 0);
    }

    /// <summary>
    /// Show's content and fallback, a row of For, and a popup's content that throw are reported with the source Build and the name
    /// of the scope that made them, and each is the error node in its place (design §2.2.2, question 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="ErrorReporting.DebugMode"/> false. In scope "Maker": a Show whose content and fallback throw, a column of For
    ///   over 1 and 2 whose row 2 throws, and a box with a popup whose content throws.
    ///
    /// Steps:
    /// - Start the app; take the reports. Set the Show's condition false; take the reports. Open the popup; take the reports.
    ///   Close it and settle.
    ///
    /// Expected:
    /// - At the start, the content's and the row's reports; then the fallback's; then the popup's: each of the source Build, owned
    ///   by "Maker", with its exception. The Show's node and row 2 are hidden nodes; row 1 is the box it made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Parts_Throw_AreReportedAndShowTheErrorNode()
    {
        bool? debug = ErrorReporting.DebugMode;
        ErrorReporting.DebugMode = false;
        try
        {
            Signal<bool> when = Signal.Create(true);
            Signal<bool> open = Signal.Create(false);
            Element rows = default;
            Element anchor = default;
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                Element shown = default;
                _ = Scope.Create(
                    () =>
                    {
                        shown = Show(when, () => throw new FormatException("content"), () => throw new FormatException("fallback"));
                        rows = Column()
                            .For(
                                Signal.Create<IReadOnlyList<int>>([1, 2]),
                                n => n,
                                item => item.Get() == 2 ? throw new ArgumentException("row") : Box().TestId("row 1")
                            );
                        anchor = Box().Width(20).Height(20).Popup(open, () => throw new InvalidOperationException("popup"));
                    },
                    "Maker"
                );
                return Column(Box(shown).TestId("show"), rows, anchor);
            });
            IReadOnlyList<ErrorReport> start = app.TakeExceptions();
            UiTree tree = app.Tree;
            Assert.True(tree.Nodes.GetRef(tree.Nodes.GetRef(app.Find("show").Node).FirstChild).Layout.Style.Hidden);
            Handle<UiNode> second = tree.Nodes.GetRef(tree.Nodes.GetRef(rows.Node).FirstChild).NextSibling;
            Assert.Equal(app.Find("row 1").Node, tree.Nodes.GetRef(rows.Node).FirstChild);
            Assert.True(tree.Nodes.GetRef(second).Layout.Style.Hidden);

            when.Set(false);
            _ = app.PumpAndSettle();
            ErrorReport fallback = Assert.Single(app.TakeExceptions());
            open.Set(true);
            _ = app.PumpAndSettle();
            ErrorReport popup = Assert.Single(app.TakeExceptions());
            open.Set(false);
            _ = app.PumpAndSettle();

            Assert.Equal(["content", "row"], start.Select(report => report.Exception.Message));
            Assert.Equal("fallback", fallback.Exception.Message);
            Assert.IsType<InvalidOperationException>(popup.Exception);
            Assert.All(start.Append(fallback).Append(popup), report => Assert.Equal((ExceptionSource.Build, "Maker"), (report.Source, report.Owner)));
        }
        finally
        {
            ErrorReporting.DebugMode = debug;
        }
    }

    /// <summary>
    /// A message receiver that throws is reported with the source Message and the name of its scope; work queued on the UI thread
    /// that throws, with the source Dispatch and no owner.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A receiver of Ping that throws, added in scope "Receives"; an app of a box.
    ///
    /// Steps:
    /// - Post a Ping and a callback that throws; settle; take the reports.
    ///
    /// Expected:
    /// - Two reports: Message owned by "Receives", then Dispatch with no owner.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MessageAndDispatch_AreReportedWithTheirSources()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        var received = new FormatException("receiver");
        var queued = new ArgumentException("queued");
        ScopeHandle scope = Scope.Create(() => UiMessage.On<Ping>(_ => throw received), "Receives");
        try
        {
            UiDispatcher.Current.Post(new Ping());
            SynchronizationContext.Current!.Post(_ => throw queued, null);
            _ = app.PumpAndSettle();
        }
        finally
        {
            Scope.Dispose(scope);
        }

        Assert.Equal(
            [new ErrorReport(received, ExceptionSource.Message, "Receives"), new ErrorReport(queued, ExceptionSource.Dispatch, null)],
            app.TakeExceptions()
        );
    }

    /// <summary>
    /// The default handler writes the process's first report in full, and each later one on one line that starts with "Another
    /// exception was reported", to <see cref="Trace"/> (design §2.2.2, question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A trace listener that keeps what it receives; the count of written reports at 0.
    ///
    /// Steps:
    /// - Pass two reports to <see cref="ErrorReporting.DefaultHandler"/>.
    ///
    /// Expected:
    /// - The first text names the source and owner and holds the exception's full text, its stack trace included; the second is
    ///   one line with the source, "no owner", the type, and the message.
    /// </remarks>
    [UiFact]
    public void DefaultHandler_WritesTheFirstInFullAndTheRestOnOneLine()
    {
        var listener = new KeepingListener();
        Trace.Listeners.Add(listener);
        int written = ErrorReporting.WrittenCount;
        ErrorReporting.WrittenCount = 0;
        try
        {
            Exception first = Thrown(new FormatException("first"));
            ErrorReporting.DefaultHandler(new ErrorReport(first, ExceptionSource.Effect, "Owner"));
            ErrorReporting.DefaultHandler(new ErrorReport(new ArgumentException("second"), ExceptionSource.Paint, null));

            Assert.Equal(2, listener.Lines.Count);
            Assert.Contains("An exception was reported: Effect, Owner" + Environment.NewLine + first, listener.Lines[0], StringComparison.Ordinal);
            Assert.Contains("   at ", listener.Lines[0], StringComparison.Ordinal);
            Assert.EndsWith(
                "Another exception was reported: Paint, no owner, System.ArgumentException: second",
                listener.Lines[1],
                StringComparison.Ordinal
            );
            Assert.DoesNotContain('\n', listener.Lines[1]);
        }
        finally
        {
            ErrorReporting.WrittenCount = written;
            Trace.Listeners.Remove(listener);
        }
    }

    /// <summary>
    /// With no platform host, as in a headless test, the default handler writes a report to <see cref="Trace"/> only: there is no
    /// writer of the standard error (design §2.2.2, question E13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app, which makes no platform host; a trace listener that keeps what it receives; the count of written reports
    ///   at 1.
    ///
    /// Steps:
    /// - Read the writer of the standard error, and pass a report to <see cref="ErrorReporting.DefaultHandler"/>.
    ///
    /// Expected:
    /// - The writer is <see langword="null"/>, and the listener received the report's line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DefaultHandler_Headless_WritesToTraceOnly()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        var listener = new KeepingListener();
        Trace.Listeners.Add(listener);
        int written = ErrorReporting.WrittenCount;
        ErrorReporting.WrittenCount = 1;
        try
        {
            Assert.Null(ErrorReporting.StandardError);
            ErrorReporting.DefaultHandler(new ErrorReport(new FormatException("headless"), ExceptionSource.Effect, null));

            Assert.EndsWith(
                "Another exception was reported: Effect, no owner, System.FormatException: headless",
                Assert.Single(listener.Lines),
                StringComparison.Ordinal
            );
        }
        finally
        {
            ErrorReporting.WrittenCount = written;
            Trace.Listeners.Remove(listener);
        }
    }

    private static Exception Thrown(Exception exception)
    {
        try
        {
            throw exception;
        }
        catch (Exception caught)
        {
            return caught;
        }
    }

    private sealed record Ping : UiMessage;

    // Keeps each message that Trace writes.
    private sealed class KeepingListener : TraceListener
    {
        public List<string> Lines { get; } = [];

        public override void Write(string? message) { }

        public override void WriteLine(string? message) { }

        public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message) =>
            Lines.Add(message ?? string.Empty);
    }
}
