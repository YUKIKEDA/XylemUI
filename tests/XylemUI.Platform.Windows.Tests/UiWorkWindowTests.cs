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

    // The kind of the run that goes on.
    private static WorkKind Running()
    {
        WorkKind kind = UiWork.Pause();
        UiWork.Resume(kind);
        return kind;
    }

    private static uint NoteMenu(HMENU menu, int x, int y, HWND hwnd)
    {
        _duringMenu!.Add(Running());
        return 0;
    }
}
