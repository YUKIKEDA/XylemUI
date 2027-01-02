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
        bool focusInFirst = IsInside(app, app.Tree.MainWindow.Focus.Focused, firstDialog.Node);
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
    /// - Confirm "First" with the token; confirm "Second" with options that paint and close on a backdrop press; settle after each;
    ///   read which backdrops paint. Cancel the token, settle; read the second's backdrop. Click the backdrop at (5, 5), settle.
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
        _ = app.PumpAndSettle();

        // The second hides the first from the accessibility tree.
        Element firstSurface = Assert.Single(app.FindByRole(SemanticsRole.AlertDialog, "First"));
        var own = new ConfirmOptions
        {
            Dialog = new DialogOptions { Backdrop = paint, DismissOnBackdropPress = true },
        };
        Task<bool> second = host.ConfirmAsync("Second", "Two.", own);
        _ = app.PumpAndSettle();
        Element secondSurface = Assert.Single(app.FindByRole(SemanticsRole.AlertDialog));
        bool Painted(Element surface)
        {
            NodeHandle backdrop = app.Tree.Nodes.GetRef(surface.Node).Parent;
            return app.Tree.Nodes.GetRef(backdrop).Visual?.Background is not null;
        }

        (bool First, bool Second) stacked = (Painted(firstSurface), Painted(secondSurface));
        source.Cancel();
        _ = app.PumpAndSettle();
        bool secondAlone = Painted(secondSurface);
        app.Pointer.Click(5, 5);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), stacked);
        Assert.True(secondAlone);
        Assert.False(Ended(first));
        Assert.False(Ended(second));
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// <see cref="DialogHost.PromptAsync"/> opens a dialog named by its title, with a field of one line labelled by the message and
    /// focused with its first text selected; it ends with the field's text for "OK" or Enter, an empty text included, and with null for
    /// "Cancel" and Esc. The message labels the field and does not describe the dialog (question 1 of the fifth implementation).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; English strings.
    ///
    /// Steps:
    /// - Prompt "Rename" / "New name:" over "old"; read the dialog, the focused node, and the buttons; type "new"; press Enter.
    /// - Prompt again with no text; press Enter. Prompt again; click "Cancel". Prompt again; press Esc. Settle after each.
    ///
    /// Expected:
    /// - The dialog: Dialog, Modal, named "Rename", no description. The focused node: an Edit named "New name:", labelled by one node.
    ///   The buttons: "OK", "Cancel". The tasks: "new", "", null, null; no popup at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PromptAsync_EndsWithTheText_OrNull_AndTheMessageLabelsTheField()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Task<string?> first = host!.PromptAsync("Rename", "New name:", new PromptOptions { InitialText = "old" });
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        AccessibilityNodeInfo field = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));
        string?[] buttons = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name)];
        _ = app.Keyboard.Type("new");
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Task<string?> second = host.PromptAsync("Rename", "New name:");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        Task<string?> third = host.PromptAsync("Rename", "New name:");
        _ = app.PumpAndSettle();
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "Cancel")), PointerButton.Left);
        _ = app.PumpAndSettle();
        Task<string?> fourth = host.PromptAsync("Rename", "New name:", new PromptOptions { InitialText = "kept" });
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(("Rename", (string?)null), (dialog.Name, dialog.Description));
        Assert.Equal(SemanticsStates.Modal, dialog.States & SemanticsStates.Modal);
        Assert.Equal((SemanticsRole.Edit, "New name:"), (field.Role, field.Name));
        _ = Assert.Single(field.LabelledBy);
        Assert.Equal(["OK", "Cancel"], buttons);
        Assert.Equal(["new", string.Empty, null, null], new[] { Ended(first), Ended(second), Ended(third), Ended(fourth) });
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A prompt's rule runs when the button that confirms or Enter is pressed, not before (design §13.1, "The dialog that asks for a
    /// value"): an error keeps the dialog open, shows the error at the field as its error message with Invalid, and moves the focus
    /// back to the field; after it, the rule runs at each change of the text; a text it accepts ends the task. The labels given
    /// replace "OK" and "Cancel".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; a rule that says "Too short" below 3 characters; the labels "Save" and "Discard"; the
    ///   first text "ab".
    ///
    /// Steps:
    /// - Prompt; read the field. Press Enter; read the field and the error. Click "Save"; read the focused node. Type "x", which
    ///   replaces the text the focus selected; read the error. Type "yz"; read the field. Click "Save".
    ///
    /// Expected:
    /// - At first: not Invalid, and the rule not called. After Enter: open, Invalid, the error message's text "Too short". After the
    ///   click: open, the focus on the field. After "x": "Too short" with no press. After "yz": not Invalid. The task: "xyz". The
    ///   buttons: "Save", "Discard".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PromptAsync_Validate_KeepsItOpen_ShowsTheError_AndRunsAgainAtEachChange()
    {
        DialogHost? host = null;
        int calls = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        var options = new PromptOptions
        {
            InitialText = "ab",
            ConfirmLabel = "Save",
            CancelLabel = "Discard",
            Validate = text =>
            {
                calls++;
                return text.Length < 3 ? "Too short" : null;
            },
        };
        Task<string?> prompt = host!.PromptAsync("Rename", "New name:", options);
        _ = app.PumpAndSettle();
        Element field = Assert.Single(app.FindByRole(SemanticsRole.Edit));
        (bool Invalid, int Calls) opened = (IsInvalid(app, field), calls);
        string?[] buttons = [.. app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name)];
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        (bool Open, bool Invalid, string? Error) entered = (!prompt.IsCompleted, IsInvalid(app, field), ErrorText(app, field));
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "Save")), PointerButton.Left);
        _ = app.PumpAndSettle();
        (bool Open, bool Focused) clicked = (!prompt.IsCompleted, app.Tree.MainWindow.Focus.Focused == field.Node);
        _ = app.Keyboard.Type("x");
        _ = app.PumpAndSettle();
        string? shortError = ErrorText(app, field);
        _ = app.Keyboard.Type("yz");
        _ = app.PumpAndSettle();
        bool fixedInvalid = IsInvalid(app, field);
        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "Save")), PointerButton.Left);
        _ = app.PumpAndSettle();

        Assert.Equal((false, 0), opened);
        Assert.Equal(["Save", "Discard"], buttons);
        Assert.Equal((true, true, "Too short"), entered);
        Assert.Equal((true, true), clicked);
        Assert.Equal("Too short", shortError);
        Assert.False(fixedInvalid);
        Assert.Equal("xyz", Ended(prompt));
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A prompt closed by other means than its buttons ends with null, as its cancel button does: its owner's scope disposed, its
    /// token cancelled while it is open (the task not cancelled); one asked for after its owner went, or with a token cancelled
    /// before, ends with null at once and shows nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A host taken in a part shown while a signal is true; a host taken at the root; the first text "kept" in each prompt.
    ///
    /// Steps:
    /// - From the part's host, prompt; settle; set the signal false; settle; prompt again and read the task and the popups at once.
    ///   From the root's host, prompt with a token; settle; cancel it; settle. Prompt with the token cancelled already and a
    ///   surface that fades in 200 ms; read the task at once; run 16 ms of frames; read the popups; settle.
    ///
    /// Expected:
    /// - One popup open each time it was shown; null, null (completed successfully); the prompt after the owner and the one with the
    ///   cancelled token: null at once, with no popup (the latter not even one fading out); no popup at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PromptAsync_ClosedByOwnerOrToken_EndsWithNull()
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
        var options = new PromptOptions { InitialText = "kept" };
        Task<string?> owned = part!.PromptAsync("Rename", "New name:", options);
        _ = app.PumpAndSettle();
        int openOwned = app.Popups.Count;
        shown.Set(false);
        _ = app.PumpAndSettle();
        Task<string?> afterOwner = part.PromptAsync("Rename", "New name:", options);
        (bool AtOnce, int Popups) gone = (afterOwner.IsCompletedSuccessfully, app.Popups.Count);
        using var source = new CancellationTokenSource();
        Task<string?> tokened = root!.PromptAsync("Rename", "New name:", options, source.Token);
        _ = app.PumpAndSettle();
        int openTokened = app.Popups.Count;
        source.Cancel();
        _ = app.PumpAndSettle();
        PromptOptions moving = options with { Dialog = new DialogOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(200)) } };
        Task<string?> before = root.PromptAsync("Rename", "New name:", moving, source.Token);
        bool beforeAtOnce = before.IsCompletedSuccessfully;
        app.Pump(TimeSpan.FromMilliseconds(16));
        (bool AtOnce, int Popups) cancelled = (beforeAtOnce, app.Popups.Count);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 1), (openOwned, openTokened));
        Assert.True(owned.IsCompletedSuccessfully);
        Assert.Null(owned.Result);
        Assert.True(tokened.IsCompletedSuccessfully);
        Assert.Null(tokened.Result);
        Assert.Equal((true, 0), gone);
        Assert.Null(afterOwner.Result);
        Assert.Equal((true, 0), cancelled);
        Assert.Null(before.Result);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A prompt ends with the field's text as it is, with its spaces before and after (question 8 of PR #1264); its rule sees the
    /// same text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host; the first text "  a "; a rule that keeps the text it sees and accepts it.
    ///
    /// Steps:
    /// - Prompt; settle; press Enter; settle.
    ///
    /// Expected:
    /// - The task: "  a ". The rule saw "  a ".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PromptAsync_ReturnsTheText_NotTrimmed()
    {
        DialogHost? host = null;
        string? seen = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        var options = new PromptOptions
        {
            InitialText = "  a ",
            Validate = text =>
            {
                seen = text;
                return null;
            },
        };
        Task<string?> prompt = host!.PromptAsync("Rename", "New name:", options);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal("  a ", Ended(prompt));
        Assert.Equal("  a ", seen);
    }

    /// <summary>
    /// <see cref="DialogHost.PromptAsync"/> throws for a null title or message, and opens nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root takes a host.
    ///
    /// Steps:
    /// - Prompt with a null title; prompt with a null message; settle.
    ///
    /// Expected:
    /// - Two ArgumentNullException, for "title" and "message"; no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PromptAsync_NullTitleOrMessage_Throws()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        ArgumentNullException title = Assert.Throws<ArgumentNullException>(() =>
        {
            _ = host!.PromptAsync(null!, "New name:");
        });
        ArgumentNullException message = Assert.Throws<ArgumentNullException>(() =>
        {
            _ = host!.PromptAsync("Rename", null!);
        });
        _ = app.PumpAndSettle();

        Assert.Equal(("title", "message"), (title.ParamName, message.ParamName));
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// The surface of the default presenter keeps its title and its buttons in the window and scrolls a content taller than the
    /// window under a scroll bar; the box that scrolls takes the focus only while it can scroll, so that the first focus stays on the
    /// default button, and the keys scroll it (design §13.1, "Size"; question 4 of the fifth implementation; "The parts that take
    /// scroll bars").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 800 × 600 whose root takes a host.
    ///
    /// Steps:
    /// - Show a request "T" with a content 2,000 high and an "OK" button, the default; settle; read the box that scrolls, the
    ///   scroll bars and their parent, the focused button, and the button's bounds. Press Tab, then End; settle; read the focus and
    ///   the box's offset. Close it with Esc. Show "Short" with a content 20 high; settle; read its box and the scroll bars.
    ///
    /// Expected:
    /// - The box: a ScrollViewer that takes the focus, with one scroll bar, its child. The focus: "OK", whose bottom is within 600.
    ///   After Tab: the box; after End: its offset at its largest, above 0. The task: 1. The short box takes no focus and has no bar
    ///   (it cannot scroll).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DefaultPresenter_ScrollsATallContent_AndTakesTheFocusOnlyWhenItScrolls()
    {
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Task<int> tall = host!.ShowAsync(
            new DialogRequest<int>("T", [new("OK", 1) { IsDefault = true }]) { Content = () => Box().Width(100).Height(2_000) }
        );
        _ = app.PumpAndSettle();
        Element box = Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer));
        bool tallFocusable = app.AccessibilityOf(box).IsFocusable;
        NodeHandle barParent = app.Tree.Nodes.GetRef(Assert.Single(app.FindByRole(SemanticsRole.ScrollBar)).Node).Parent;
        string? first = FocusedName(app);
        Rect ok = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Button, "OK"))).Bounds;
        _ = app.Keyboard.Press(Key.Tab);
        bool boxFocused = app.Tree.MainWindow.Focus.Focused == box.Node;
        _ = app.Keyboard.Press(Key.End);
        _ = app.PumpAndSettle();
        ScrollState state = app.Tree.ScrollStateOf(box.Node)!;
        (float Offset, float Max) scrolled = (state.Offset.Get().Y, state.MaxOffset.Get().Y);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        _ = host.ShowAsync(new DialogRequest<int>("Short", [new("OK", 1)]) { Content = () => Box().Width(100).Height(20) });
        _ = app.PumpAndSettle();
        bool shortFocusable = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer))).IsFocusable;
        int shortBars = app.FindByRole(SemanticsRole.ScrollBar).Count;

        Assert.True(tallFocusable);
        Assert.Equal(box.Node, barParent);
        Assert.Equal("OK", first);
        Assert.InRange(ok.Y + ok.Height, 1, 600);
        Assert.True(boxFocused);
        Assert.True(scrolled.Max > 0);
        Assert.Equal(scrolled.Max, scrolled.Offset);
        Assert.Equal(1, Ended(tall));
        Assert.False(shortFocusable);
        Assert.Equal(0, shortBars);
    }

    /// <summary>
    /// A part in a dialog's content keeps the focus when the content becomes short enough to need no scrolling (Issue #2271).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 800 × 600 whose root takes a host, and a dialog with a button and a box 2,000 high.
    ///
    /// Steps:
    /// - Focus the button; make the box 20 high; settle. Make it 2,000 high; settle.
    ///
    /// Expected:
    /// - The box that scrolls takes the focus before, not when it is short, and after. The button has the focus each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DefaultPresenter_ContentStopsScrolling_KeepsTheFocusInIt()
    {
        DialogHost? host = null;
        Signal<float> height = Signal.Create(2_000f);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Element Content()
        {
            Element box = Box().Width(100);
            _ = Effect.Create(() => box.Height(height.Get()));
            return Column(Primitive.Button(Elements.Text("More"), static () => { }), box);
        }

        _ = host!.ShowAsync(new DialogRequest<int>("T", [new("OK", 1)]) { Content = Content });
        _ = app.PumpAndSettle();
        _ = Assert.Single(app.FindByRole(SemanticsRole.Button, "More")).Focus();
        var seen = new List<(bool Scrolls, string? Focused)>();
        foreach (float next in new[] { 2_000f, 20f, 2_000f })
        {
            height.Set(next);
            _ = app.PumpAndSettle();
            seen.Add((app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer))).IsFocusable, FocusedName(app)));
        }

        Assert.Equal([(true, "More"), (false, "More"), (true, "More")], seen);
    }

    /// <summary>
    /// The box that scrolls keeps the focus it has when it can no longer scroll, and takes none again once the focus left it (Issue
    /// #2271).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 800 × 600 whose root takes a host, and a dialog with a box 2,000 high and an "OK" button.
    ///
    /// Steps:
    /// - Tab from "OK" to the box that scrolls; make the content 20 high; settle. Make the window not active, and active. Tab twice.
    ///
    /// Expected:
    /// - The box has the focus and takes it, both after the content and after the window's return. After Tab: "OK", and the box takes no
    ///   focus; after the second: "OK" still, the only stop.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DefaultPresenter_BoxWithTheFocusStopsScrolling_KeepsItUntilItLeaves()
    {
        DialogHost? host = null;
        Signal<float> height = Signal.Create(2_000f);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            return Box();
        });
        Element Content()
        {
            Element box = Box().Width(100);
            _ = Effect.Create(() => box.Height(height.Get()));
            return box;
        }

        _ = host!.ShowAsync(new DialogRequest<int>("T", [new("OK", 1) { IsDefault = true }]) { Content = Content });
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        Element box = Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer));
        var seen = new List<(bool Has, bool Takes)>();
        height.Set(20);
        _ = app.PumpAndSettle();
        seen.Add(Now());
        app.SetActive(false);
        app.SetActive(true);
        _ = app.PumpAndSettle();
        seen.Add(Now());
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        seen.Add(Now());
        string? after = FocusedName(app);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.Equal([(true, true), (true, true), (false, false)], seen);
        Assert.Equal(("OK", "OK"), (after, FocusedName(app)));

        (bool Has, bool Takes) Now() => (app.Tree.MainWindow.Focus.Focused == box.Node, app.AccessibilityOf(box).IsFocusable);
    }

    // A dialog's task ends on the UI thread, which the test holds: waiting for one that did not end would never return, so a test
    // reads only an ended one.
    private static T Ended<T>(Task<T> task)
    {
        Assert.True(task.IsCompleted, "The dialog has not ended.");
        return task.Result;
    }

    private static bool IsInvalid(HeadlessApp app, Element field) => app.AccessibilityOf(field).States.HasFlag(SemanticsStates.Invalid);

    // The text of the field's error message node, read while the field is invalid; null when it is valid.
    private static string? ErrorText(HeadlessApp app, Element field)
    {
        AccessibilityNodeInfo info = app.AccessibilityOf(field);
        return info.States.HasFlag(SemanticsStates.Invalid) && !info.ErrorMessage.IsNone ? app.AccessibilityOf(info.ErrorMessage).Name : null;
    }

    private static string? FocusedName(HeadlessApp app) => app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused)).Name;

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
