using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The dialogs whose result is awaited (row B7's first PR, design §13.1, "The dialog and flyout group", "API", "Where it opens",
// "When the owner goes"), over a headless window of 800 × 600. The dialogs' titles are text, which needs HarfBuzz (Windows only
// until rows P04 and P06), so these tests are here, not in XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class DialogHostTests
{
    /// <summary>
    /// <see cref="DialogHost.ConfirmAsync"/> ends with true for its confirm button and false for its cancel button, Esc, and the
    /// default "OK" and "Cancel" labels; a press on the backdrop does not close it. It is an alert dialog named by its title and
    /// described by its message.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; English strings.
    ///
    /// Steps:
    /// - Confirm, read the alert dialog, click the backdrop, settle, click "OK". Confirm again, click "Cancel". Confirm again, press
    ///   Esc. Settle after each.
    ///
    /// Expected:
    /// - The dialog: AlertDialog, Modal, named "Delete?", described "It cannot be undone.". After the backdrop's click, still open.
    ///   The three tasks: true, false, false; no popup at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ConfirmAsync_EndsWithTheButtonPressed_AndEscCancels()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Task<bool> first = host!.ConfirmAsync("Delete?", "It cannot be undone.");
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.AlertDialog)));
        app.Pointer.Click(5, 5);
        _ = app.PumpAndSettle();
        bool stayed = !first.IsCompleted && app.Popups.Count == 1;
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "OK")), PointerButton.Left);
        _ = app.PumpAndSettle();
        Task<bool> second = host.ConfirmAsync("Delete?", "It cannot be undone.");
        _ = app.PumpAndSettle();
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "Cancel")), PointerButton.Left);
        _ = app.PumpAndSettle();
        Task<bool> third = host.ConfirmAsync("Delete?", "It cannot be undone.");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(("Delete?", "It cannot be undone."), (dialog.Name, dialog.Description));
        Assert.Equal(SemanticsStates.Modal, dialog.States & SemanticsStates.Modal);
        Assert.True(stayed);
        Assert.Equal([true, false, false], new[] { first, second, third }.Select(t => t.IsCompletedSuccessfully && t.Result));
        Assert.True(third.IsCompletedSuccessfully);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A destructive confirmation focuses its cancel button, whose Enter cancels; a plain one focuses the confirm button, the
    /// default, whose Enter confirms; the labels given replace "OK" and "Cancel".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host.
    ///
    /// Steps:
    /// - Confirm with "Remove" and "Keep", destructive; read the focused button's name; press Enter. Confirm plainly; read the
    ///   focused button's name; press Enter. Settle after each.
    ///
    /// Expected:
    /// - "Keep", false; "OK", true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ConfirmAsync_Destructive_FocusesTheCancelButton()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Task<bool> destructive = host!.ConfirmAsync(
            "Remove?",
            "The item goes.",
            new ConfirmOptions
            {
                ConfirmLabel = "Remove",
                CancelLabel = "Keep",
                IsDestructive = true,
            }
        );
        _ = app.PumpAndSettle();
        string? firstFocus = FocusedName(app);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Task<bool> plain = host.ConfirmAsync("Go on?", "Next step.");
        _ = app.PumpAndSettle();
        string? secondFocus = FocusedName(app);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal(("Keep", false), (firstFocus, Ended(destructive)));
        Assert.Equal(("OK", true), (secondFocus, Ended(plain)));
    }

    /// <summary>
    /// <see cref="DialogHost.MessageAsync"/> has one button, "OK" by default, which Enter and Esc press; its task ends then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host.
    ///
    /// Steps:
    /// - Show a message; read its buttons; press Enter. Show another with the label "Close"; read its buttons; press Esc. Settle
    ///   after each.
    ///
    /// Expected:
    /// - ["OK"], then ["Close"]; both tasks completed; no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MessageAsync_OneButton_EnterAndEscClose()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Task first = host!.MessageAsync("Saved", "The file was saved.");
        _ = app.PumpAndSettle();
        string?[] firstButtons = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name)];
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Task second = host.MessageAsync("Saved", "The file was saved.", new MessageOptions { CloseLabel = "Close" });
        _ = app.PumpAndSettle();
        string?[] secondButtons = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name)];
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(["OK"], firstButtons);
        Assert.Equal(["Close"], secondButtons);
        Assert.True(first.IsCompletedSuccessfully && second.IsCompletedSuccessfully);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A dialog whose owner's scope is disposed closes, and its task ends with its cancel button's value, else its dismiss value; a
    /// dialog whose token is cancelled does the same, and its task is not cancelled; a token cancelled before shows nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host taken in a part shown while a signal is true; a host taken at the root.
    ///
    /// Steps:
    /// - From the part's host: show a request with a cancel button of the value 7, and one with no cancel button and a dismiss
    ///   value of 9. Set the signal false and settle. From the root's host: show the first request with a token, cancel it, and
    ///   settle; show it with a token cancelled already.
    ///
    /// Expected:
    /// - 7 and 9, no popup; 7, its task completed successfully, no popup; 7 at once, no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosedByOwnerOrToken_EndsWithTheCancelValue_OrTheDismissValue()
    {
        var shown = Signal.Create(true);
        DialogHost? part = null;
        DialogHost? root = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            root = Dialogs.Use();
            return Show(shown, () =>
            {
                part = Dialogs.Use();
                return Box();
            });
        });
        var withCancel = new DialogRequest<int>("A", [new("Go", 1), new("Stop", 7, DialogButtonKind.Cancel)]);
        var withoutCancel = new DialogRequest<int>("B", [new("Yes", 1), new("No", 2, DialogButtonKind.Negative)]) { DismissValue = 9 };
        Task<int> a = part!.ShowAsync(withCancel);
        Task<int> b = part.ShowAsync(withoutCancel);
        _ = app.PumpAndSettle();
        int openBoth = app.Popups.Count;
        shown.Set(false);
        _ = app.PumpAndSettle();
        int afterOwner = app.Popups.Count;
        using var source = new CancellationTokenSource();
        Task<int> c = root!.ShowAsync(withCancel, source.Token);
        _ = app.PumpAndSettle();
        int openC = app.Popups.Count;
        source.Cancel();
        _ = app.PumpAndSettle();
        int afterToken = app.Popups.Count;
        Task<int> d = root.ShowAsync(withCancel, source.Token);
        _ = app.PumpAndSettle();

        Assert.Equal((2, 0), (openBoth, afterOwner));
        Assert.Equal((7, 9), (Ended(a), Ended(b)));
        Assert.Equal((1, 0), (openC, afterToken));
        Assert.True(c.IsCompletedSuccessfully);
        Assert.Equal(7, Ended(c));
        Assert.Equal(7, Ended(d));
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A token cancelled on another thread closes the dialog on the UI thread, not on the cancelling one; a dialog with a token needs
    /// the UI thread's synchronization context to do so, and is refused without it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; two token sources.
    ///
    /// Steps:
    /// - Confirm with the first token and settle; cancel it on a new thread, keeping what the cancel throws there, and wait for
    ///   that thread; read whether the task has ended and the popups; settle. Then, with the UI thread's synchronization context
    ///   taken away, confirm with the second token.
    ///
    /// Expected:
    /// - The cancel throws nothing on its thread; after it, the task not ended and one popup; after settling, false and no popup.
    ///   The second confirm throws <see cref="InvalidOperationException"/> and opens nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TokenCancelledOnAnotherThread_ClosesOnTheUiThread()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        Task<bool> task = host!.ConfirmAsync("Delete?", "It cannot be undone.", cancellationToken: first.Token);
        _ = app.PumpAndSettle();
        Exception? onTheCanceller = null;
        var canceller = new Thread(() => onTheCanceller = Record.Exception(first.Cancel));
        canceller.Start();
        canceller.Join();
        (bool Ended, int Popups) afterCancel = (task.IsCompleted, app.Popups.Count);
        _ = app.PumpAndSettle();

        SynchronizationContext? context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        Exception? refused;
        try
        {
            refused = Record.Exception(() =>
            {
                _ = host.ConfirmAsync("Delete?", "It cannot be undone.", cancellationToken: second.Token);
            });
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        Assert.Null(onTheCanceller);
        Assert.Equal((false, 1), afterCancel);
        Assert.False(Ended(task));
        Assert.IsType<InvalidOperationException>(refused);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// Dialogs stack: Esc closes the top one alone, and the one below goes on waiting with the focus back in it. Which backdrop
    /// paints is tested in <see cref="Options_OfTheRequestOrThePresenter_AndTheLowestPaints"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host.
    ///
    /// Steps:
    /// - Confirm "First"; confirm "Second"; press Esc and settle; read the tasks, the popups, and whether the focus is in the first
    ///   dialog; press Esc and settle.
    ///
    /// Expected:
    /// - After the first Esc: the second false, the first not ended, one popup, the focus in it. After the second: the first false
    ///   and no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stacked_EscClosesTheTopOne()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Task<bool> first = host!.ConfirmAsync("First", "One.");
        _ = app.PumpAndSettle();
        Element firstDialog = Assert.Single(app.FindByRole(SemanticsRole.AlertDialog));
        Task<bool> second = host.ConfirmAsync("Second", "Two.");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (bool SecondEnded, bool FirstEnded, int Popups) middle = (second.IsCompleted && !second.Result, first.IsCompleted, app.Popups.Count);
        bool focusInFirst = IsInside(app, app.Tree.Focus.Focused, firstDialog.Node);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false, 1), middle);
        Assert.True(focusInFirst);
        Assert.False(Ended(first));
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// The dialogs read the presenter provided where <see cref="Dialogs.Use"/> was called, and show the request's content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A presenter that puts a marked box around the surface and makes its buttons with a mark, provided around the part that
    ///   takes the host.
    ///
    /// Steps:
    /// - Show a request with a content of a 30 × 30 box; settle.
    ///
    /// Expected:
    /// - The marked surface and the marked button are in the popup; the content is there; the surface was given the title and the
    ///   content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presenter_IsTheOneProvided_AndTheContentIsShown()
    {
        var presenter = new MarkingPresenter();
        DialogHost? host = null;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DialogPresenter.Current.Provide(presenter, () =>
            {
                host = Dialogs.Use();
                return Box();
            }));
        _ = host!.ShowAsync(new DialogRequest<int>("T", [new("OK", 1)]) { Content = () => content = Box().Width(30).Height(30) });
        _ = app.PumpAndSettle();

        Assert.Equal(1, presenter.Surfaces);
        Assert.Equal(1, presenter.Buttons);
        Assert.True(presenter.HadTitleAndContent);
        Assert.True(app.Tree.Nodes.GetRef(content.Node).IsAttached);
    }

    /// <summary>
    /// <see cref="Dialogs.Use"/> outside a part's scope throws, and the host refuses another thread.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host.
    ///
    /// Steps:
    /// - Call <see cref="Dialogs.Use"/> with no current scope; call ConfirmAsync from a thread of the pool.
    ///
    /// Expected:
    /// - InvalidOperationException both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Use_OutsideAPart_AndAnotherThread_Throw()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });

        _ = Assert.Throws<InvalidOperationException>(() => Dialogs.Use());
        Exception? other = await Task.Run(() =>
            Record.Exception(() =>
            {
                _ = host!.ConfirmAsync("t", "m");
            })
        );

        Assert.IsType<InvalidOperationException>(other);
    }

    /// <summary>
    /// An awaited dialog takes its options from its request, else from the presenter (PR #1107's question 8): the presenter's
    /// backdrop paints under the lowest dialog only, the one above takes the paint over when the lowest closes, and a request's own
    /// options close it on a backdrop press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A presenter whose options paint a backdrop, provided around the part that takes the host; a token source.
    ///
    /// Steps:
    /// - Confirm "First" with the token; confirm "Second" with options that paint and close on a backdrop press; settle; read which
    ///   backdrops paint. Cancel the token, settle; read the second's backdrop. Click the backdrop at (5, 5), settle.
    ///
    /// Expected:
    /// - First painted, Second not; then Second painted; the click ends Second with false; no popup; both tasks false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_OfTheRequestOrThePresenter_AndTheLowestPaints()
    {
        DialogHost? host = null;
        var paint = new Paint(new Color(0, 0, 0, 0x66));
        var presenter = new PaintingPresenter(new DialogOptions { Backdrop = paint });
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DialogPresenter.Current.Provide(presenter, () =>
            {
                host = Dialogs.Use();
                return Box();
            }));
        using var source = new CancellationTokenSource();
        Task<bool> first = host!.ConfirmAsync("First", "One.", cancellationToken: source.Token);
        var own = new ConfirmOptions
        {
            Dialog = new DialogOptions { Backdrop = paint, DismissOnBackdropPress = true },
        };
        Task<bool> second = host.ConfirmAsync("Second", "Two.", own);
        _ = app.PumpAndSettle();
        bool Painted(string title)
        {
            Element surface = Assert.Single(app.FindByRole(SemanticsRole.AlertDialog, title));
            NodeHandle backdrop = app.Tree.Nodes.GetRef(surface.Node).Parent;
            return app.Tree.Nodes.GetRef(backdrop).Visual?.Background is not null;
        }

        (bool First, bool Second) stacked = (Painted("First"), Painted("Second"));
        source.Cancel();
        _ = app.PumpAndSettle();
        bool secondAlone = Painted("Second");
        app.Pointer.Click(5, 5);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), stacked);
        Assert.True(secondAlone);
        Assert.False(Ended(first));
        Assert.False(Ended(second));
        Assert.Empty(app.Popups);
    }

    // A dialog's task ends on the UI thread, which the test holds: waiting for one that did not end would never return, so a test
    // reads only an ended one.
    private static T Ended<T>(Task<T> task)
    {
        Assert.True(task.IsCompleted, "The dialog has not ended.");
        return task.Result;
    }

    private static string? FocusedName(HeadlessApp app) => app.AccessibilityOf(new Element(app.Tree, app.Tree.Focus.Focused)).Name;

    private static bool IsInside(HeadlessApp app, NodeHandle node, NodeHandle top)
    {
        for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (at == top)
            {
                return true;
            }
        }

        return false;
    }

    // A presenter that marks what it makes.
    private sealed class MarkingPresenter : DialogPresenter
    {
        public int Surfaces { get; private set; }

        public int Buttons { get; private set; }

        public bool HadTitleAndContent { get; private set; }

        public override Element Surface(DialogSurface surface)
        {
            Surfaces++;
            HadTitleAndContent = surface.Title is not null && surface.Content is not null && surface.Message is null;
            return Column(DialogTitle(surface.Title!.Value), surface.Content!.Value, surface.Buttons);
        }

        public override Element Button(DialogButtonLook button, Action onClick)
        {
            Buttons++;
            return Primitive.Button(button.Label, onClick);
        }
    }

    // The default surface and buttons, with options that paint a backdrop.
    private sealed class PaintingPresenter(DialogOptions dialog) : DialogPresenter
    {
        public override DialogOptions? Dialog => dialog;

        public override Element Surface(DialogSurface surface) =>
            Column(Primitive.DialogTitle(surface.Title!.Value), Primitive.DialogDescription(surface.Message!.Value), surface.Buttons);

        public override Element Button(DialogButtonLook button, Action onClick) => Primitive.Button(button.Label, onClick);
    }
}
