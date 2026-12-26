using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The runs of the app's code that a real window's messages begin (design §12.6). The tests make windows, so they are a class of their
// own: UiWorkEntryTests makes none.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class UiWorkWindowTests(UiThreadFixture ui)
{
    [ThreadStatic]
    private static List<WorkKind>? _duringMenu;

    [ThreadStatic]
    private static List<WorkKind>? _duringDrag;

    /// <summary>
    /// What a window's message runs is inside a run of the message's kind, and nothing is left running after it, with the system menu's
    /// wait outside every run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with the title bar the tree draws, whose message hook notes the kind of the run that goes on; the menu's tracking
    ///   replaced by one that notes it too.
    ///
    /// Steps:
    /// - Send a mouse move, a key, a character, and a close, which the hook takes; then a right click of the bar.
    ///
    /// Expected:
    /// - The pointer, the key, the text, and the window; no run while the menu waits, and none at the end.
    /// </remarks>
    [Fact]
    public void Messages_RunInTheirKind() =>
        ui.Invoke(() =>
        {
            delegate* managed<HMENU, int, int, HWND, uint> tracker = Win32Window.MenuTracker;
            UiWork? before = UiWork.Current;
            List<WorkKind> kinds = [];
            _duringMenu = [];
            try
            {
                using var window = new Win32Window("work", 300, 200, TitleBarKind.Custom);
                window.WindowControlHitTest = static (_, _) => WindowControlArea.Drag;
                Win32Window.MenuTracker = &NoteMenu;
                UiWork.Current = new UiWork();
                window.MessageHook = (_, message) =>
                {
                    if (message is WM.WM_MOUSEMOVE or WM.WM_KEYDOWN or WM.WM_CHAR or WM.WM_CLOSE)
                    {
                        kinds.Add(Running());
                        return true;
                    }

                    return false;
                };

                foreach (uint message in (uint[])[WM.WM_MOUSEMOVE, WM.WM_KEYDOWN, WM.WM_CHAR, WM.WM_CLOSE])
                {
                    _ = SendMessageW(window.Hwnd, message, 0, 0);
                }

                window.MessageHook = null;
                _ = SendMessageW(window.Hwnd, WM.WM_NCRBUTTONUP, HTCAPTION, 0);

                Assert.Equal([WorkKind.Pointer, WorkKind.Key, WorkKind.Text, WorkKind.Window], kinds);
                Assert.Equal([WorkKind.None], _duringMenu);
                Assert.Equal(WorkKind.None, Running());
            }
            finally
            {
                UiWork.Current = before;
                Win32Window.MenuTracker = tracker;
                _duringMenu = null;
            }
        });

    /// <summary>
    /// A drag that the OS has is waited for outside every run: the user may hold it for seconds. What follows the drag is in the run of
    /// the message again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose message hook starts a drag of a text at a mouse move; what runs the drag is replaced by one that notes the kind
    ///   of the run that goes on, and that the drop copied.
    ///
    /// Steps:
    /// - Send a mouse move.
    ///
    /// Expected:
    /// - The pointer's run before the drag, none in it, and the pointer's after it; none at the end.
    /// </remarks>
    [Fact]
    public void Drag_IsWaitedForOutsideEveryRun() =>
        ui.Invoke(() =>
        {
            delegate* managed<IDataObject*, IDropSource*, uint, uint*, int> runner = Win32Window.DragRunner;
            UiWork? before = UiWork.Current;
            List<WorkKind> kinds = [];
            _duringDrag = [];
            try
            {
                using var window = new Win32Window("drag", 300, 200, TitleBarKind.System);
                Win32Window.DragRunner = &NoteDrag;
                UiWork.Current = new UiWork();
                window.MessageHook = (_, message) =>
                {
                    if (message != WM.WM_MOUSEMOVE)
                    {
                        return false;
                    }

                    kinds.Add(Running());
                    Assert.Equal(DragEffects.Copy, window.StartExternalDrag(new ExternalDragData(null, "a"), DragEffects.Copy));
                    kinds.Add(Running());
                    return true;
                };

                _ = SendMessageW(window.Hwnd, WM.WM_MOUSEMOVE, 0, 0);

                Assert.Equal([WorkKind.None], _duringDrag);
                Assert.Equal([WorkKind.Pointer, WorkKind.Pointer], kinds);
                Assert.Equal(WorkKind.None, Running());
            }
            finally
            {
                UiWork.Current = before;
                Win32Window.DragRunner = runner;
                _duringDrag = null;
            }
        });

    // The kind of the run that goes on.
    private static WorkKind Running()
    {
        WorkKind kind = UiWork.Pause();
        UiWork.Resume(kind);
        return kind;
    }

    private static int NoteDrag(IDataObject* data, IDropSource* source, uint allowed, uint* effect)
    {
        _duringDrag!.Add(Running());
        *effect = allowed;
        return Ole.DragDropDrop;
    }

    private static uint NoteMenu(HMENU menu, int x, int y, HWND hwnd)
    {
        _duringMenu!.Add(Running());
        return 0;
    }
}
