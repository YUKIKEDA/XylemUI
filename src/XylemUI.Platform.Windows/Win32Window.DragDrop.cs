using System.Numerics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <content>
/// OLE's drag and drop (design §7, "Drag and drop", row DD1): the window's drop target, which hands a drag from the OS to the input
/// as a drag of <see cref="DroppedFiles"/> or <see cref="DroppedText"/>, and the drag the input hands to the OS.
/// </content>
public sealed unsafe partial class Win32Window
{
    private const uint WmTimer = WM.WM_TIMER;

    // The timer that runs the frames while OLE's DoDragDrop runs its own loop, in which the message loop's frame clock is not waited
    // on (design §2.11.1). The id is the window's own.
    private const nuint DragFrameTimer = 0xD7A6;
    private const uint DragFrameMilliseconds = 16;

    // The size of DROPFILES (shlobj_core.h): pFiles, pt, fNC, fWide.
    private const int DropFilesSize = 20;

    private OleDropTarget* _dropTarget;
    private IDropTargetHelper* _dropHelper;
    private bool _dropRegistered;

    // The OS's drag over the window, from its enter to its leave or drop: its data object, with a reference of the window's; whether it is
    // the app's own; the value read from it; and whether the input has it as a drag of the app, which it has not while it is over a view.
    private IDataObject* _osDragData;
    private bool _osDragOwn;
    private object? _osDragValue;
    private bool _osDragInInput;

    /// <summary>
    /// Gets or sets what the drags from the OS over the window are handed to: the window's input (design §7, "Drag and drop").
    /// </summary>
    internal IExternalDropTarget? ExternalDrops { get; set; }

    // The clipboard format that marks a drag of this app in its data object (design §6.0.1, "窓をまたぐドラッグ"): the process and the
    // number of the drag, so that a window of the app that the OS's drag comes over knows it as the app's own. Registered once.
    private static readonly ushort OwnDragFormat = RegisterOwnDragFormat();

    // The number of the drags handed to the OS, and of the one it runs now; 0 while it runs none. The UI thread's.
    private static long _ownDrags;
    private static long _ownDragRunning;

    /// <summary>
    /// Gets or sets what runs a drag that the OS has and waits for its end: <c>DoDragDrop</c>, or a test's stand-in, as a real drag
    /// needs a pressed mouse button.
    /// </summary>
    internal static delegate* managed<IDataObject*, IDropSource*, uint, uint*, int> DragRunner { get; set; } = &RunDrag;

    /// <summary>
    /// Hands a drag that left the window to the OS (design §7, "Drag and drop", "Out to the OS"): a data object of the shell
    /// (<c>SHCreateDataObject</c>, which takes any format by <c>SetData</c>) holding the files as <c>CF_HDROP</c> and the text as
    /// <c>CF_UNICODETEXT</c>, and <c>DoDragDrop</c> with the window's drop source. A timer runs the frames meanwhile.
    /// </summary>
    /// <param name="data">What the value is outside the app.</param>
    /// <param name="allowed">The effects the source allows.</param>
    /// <returns>The effect the drop chose, or <see cref="DragEffects.None"/>.</returns>
    [UiThreadOnly]
    public DragEffects StartExternalDrag(ExternalDragData data, DragEffects allowed)
    {
        ArgumentNullException.ThrowIfNull(data);
        UiThread.VerifyAccess();
        IDataObject* dataObject = CreateDataObject(data);
        if (dataObject is null)
        {
            return DragEffects.None;
        }

        OleDropSource* source = null;
        try
        {
            // An object that does not take the mark comes back as a drop from the OS.
            _ownDragRunning = ++_ownDrags;
            ReadOnlySpan<long> mark = [Environment.ProcessId, _ownDragRunning];
            _ = SetGlobal(dataObject, OwnDragFormat, MemoryMarshal.AsBytes(mark));
            source = OleDropSource.Create();
            _ = SetTimer(_hwnd, DragFrameTimer, DragFrameMilliseconds, null);
            uint effect = 0;
            WorkKind waiting = UiWork.Pause();
            int result = DragRunner(dataObject, (IDropSource*)source, (uint)allowed, &effect);
            UiWork.Resume(waiting);
            return result == Ole.DragDropDrop ? (DragEffects)(effect & (uint)allowed) : DragEffects.None;
        }
        finally
        {
            _ownDragRunning = 0;
            _ = KillTimer(_hwnd, DragFrameTimer);
            if (source is not null)
            {
                OleDropSource.Release(source);
            }

            Com.Release(ref dataObject);
        }
    }

    private static int RunDrag(IDataObject* data, IDropSource* source, uint allowed, uint* effect) => DoDragDrop(data, source, allowed, effect);

    /// <summary>
    /// Makes a data object of the shell (<c>SHCreateDataObject</c>) holding the files as <c>CF_HDROP</c> and the text as
    /// <c>CF_UNICODETEXT</c>; <see langword="null"/> when it cannot be made or holds neither. The caller releases it.
    /// </summary>
    /// <param name="data">The files and the text.</param>
    /// <returns>The data object with one reference, or <see langword="null"/>.</returns>
    internal static IDataObject* CreateDataObject(ExternalDragData data)
    {
        IDataObject* dataObject = null;
        Guid iid = __uuidof<IDataObject>();
        if (SHCreateDataObject(null, 0, null, null, &iid, (void**)&dataObject) < 0)
        {
            return null;
        }

        bool any = false;
        if (data.Files is { Count: > 0 } files)
        {
            any |= SetGlobal(dataObject, CF.CF_HDROP, DropFiles(files));
        }

        if (data.Text is { } text)
        {
            any |= SetGlobal(dataObject, CF.CF_UNICODETEXT, MemoryMarshal.AsBytes((text + '\0').AsSpan()).ToArray());
        }

        if (!any)
        {
            Com.Release(ref dataObject);
        }

        return dataObject;
    }

    /// <summary>
    /// Returns whether a data object is the one of the app's drag that the OS runs now.
    /// </summary>
    /// <param name="data">The data object.</param>
    /// <returns>Whether it is; <see langword="false"/> for a drag of another process, or of an earlier one of this process.</returns>
    internal static bool IsOwnDrag(IDataObject* data)
    {
        if (_ownDragRunning == 0)
        {
            return false;
        }

        var format = new FORMATETC
        {
            cfFormat = OwnDragFormat,
            dwAspect = (uint)DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = (uint)TYMED.TYMED_HGLOBAL,
        };
        STGMEDIUM medium;
        if (data->GetData(&format, &medium) < 0)
        {
            return false;
        }

        try
        {
            if (!HoldsMemory(medium) || GlobalSize(medium.hGlobal) < 2 * sizeof(long))
            {
                return false;
            }

            long* mark = (long*)GlobalLock(medium.hGlobal);
            if (mark is null)
            {
                return false;
            }

            bool own = mark[0] == Environment.ProcessId && mark[1] == _ownDragRunning;
            _ = GlobalUnlock(medium.hGlobal);
            return own;
        }
        finally
        {
            ReleaseStgMedium(&medium);
        }
    }

    private static ushort RegisterOwnDragFormat()
    {
        fixed (char* name = "XylemUI.Drag")
        {
            return (ushort)RegisterClipboardFormatW(name);
        }
    }

    /// <summary>
    /// Returns what a data object holds as a dropped value: <see cref="DroppedFiles"/> from <c>CF_HDROP</c>, read with
    /// <c>DragQueryFileW</c>, else <see cref="DroppedText"/> from <c>CF_UNICODETEXT</c>, else <see langword="null"/>.
    /// </summary>
    /// <param name="data">The data object.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    internal static object? ReadDropped(IDataObject* data)
    {
        var format = new FORMATETC
        {
            cfFormat = CF.CF_HDROP,
            dwAspect = (uint)DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = (uint)TYMED.TYMED_HGLOBAL,
        };
        STGMEDIUM medium;
        if (data->GetData(&format, &medium) >= 0)
        {
            try
            {
                if (HoldsMemory(medium))
                {
                    var drop = (HDROP)(void*)medium.hGlobal;
                    uint count = DragQueryFileW(drop, uint.MaxValue, null, 0);
                    var paths = new string[count];
                    for (uint i = 0; i < count; i++)
                    {
                        uint length = DragQueryFileW(drop, i, null, 0);
                        var path = new char[length + 1];
                        fixed (char* buffer = path)
                        {
                            _ = DragQueryFileW(drop, i, buffer, length + 1);
                        }

                        paths[i] = new string(path, 0, (int)length);
                    }

                    return new DroppedFiles(paths);
                }
            }
            finally
            {
                ReleaseStgMedium(&medium);
            }
        }

        format.cfFormat = CF.CF_UNICODETEXT;
        if (data->GetData(&format, &medium) >= 0)
        {
            try
            {
                return HoldsMemory(medium) && Win32Clipboard.ReadText(medium.hGlobal) is { } text ? new DroppedText(text) : null;
            }
            finally
            {
                ReleaseStgMedium(&medium);
            }
        }

        return null;
    }

    // Whether a medium is the global memory that was asked for: another process fills it, and may give another kind or no block.
    private static bool HoldsMemory(in STGMEDIUM medium) => medium.tymed == (uint)TYMED.TYMED_HGLOBAL && medium.hGlobal != HGLOBAL.NULL;

    /// <summary>
    /// Returns the bytes of a <c>CF_HDROP</c>: a <c>DROPFILES</c> of wide paths, each ended by a null, and a null after the last.
    /// </summary>
    /// <param name="files">The files' full paths.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] DropFiles(IReadOnlyList<string> files)
    {
        int chars = 1;
        foreach (string file in files)
        {
            chars += file.Length + 1;
        }

        var bytes = new byte[DropFilesSize + (chars * sizeof(char))];
        BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), DropFilesSize);
        BitConverter.TryWriteBytes(bytes.AsSpan(16, 4), 1);
        Span<char> text = MemoryMarshal.Cast<byte, char>(bytes.AsSpan(DropFilesSize));
        int at = 0;
        foreach (string file in files)
        {
            file.AsSpan().CopyTo(text[at..]);
            at += file.Length + 1;
        }

        return bytes;
    }

    // Puts bytes in movable global memory into the data object as one format; the object owns the memory once SetData succeeds.
    private static bool SetGlobal(IDataObject* data, ushort format, ReadOnlySpan<byte> bytes)
    {
        HGLOBAL memory = GlobalAlloc(GMEM.GMEM_MOVEABLE, (nuint)bytes.Length);
        if (memory == HGLOBAL.NULL)
        {
            return false;
        }

        void* at = GlobalLock(memory);
        if (at is null)
        {
            _ = GlobalFree(memory);
            return false;
        }

        bytes.CopyTo(new Span<byte>(at, bytes.Length));
        _ = GlobalUnlock(memory);
        var formatEtc = new FORMATETC
        {
            cfFormat = format,
            dwAspect = (uint)DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = (uint)TYMED.TYMED_HGLOBAL,
        };
        var medium = new STGMEDIUM { tymed = (uint)TYMED.TYMED_HGLOBAL };
        medium.hGlobal = memory;
        if (data->SetData(&formatEtc, &medium, BOOL.TRUE) < 0)
        {
            _ = GlobalFree(memory);
            return false;
        }

        return true;
    }

    // Registers the window's drop target, and makes the shell's helper that draws a drag's image over it. With no OLE on the thread
    // (a thread not in a single-threaded apartment), RegisterDragDrop fails and the window takes no drops.
    private void CreateDropTarget(HWND hwnd)
    {
        OleDropTarget* target = OleDropTarget.Create(_id);
        if (RegisterDragDrop(hwnd, (IDropTarget*)target) < 0)
        {
            OleDropTarget.Release(target);
            return;
        }

        _dropTarget = target;
        _dropRegistered = true;
        Guid clsid = Ole.DragDropHelper;
        Guid iid = __uuidof<IDropTargetHelper>();
        IDropTargetHelper* helper = null;
        if (CoCreateInstance(&clsid, null, (uint)CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&helper) >= 0)
        {
            _dropHelper = helper;
        }
    }

    private void DestroyDropTarget(HWND hwnd)
    {
        EndOsDrag();
        if (_dropRegistered)
        {
            _ = RevokeDragDrop(hwnd);
            _dropRegistered = false;
        }

        Com.Release(ref _dropHelper);
        if (_dropTarget is not null)
        {
            OleDropTarget.Release(_dropTarget);
            _dropTarget = null;
        }
    }

    /// <summary>
    /// A drag from the OS came over the window (<c>IDropTarget::DragEnter</c>): its value is read, and the input starts a drag of it, or
    /// goes on with the app's own drag that the OS runs; over a native view the view gets the OS's data instead (design §5.0.6,
    /// "OS からのドロップ"). The shell's helper draws the drag's image.
    /// </summary>
    /// <param name="data">The drag's data object.</param>
    /// <param name="keyState">The key state.</param>
    /// <param name="point">The point on the screen.</param>
    /// <param name="allowed">The effects the OS's source allows.</param>
    /// <returns>The effect a drop would choose now.</returns>
    internal uint DropEnter(IDataObject* data, uint keyState, POINTL point, uint allowed)
    {
        EndOsDrag();
        _osDragData = data;
        _ = data->AddRef();
        _osDragOwn = IsOwnDrag(data);
        _osDragValue = _osDragOwn ? null : ReadDropped(data);
        uint effect = RouteOsDrag(NativeViewDropKind.Over, keyState, point, allowed);
        if (_dropHelper is not null)
        {
            var at = new POINT { x = point.x, y = point.y };
            _ = _dropHelper->DragEnter(_hwnd, data, &at, effect);
        }

        return effect;
    }

    /// <summary>
    /// The drag from the OS moved (<c>IDropTarget::DragOver</c>).
    /// </summary>
    /// <param name="keyState">The key state.</param>
    /// <param name="point">The point on the screen.</param>
    /// <param name="allowed">The effects the OS's source allows.</param>
    /// <returns>The effect a drop would choose now.</returns>
    internal uint DropOver(uint keyState, POINTL point, uint allowed)
    {
        uint effect = RouteOsDrag(NativeViewDropKind.Over, keyState, point, allowed);
        if (_dropHelper is not null)
        {
            var at = new POINT { x = point.x, y = point.y };
            _ = _dropHelper->DragOver(&at, effect);
        }

        return effect;
    }

    /// <summary>
    /// The drag from the OS left the window, or was cancelled (<c>IDropTarget::DragLeave</c>).
    /// </summary>
    internal void DropLeave()
    {
        _ = RouteOsDrag(NativeViewDropKind.Leave, 0, default, 0);
        EndOsDrag();
        if (_dropHelper is not null)
        {
            _ = _dropHelper->DragLeave();
        }
    }

    /// <summary>
    /// The drag from the OS dropped on the window (<c>IDropTarget::Drop</c>).
    /// </summary>
    /// <param name="data">The drag's data object.</param>
    /// <param name="keyState">The key state.</param>
    /// <param name="point">The point on the screen.</param>
    /// <param name="allowed">The effects the OS's source allows.</param>
    /// <returns>The effect the drop chose.</returns>
    internal uint DropDrop(IDataObject* data, uint keyState, POINTL point, uint allowed)
    {
        uint effect = RouteOsDrag(NativeViewDropKind.Drop, keyState, point, allowed);
        EndOsDrag();
        if (_dropHelper is not null)
        {
            var at = new POINT { x = point.x, y = point.y };
            _ = _dropHelper->Drop(data, &at, effect);
        }

        return effect;
    }

    // Gives one of the OS's calls to the native view in front at the point, else to the input as a drag of the app: the drag of the app
    // starts when the point first leaves the views, and ends when it comes over one (design §5.0.6, "OS からのドロップ").
    private uint RouteOsDrag(NativeViewDropKind kind, uint keyState, POINTL point, uint allowed)
    {
        if (ExternalDrops is not { } target)
        {
            return 0;
        }

        (int x, int y) = kind == NativeViewDropKind.Leave ? default : ClientPoint(point);
        if (!_osDragOwn && target.DropOnNativeView(kind, (nint)_osDragData, (int)keyState, x, y, (DragEffects)(allowed & 7)) is { } viewEffect)
        {
            if (_osDragInInput)
            {
                _osDragInInput = false;
                target.DropLeave();
            }

            return (uint)viewEffect & allowed;
        }

        KeyModifiers modifiers = Ole.Modifiers(keyState);
        switch (kind)
        {
            case NativeViewDropKind.Leave:
                if (_osDragInInput)
                {
                    _osDragInInput = false;
                    target.DropLeave();
                }

                return 0;
            case NativeViewDropKind.Drop:
                if (!_osDragInInput && !EnterInput(target, x, y, allowed, modifiers, out _))
                {
                    return 0;
                }

                _osDragInInput = false;
                return (uint)target.Drop(x, y, modifiers) & allowed;
            default:
                if (!_osDragInInput)
                {
                    return EnterInput(target, x, y, allowed, modifiers, out DragEffects entered) ? (uint)entered & allowed : 0;
                }

                return (uint)target.DropOver(x, y, modifiers) & allowed;
        }
    }

    // Starts the input's drag of the OS's drag: the app's own drag, or the value read at the enter. Returns whether it started.
    private bool EnterInput(IExternalDropTarget target, int x, int y, uint allowed, KeyModifiers modifiers, out DragEffects effect)
    {
        if (_osDragOwn)
        {
            effect = target.DropReturn(x, y, modifiers);
        }
        else if (_osDragValue is { } value)
        {
            effect = target.DropEnter(value, x, y, (DragEffects)(allowed & 7), modifiers);
        }
        else
        {
            effect = DragEffects.None;
            return false;
        }

        _osDragInInput = true;
        return true;
    }

    private void EndOsDrag()
    {
        _osDragInInput = false;
        _osDragOwn = false;
        _osDragValue = null;
        Com.Release(ref _osDragData);
    }

    // While OLE's DoDragDrop runs its loop, the timer runs the frames waiting, every window's (design §2.11.1).
    private static bool HandleDragFrameTimer(uint message, WPARAM wParam)
    {
        if (message != WmTimer || (nuint)wParam != DragFrameTimer)
        {
            return false;
        }

        Win32MessageLoop.RunPendingFrames();
        return true;
    }

    /// <summary>
    /// Returns a point of the client area as a point of the screen, in physical pixels (<c>ClientToScreen</c>).
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns>The point of the screen.</returns>
    internal Vector2 ToScreen(Vector2 point)
    {
        var at = new POINT { x = (int)point.X, y = (int)point.Y };
        _ = ClientToScreen(_hwnd, &at);
        return new Vector2(at.x, at.y);
    }

    /// <summary>
    /// Returns a point of the screen as a point of the client area, in physical pixels (<c>ScreenToClient</c>).
    /// </summary>
    /// <param name="point">The point of the screen.</param>
    /// <returns>The point.</returns>
    internal Vector2 ToClient(Vector2 point)
    {
        (int x, int y) = ClientPoint(new POINTL { x = (int)point.X, y = (int)point.Y });
        return new Vector2(x, y);
    }

    // A point on the screen, in the window's client area.
    private (int X, int Y) ClientPoint(POINTL point)
    {
        var at = new POINT { x = point.x, y = point.y };
        _ = ScreenToClient(_hwnd, &at);
        return (at.x, at.y);
    }
}
