using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <summary>
/// Opens modal dialogs and ends their tasks with the value chosen (design §13.1, "The dialog and flyout group"): got from
/// <see cref="Dialogs.Use"/>, called on the UI thread. Each dialog is made in a scope under the one <see cref="Dialogs.Use"/> was
/// called in, and reads the values provided there (the locale, the theme, the <see cref="DialogPresenter"/>). Dialogs stack: the
/// top one takes the keys. A dialog whose owner's scope is disposed, or whose token is cancelled, closes and ends with the value of
/// its cancel button, else its <see cref="DialogRequest{T}.DismissValue"/>; a press on the backdrop closes it the same way only
/// where its options say so (<see cref="DialogOptions.DismissOnBackdropPress"/>).
/// </summary>
public sealed partial class DialogHost
{
    private readonly UiWindow _window;
    private readonly ScopeHandle _owner;
    private readonly IReadOnlySignal<PrimitiveStrings> _strings;

    /// <summary>
    /// Initializes a new instance of the <see cref="DialogHost"/> class.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="owner">The scope that owns the dialogs.</param>
    /// <param name="strings">The primitives' strings of the window's locale.</param>
    internal DialogHost(UiWindow window, ScopeHandle owner, IReadOnlySignal<PrimitiveStrings> strings) =>
        (_window, _owner, _strings) = (window, owner, strings);

    /// <summary>
    /// Opens a dialog of a title, a message, a content, and a row of buttons, and ends with the value of the button pressed. Enter
    /// and Esc press its buttons as <see cref="Primitive.DialogButtons{T}"/> says.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="request">The dialog.</param>
    /// <param name="cancellationToken">Closes the dialog when it is cancelled; the task then ends with the value of a dialog closed
    /// by other means, not with a cancellation.</param>
    /// <returns>The task of the value chosen.</returns>
    /// <exception cref="ArgumentException">No button, two cancel buttons, or two default buttons.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the token can be cancelled and the UI
    /// thread has no synchronization context to close the dialog on (a host sets one when it starts).</exception>
    public Task<T> ShowAsync<T>(DialogRequest<T> request, CancellationToken cancellationToken = default) => Show(request, null, cancellationToken);

    /// <summary>
    /// Opens an alert dialog of a title, a message, and one button, which Enter and Esc press too; it ends when the button is pressed
    /// or the dialog is closed by other means.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="message">The message.</param>
    /// <param name="options">The button's text; "OK" when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Closes the dialog when it is cancelled.</param>
    /// <returns>The task that ends when the dialog closes.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the token can be cancelled and the UI
    /// thread has no synchronization context to close the dialog on (a host sets one when it starts).</exception>
    public Task MessageAsync(string title, string message, MessageOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        UiThread.VerifyAccess();
        string close = options?.CloseLabel ?? _strings.Get().OkButtonLabel;
        DialogButton<bool>[] buttons = [new(close, true) { IsDefault = true }];
        return ShowAsync(
            new DialogRequest<bool>(title, buttons)
            {
                Message = message,
                Kind = DialogKind.Alert,
                Dialog = options?.Dialog,
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Opens an alert dialog of a title, a message, a button that confirms, the default, and a cancel button; it ends with
    /// <see langword="true"/> when the first is pressed, and <see langword="false"/> when the second is, or the dialog is closed by
    /// other means.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="message">The message.</param>
    /// <param name="options">The buttons' texts, "OK" and "Cancel" when <see langword="null"/>, and whether what is confirmed
    /// destroys something.</param>
    /// <param name="cancellationToken">Closes the dialog when it is cancelled.</param>
    /// <returns>The task of the answer.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the token can be cancelled and the UI
    /// thread has no synchronization context to close the dialog on (a host sets one when it starts).</exception>
    public Task<bool> ConfirmAsync(string title, string message, ConfirmOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        UiThread.VerifyAccess();
        ConfirmOptions confirm = options ?? new ConfirmOptions();
        PrimitiveStrings strings = _strings.Get();
        DialogButton<bool>[] buttons =
        [
            new(confirm.ConfirmLabel ?? strings.OkButtonLabel, true) { IsDefault = true, IsDestructive = confirm.IsDestructive },
            new(confirm.CancelLabel ?? strings.CancelButtonLabel, false, DialogButtonKind.Cancel),
        ];
        return ShowAsync(
            new DialogRequest<bool>(title, buttons)
            {
                Message = message,
                Kind = DialogKind.Alert,
                Dialog = confirm.Dialog,
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Opens a dialog of a title, a field of one line labelled by the message, a button that confirms, the default, and a cancel
    /// button; it ends with the field's text when the first is pressed, and <see langword="null"/> when the second is, or the dialog
    /// is closed by other means (design §13.1, "The dialog and flyout group", "The dialog that asks for a value"). With a rule, the
    /// button that confirms and Enter check the text first: an error keeps the dialog open, shows the error at the field, and moves
    /// the focus back to the field, and the rule then runs again at each change of the text.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="message">The message, which labels the field.</param>
    /// <param name="options">The first text, the rule, and the buttons' texts, "OK" and "Cancel" when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Closes the dialog when it is cancelled.</param>
    /// <returns>The task of the text, or <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the token can be cancelled and the UI
    /// thread has no synchronization context to close the dialog on (a host sets one when it starts).</exception>
    public Task<string?> PromptAsync(string title, string message, PromptOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        UiThread.VerifyAccess();
        PromptOptions prompt = options ?? new PromptOptions();
        PrimitiveStrings strings = _strings.Get();
        Signal<string> text = Signal.Create(prompt.InitialText);
        FieldValidation<string>? validation = prompt.Validate is { } rule ? new FieldValidation<string>(text, rule) : null;

        // The button that confirms carries a text that is not null in place of the field's, which the choice reads when it is pressed.
        DialogButton<string?>[] buttons =
        [
            new(prompt.ConfirmLabel ?? strings.OkButtonLabel, string.Empty) { IsDefault = true },
            new(prompt.CancelLabel ?? strings.CancelButtonLabel, null, DialogButtonKind.Cancel),
        ];
        var request = new DialogRequest<string?>(title, buttons)
        {
            Content = () =>
                Primitive.Field(
                    Elements.Text(message),
                    () => Primitive.TextField(text),
                    validation is null ? null : new FieldOptions { Validation = validation }
                ),
            Dialog = prompt.Dialog,
        };
        return Show(
            request,
            chosen =>
            {
                if (chosen is null)
                {
                    return (true, null);
                }

                // Outside a form, the button that confirms and Enter run the validation (design §13.1, "`Form` の外の `Field`").
                if (validation is not null && !validation.Validate())
                {
                    validation.Field?.FocusTarget();
                    return (false, null);
                }

                return (true, text.Peek());
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Opens a dialog whose choice may keep it open: a press of a button that the choice refuses leaves the dialog as it is, and the
    /// choice may give another value to end with.
    /// </summary>
    /// <typeparam name="T">The type of the value a button gives.</typeparam>
    /// <param name="request">What the dialog shows.</param>
    /// <param name="choose">Runs as a button is pressed, with its value; <see langword="null"/> accepts every one.</param>
    /// <param name="cancellationToken">Closes the dialog.</param>
    /// <param name="keepsOpen">Whether the dialog closes only through its token or a choice: neither a press on the backdrop, whatever
    /// its options say, nor Core's Esc closes it.</param>
    /// <returns>The value chosen, once the dialog closes.</returns>
    internal Task<T> Show<T>(
        DialogRequest<T> request,
        Func<T, (bool Accept, T Value)>? choose,
        CancellationToken cancellationToken,
        bool keepsOpen = false
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Title, nameof(request));
        ArgumentNullException.ThrowIfNull(request.Buttons, nameof(request));
        UiThread.VerifyAccess();
        if (cancellationToken.CanBeCanceled && SynchronizationContext.Current is null)
        {
            // A token cancelled on another thread closes the dialog through the UI thread's context, never on that thread.
            throw new InvalidOperationException(
                "A dialog with a token needs the UI thread's synchronization context, which a host sets (XylemApp.Run, HeadlessSession)."
            );
        }

        Primitive.CheckDialogButtons(request.Buttons);
        T dismissed = request.DismissValue;
        foreach (DialogButton<T> button in request.Buttons)
        {
            if (button.Kind == DialogButtonKind.Cancel)
            {
                dismissed = button.Value;
            }
        }

        if (!Scope.IsAlive(_owner))
        {
            return Task.FromResult(dismissed);
        }

        return new Shown<T>(this, request, dismissed, choose, keepsOpen).Start(cancellationToken);
    }

    // One dialog opened: its signal, its scope, and the task it ends.
    private sealed class Shown<T>(DialogHost host, DialogRequest<T> request, T dismissed, Func<T, (bool Accept, T Value)>? choose, bool keepsOpen)
    {
        private readonly TaskCompletionSource<T> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Signal<bool> _open = Signal.Create(true);
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private CancellationTokenRegistration _cancel;
        private ScopeHandle _scope;

        public Task<T> Start(CancellationToken cancellationToken)
        {
            UiWindow window = host._window;
            UiWindow? previous = UiWindow.Current;
            UiWindow.Current = window;
            try
            {
                _ = Scope.Run(host._owner, () =>
                    _scope = Scope.Create(
                        () =>
                        {
                            // The owner's scope disposed, or this one when the dialog has gone: a task not ended yet ends as closed.
                            Scope.OnCleanup(() => End(dismissed));

                            // The request's options, else the presenter's (Flutter's barrier color: the call's, else the theme's).
                            DialogOptions options = request.Dialog ?? DialogPresenter.Current.Use().Dialog ?? new DialogOptions();
                            PopupBlock block = Primitive.OpenDialog(
                                window.Tree,
                                window.Root,
                                _open,
                                Content,
                                () => options with { Kind = request.Kind },
                                ofWindow: true,
                                keepsOpen: keepsOpen
                            );
                            block.Closed = Gone;
                        },
                        "Dialog"
                    )
                );
            }
            finally
            {
                UiWindow.Current = previous;
            }

            if (cancellationToken.CanBeCanceled && !_done.Task.IsCompleted)
            {
                _cancel = cancellationToken.Register(static state => ((Shown<T>)state!).Cancelled(), this);
            }

            return _done.Task;
        }

        // The surface the provided presenter lays out, made each time the dialog opens, under the dialog's scope.
        private Element Content()
        {
            DialogPresenter presenter = DialogPresenter.Current.Use();
            Element? title = Elements.Text(request.Title);
            Element? message = request.Message is { } text ? Elements.Text(text) : null;
            Element? content = request.Content?.Invoke();
            Element buttons = Primitive.DialogButtons(request.Buttons, Choose, new DialogButtonsOptions { Button = presenter.Button });
            return presenter.Surface(new DialogSurface(title, message, content, buttons, request.Kind));
        }

        private void Choose(T value)
        {
            if (choose is not null)
            {
                (bool accept, value) = choose(value);
                if (!accept)
                {
                    return;
                }
            }

            End(value);
            _open.Set(false);
        }

        // The token was cancelled, on any thread: the dialog closes on the UI thread.
        private void Cancelled()
        {
            if (UiThread.CheckAccess())
            {
                Close();
                return;
            }

            _ui!.Post(static state => ((Shown<T>)state!).Close(), this);
        }

        private void Close()
        {
            if (End(dismissed))
            {
                _open.Set(false);
            }
        }

        // The popup has gone, after its motions: the task ends as closed when nothing was chosen, and the dialog's scope goes.
        private void Gone()
        {
            _ = End(dismissed);
            ScopeHandle scope = _scope;
            _scope = default;
            if (!scope.IsNone)
            {
                Scope.Dispose(scope);
            }
        }

        private bool End(T value)
        {
            if (!_done.TrySetResult(value))
            {
                return false;
            }

            _cancel.Dispose();
            return true;
        }
    }
}
