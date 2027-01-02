using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The progress dialog (row B6's fifth PR, design §13.1, "The status and notification group", "The progress dialog"), over a
// headless window of 800 × 600 that asks for less motion, so that an indeterminate progress asks for no frame and the window
// settles. The dialog's title is text, which needs HarfBuzz (Windows only until rows P04 and P06), so these tests are here, as
// DialogHostTests are, not in XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class ProgressDialogTests
{
    private static readonly HeadlessOptions LessMotion = new() { ReduceMotion = true };

    /// <summary>
    /// <see cref="DialogHost.ProgressAsync"/> opens at once a modal dialog named by its title and described by its message, with a
    /// progress bar that is indeterminate until the work reports; it shows the last value reported, on the UI thread or another;
    /// the dialog closes when the work ends, and its task then ends as the work's did; a report after the end shows nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; English strings; a work that keeps what reports its progress and waits for a task the
    ///   test ends.
    ///
    /// Steps:
    /// - Start the progress dialog "Copying" with the message "3 files", without settling; read the popups and whether the work has
    ///   started. Settle; read the dialog, its progress bar, and its buttons. Report 0.4 on the UI thread and settle; read the bar.
    ///   Report 0.2 and then 0.7 on another thread, wait for it, read the bar, settle, read the bar. End the work and settle; report
    ///   0.9.
    ///
    /// Expected:
    /// - One popup and the work started before any settling. The dialog: Dialog, Modal, "Copying", described "3 files"; its bar a
    ///   progress bar with no range; one button, "Cancel". Then 0.4; still 0.4 before settling and 0.7 after. The task ended
    ///   successfully, no popup, and the last report throws nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressAsync_OpensAtOnce_ShowsTheReports_AndClosesWhenTheWorkEnds()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            LessMotion
        );
        var finish = new TaskCompletionSource();
        IProgress<double?>? progress = null;
        Task task = host!.ProgressAsync(
            "Copying",
            (reporter, _) =>
            {
                progress = reporter;
                return finish.Task;
            },
            new ProgressDialogOptions { Message = "3 files" }
        );
        (int Popups, bool Started) atOnce = (app.Popups.Count, progress is not null);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        Element bar = Assert.Single(app.FindByRole(SemanticsRole.ProgressBar));
        SemanticsRange? first = app.AccessibilityOf(bar).Range;
        string?[] buttons = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name)];
        progress!.Report(0.4);
        _ = app.PumpAndSettle();
        double? onTheUiThread = app.AccessibilityOf(bar).Range?.Value;
        var reporter = TestThread.Start(() =>
        {
            progress.Report(0.2);
            progress.Report(0.7);
        });
        reporter.Join();
        double? beforeSettling = app.AccessibilityOf(bar).Range?.Value;
        _ = app.PumpAndSettle();
        double? afterSettling = app.AccessibilityOf(bar).Range?.Value;
        finish.SetResult();
        _ = app.PumpAndSettle();
        Exception? late = Record.Exception(() => progress.Report(0.9));

        Assert.Equal((1, true), atOnce);
        Assert.Equal(("Copying", "3 files"), (dialog.Name, dialog.Description));
        Assert.Equal(SemanticsStates.Modal, dialog.States & SemanticsStates.Modal);
        Assert.Null(first);
        Assert.Equal(["Cancel"], buttons);
        Assert.Equal(0.4, onTheUiThread);
        Assert.Equal((0.4, 0.7), (beforeSettling, afterSettling));
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Empty(app.Popups);
        Assert.Null(late);
    }

    /// <summary>
    /// A report on the UI thread to an open progress dialog, and the frame that shows it, allocate nothing (design §13.1, "Progress":
    /// the value is a signal the progress's effect reads).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; a progress dialog whose work keeps what reports its progress and does not end.
    ///
    /// Steps:
    /// - Settle; report 0.25 and 0.75 in turn on the UI thread, settling after each, 200 times to warm up and then 1,000 times
    ///   measured; report 0.5, settle, and read the progress bar's value.
    ///
    /// Expected:
    /// - No allocation in the 1,000; the bar at 0.5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReportOnTheUiThread_AndItsFrame_AllocateNothing()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            LessMotion
        );
        var never = new TaskCompletionSource();
        IProgress<double?>? progress = null;
        _ = host!.ProgressAsync("Copying", (reporter, _) =>
        {
            progress = reporter;
            return never.Task;
        });
        _ = app.PumpAndSettle();
        void Report(int i)
        {
            progress!.Report((i & 1) == 0 ? 0.25 : 0.75);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 200; i++)
        {
            Report(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Report);
        progress!.Report(0.5);
        _ = app.PumpAndSettle();
        Element bar = Assert.Single(app.FindByRole(SemanticsRole.ProgressBar));

        Assert.Equal(0.5, app.AccessibilityOf(bar).Range?.Value);
    }

    /// <summary>
    /// The cancel button cancels the work's token and is disabled, and the dialog stays open, through Esc and a press on the
    /// backdrop too, even with options that let the backdrop close a dialog, and though the focus left the disabled button; it
    /// closes when the work ends, and a work that ends with <see cref="OperationCanceledException"/> ends the task as cancelled. Esc
    /// presses the cancel button as a click does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; two works that wait for the token and then throw what it throws.
    ///
    /// Steps:
    /// - Start the first with the cancel label "Stop" and dialog options that close at a press on the backdrop, and settle. Click
    ///   the backdrop and settle; read the token and the popups. Click "Stop" and settle; read the token, the button, the popups.
    ///   Press Esc and settle; read the popups; click the backdrop and settle; read the popups. Let the work throw and settle.
    ///   Start the second, settle, press Esc, settle; read its token and the popups; let it throw and settle.
    ///
    /// Expected:
    /// - After the backdrop: not cancelled, one popup. After "Stop": cancelled, the button disabled, one popup; after Esc and the
    ///   backdrop, one popup each time. The first task cancelled and no popup. The second: cancelled, one popup; then its task
    ///   cancelled and no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cancel_CancelsTheToken_DisablesTheButton_AndStaysOpenUntilTheWorkEnds()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            LessMotion
        );
        var firstEnd = new TaskCompletionSource();
        CancellationToken firstToken = default;
        Task first = host!.ProgressAsync(
            "Copying",
            async (_, token) =>
            {
                firstToken = token;
                await firstEnd.Task;
                token.ThrowIfCancellationRequested();
            },
            new ProgressDialogOptions
            {
                CancelLabel = "Stop",
                Dialog = new DialogOptions { DismissOnBackdropPress = true },
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Click(5, 5);
        _ = app.PumpAndSettle();
        (bool Cancelled, int Popups) afterBackdrop = (firstToken.IsCancellationRequested, app.Popups.Count);
        Element stop = Assert.Single(app.FindByRole(SemanticsRole.Button, "Stop"));
        app.Pointer.Click(stop, PointerButton.Left);
        _ = app.PumpAndSettle();
        (bool Cancelled, bool Disabled, int Popups) afterStop = (
            firstToken.IsCancellationRequested,
            app.AccessibilityOf(stop).IsDisabled,
            app.Popups.Count
        );
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        int afterEsc = app.Popups.Count;
        app.Pointer.Click(5, 5);
        _ = app.PumpAndSettle();
        int afterBackdropAgain = app.Popups.Count;
        firstEnd.SetResult();
        _ = app.PumpAndSettle();
        (bool Cancelled, int Popups) firstEnded = (first.IsCanceled, app.Popups.Count);

        var secondEnd = new TaskCompletionSource();
        CancellationToken secondToken = default;
        Task second = host.ProgressAsync("Moving", async (_, token) =>
        {
            secondToken = token;
            await secondEnd.Task;
            token.ThrowIfCancellationRequested();
        });
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (bool Cancelled, int Popups) secondAfterEsc = (secondToken.IsCancellationRequested, app.Popups.Count);
        secondEnd.SetResult();
        _ = app.PumpAndSettle();

        Assert.Equal((false, 1), afterBackdrop);
        Assert.Equal((true, true, 1), afterStop);
        Assert.Equal((1, 1), (afterEsc, afterBackdropAgain));
        Assert.Equal((true, 0), firstEnded);
        Assert.Equal((true, 1), secondAfterEsc);
        Assert.True(second.IsCanceled);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// While the work runs, Esc with the focus outside the dialog does not close it, though its cancel button can be pressed: the
    /// dialog closes only when the work ends (design §13.1, "The progress dialog", question 20).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; a work that waits for a task the test ends.
    ///
    /// Steps:
    /// - Start the work and settle; empty the focus; press Esc and settle; read the focus, the cancel button, the token, and the
    ///   popups. End the work and settle.
    ///
    /// Expected:
    /// - No focus, the button enabled, not cancelled, one popup; then the task ended successfully and no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EscWithNoFocus_WhileTheWorkRuns_KeepsTheDialogOpen()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            LessMotion
        );
        var finish = new TaskCompletionSource();
        CancellationToken token = default;
        Task task = host!.ProgressAsync("Copying", (_, given) =>
        {
            token = given;
            return finish.Task;
        });
        _ = app.PumpAndSettle();
        app.Tree.MainWindow.Focus.Lose(app.Tree.MainWindow.Focus.Focused);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Element cancel = Assert.Single(app.FindByRole(SemanticsRole.Button, "Cancel"));
        (bool NoFocus, bool Disabled, bool Cancelled, int Popups) afterEsc = (
            app.Tree.MainWindow.Focus.Focused.IsNone,
            app.AccessibilityOf(cancel).IsDisabled,
            token.IsCancellationRequested,
            app.Popups.Count
        );
        finish.SetResult();
        _ = app.PumpAndSettle();

        Assert.Equal((true, false, false, 1), afterEsc);
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// The progress takes its look from the provided presenter's <see cref="DialogPresenter.Progress"/>, made once when the dialog
    /// opens, and the look's view follows the reports; with the default presenter it has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A presenter of the default surface and buttons whose progress look is a 100 × 8 box that keeps its view, provided around the
    ///   part that takes the host; a work that keeps what reports its progress.
    ///
    /// Steps:
    /// - Start the work and settle; read how many looks were made and the view's value; report 0.6 and settle; read the view's value.
    ///
    /// Expected:
    /// - One look; null (indeterminate), then 0.6. The progress bar's node has the look as its child.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Look_IsThePresentersProgress()
    {
        var presenter = new LookPresenter();
        DialogHost? host = null;

        Element Part()
        {
            host = Dialogs.Use();
            return Box();
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DialogPresenter.Current.Provide(presenter, Part), LessMotion);
        var never = new TaskCompletionSource();
        IProgress<double?>? progress = null;
        _ = host!.ProgressAsync("Copying", (reporter, _) =>
        {
            progress = reporter;
            return never.Task;
        });
        _ = app.PumpAndSettle();
        (int Looks, double? Value) first = (presenter.Looks, presenter.View.Value.Get());
        progress!.Report(0.6);
        _ = app.PumpAndSettle();
        Element bar = Assert.Single(app.FindByRole(SemanticsRole.ProgressBar));

        Assert.Equal((1, (double?)null), first);
        Assert.Equal(0.6, presenter.View.Value.Get());
        Assert.Equal(bar.Node, app.Tree.Nodes.GetRef(presenter.Look.Node).Parent);
    }

    /// <summary>
    /// An exception the work throws, in its task or before it returns one, goes on the task after the dialog has closed; a work that
    /// returns no task is refused the same way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host.
    ///
    /// Steps:
    /// - Start a work whose task waits and then throws <see cref="InvalidOperationException"/>, settle, let it throw; at the moment
    ///   its task ends, read the popups. Start a work that throws <see cref="FormatException"/> before it returns, and settle. Start
    ///   a work that returns null, and settle.
    ///
    /// Expected:
    /// - The first task faulted with its exception, and no popup when it ended; the second faulted with its
    ///   <see cref="FormatException"/>; the third with <see cref="InvalidOperationException"/>. No popup at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WorkThatThrows_FaultsTheTask_AfterTheDialogCloses()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            LessMotion
        );
        var fail = new TaskCompletionSource();
        var thrown = new InvalidOperationException("The disk is full.");
        Task inTask = host!.ProgressAsync("Copying", async (_, _) =>
        {
            await fail.Task;
            throw thrown;
        });
        int popupsWhenEnded = -1;
        _ = inTask.ContinueWith(_ => popupsWhenEnded = app.Popups.Count, TaskScheduler.FromCurrentSynchronizationContext());
        _ = app.PumpAndSettle();
        fail.SetResult();
        _ = app.PumpAndSettle();
        Task before = host.ProgressAsync("Copying", (_, _) => throw new FormatException("No such file."));
        _ = app.PumpAndSettle();
        Task none = host.ProgressAsync("Copying", (_, _) => null!);
        _ = app.PumpAndSettle();

        Assert.True(inTask.IsFaulted);
        Assert.Same(thrown, inTask.Exception!.InnerException);
        Assert.Equal(0, popupsWhenEnded);
        Assert.IsType<FormatException>(before.Exception!.InnerException);
        Assert.IsType<InvalidOperationException>(none.Exception!.InnerException);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// When the host's owner scope is disposed while the work runs, the dialog goes and the work's token is cancelled; the task ends
    /// as the work's does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host taken in a part shown while a signal is true; a work that waits for a task the test ends.
    ///
    /// Steps:
    /// - Start the work and settle; set the signal false and settle; read the token, the popups, and whether the task ended. End the
    ///   work and settle.
    ///
    /// Expected:
    /// - Cancelled, no popup, the task not ended; then the task ended successfully.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerDisposed_ClosesTheDialog_AndCancelsTheWork()
    {
        var shown = Signal.Create(true);
        DialogHost? host = null;
        Element Part()
        {
            host = Dialogs.Use();
            return Box();
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Show(shown, Part), LessMotion);
        var finish = new TaskCompletionSource();
        CancellationToken token = default;
        Task task = host!.ProgressAsync("Copying", (_, given) =>
        {
            token = given;
            return finish.Task;
        });
        _ = app.PumpAndSettle();
        shown.Set(false);
        _ = app.PumpAndSettle();
        (bool Cancelled, int Popups, bool Ended) afterOwner = (token.IsCancellationRequested, app.Popups.Count, task.IsCompleted);
        finish.SetResult();
        _ = app.PumpAndSettle();

        Assert.Equal((true, 0, false), afterOwner);
        Assert.True(task.IsCompletedSuccessfully);
    }

    /// <summary>
    /// <see cref="DialogHost.ProgressAsync"/> refuses a null title or work, and needs the UI thread's synchronization context.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host.
    ///
    /// Steps:
    /// - Call it with a null title, then a null work; then with the UI thread's synchronization context taken away.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> twice, then <see cref="InvalidOperationException"/>; no popup, and no work started.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ProgressAsync_RefusesNull_AndNeedsTheSynchronizationContext()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                host = Dialogs.Use();
                return Box();
            },
            LessMotion
        );
        bool started = false;
        Func<IProgress<double?>, CancellationToken, Task> work = (_, _) =>
        {
            started = true;
            return Task.CompletedTask;
        };
        Exception? noTitle = Record.Exception(() =>
        {
            _ = host!.ProgressAsync(null!, work);
        });
        Exception? noWork = Record.Exception(() =>
        {
            _ = host!.ProgressAsync("Copying", null!);
        });
        SynchronizationContext? context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        Exception? noContext;
        try
        {
            noContext = Record.Exception(() =>
            {
                _ = host!.ProgressAsync("Copying", work);
            });
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        _ = app.PumpAndSettle();

        Assert.IsType<ArgumentNullException>(noTitle);
        Assert.IsType<ArgumentNullException>(noWork);
        Assert.IsType<InvalidOperationException>(noContext);
        Assert.False(started);
        Assert.Empty(app.Popups);
    }

    // The default surface and buttons, with a progress look that keeps what it was given.
    private sealed class LookPresenter : DialogPresenter
    {
        public int Looks { get; private set; }

        public ProgressView View { get; private set; }

        public Element Look { get; private set; }

        public override Func<ProgressView, Element>? Progress =>
            view =>
            {
                Looks++;
                View = view;
                return Look = Box().Width(100).Height(8);
            };

        public override Element Surface(DialogSurface surface) => Column(DialogTitle(surface.Title!.Value), surface.Content!.Value, surface.Buttons);

        public override Element Button(DialogButtonLook button, Action onClick) => Primitive.Button(button.Label, onClick);
    }
}
