namespace XylemUI;

/// <summary>
/// What an <see cref="Elements.Window"/> keeps (design §6.0.1, "`Window` の要素"): while its signal is true, a window owned by the
/// window its anchor is in, whose root scope is under the block's. When the signal turns false, or the block's scope is disposed, the
/// window closes and is not asked; when the user closes it, it writes false to the signal.
/// </summary>
internal sealed class OwnedWindow
{
    private readonly Signal<bool> _isOpen;

    // The scope Window was called in, which the app's callbacks run in.
    private readonly ScopeRef _opener;
    private WindowHandle? _handle;

    // The open window whose root a hot reload's rebuild made for this element, until the rebuild takes the new roots.
    private WindowHandle? _taken;

    // The window waits until its owner has opened and shows.
    private bool _waits;
    private bool _disabledOwner;

    // Inside AppCore.OpenOwnedWindow, which opens the window for the owner it began with.
    private bool _opens;

    // The window that is to own this one, while this one cannot change its owner yet (MoveTo).
    private WindowCore? _next;

    private OwnedWindow(WindowCore owner, Signal<bool> isOpen, Func<Element> render, OwnedWindowOptions options, ScopeRef opener, ScopeRef scope)
    {
        Owner = owner;
        _isOpen = isOpen;
        Render = render;
        Options = options;
        _opener = opener;
        Scope = scope;
    }

    /// <summary>
    /// Gets the core of the window that owns this one.
    /// </summary>
    public WindowCore Owner { get; private set; }

    /// <summary>
    /// Gets the root function.
    /// </summary>
    public Func<Element> Render { get; }

    /// <summary>
    /// Gets the options.
    /// </summary>
    public OwnedWindowOptions Options { get; }

    /// <summary>
    /// Gets the block's scope, the parent of the window's root scope.
    /// </summary>
    public ScopeRef Scope { get; }

    /// <summary>
    /// Makes a block in a scope of its own under the current one, which opens the window while the signal is true.
    /// </summary>
    /// <param name="owner">The core of the window that owns the window.</param>
    /// <param name="isOpen">Whether the window is open.</param>
    /// <param name="render">The root function.</param>
    /// <param name="options">The window.</param>
    /// <returns>The block, which moves with the part that declares the window (<see cref="MoveTo"/>).</returns>
    public static OwnedWindow Create(WindowCore owner, Signal<bool> isOpen, Func<Element> render, OwnedWindowOptions options)
    {
        ScopeRef opener = XylemUI.Scope.CurrentRef;
        OwnedWindow window = null!;
        _ = XylemUI.Scope.Create(
            () =>
            {
                window = new OwnedWindow(owner, isOpen, render, options, opener, XylemUI.Scope.CurrentRef);
                XylemUI.Scope.OnCleanup(window.CloseWithoutAsking);

                // Before the window opens, whose first state is the signal's value then.
                if (options.State is { } state)
                {
                    _ = Effect.Create(() =>
                    {
                        // Read also while no window is open, so that the effect follows the signal.
                        WindowState wanted = state.Get();
                        window._handle?.SetState(wanted);
                    });
                }

                if (options.SizeLimits is { } limits)
                {
                    _ = Effect.Create(() =>
                    {
                        WindowSizeLimits wanted = limits.Get();
                        window._handle?.SetSizeLimits(wanted);
                    });
                }

                _ = Effect.Create(() => window.Change(isOpen.Get()));
            },
            "Window"
        );
        return window;
    }

    /// <summary>
    /// Takes that the part that declares the window moved to another window, which owns it from now on (design §2.7,
    /// "別の窓へ移す時"). An open window stays open. A modal one keeps its owner, which waits for its answer, until it closes, and opens
    /// over the new one after that.
    /// </summary>
    /// <param name="owner">The core of the window the part is in now.</param>
    public void MoveTo(WindowCore owner)
    {
        _next = owner == Owner ? null : owner;
        if (_next is not null && !_opens && !(Options.IsModal && _handle is { IsOpen: true }))
        {
            // Until the new owner has its handle, as while its root function runs, the window stays with the old one.
            owner.WhenHandled(opened =>
            {
                if (_next != owner)
                {
                    return;
                }

                if (opened)
                {
                    TakeNext();
                }
                else
                {
                    _next = null;
                }
            });
        }
    }

    /// <summary>
    /// Asks <see cref="OwnedWindowOptions.Closing"/>.
    /// </summary>
    /// <param name="question">The question.</param>
    public void Ask(WindowClosingEventArgs question)
    {
        if (Options.Closing is { } closing)
        {
            RunInOpener(() => closing(question));
        }
    }

    /// <summary>
    /// Takes that the window's placement changed: writes a new state to the signal, and tells
    /// <see cref="OwnedWindowOptions.PlacementChanged"/>.
    /// </summary>
    /// <param name="handle">The window.</param>
    /// <param name="stateChanged">Whether the state changed too.</param>
    public void PlacementChanged(WindowHandle handle, bool stateChanged)
    {
        if (stateChanged)
        {
            // The effect that the write runs asks for the state the window has, which does nothing.
            Options.State?.Set(handle.Placement.State);
        }

        if (Options.PlacementChanged is { } changed && handle.IsOpen)
        {
            WindowPlacement placement = handle.Placement;
            RunInOpener(() => changed(placement));
        }
    }

    /// <summary>
    /// Shows the window; a modal one takes the input from its owner first. It is not called in the reactive flow, as both make the OS
    /// call the app's windows back.
    /// </summary>
    /// <param name="show">What shows the window.</param>
    public void Show(Action show)
    {
        if (Options.IsModal && !_disabledOwner)
        {
            _disabledOwner = true;
            Owner.AddModal();
        }

        try
        {
            show();
        }
        catch
        {
            // The window closes: its owner takes input again.
            EnableOwner();
            throw;
        }
    }

    /// <summary>
    /// Takes that the window closed: a modal one gives its owner the input back before the OS's window goes, so that the OS activates
    /// the owner and not another app's window.
    /// </summary>
    public void Closed()
    {
        EnableOwner();
        if (_next is { } next)
        {
            _next = null;

            // The window to move to may have closed while the modal one waited for its answer: a closed one opens no window.
            if (!next.IsGone)
            {
                Owner = next;
            }
        }
    }

    /// <summary>
    /// Writes to the signal that the user, or the OS, closed the window.
    /// </summary>
    public void WriteClosed() => _isOpen.Set(false);

    /// <summary>
    /// Takes the window from the element of the old tree, once a rebuild has made every root and none threw. The rebuild takes every
    /// window before it disposes an old tree, whose elements close the windows they still have.
    /// </summary>
    internal void Take()
    {
        if (_taken is not { } open || open.Core.Owned is not { } before)
        {
            return;
        }

        _taken = null;
        _handle = open;
        _disabledOwner = before._disabledOwner;
        before._handle = null;
        before._disabledOwner = false;
    }

    /// <summary>
    /// Gives the window what the signals hold now: the root function may have written to them, whose effects had no window yet.
    /// </summary>
    internal void FollowSignals()
    {
        if (_handle is { IsOpen: true } handle)
        {
            if (!_isOpen.Peek())
            {
                CloseWithoutAsking();
            }
            else
            {
                handle.SetSizeLimits(Options.SizeLimits?.Peek() ?? default);
                if (Options.State?.Peek() is { } state && state != handle.Placement.State)
                {
                    handle.SetState(state);
                }
            }
        }
    }

    private void EnableOwner()
    {
        if (_disabledOwner)
        {
            _disabledOwner = false;
            Owner.RemoveModal();
        }
    }

    private void Change(bool open)
    {
        if (!open)
        {
            CloseWithoutAsking();
        }
        else if (_handle is not { IsOpen: true } && !_waits && _taken is null)
        {
            if (KeptSignals.IsActive && TakeOver())
            {
                return;
            }

            _waits = true;
            OpenWithOwner();
        }
    }

    // Opens the window once its owner shows. The window may have another owner by then, which opens it.
    private void OpenWithOwner()
    {
        WindowCore owner = Owner;
        owner.WhenOwns(() =>
        {
            if (_waits && Owner == owner)
            {
                Open();
            }
        });
    }

    private void TakeNext()
    {
        WindowCore owner = _next!;
        _next = null;
        if (_handle is { IsOpen: true } handle)
        {
            handle.App.MoveOwnedWindow(handle, () => Owner = owner);
        }
        else
        {
            Owner = owner;
            if (_waits)
            {
                OpenWithOwner();
            }
        }
    }

    // On a hot reload, the window that the same Window element of the owner's old tree opened stays open, with its place on the screen
    // and its size, and its root is made again as its owner's is (design §2.13, "ホットリロード"). Closed and opened again, it would jump
    // back to where it opened first, and the windows it owns would come after the rebuild, without their signals. The window stays the
    // old element's until every root is made (Take): a rebuild that fails leaves it as it was.
    private bool TakeOver()
    {
        if (!HotReloadKeys.IsRebuilding || Owner.Handle is not { } owner)
        {
            return false;
        }

        foreach (WindowHandle open in owner.Owns)
        {
            if (open.Core.Owned is not { } before || before.Scope == Scope || !HotReloadKeys.HaveSameKey(before.Scope, Scope))
            {
                continue;
            }

            if (!open.Core.CanRebuild)
            {
                return false;
            }

            _taken = open;
            XylemUI.Scope.RunOutside(() => HotReload.MakeOwned(open.Core, this));
            return true;
        }

        return false;
    }

    private void Open()
    {
        _waits = false;
        _opens = true;
        try
        {
            _handle = Owner.Handle!.App.OpenOwnedWindow(this);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            // No call of the app's waits for the window. The signal stays true, which is what the app wrote; false and then true
            // open the window again.
            ErrorReporting.Report(exception, ExceptionSource.Window, XylemUI.Scope.NameOf(Scope));
            return;
        }
        finally
        {
            _opens = false;
            if (_next is { } next)
            {
                // The root function moved the part.
                MoveTo(next);
            }
        }

        FollowSignals();
    }

    // The app decided it already, so nobody is asked (design §6.0.1, "Signal で閉じる時").
    private void CloseWithoutAsking()
    {
        _waits = false;
        if (_handle is { IsOpen: true } handle)
        {
            // What the cleanups read is not the effect's.
            XylemUI.Scope.RunOutside(() => handle.App.CloseOwnedWindow(handle));
        }
    }

    private void RunInOpener(Action callback) => XylemUI.Scope.RunOutside(() => _ = XylemUI.Scope.Run(new ScopeHandle(_opener), callback));
}
