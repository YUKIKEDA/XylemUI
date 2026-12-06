using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// What a headless app does with what goes wrong (design §12.2, §12.4): options out of range, a root function that throws or returns
// a node it may not, and work on the UI queue that throws.
public sealed class HeadlessAppErrorTests
{
    /// <summary>
    /// Options out of range throw before an app is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Start an app with a width of 0, a height of infinity, a scale of 0, a frame interval of 0, at most 0 iterations, the title
    ///   bar 7, and the backdrop 7, one at a time.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartAsync_OptionsOutOfRange_Throw()
    {
        HeadlessOptions[] bad =
        [
            new() { Width = 0 },
            new() { Height = float.PositiveInfinity },
            new() { Scale = 0 },
            new() { FrameInterval = TimeSpan.Zero },
            new() { MaxIterations = 0 },
            new() { TitleBar = (TitleBarKind)7 },
            new() { Backdrop = (WindowBackdrop)7 },
        ];
        foreach (HeadlessOptions options in bad)
        {
            _ = await Assert.ThrowsAsync<ArgumentException>(() => HeadlessApp.StartAsync(() => Box(), options));
        }
    }

    /// <summary>
    /// A root function that returns no node or a node with a parent, or that throws, is reported with the source Build, and the
    /// window shows the error node, which leaves no scope behind.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="ErrorReporting.DebugMode"/> false.
    ///
    /// Steps:
    /// - Start an app whose root function returns the default element; one that returns a box inside a column; one that throws.
    ///   Take the reports of each, check it for leaks, and dispose it.
    ///
    /// Expected:
    /// - Each start succeeds with one report of the source Build: <see cref="InvalidOperationException"/> for the first two, and
    ///   the root function's own exception for the third; no scope leaks.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartAsync_TheRootFunctionFails_ReportsItAndShowsTheErrorNode()
    {
        bool? debug = ErrorReporting.DebugMode;
        ErrorReporting.DebugMode = false;
        try
        {
            var thrown = new FormatException("the root function's");
            Func<Element>[] roots =
            [
                () => default,
                () =>
                {
                    Element inner = Box();
                    _ = Column(inner);
                    return inner;
                },
                () => throw thrown,
            ];
            var reports = new List<ErrorReport>();
            foreach (Func<Element> root in roots)
            {
                await using HeadlessApp app = await HeadlessApp.StartAsync(root);
                reports.Add(Assert.Single(app.TakeExceptions()));
                app.AssertNoLeakedScopes();
            }

            Assert.All(reports, report => Assert.Equal(ExceptionSource.Build, report.Source));
            Assert.IsType<InvalidOperationException>(reports[0].Exception);
            Assert.IsType<InvalidOperationException>(reports[1].Exception);
            Assert.Same(thrown, reports[2].Exception);
        }
        finally
        {
            ErrorReporting.DebugMode = debug;
        }
    }

    /// <summary>
    /// Work on the UI queue that throws is reported with the source Dispatch, and the pump goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box, settled.
    ///
    /// Steps:
    /// - Post one callback that throws; pump; take the reports. Post two that throw; pump; take the reports.
    ///
    /// Expected:
    /// - No pump throws; the first take holds the first callback's exception, the second the other two in order, each with the
    ///   source Dispatch.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PumpAndSettle_QueuedWorkThrows_ReportsItsExceptions()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        SynchronizationContext context = SynchronizationContext.Current!;
        var one = new FormatException("one");
        context.Post(_ => throw one, null);
        _ = app.PumpAndSettle();
        ErrorReport first = Assert.Single(app.TakeExceptions());
        Assert.Same(one, first.Exception);
        Assert.Equal(ExceptionSource.Dispatch, first.Source);

        context.Post(_ => throw new FormatException("two"), null);
        context.Post(_ => throw new FormatException("three"), null);
        _ = app.PumpAndSettle();
        IReadOnlyList<ErrorReport> both = app.TakeExceptions();
        Assert.Equal(["two", "three"], both.Select(report => report.Exception.Message));
        Assert.All(both, report => Assert.Equal(ExceptionSource.Dispatch, report.Source));
    }

    /// <summary>
    /// A report the test did not take fails the app's disposal, after the app freed what it held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of a box, settled.
    ///
    /// Steps:
    /// - Post a callback that throws; pump; dispose the app without taking the report. Take the reports after.
    ///
    /// Expected:
    /// - The disposal throws <see cref="AggregateException"/> that holds the callback's exception and names the source; no report
    ///   is left after it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisposeAsync_ReportNotTaken_Throws()
    {
        HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        var thrown = new FormatException("not taken");
        SynchronizationContext.Current!.Post(_ => throw thrown, null);
        _ = app.PumpAndSettle();

        AggregateException failed = await Assert.ThrowsAsync<AggregateException>(() => app.DisposeAsync().AsTask());

        Assert.Same(thrown, Assert.Single(failed.InnerExceptions));
        Assert.Contains("Dispatch", failed.Message, StringComparison.Ordinal);
        Assert.Empty(HeadlessSession.TakeExceptions());
    }
}

// Work that no test awaits throws between two bodies, on the session's own loop; the next body that HeadlessSession.Run hands over
// ends with its report. No other test may run beside these, or its body would end with the report.
[CollectionDefinition(nameof(UnobservedWorkTests), DisableParallelization = true)]
[Collection(nameof(UnobservedWorkTests))]
public sealed class UnobservedWorkTests
{
    /// <summary>
    /// A report of work that ran between two bodies is there for the next body to take.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread with nothing on its queue.
    ///
    /// Steps:
    /// - In one body, post a callback that throws, and end. In the next body, take the reports.
    ///
    /// Expected:
    /// - Both bodies end without an exception; the second takes one report of the source Dispatch with the callback's exception.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task UnobservedWork_IsReportedToTheNextBody()
    {
        var thrown = new FormatException("no one awaited it");
        await HeadlessSession.Run(() => SynchronizationContext.Current!.Post(_ => throw thrown, null));
        ErrorReport report = default;
        await HeadlessSession.Run(() => report = Assert.Single(HeadlessSession.TakeExceptions()));

        Assert.Same(thrown, report.Exception);
        Assert.Equal(ExceptionSource.Dispatch, report.Source);
    }

    /// <summary>
    /// A body that ends with a report it did not take fails, and the report does not reach the next body.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread with nothing on its queue.
    ///
    /// Steps:
    /// - In one body, post a callback that throws, and end. Run an empty body; then another that takes the reports.
    ///
    /// Expected:
    /// - The empty body fails with <see cref="AggregateException"/> that holds the callback's exception; the last body takes none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Run_ReportNotTaken_FailsTheBody()
    {
        var thrown = new FormatException("no one took it");
        await HeadlessSession.Run(() => SynchronizationContext.Current!.Post(_ => throw thrown, null));

        AggregateException failed = await Assert.ThrowsAsync<AggregateException>(() => HeadlessSession.Run(() => { }));

        Assert.Same(thrown, Assert.Single(failed.InnerExceptions));
        IReadOnlyList<ErrorReport> left = [];
        await HeadlessSession.Run(() => left = HeadlessSession.TakeExceptions());
        Assert.Empty(left);
    }
}
