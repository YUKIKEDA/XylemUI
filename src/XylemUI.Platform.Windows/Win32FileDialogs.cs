using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Shows one window's file dialogs with the shell's <c>IFileOpenDialog</c> and <c>IFileSaveDialog</c> (design §6.0.3,
/// "ファイルのダイアログ"): each on a new thread in COM's single-threaded apartment, owned by the window, whose result is posted to
/// the UI thread's queue, where the task completes.
/// </summary>
/// <remarks>
/// The window's queue (<see cref="FileDialogQueue"/>) shows one dialog at a time, so this host has at most one open. While it is
/// open, a request of the OS or the app to destroy the window hides the window instead and destroys it once the dialog's thread has
/// returned (<see cref="DeferDestroy"/>), as GPUI waits for its dialog before <c>DestroyWindow</c> (<c>window.rs</c> lines 611 to
/// 631).
/// </remarks>
/// <param name="owner">The window that owns the dialogs.</param>
internal sealed class Win32FileDialogs(Win32Window owner) : IFileDialogHost
{
    private Win32FileDialog? _open;
    private bool _destroyAfter;

    /// <summary>
    /// Gets what runs on each dialog's thread before the dialog is made: the tests read the thread's apartment and DPI awareness.
    /// </summary>
    internal Action? DialogThreadStarted { get; init; }

    /// <summary>
    /// Gets what runs on a dialog's thread after each <c>IFileDialog::Close</c>, with its result: the tests say how a dialog that
    /// stayed open was asked to close.
    /// </summary>
    internal Action<int>? CloseAttempted { get; init; }

    /// <summary>
    /// Gets what runs on a dialog's thread just before each <c>IFileDialog::Close</c>: with <see cref="CloseAttempted"/>, the tests
    /// tell the time the timer's message waited from the time the call took (a night run of PR #1641 on a loaded PC: a first Close
    /// that returned 3.4 s after the dialog's first folder).
    /// </summary>
    internal Action? CloseCalling { get; init; }

    /// <summary>
    /// Gets what runs on a dialog's thread at its first folder, from when its Close takes effect; for the tests.
    /// </summary>
    internal Action? Ready { get; init; }

    /// <summary>
    /// Gets what runs on a dialog's thread when it posts a cancel to the dialog's window, or to a window in front of it, after a
    /// Close that succeeded left the dialog open, with what was posted to which window: the tests say how the dialog was closed.
    /// </summary>
    internal Action<string>? CancelPosted { get; init; }

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<string[]?> ShowAsync(FileDialogRequest request, CancellationToken close)
    {
        UiThread.VerifyAccess();

        // The host's queue, which it set when it started (design §2.12): the result is posted there.
        var dispatcher = (UiDispatcher)UiDispatcher.Current;
        var dialog = new Win32FileDialog(request, owner.Hwnd, dispatcher);
        var done = new TaskCompletionSource<string[]?>();
        dialog.Completed = () => Complete(dialog, done);
        dialog.Started = DialogThreadStarted;
        dialog.CloseAttempted = CloseAttempted;
        dialog.CloseCalling = CloseCalling;
        dialog.Ready = Ready;
        dialog.CancelPosted = CancelPosted;
        if (close.CanBeCanceled)
        {
            dialog.Registration = close.Register(static state => ((Win32FileDialog)state!).RequestClose(), dialog);
        }

        try
        {
            var thread = new Thread(dialog.Run) { IsBackground = true, Name = "XylemUI file dialog" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        catch (Exception exception) when (exception is OutOfMemoryException or ThreadStartException)
        {
            // The OS made no thread, or the runtime could not put it in the apartment (Thread.Start's documented failures).
            dialog.Registration.Dispose();
            return Task.FromException<string[]?>(exception);
        }

        _open = dialog;
        return done.Task;
    }

    /// <summary>
    /// Hides the window and keeps it until the open dialog's thread has returned, when one is open: the window asks it to close and
    /// destroys itself after (design §6.0.3, "持ち主の窓が閉じる時").
    /// </summary>
    /// <returns><see langword="true"/> when a dialog is open and the window must not be destroyed yet.</returns>
    [UiThreadOnly]
    public bool DeferDestroy()
    {
        // The open dialog and the destruction that waits for it are the UI thread's state, which Complete reads there.
        UiThread.VerifyAccess();
        if (_open is null)
        {
            return false;
        }

        _destroyAfter = true;
        _open.RequestClose();
        return true;
    }

    private void Complete(Win32FileDialog dialog, TaskCompletionSource<string[]?> done)
    {
        dialog.Registration.Dispose();
        _open = null;
        if (dialog.Error is { } error)
        {
            done.SetException(error);
        }
        else
        {
            done.SetResult(dialog.Paths);
        }

        if (_destroyAfter)
        {
            _destroyAfter = false;
            owner.Dispose();
        }
    }
}

/// <summary>
/// One file dialog and the thread it runs on.
/// </summary>
internal sealed unsafe class Win32FileDialog
{
    // How often the dialog's thread looks for a request to close while the OS's modal loop runs (design §6.0.3, "取り消し"; GPUI's
    // dialog.rs lines 175 to 194 use the same 100 ms).
    private const uint ClosePollMilliseconds = 100;

    // The ticks a close waits for the dialog's first folder before it tries anyway: a dialog that never reports one still closes.
    private const int ReadyWaitTicks = 20;

    // The ticks a Close that succeeded is asked again while Show has not returned: the safety net has an end.
    private const int RepeatTicks = 10;

    // The Closes that succeeded before the dialog is also cancelled through its window (PostCancel).
    private const int CancelAfterRepeats = 2;

    // The class of the close window, and its message: a registered message, so that a window that took the handle of a destroyed
    // close window ignores it.
    private const string CloseWindowClass = "XylemUI.FileDialogClose";
    private static readonly uint CloseMessage = RegisterCloseMessage();

    // The cancel the user's own gives: Show returns it, and the dialog has no result (Microsoft Learn's IModalWindow::Show).
    private static readonly HRESULT Cancelled = HRESULT_FROM_WIN32(TerraFX.Interop.Windows.ERROR.ERROR_CANCELLED);

    // The dialog of the calling thread, which the timer's callback closes; each dialog has a thread of its own.
    [ThreadStatic]
    private static Win32FileDialog? _current;

    private readonly FileDialogRequest _request;
    private readonly HWND _owner;
    private readonly UiDispatcher _dispatcher;
    private IFileDialog* _dialog;
    private volatile bool _closeRequested;

    // Set at the dialog's first OnFolderChange: from then its Close takes effect. A Close before that can return S_OK and leave the
    // dialog open (CI run 51276430533 of PR #1641: S_OK 63 ms after the window showed, and the dialog still open 10 s later). Read
    // on the thread that cancels too.
    private volatile bool _ready;

    // The message-only window of the dialog's thread, which takes CloseMessage while the dialog's modal loop runs (0 when there is
    // none). A posted message comes before the timer's WM_TIMER, which the system makes only when the thread's queue is empty: on
    // a loaded PC the first Close came 3.5 to 5.5 s after the first folder (a night run of PR #1641). The timer stays for the
    // dialog that reports no folder and for the repeated Close.
    private nint _closeWindow;
    private int _waitedTicks;
    private int _repeats;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32FileDialog"/> class.
    /// </summary>
    /// <param name="request">The dialog.</param>
    /// <param name="owner">The window that owns it.</param>
    /// <param name="dispatcher">The UI thread's queue, where the result is posted.</param>
    public Win32FileDialog(FileDialogRequest request, HWND owner, UiDispatcher dispatcher)
    {
        _request = request;
        _owner = owner;
        _dispatcher = dispatcher;
    }

    /// <summary>Gets or sets what runs on the UI thread once the dialog has closed.</summary>
    public Action Completed { get; set; } = null!;

    /// <summary>Gets or sets the registration of the token that closes the dialog.</summary>
    public CancellationTokenRegistration Registration { get; set; }

    /// <summary>Gets or sets what runs on the dialog's thread first (<see cref="Win32FileDialogs.DialogThreadStarted"/>).</summary>
    public Action? Started { get; set; }

    /// <summary>Gets or sets what runs on the dialog's thread after each close (<see cref="Win32FileDialogs.CloseAttempted"/>).</summary>
    public Action<int>? CloseAttempted { get; set; }

    /// <summary>Gets or sets what runs on the dialog's thread before each close (<see cref="Win32FileDialogs.CloseCalling"/>).</summary>
    public Action? CloseCalling { get; set; }

    /// <summary>Gets or sets what runs on the dialog's thread at its first folder (<see cref="Win32FileDialogs.Ready"/>).</summary>
    public Action? Ready { get; set; }

    /// <summary>Gets or sets what runs on the dialog's thread after a cancel is posted (<see cref="Win32FileDialogs.CancelPosted"/>).</summary>
    public Action<string>? CancelPosted { get; set; }

    /// <summary>Gets the chosen paths; <see langword="null"/> when the dialog closed without a choice.</summary>
    public string[]? Paths { get; private set; }

    /// <summary>Gets what the dialog failed with.</summary>
    public Exception? Error { get; private set; }

    /// <summary>
    /// Asks the dialog to close as the user's cancel does; from any thread. The dialog's thread closes it at its next look.
    /// </summary>
    public void RequestClose()
    {
        _closeRequested = true;

        // From the first folder the close is posted at once; before it, FolderChanged posts it.
        if (_ready)
        {
            PostClose();
        }
    }

    // Posts CloseMessage to the dialog thread's close window, if it has one still; from any thread.
    private void PostClose()
    {
        nint window = Volatile.Read(ref _closeWindow);
        if (window != 0)
        {
            _ = PostMessageW((HWND)window, CloseMessage, 0, 0);
        }
    }

    private static uint RegisterCloseMessage()
    {
        fixed (char* name = CloseWindowClass)
        {
            return RegisterWindowMessageW(name);
        }
    }

    // The close window's procedure, on the dialog's thread: CloseMessage closes the thread's dialog as a tick of the timer does.
    // After Show returned, the thread has no dialog (_current), and a message that came late does nothing. A dialog in front (the
    // question whether to replace a file) runs its own modal loop, which dispatches this message here, to this window, not to
    // the question: the close then goes the same way as the timer's.
    [UnmanagedCallersOnly]
    private static LRESULT CloseWindowProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message == CloseMessage)
        {
            _current?.Tick();
            return 0;
        }

        return DefWindowProcW(window, message, wParam, lParam);
    }

    /// <summary>
    /// The thread's body: the result goes to the UI thread's queue, and the task completes there (design §2.12).
    /// </summary>
    public void Run()
    {
        try
        {
            Started?.Invoke();
            Paths = Show();
        }
        catch (Exception exception)
        {
            Error = exception;
        }

        _dispatcher.PostCallback(static state => ((Win32FileDialog)state!).Completed(), this);
    }

    [UnmanagedCallersOnly]
    private static void OnTimer(HWND window, uint message, nuint id, uint time) => _current?.Tick();

    // One look at the close request, from the timer or from CloseMessage.
    private void Tick()
    {
        // The timer's message comes when the dialog's loop is idle; CloseMessage comes as soon as the loop takes it. A close
        // waits for the dialog's first folder (_ready), or tries anyway after ReadyWaitTicks; a Close that failed is asked again,
        // and one that succeeded only RepeatTicks more times.
        if (!_closeRequested || _dialog == null || _repeats > RepeatTicks)
        {
            return;
        }

        if (!_ready && ++_waitedTicks < ReadyWaitTicks)
        {
            return;
        }

        CloseCalling?.Invoke();
        HRESULT result = _dialog->Close(Cancelled);
        if (result.SUCCEEDED)
        {
            _repeats++;
        }

        CloseAttempted?.Invoke(result.Value);

        // A Close that succeeded can leave the dialog open on a runner of GitHub Actions (run 51295729095 of PR #1641: S_OK every
        // 100 ms for 10 s, long after the first folder, the window visible and enabled, nothing in front of it). From the second
        // such Close, the dialog is cancelled as the user's Cancel or Esc is: a WM_COMMAND of IDCANCEL to its window, or WM_CLOSE to
        // the window in front of it (the question whether to replace a file) first.
        if (result.SUCCEEDED && _repeats >= CancelAfterRepeats)
        {
            PostCancel();
        }
    }

    // Posts the cancel to the dialog's window (IOleWindow), or to the enabled window it owns, in front of it.
    private void PostCancel()
    {
        IOleWindow* ole = null;
        Guid iid = __uuidof<IOleWindow>();
        if (_dialog->QueryInterface(&iid, (void**)&ole) < 0)
        {
            CancelPosted?.Invoke("no IOleWindow");
            return;
        }

        try
        {
            HWND window;
            if (ole->GetWindow(&window) < 0 || window == HWND.NULL)
            {
                CancelPosted?.Invoke("no window");
                return;
            }

            HWND front = GetWindow(window, GW_ENABLEDPOPUP);
            if (front != HWND.NULL && front != window)
            {
                _ = PostMessageW(front, WM.WM_CLOSE, 0, 0);
                CancelPosted?.Invoke("WM_CLOSE to the window in front");
            }
            else
            {
                _ = PostMessageW(window, WM.WM_COMMAND, IDCANCEL, 0);
                CancelPosted?.Invoke("IDCANCEL to the dialog");
            }
        }
        finally
        {
            _ = ole->Release();
        }
    }

    /// <summary>
    /// Notes the dialog's folder change on its thread (<see cref="FileDialogEvents"/>): from its first, a Close takes effect.
    /// </summary>
    internal static void FolderChanged()
    {
        if (_current is { _ready: false } dialog)
        {
            dialog._ready = true;
            dialog.Ready?.Invoke();

            // A close asked before the first folder is posted now, not called from inside the dialog's event.
            if (dialog._closeRequested)
            {
                dialog.PostClose();
            }
        }
    }

    // Two FNV-1a hashes of the text, which name the dialog's remembered state apart from the other names (design §6.0.3, "項目").
    private static Guid ClientGuid(string text)
    {
        Span<byte> bytes = stackalloc byte[16];
        ulong first = 14695981039346656037UL;
        ulong second = 1099511628211UL * 31;
        foreach (char c in text)
        {
            first = (first ^ c) * 1099511628211UL;
            second = ((second ^ c) * 1099511628211UL) + 0x9E3779B97F4A7C15UL;
        }

        BitConverter.TryWriteBytes(bytes, first);
        BitConverter.TryWriteBytes(bytes[8..], second);
        return new Guid(bytes);
    }

    private static IShellItem* Folder(string path)
    {
        Guid iid = __uuidof<IShellItem>();
        IShellItem* item = null;
        fixed (char* name = path)
        {
            // A folder that does not exist is left out, as the Windows App SDK's pickers leave it (PickerCommon.cpp, TryParseFolderItem).
            return SHCreateItemFromParsingName(name, null, &iid, (void**)&item).SUCCEEDED ? item : null;
        }
    }

    private static string PathOf(IShellItem* item)
    {
        char* name = null;
        Com.ThrowIfFailed(item->GetDisplayName(SIGDN.SIGDN_FILESYSPATH, &name), "IShellItem::GetDisplayName");
        try
        {
            return new string(name);
        }
        finally
        {
            CoTaskMemFree(name);
        }
    }

    // Makes the dialog, sets it from the request, shows it owned by the window, and reads what the user chose.
    private string[]? Show()
    {
        bool save = _request.Kind == FileDialogKind.SaveFile;
        Guid clsid = save ? __uuidof<FileSaveDialog>() : __uuidof<FileOpenDialog>();
        Guid iid = save ? __uuidof<IFileSaveDialog>() : __uuidof<IFileOpenDialog>();
        IFileDialog* dialog = null;
        Com.ThrowIfFailed(CoCreateInstance(&clsid, null, (uint)CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&dialog), "CoCreateInstance");
        nuint timer = 0;
        FileDialogEvents* events = FileDialogEvents.Create();
        uint cookie = 0;
        try
        {
            _dialog = dialog;
            Set(dialog);
            Com.ThrowIfFailed(dialog->Advise((IFileDialogEvents*)events, &cookie), "IFileDialog::Advise");
            _current = this;
            timer = SetTimer(HWND.NULL, 0, ClosePollMilliseconds, &OnTimer);

            // Without the window, the timer alone closes the dialog, as before.
            Volatile.Write(ref _closeWindow, (nint)MessageWindow.Create(CloseWindowClass, out _, &CloseWindowProcedure));

            // A request that came after the thread started and before the dialog shows keeps it from showing.
            if (_closeRequested)
            {
                return null;
            }

            HRESULT shown = dialog->Show(_owner);
            if (shown == Cancelled)
            {
                return null;
            }

            Com.ThrowIfFailed(shown, "IFileDialog::Show");
            return _request.Multiple ? Results((IFileOpenDialog*)dialog) : [Result(dialog)];
        }
        finally
        {
            if (timer != 0)
            {
                _ = KillTimer(HWND.NULL, timer);
            }

            _current = null;
            _dialog = null;
            nint closeWindow = Interlocked.Exchange(ref _closeWindow, 0);
            if (closeWindow != 0)
            {
                _ = DestroyWindow((HWND)closeWindow);
            }

            if (cookie != 0)
            {
                _ = dialog->Unadvise(cookie);
            }

            _ = dialog->Release();
            _ = ((IUnknown*)events)->Release();
        }
    }

    private void Set(IFileDialog* dialog)
    {
        uint options;
        Com.ThrowIfFailed(dialog->GetOptions(&options), "IFileDialog::GetOptions");

        // Every result has a path: an item outside the file system, as on a phone, cannot be picked (design §6.0.3, "結果").
        options |= (uint)FILEOPENDIALOGOPTIONS.FOS_FORCEFILESYSTEM;
        if (_request.Kind is FileDialogKind.PickFolder or FileDialogKind.PickFolders)
        {
            options |= (uint)FILEOPENDIALOGOPTIONS.FOS_PICKFOLDERS;
        }

        if (_request.Multiple)
        {
            options |= (uint)FILEOPENDIALOGOPTIONS.FOS_ALLOWMULTISELECT;
        }

        if (_request.Kind == FileDialogKind.SaveFile && !_request.ShowOverwritePrompt)
        {
            options &= ~(uint)FILEOPENDIALOGOPTIONS.FOS_OVERWRITEPROMPT;
        }

        Com.ThrowIfFailed(dialog->SetOptions(options), "IFileDialog::SetOptions");
        fixed (char* title = _request.Title)
        {
            if (title is not null)
            {
                Com.ThrowIfFailed(dialog->SetTitle(title), "IFileDialog::SetTitle");
            }
        }

        fixed (char* commit = _request.CommitButtonText)
        {
            if (commit is not null)
            {
                Com.ThrowIfFailed(dialog->SetOkButtonLabel(commit), "IFileDialog::SetOkButtonLabel");
            }
        }

        fixed (char* name = _request.SuggestedFileName)
        {
            if (name is not null)
            {
                Com.ThrowIfFailed(dialog->SetFileName(name), "IFileDialog::SetFileName");
            }
        }

        // IFileDialog takes the extension without its dot (Microsoft Learn's SetDefaultExtension).
        fixed (char* extension = _request.DefaultFileExtension?[1..])
        {
            if (extension is not null)
            {
                Com.ThrowIfFailed(dialog->SetDefaultExtension(extension), "IFileDialog::SetDefaultExtension");
            }
        }

        SetTypes(dialog);
        if (_request.SuggestedStartFolder is { } start && Folder(start) is var startItem && startItem is not null)
        {
            try
            {
                Com.ThrowIfFailed(dialog->SetDefaultFolder(startItem), "IFileDialog::SetDefaultFolder");
            }
            finally
            {
                _ = startItem->Release();
            }
        }

        if (_request.SuggestedFolder is { } always && Folder(always) is var folderItem && folderItem is not null)
        {
            try
            {
                Com.ThrowIfFailed(dialog->SetFolder(folderItem), "IFileDialog::SetFolder");
            }
            finally
            {
                _ = folderItem->Release();
            }
        }

        if (_request.SettingsIdentifier is { } settings)
        {
            // The app's distinct text, then the name, as the Windows App SDK's pickers hash them (PickerCommon.cpp lines 680 to 691).
            Guid client = ClientGuid((Environment.ProcessPath ?? string.Empty) + "|" + settings);
            Com.ThrowIfFailed(dialog->SetClientGuid(&client), "IFileDialog::SetClientGuid");
        }
    }

    private void SetTypes(IFileDialog* dialog)
    {
        IReadOnlyList<FileTypeChoice> choices = _request.FileTypeChoices;
        if (choices.Count == 0)
        {
            return;
        }

        // The specs point into pinned strings until SetFileTypes has copied them.
        var handles = new GCHandle[choices.Count * 2];
        var specs = new COMDLG_FILTERSPEC[choices.Count];
        try
        {
            for (int i = 0; i < choices.Count; i++)
            {
                handles[2 * i] = GCHandle.Alloc(choices[i].Name, GCHandleType.Pinned);
                handles[(2 * i) + 1] = GCHandle.Alloc(string.Join(';', choices[i].Patterns), GCHandleType.Pinned);
                specs[i].pszName = (char*)handles[2 * i].AddrOfPinnedObject();
                specs[i].pszSpec = (char*)handles[(2 * i) + 1].AddrOfPinnedObject();
            }

            fixed (COMDLG_FILTERSPEC* first = specs)
            {
                Com.ThrowIfFailed(dialog->SetFileTypes((uint)specs.Length, first), "IFileDialog::SetFileTypes");
            }

            // The index is 1-based (Microsoft Learn's SetFileTypeIndex).
            Com.ThrowIfFailed(dialog->SetFileTypeIndex((uint)_request.InitialFileTypeIndex + 1), "IFileDialog::SetFileTypeIndex");
        }
        finally
        {
            foreach (GCHandle handle in handles)
            {
                if (handle.IsAllocated)
                {
                    handle.Free();
                }
            }
        }
    }

    private static string Result(IFileDialog* dialog)
    {
        IShellItem* item = null;
        Com.ThrowIfFailed(dialog->GetResult(&item), "IFileDialog::GetResult");
        try
        {
            return PathOf(item);
        }
        finally
        {
            _ = item->Release();
        }
    }

    private static string[] Results(IFileOpenDialog* dialog)
    {
        IShellItemArray* items = null;
        Com.ThrowIfFailed(dialog->GetResults(&items), "IFileOpenDialog::GetResults");
        try
        {
            uint count;
            Com.ThrowIfFailed(items->GetCount(&count), "IShellItemArray::GetCount");
            var paths = new string[count];
            for (uint i = 0; i < count; i++)
            {
                IShellItem* item = null;
                Com.ThrowIfFailed(items->GetItemAt(i, &item), "IShellItemArray::GetItemAt");
                try
                {
                    paths[i] = PathOf(item);
                }
                finally
                {
                    _ = item->Release();
                }
            }

            return paths;
        }
        finally
        {
            _ = items->Release();
        }
    }
}
